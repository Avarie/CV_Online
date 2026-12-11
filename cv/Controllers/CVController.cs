using cv.db;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace cv.Controllers;

public class CvController(CvStore cvStore, ILogRepository logRepo, IOptions<CvOptions> options) : Controller
{
    private CvOptions Options => options.Value;

    public IActionResult Index()
    {
        logRepo.Add(new LogItem(Request, "check CV"));
        ViewBag.Title = Options.Title;
        return View(nameof(Index), cvStore.Read());
    }

    public async Task<IActionResult> GetPdf()
    {
        logRepo.Add(new LogItem(Request, "get Pdf"));

        byte[] pdf;
        try
        {
            pdf = await cvStore.ReadPdfAsync();
        }
        catch (PdfRendererNotReadyException)
        {
            // Only right after the first start, while Chrome is being downloaded.
            Response.Headers.RetryAfter = "60";
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The PDF is being prepared. Please try again in a minute.");
        }
        // PdfRendererUnavailableException (Chrome setup failed) is left to the error handler:
        // it's logged with the real cause and the visitor gets the error page.

        var fileName = string.Format(Options.FileName, DateTime.Now.ToString(Options.DateFormat));
        return File(pdf, "application/pdf", fileName);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();
}
