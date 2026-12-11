using cv;
using cv.db;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<CvOptions>(builder.Configuration.GetSection(CvOptions.Section));
builder.Services.AddSingleton<PdfRenderer>();
builder.Services.AddSingleton<CvStore>();
builder.Services.AddSingleton<ILogRepository, LogRepository>();
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Cv/Error");
}

app.UseStaticFiles();
app.UseRouting();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Cv}/{action=Index}/{id?}");

// Locate (or download) Chrome for PDF rendering in the background, so the first PDF doesn't wait for it.
app.Lifetime.ApplicationStarted.Register(() => _ = app.Services.GetRequiredService<PdfRenderer>().WarmUpAsync());

app.Run();
