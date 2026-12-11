namespace cv;

/// <summary>Settings from the "Cv" section of appsettings.json.</summary>
public class CvOptions
{
    public const string Section = "Cv";

    /// <summary>IPs allowed into the back office (edit / visitor list).</summary>
    public string[] OwnerIps { get; set; } = [];

    /// <summary>PDF file name; {0} is replaced by the date.</summary>
    public string FileName { get; set; } = "CV_{0}.pdf";

    /// <summary>Date format used for {0} in <see cref="FileName"/>.</summary>
    public string DateFormat { get; set; } = "yyyy-MM-dd";

    public string Title { get; set; } = "CV";

    /// <summary>Page footer; {0} is replaced by the current year.</summary>
    public string Footer { get; set; } = "";

    /// <summary><see cref="Footer"/> with {0} filled in with the current year.</summary>
    public string FooterText => string.Format(Footer, DateTime.Now.Year);

    /// <summary>The CV HTML, relative to the content root.</summary>
    public string CvPath { get; set; } = "App_Data/cv.html";

    /// <summary>LiteDB file for the visitor log.</summary>
    public string FileDbPath { get; set; } = "App_Data/log.db";

    /// <summary>
    /// Chrome or Chromium used to render the PDF. Leave empty to have Chrome Headless Shell downloaded
    /// into <see cref="ChromeDownloadPath"/> on first start (needs internet once: ~120 MB download,
    /// ~540 MB on disk). Until it's ready, PDF downloads answer 503 "try again in a minute".
    /// </summary>
    public string? ChromePath { get; set; }

    /// <summary>
    /// Where Chrome is downloaded when <see cref="ChromePath"/> is empty, relative to the content root.
    /// A downloaded build is reused on later starts; delete the folder to get the current Chrome.
    /// If you change it, update the App_Data\chrome exclusions in cv.csproj too, so builds don't scan
    /// the browser and publish doesn't copy it.
    /// </summary>
    public string ChromeDownloadPath { get; set; } = "App_Data/chrome";

    /// <summary>
    /// Start Chrome without its sandbox. Empty = automatic: on Linux when running as root or in a
    /// container (DOTNET_RUNNING_IN_CONTAINER=true, set by the official .NET images), where the
    /// sandbox can't start. Set true for other hosts where Chrome reports "No usable sandbox".
    /// </summary>
    public bool? ChromeNoSandbox { get; set; }

    /// <summary>
    /// PDF zoom, 0.1–2. 0.65 matches the old SelectPdf export (page laid out 1024px wide, then fitted
    /// to A4: about 8pt text); 1 is normal print size (12pt text).
    /// </summary>
    public decimal PdfScale { get; set; } = 0.65m;

    /// <summary>Document properties written into the PDF (shown in a PDF viewer's Properties).</summary>
    public PdfInfoOptions PdfInfo { get; set; } = new();
}

/// <summary>PDF document properties. Empty values are left out; an empty Title falls back to <see cref="CvOptions.Title"/>.</summary>
public class PdfInfoOptions
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string? Subject { get; set; }
    public string? Keywords { get; set; }
}
