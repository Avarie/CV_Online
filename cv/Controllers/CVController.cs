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
        ViewBag.cv = cvStore.Read();
        ViewBag.Title = Options.Title;
        return View();
    }

    public IActionResult GetPdf()
    {
        logRepo.Add(new LogItem(Request, "get Pdf"));

        var fileName = string.Format(Options.FileName, DateTime.Now.ToString(Options.DateFormat));
        return File(cvStore.ReadPdf(), "application/pdf", fileName);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();
}
