# CV_Online

This small web application allows you to make simple actions with your CV.

- online editing via a built-in rich text / HTML editor,
- download/export your CV to pdf file
- check visitor's actions in dedicated log

Used technologies and libraries:
- ASP.NET Core MVC on .NET 10 (LTS)
- TypeScript (no framework) for the online editor: `cv/ClientApp/editor.ts`, compiled to `wwwroot/js` on build (needs Node.js)
- PuppeteerSharp (headless Chrome) for PDF export: cross-platform
- LiteDB 5 for logs (local file db)
- Plain responsive CSS (`cv/wwwroot/css`), no CSS framework or icon font

Settings (owner IPs, PDF file name, scale and document properties, Chrome path, title, footer, log db path) live in the `Cv` section of `cv/appsettings.json`.

PDF export needs Chrome on the server:
- set `Cv:ChromePath` to an installed Chrome/Chromium, or
- leave it empty: Chrome Headless Shell is downloaded into `cv/App_Data/chrome` on the first start (needs internet once; ~120 MB download, ~540 MB on disk) and reused afterwards. Delete that folder to update Chrome. While it downloads, PDF links answer "try again in a minute"; the rest of the site works normally.
- Linux: Chrome needs its system libraries (e.g. `libnss3`). In containers (official .NET images set `DOTNET_RUNNING_IN_CONTAINER=true`) and as root, Chrome's sandbox can't start, so it's turned off automatically; set `Cv:ChromeNoSandbox` to `true`/`false` to override (e.g. other hosts reporting "No usable sandbox").
- If Chrome setup fails (no internet, wrong `ChromePath`), it's retried in the background (30 s, 1, 2, 5, then every 10 min); PDF links show an error page meanwhile and the cause is logged.
- Behind an outgoing proxy (`HTTP(S)_PROXY`), also set `NO_PROXY=localhost,127.0.0.1`: the app talks to Chrome over a local connection.

Run locally: `dotnet run --project cv` → http://localhost:14681

## Editing the CV

Open `/Back/Edit` (locally: http://localhost:14681/Back/Edit).

- Only the owner's IPs can open it: add yours to `Cv:OwnerIps` (`::1` and `127.0.0.1` cover local runs). Anyone else is sent to the CV page.
- Edit the text in place with the toolbar (headings, bold/italic, lists, alignment, images, links), or switch to the HTML source with the **Edit HTML source** button (`</>`).
- **Save** appears once something has changed. It writes `cv/App_Data/cv.html` right away; the PDF is rendered in the background, so the next download is quick.
- `cv/App_Data/cv.html` is your content, not part of the code: git ignores it and `dotnet publish` doesn't ship it, so a deploy never overwrites the live CV. Until it exists, the site shows "Example"; the first Save creates it. Back it up yourself.
- You can also edit `cv/App_Data/cv.html` by hand (or copy it to the server): the PDF is re-rendered on the next download, never served out of date.

## Visitor log

Open `/Back/List` (locally: http://localhost:14681/Back/List), with the same owner-IP rule as the editor.

- Shows the latest 200 entries, newest first: date, visitor IP and action (`check CV` for a page view, `get Pdf` for a download).
- Entries are kept in a LiteDB file at `Cv:FileDbPath` (default `cv/App_Data/log.db`). To see older entries, open that file with a LiteDB viewer such as LiteDB Studio while the app is stopped.
- Behind a reverse proxy the app sees the proxy's IP, both in the log and in the owner-IP check.

## Docker

```
docker build -t cv-online .
docker run -d -p 8080:8080 -v cv-data:/app/App_Data --name cv-online cv-online
```
→ http://localhost:8080

- The `cv-data` volume keeps `cv.html`, the PDF, the visitor log and the downloaded Chrome across restarts and image updates. The image has no `cv.html`: a new volume shows "Example" until you save the CV in the editor, or copy yours in (`docker cp cv.html cv-online:/app/App_Data/`, or put it in the folder of a bind mount `-v /some/folder:/app/App_Data`).
- Chrome is downloaded into the volume on the first start (see PDF export above); the image only has the libraries and fonts it needs.
- The visitor log goes to `App_Data/log.db` in the volume (the image sets `Cv__FileDbPath`).
- The editor and log only let in `Cv:OwnerIps`. Opened from the same machine (and on Docker Desktop, from anywhere), requests reach the app from Docker's gateway, not your IP. For local testing, allow the gateway: get it with `docker network inspect bridge -f "{{(index .IPAM.Config 0).Gateway}}"` (usually `172.17.0.1`) and add e.g. `-e Cv__OwnerIps__0=172.17.0.1` (this replaces the first entry of `Cv:OwnerIps`). Don't do that on a server where others reach the site the same way: they'd count as the owner too.

Example: http://cv.freeze.pp.ua
