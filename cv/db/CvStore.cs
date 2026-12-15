using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace cv.db;

/// <summary>
/// Reads and writes the CV HTML file, and keeps a ready-made PDF of it next to it
/// (App_Data/cv.html → App_Data/cv.pdf) so downloads don't wait for PDF rendering.
/// </summary>
/// <remarks>
/// <para>
/// cv.html is the owner's content, not part of the code: git ignores it and publish doesn't ship it.
/// Until it exists the CV is <see cref="DefaultHtml"/>; the first Save in the editor creates it.
/// </para>
/// <para>
/// cv.pdf.sha256 holds the hash of the HTML and render settings that cv.pdf was made from.
/// A download serves cv.pdf only when that hash matches the current cv.html and settings, so a CV
/// edited outside the editor (by hand, or replaced by a publish), or a changed PdfScale, is never
/// answered with an outdated PDF. File timestamps aren't used for this: their precision depends
/// on the file system (exFAT/FAT are coarse).
/// </para>
/// <para>
/// Each CV version is rendered at most once at a time: downloads and background refreshes that need
/// the same version share one render, and a finished render is only saved if it still matches cv.html.
/// </para>
/// </remarks>
public class CvStore
{
    /// <summary>The CV shown while cv.html doesn't exist yet.</summary>
    public const string DefaultHtml = "<h1>Example</h1>";

    private readonly string _htmlPath;
    private readonly string _pdfPath;
    private readonly string _hashPath;
    private readonly PdfRenderer _renderer;
    private readonly ILogger<CvStore> _logger;

    // Guards cv.html: saves at the same moment (e.g. a double-click) would otherwise clash,
    // and a read during a save could see half a file. Held only for the file operation itself.
    private readonly ReaderWriterLockSlim _htmlLock = new();

    // Guards reads and writes of the PDF and hash files; never held while rendering.
    private readonly SemaphoreSlim _pdfLock = new(1, 1);

    // Renders in progress, by hash of the version being rendered.
    private readonly Lock _rendersGate = new();
    private readonly Dictionary<string, Task<byte[]>> _renders = [];

    // Background refreshes run one at a time; at most one more waits (it reads the newest cv.html).
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private int _refreshWaiting;

    public CvStore(IOptions<CvOptions> options, IWebHostEnvironment env, PdfRenderer renderer, ILogger<CvStore> logger)
    {
        _htmlPath = Path.Combine(env.ContentRootPath, options.Value.CvPath);
        _pdfPath = Path.ChangeExtension(_htmlPath, ".pdf");
        _hashPath = _pdfPath + ".sha256";
        _renderer = renderer;
        _logger = logger;
    }

    public string Read()
    {
        _htmlLock.EnterReadLock();
        try
        {
            return File.Exists(_htmlPath) ? File.ReadAllText(_htmlPath) : DefaultHtml;
        }
        finally
        {
            _htmlLock.ExitReadLock();
        }
    }

    /// <summary>Saves the HTML and starts rendering the PDF next to it in the background.</summary>
    /// <remarks>
    /// Returns as soon as the HTML is on disk, so a slow render (or Chrome still being downloaded
    /// on first start) never makes the editor's Save fail. If the background render fails,
    /// <see cref="ReadPdfAsync"/> renders the PDF on the next download instead.
    /// </remarks>
    public void Write(string html)
    {
        _htmlLock.EnterWriteLock();
        try
        {
            // On a fresh checkout App_Data doesn't exist yet: it only holds files the app creates.
            Directory.CreateDirectory(Path.GetDirectoryName(_htmlPath)!);

            // Write a temp file and swap it in: a crash mid-save never leaves the only copy of the CV truncated.
            var tempPath = _htmlPath + ".tmp";
            File.WriteAllText(tempPath, html);
            File.Move(tempPath, _htmlPath, overwrite: true);
        }
        finally
        {
            _htmlLock.ExitWriteLock();
        }
        RefreshPdfInBackground();
    }

    /// <summary>
    /// Brings cv.pdf up to date with cv.html in the background: on Save, and once at startup
    /// (which also starts setting up Chrome). Waits for Chrome without holding any lock that
    /// downloads need, so downloads are never held up by it.
    /// </summary>
    public void RefreshPdfInBackground()
    {
        // One refresh already waiting will pick up this change too: it reads cv.html when it runs.
        if (Interlocked.Exchange(ref _refreshWaiting, 1) == 1) return;

        _ = Task.Run(async () =>
        {
            await _refreshGate.WaitAsync();
            Interlocked.Exchange(ref _refreshWaiting, 0);
            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    await _renderer.WaitUntilReadyAsync();

                    var html = Read();
                    var hash = Hash(html);
                    if (await ReadCachedPdfAsync(hash) is not null) return;
                    try
                    {
                        await RenderOnceAsync(html, hash);
                        return;
                    }
                    catch (PdfRendererNotReadyException) when (attempt < 3)
                    {
                        // Chrome vanished and is being set up again: wait for it, then try once more.
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The app is shutting down while Chrome setup was still pending.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not render {PdfPath} in the background; it will be rendered on the next download.", _pdfPath);
            }
            finally
            {
                _refreshGate.Release();
            }
        });
    }

    /// <summary>The CV as PDF: the saved file if it matches the current HTML, otherwise rendered now and saved.</summary>
    /// <exception cref="PdfRendererNotReadyException">A render is needed but Chrome is still being set up.</exception>
    /// <exception cref="PdfRendererUnavailableException">A render is needed but Chrome setup failed.</exception>
    public async Task<byte[]> ReadPdfAsync()
    {
        var html = Read();
        var hash = Hash(html);
        return await ReadCachedPdfAsync(hash) ?? await RenderOnceAsync(html, hash);
    }

    private async Task<byte[]?> ReadCachedPdfAsync(string hash)
    {
        await _pdfLock.WaitAsync();
        try
        {
            return File.Exists(_pdfPath) && File.Exists(_hashPath) && await File.ReadAllTextAsync(_hashPath) == hash
                ? await File.ReadAllBytesAsync(_pdfPath)
                : null;
        }
        finally
        {
            _pdfLock.Release();
        }
    }

    /// <summary>Renders this version and saves it, or joins a render of the same version already running.</summary>
    private Task<byte[]> RenderOnceAsync(string html, string hash)
    {
        lock (_rendersGate)
        {
            if (_renders.TryGetValue(hash, out var running)) return running;

            var render = RenderAndSaveAsync(html, hash);
            _renders[hash] = render;
            return render;
        }
    }

    private async Task<byte[]> RenderAndSaveAsync(string html, string hash)
    {
        try
        {
            await Task.Yield();  // let RenderOnceAsync register this render before it can finish
            var pdf = await _renderer.RenderAsync(html);
            await SaveIfCurrentAsync(hash, pdf);
            return pdf;
        }
        finally
        {
            lock (_rendersGate)
            {
                _renders.Remove(hash);
            }
        }
    }

    /// <summary>Saves the PDF unless cv.html changed while it was rendering (then a newer render will follow).</summary>
    private async Task SaveIfCurrentAsync(string hash, byte[] pdf)
    {
        await _pdfLock.WaitAsync();
        try
        {
            if (Hash(Read()) != hash) return;
            SavePdf(hash, pdf);
        }
        catch (Exception ex)
        {
            // Still serve the freshly rendered PDF; it just isn't cached.
            _logger.LogError(ex, "Could not save {PdfPath}.", _pdfPath);
        }
        finally
        {
            _pdfLock.Release();
        }
    }

    private void SavePdf(string htmlHash, byte[] pdf)
    {
        // Drop the old hash first: if anything below fails, the PDF counts as outdated, never as current.
        File.Delete(_hashPath);

        // Write to a temp file and swap it in, so a crash never leaves a half-written PDF behind.
        var tempPath = _pdfPath + ".tmp";
        File.WriteAllBytes(tempPath, pdf);
        File.Move(tempPath, _pdfPath, overwrite: true);

        File.WriteAllText(_hashPath, htmlHash);
    }

    private string Hash(string html) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_renderer.Settings + "\n" + html)));
}
