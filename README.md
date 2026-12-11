# CV_Online

This small web application allows you to make simple actions with your CV.

- online editing via angular text/html editor,
- download/export your CV to pdf file
- check visitor's actions in dedicated log

Used technologies and libraries:
- ASP.NET Core MVC on .NET 10 (LTS)
- AngularJs 1.x for online editor
- Select.HtmlToPdf.NetCore for export (Windows only)
- LiteDB 5 for logs (local file db)

Settings (owner IPs, PDF file name, title, footer, log db path) live in the `Cv` section of `cv/appsettings.json`.

Run locally: `dotnet run --project cv` → http://localhost:14681


Example: http://cv.freeze.pp.ua
