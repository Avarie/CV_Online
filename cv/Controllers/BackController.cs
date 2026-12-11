using cv.db;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace cv.Controllers;

[PrivacyShield]
public class BackController(CvStore cvStore, ILogRepository logRepo) : Controller
{
    public IActionResult Edit() => View();

    public IActionResult List() => View(logRepo.GetAll());

    public IActionResult Get() => Json(cvStore.Read());

    [HttpPost]
    public async Task<IActionResult> Save([FromBody] SaveRequest request)
    {
        await cvStore.WriteAsync(request.Cv);
        return Ok();
    }

    public record SaveRequest(string Cv);
}

/// <summary>Lets only the owner's IPs (Cv:OwnerIps) in; everyone else is sent to the CV page.</summary>
public class PrivacyShieldAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var options = context.HttpContext.RequestServices.GetRequiredService<IOptions<CvOptions>>().Value;
        var ip = context.HttpContext.Connection.RemoteIpAddress.Normalize();

        if (ip is not null && options.OwnerIps.Any(allowed => allowed.Trim() == ip)) return;
        context.Result = new RedirectResult("/");
    }
}
