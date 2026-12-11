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
}
