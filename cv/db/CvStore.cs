using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SelectPdf;

namespace cv.db;

/// <summary>
/// Reads and writes the CV HTML file, and keeps a ready-made PDF of it next to it
/// (App_Data/cv.html → App_Data/cv.pdf) so downloads don't wait for PDF rendering.
/// </summary>
/// <remarks>
/// cv.pdf.sha256 holds the hash of the HTML that cv.pdf was rendered from. A download serves
/// cv.pdf only when that hash matches the current cv.html, so a CV edited outside the editor
/// (by hand, or replaced by a publish) is never answered with an outdated PDF. File timestamps
/// aren't used for this: their precision depends on the file system (exFAT/FAT are coarse).
/// </remarks>
public class CvStore
{
    private readonly string _htmlPath;
    private readonly string _pdfPath;
    private readonly string _hashPath;
    private readonly ILogger<CvStore> _logger;

    // Guards every read and write of the PDF and hash files within this process.
    private readonly Lock _pdfLock = new();

    public CvStore(IOptions<CvOptions> options, IWebHostEnvironment env, ILogger<CvStore> logger)
    {
        _htmlPath = Path.Combine(env.ContentRootPath, options.Value.CvPath);
        _pdfPath = Path.ChangeExtension(_htmlPath, ".pdf");
        _hashPath = _pdfPath + ".sha256";
        _logger = logger;
    }

    public string Read() => File.ReadAllText(_htmlPath);

    /// <summary>Saves the HTML, then renders the PDF next to it.</summary>
    /// <remarks>
    /// If rendering fails the HTML is still saved, and <see cref="ReadPdf"/> renders the PDF
    /// on the next download instead.
    /// </remarks>
    public void Write(string html)
    {
        File.WriteAllText(_htmlPath, html);

        try
        {
            var pdf = RenderPdf(html);
            lock (_pdfLock)
            {
                SavePdf(Hash(html), pdf);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not render {PdfPath}; it will be rendered on the next download.", _pdfPath);
        }
    }

    /// <summary>The CV as PDF: the saved file if it matches the current HTML, otherwise rendered now and saved.</summary>
    public byte[] ReadPdf()
    {
        var html = Read();
        var hash = Hash(html);

        lock (_pdfLock)
        {
            if (File.Exists(_pdfPath) && File.Exists(_hashPath) && File.ReadAllText(_hashPath) == hash)
            {
                return File.ReadAllBytes(_pdfPath);
            }

            var pdf = RenderPdf(html);
            try
            {
                SavePdf(hash, pdf);
            }
            catch (Exception ex)
            {
                // Still serve the freshly rendered PDF; it just isn't cached.
                _logger.LogError(ex, "Could not save {PdfPath}.", _pdfPath);
            }
            return pdf;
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

    private static string Hash(string html) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(html)));

    private static byte[] RenderPdf(string html)
    {
        var converter = new HtmlToPdf();
        converter.Options.MarginTop = 50;
        converter.Options.MarginLeft = 50;
        converter.Options.MarginRight = 50;
        converter.Options.MarginBottom = 50;

        var doc = converter.ConvertHtmlString(html);
        try
        {
            return doc.Save();
        }
        finally
        {
            doc.Close();
        }
    }
}
