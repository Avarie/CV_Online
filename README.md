# CV_Online

This small web application allows you to make simple actions with your CV.

- online editing via a built-in rich text / HTML editor,
- download/export your CV to pdf file
- check visitor's actions in dedicated log

Used technologies and libraries:
- ASP.NET Core MVC on .NET 10 (LTS)
- TypeScript (no framework) for the online editor: `cv/ClientApp/editor.ts`, compiled to `wwwroot/js` on build (needs Node.js)
- PuppeteerSharp (headless Chrome) for PDF export: cross-platform. Set `Cv:ChromePath` to an installed Chrome/Chromium, or leave it empty to have Chrome downloaded into `cv/App_Data/chrome` on first start (~200 MB, needs internet)
- LiteDB 5 for logs (local file db)
- Plain responsive CSS (`cv/wwwroot/css`), no CSS framework or icon font

Settings (owner IPs, PDF file name, scale and document properties, Chrome path, title, footer, log db path) live in the `Cv` section of `cv/appsettings.json`.

Run locally: `dotnet run --project cv` → http://localhost:14681


Example: http://cv.freeze.pp.ua
