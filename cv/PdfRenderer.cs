using Microsoft.Extensions.Options;
using PuppeteerSharp;
using PuppeteerSharp.Media;

namespace cv;

/// <summary>Thrown when a PDF is requested while Chrome is still being set up (e.g. downloaded on first start).</summary>
public class PdfRendererNotReadyException() : Exception("The PDF renderer is still being set up.");

/// <summary>Thrown when a PDF is requested after Chrome setup failed; the cause is the inner exception.</summary>
public class PdfRendererUnavailableException(Exception cause)
    : Exception($"Chrome for PDF rendering isn't available ({cause.Message}); setup is retried in the background.", cause);

/// <summary>Renders HTML to PDF with headless Chrome (PuppeteerSharp); works on Windows, Linux and macOS.</summary>
/// <remarks>
/// Chrome is either the configured Cv:ChromePath, or Chrome Headless Shell downloaded into
/// Cv:ChromeDownloadPath on first start. Setup runs once in the background and retries with growing
/// pauses until it succeeds. Web requests never wait for it or start it again: <see cref="RenderAsync"/>
/// throws <see cref="PdfRendererNotReadyException"/> while the first attempt runs and
/// <see cref="PdfRendererUnavailableException"/> (with the real cause) after a failure.
/// Only background work waits (<see cref="WaitUntilReadyAsync"/>).
/// </remarks>
public sealed class PdfRenderer(
    IOptions<CvOptions> options, IWebHostEnvironment env, IHostApplicationLifetime lifetime, ILogger<PdfRenderer> logger)
{
    // Pauses between setup attempts; the last one repeats.
    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)];

    private readonly Lock _setupGate = new();
    private Task<Chrome>? _setup;          // the one setup job; completes when Chrome is ready
    private volatile Exception? _lastFailure;

    // Builds downloaded by this process (see LocateChromeAsync).
    private readonly HashSet<string> _downloadedBuilds = [];

    private sealed record Chrome(string ExecutablePath, HeadlessMode Mode);

    /// <summary>
    /// Identifies how PDFs are rendered (engine and settings). Saved PDFs are tied to it,
    /// so changing the engine, PdfScale or PdfInfo re-renders them instead of serving old ones.
    /// </summary>
    public string Settings =>
        $"chrome;A4;margin=18mm;scale={options.Value.PdfScale};" +
        $"info={PdfTitle}|{Info.Author}|{Info.Subject}|{Info.Keywords}";

    private PdfInfoOptions Info => options.Value.PdfInfo;

    private string PdfTitle => string.IsNullOrWhiteSpace(Info.Title) ? options.Value.Title : Info.Title;

    /// <summary>Waits until Chrome is available (downloading it if needed). For background work only.</summary>
    public Task WaitUntilReadyAsync() => Setup();

    /// <summary>Renders right away; never waits for Chrome setup.</summary>
    /// <exception cref="PdfRendererNotReadyException">Chrome is still being set up.</exception>
    /// <exception cref="PdfRendererUnavailableException">Chrome setup failed (and is being retried).</exception>
    public async Task<byte[]> RenderAsync(string html)
    {
        var setup = Setup();
        if (!setup.IsCompletedSuccessfully)
        {
            if (_lastFailure is { } failure) throw new PdfRendererUnavailableException(failure);
            throw new PdfRendererNotReadyException();
        }
        var chrome = setup.Result;

        // Chrome can disappear while the app runs (its folder deleted to update it, or the system
        // Chrome at Cv:ChromePath uninstalled): set it up again instead of failing until a restart.
        if (!File.Exists(chrome.ExecutablePath))
        {
            logger.LogWarning("Chrome at {Path} is gone; setting it up again.", chrome.ExecutablePath);
            RestartSetup(setup);
            throw new PdfRendererNotReadyException();
        }

        var started = DateTime.UtcNow;

        // A browser per render: renders are rare (on Save, or when cv.pdf is missing),
        // so it isn't worth keeping Chrome running in the background.
        await using var browser = await Puppeteer.LaunchAsync(LaunchOptionsFor(chrome));
        await using var page = await browser.NewPageAsync();

        // cv.html is an HTML fragment without styles; it is rendered with the browser's defaults.
        await page.SetContentAsync(
            $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"></head><body>{html}</body></html>",
            new SetContentOptions { WaitUntil = [WaitUntilNavigation.Load] }); // wait for images too

        var pdf = await page.PdfDataAsync(new PdfOptions
        {
            Format = PaperFormat.A4,
            Scale = options.Value.PdfScale,
            PrintBackground = true,
            MarginOptions = new MarginOptions { Top = "18mm", Right = "18mm", Bottom = "18mm", Left = "18mm" },
        });

        logger.LogInformation("Rendered the CV PDF in {Ms} ms.", (int)(DateTime.UtcNow - started).TotalMilliseconds);
        return SetDocumentProperties(pdf);
    }

    private LaunchOptions LaunchOptionsFor(Chrome chrome) => new()
    {
        ExecutablePath = chrome.ExecutablePath,
        HeadlessMode = chrome.Mode,
        Args = DisableSandbox ? ["--no-sandbox", "--disable-setuid-sandbox"] : [],
    };

    /// <summary>
    /// Chrome's sandbox can't start in most containers: as root it refuses to, and as a normal user
    /// (e.g. "app" in the official .NET images) Docker's default seccomp profile blocks it.
    /// Cv:ChromeNoSandbox overrides the automatic choice.
    /// </summary>
    private bool DisableSandbox => options.Value.ChromeNoSandbox ?? (
        OperatingSystem.IsLinux() &&
        (Environment.UserName == "root" || Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true"));

    /// <summary>
    /// Writes Title, Author, Subject and Keywords (Cv:PdfInfo) into the PDF. Chrome itself only sets
    /// Title (from &lt;title&gt;) and puts its user-agent string in Creator, so they are set afterwards.
    /// </summary>
    private byte[] SetDocumentProperties(byte[] pdf)
    {
        var properties = new Dictionary<string, string>
        {
            ["Title"] = PdfTitle,
            ["Author"] = Info.Author ?? "",
            ["Subject"] = Info.Subject ?? "",
            ["Keywords"] = Info.Keywords ?? "",
            ["Creator"] = "CV Online",
            ["Producer"] = "Chrome (Skia/PDF) via PuppeteerSharp",
        };
        foreach (var empty in properties.Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList())
        {
            properties.Remove(empty);
        }

        try
        {
            return PdfDocumentInfo.Set(pdf, properties);
        }
        catch (NotSupportedException ex)
        {
            // Not worth failing the download over: serve the PDF without the properties.
            logger.LogWarning(ex, "Could not set the PDF document properties.");
            return pdf;
        }
    }

    /// <summary>The one Chrome setup job, started on first use (at startup, by the background PDF refresh).</summary>
    private Task<Chrome> Setup()
    {
        lock (_setupGate)
        {
            return _setup ??= Task.Run(SetupWithRetriesAsync);
        }
    }

    /// <summary>Discards a finished setup whose Chrome stopped working, so the next use sets it up again.</summary>
    private void RestartSetup(Task<Chrome> broken)
    {
        lock (_setupGate)
        {
            if (_setup == broken) _setup = null;  // another request may already have restarted it
        }
        Setup();
    }

    /// <summary>Tries to locate (or download) Chrome until it works; ends only on success or app shutdown.</summary>
    private async Task<Chrome> SetupWithRetriesAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var chrome = await LocateChromeAsync();
                _lastFailure = null;
                return chrome;
            }
            catch (Exception ex) when (!lifetime.ApplicationStopping.IsCancellationRequested)
            {
                _lastFailure = ex;
                var delay = RetryDelays[Math.Min(attempt, RetryDelays.Length - 1)];
                logger.LogError(ex, "Chrome for PDF rendering isn't available; retrying in {Delay}.", delay);
                await Task.Delay(delay, lifetime.ApplicationStopping);
            }
        }
    }

    private async Task<Chrome> LocateChromeAsync()
    {
        var configured = options.Value.ChromePath;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!File.Exists(configured))
            {
                throw new FileNotFoundException($"Cv:ChromePath points to a missing file: {configured}");
            }
            var system = new Chrome(configured, HeadlessMode.True);
            await TestStartAsync(system);
            logger.LogInformation("PDF rendering uses Chrome at {Path}", configured);
            return system;
        }

        // Chrome Headless Shell: the build of Chrome made for automation, about half the size of full Chrome.
        var folder = Path.Combine(env.ContentRootPath, options.Value.ChromeDownloadPath);
        var fetcher = new BrowserFetcher(new BrowserFetcherOptions
        {
            Path = folder,
            Browser = SupportedBrowser.ChromeHeadlessShell,
        });

        // Use a build that's already there: DownloadAsync() looks up the current stable release online,
        // so calling it on every start would need internet and fetch a new build after each Chrome
        // release. To update Chrome, delete the folder; the next start downloads the current build.
        // Only builds for this platform count: App_Data may be shared with another OS (e.g. a Docker volume).
        var installed = fetcher.GetInstalledBrowsers()
            .Where(b => b.Browser == SupportedBrowser.ChromeHeadlessShell && b.Platform == fetcher.Platform)
            .Where(b => File.Exists(b.GetExecutablePath()))
            .MaxBy(b => Version.TryParse(b.BuildId, out var version) ? version : new Version());
        if (installed is null)
        {
            logger.LogInformation("Downloading Chrome Headless Shell (~120 MB) into {Folder}…", folder);
            installed = await fetcher.DownloadAsync();
            lock (_downloadedBuilds) _downloadedBuilds.Add(installed.BuildId);
        }

        var chrome = new Chrome(installed.GetExecutablePath(), HeadlessMode.Shell);
        try
        {
            await TestStartAsync(chrome);
        }
        catch (Exception ex)
        {
            // A build left from an earlier run may be incomplete (e.g. the app stopped while unpacking it):
            // delete it, so the next attempt downloads it again. A build this run downloaded is kept, because
            // then the cause is the machine (missing libraries, sandbox), and downloading again won't help.
            bool downloadedNow;
            lock (_downloadedBuilds) downloadedNow = _downloadedBuilds.Contains(installed.BuildId);
            if (!downloadedNow)
            {
                logger.LogWarning(ex, "Chrome Headless Shell {Build} doesn't start; deleting it to download it again.", installed.BuildId);
                try
                {
                    fetcher.Uninstall(installed.BuildId);
                }
                catch (Exception uninstallEx)
                {
                    // E.g. a file still locked by the Chrome that just failed; the next attempt tries again.
                    // Keep rethrowing the start failure: it's the cause worth reporting.
                    logger.LogWarning(uninstallEx, "Could not delete Chrome Headless Shell {Build}.", installed.BuildId);
                }
            }
            throw;
        }

        logger.LogInformation("PDF rendering uses Chrome Headless Shell {Build} at {Path}", installed.BuildId, chrome.ExecutablePath);
        return chrome;
    }

    /// <summary>Starts and closes Chrome once, so a broken install fails setup instead of a visitor's PDF.</summary>
    private async Task TestStartAsync(Chrome chrome)
    {
        await using var browser = await Puppeteer.LaunchAsync(LaunchOptionsFor(chrome));
        await browser.CloseAsync();
    }
}
