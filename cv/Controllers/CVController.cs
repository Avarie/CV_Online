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

        var fileName = string.Format(Options.FileName, DateTime.Now.ToString(Options.DateFormat));
        return File(await cvStore.ReadPdfAsync(), "application/pdf", fileName);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();
}
