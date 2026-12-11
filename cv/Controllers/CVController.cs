using cv.db;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SelectPdf;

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

        var converter = new HtmlToPdf();
        converter.Options.MarginTop = 50;
        converter.Options.MarginLeft = 50;
        converter.Options.MarginRight = 50;
        converter.Options.MarginBottom = 50;

        var doc = converter.ConvertHtmlString(cvStore.Read());
        byte[] pdf;
        try
        {
            pdf = doc.Save();
        }
        finally
        {
            doc.Close();
        }

        var fileName = string.Format(Options.FileName, DateTime.Now.ToString(Options.DateFormat));
        return File(pdf, "application/pdf", fileName);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();
}
