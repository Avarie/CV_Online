using Microsoft.Extensions.Options;
using PuppeteerSharp;
using PuppeteerSharp.Media;

namespace cv;

/// <summary>Renders HTML to PDF with headless Chrome (PuppeteerSharp); works on Windows, Linux and macOS.</summary>
public sealed class PdfRenderer(IOptions<CvOptions> options, IWebHostEnvironment env, ILogger<PdfRenderer> logger)
{
    private readonly SemaphoreSlim _setupLock = new(1, 1);
    private string? _chromePath;

    /// <summary>
    /// Identifies how PDFs are rendered (engine and settings). Saved PDFs are tied to it,
    /// so changing the engine, PdfScale or PdfInfo re-renders them instead of serving old ones.
    /// </summary>
    public string Settings =>
        $"chrome;A4;margin=18mm;scale={options.Value.PdfScale};" +
        $"info={PdfTitle}|{Info.Author}|{Info.Subject}|{Info.Keywords}";

    private PdfInfoOptions Info => options.Value.PdfInfo;

    private string PdfTitle => string.IsNullOrWhiteSpace(Info.Title) ? options.Value.Title : Info.Title;

    public async Task<byte[]> RenderAsync(string html)
    {
        var launchOptions = new LaunchOptions { Headless = true, ExecutablePath = await GetChromePathAsync() };

        // A browser per render: renders are rare (on Save, or when cv.pdf is missing),
        // so it isn't worth keeping Chrome running in the background.
        await using var browser = await Puppeteer.LaunchAsync(launchOptions);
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

        return SetDocumentProperties(pdf);
    }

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

    /// <summary>
    /// Locates Chrome, downloading it on first use if no ChromePath is configured.
    /// Called once at startup (<see cref="WarmUpAsync"/>) so the first PDF doesn't wait for the download.
    /// </summary>
    private async Task<string> GetChromePathAsync()
    {
        if (_chromePath is not null) return _chromePath;

        await _setupLock.WaitAsync();
        try
        {
            if (_chromePath is not null) return _chromePath;

            var configured = options.Value.ChromePath;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                if (!File.Exists(configured))
                {
                    throw new FileNotFoundException($"Cv:ChromePath points to a missing file: {configured}");
                }
                return _chromePath = configured;
            }

            var folder = Path.Combine(env.ContentRootPath, options.Value.ChromeDownloadPath);
            var fetcher = new BrowserFetcher(new BrowserFetcherOptions { Path = folder, Browser = SupportedBrowser.Chrome });
            logger.LogInformation("Making sure Chrome for PDF rendering is in {Folder} (downloads it the first time)…", folder);
            var installed = await fetcher.DownloadAsync();
            return _chromePath = installed.GetExecutablePath();
        }
        finally
        {
            _setupLock.Release();
        }
    }

    /// <summary>Prepares Chrome in the background at startup; failures are logged, and retried on the next render.</summary>
    public async Task WarmUpAsync()
    {
        try
        {
            logger.LogInformation("PDF rendering uses Chrome at {Path}", await GetChromePathAsync());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Chrome for PDF rendering isn't available yet; it will be retried on the next PDF.");
        }
    }
}
