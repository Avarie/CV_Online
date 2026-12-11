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

// In the background: set up Chrome (downloading it on first start) and bring cv.pdf up to date.
app.Lifetime.ApplicationStarted.Register(() => app.Services.GetRequiredService<CvStore>().RefreshPdfInBackground());

app.Run();
