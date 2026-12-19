# CV_Online

A lightweight, self-hosted web application to host, edit, and export your CV to PDF. Built with .NET 10, vanilla TypeScript, PuppeteerSharp, and LiteDB—designed to run on bare-metal IIS or inside a Docker container without external database dependencies.

**Live Demo:** [cv.freeze.pp.ua](http://cv.freeze.pp.ua)

## Key Features

- **In-Place Rich Text & HTML Editor (`/Back/Edit`):** Custom lightweight TypeScript editor supporting headings, formatting, lists, alignment, images, links, and raw HTML source editing (`</>`).
- **Automated Background PDF Rendering:** Uses PuppeteerSharp (Headless Chrome) to render up-to-date PDF exports in the background upon saving, ensuring instant downloads.
- **Self-Healing Chrome Provisioning:** Automatically downloads Chrome Headless Shell on first startup if `Cv:ChromePath` is unset, with exponential background retries if network initialization fails.
- **IP-Based Access Control:** Admin routes (`/Back/Edit` and `/Back/List`) are restricted to configured `Cv:OwnerIps` addresses, transparently redirecting public visitors to the CV page.
- **Zero-Config Visitor Analytics (`/Back/List`):** Tracks the latest 200 page views and PDF downloads (timestamp, IP, action) in an embedded LiteDB 5 database.
- **Deployment-Safe Storage:** Content (`cv.html`), cached PDFs, and logs reside in `App_Data` (ignored by Git and publish profiles), preventing deployments from overwriting live CV edits.

## Tech Stack

- **Backend:** ASP.NET Core MVC (.NET 10 LTS), Background Services
- **Frontend:** Vanilla TypeScript (`cv/ClientApp/editor.ts`, compiled to `wwwroot/js` on build), Responsive CSS (no external UI frameworks)
- **PDF Engine:** PuppeteerSharp (Headless Chromium)
- **Storage:** LiteDB 5 (embedded NoSQL) & local HTML/PDF filesystem storage
- **Deployment:** Docker (Linux containers) & Windows IIS with CI/CD workflows

## Quick Start

### Local Run

1. **Prerequisites:** .NET 10 SDK and Node.js (used automatically during build to compile `editor.ts`).
2. **Run the application:**

   ```bash
   dotnet run --project cv
   ```

Open http://localhost:14681 to view the CV, http://localhost:14681/Back/Edit to edit, and http://localhost:14681/Back/List to inspect visitor logs (`127.0.0.1` and `::1` are allowed by default).

### Docker

Build and run with a persistent volume for `App_Data` (stores `cv.html`, generated PDFs, `log.db`, and the downloaded Headless Chrome binary):

```bash
docker build -t cv-online .
docker run -d -p 8080:8080 -v cv-data:/app/App_Data --name cv-online cv-online
```

Then open http://localhost:8080.

- The `cv-data` volume keeps your CV, the PDF, the visitor log and the downloaded Chrome across restarts and image updates.
- The image contains no `cv.html`: a new volume shows "Example" until you save the CV in the editor or copy yours in (`docker cp cv.html cv-online:/app/App_Data/`, or use a bind mount such as `-v /some/folder:/app/App_Data`).
- Chrome is downloaded into the volume on first start (see [PDF Export](#pdf-export-chrome)); the image only contains the libraries and fonts Chrome needs.
- The visitor log is written to `App_Data/log.db` in the volume (the image sets `Cv__FileDbPath`).

> **Docker Gateway Note:** When you open the site from the same machine (or from anywhere, on Docker Desktop), requests arrive from Docker's bridge gateway IP, not your own. To access `/Back/Edit` for local testing, look up the gateway IP (usually `172.17.0.1`):
>
> ```bash
> docker network inspect bridge -f "{{(index .IPAM.Config 0).Gateway}}"
> ```
>
> and allow it via an environment variable (this replaces the first entry of `Cv:OwnerIps`):
>
> ```bash
> docker run -d -p 8080:8080 -v cv-data:/app/App_Data -e Cv__OwnerIps__0=172.17.0.1 --name cv-online cv-online
> ```
>
> Don't do this on a server where other visitors reach the site the same way: they would count as the owner too.

## Editing the CV

Open `/Back/Edit` (locally: http://localhost:14681/Back/Edit).

- Only the owner's IPs can open it: add yours to `Cv:OwnerIps` (`::1` and `127.0.0.1` cover local runs). Anyone else is redirected to the CV page.
- Edit the text in place with the toolbar (headings, bold/italic, lists, alignment, images, links), or switch to the HTML source with the **Edit HTML source** button (`</>`).
- **Save** appears once something has changed. It writes `cv/App_Data/cv.html` immediately; the PDF is rendered in the background, so the next download is quick.
- `cv/App_Data/cv.html` is your content, not part of the code: Git ignores it and `dotnet publish` doesn't ship it, so a deployment never overwrites the live CV. Until it exists, the site shows "Example"; the first Save creates it. **Back it up yourself.**
- You can also edit `cv/App_Data/cv.html` by hand (or copy it to the server): the PDF is re-rendered on the next download, so it is never served out of date.

## Visitor Log

Open `/Back/List` (locally: http://localhost:14681/Back/List); the same owner-IP rule as the editor applies.

- Shows the latest 200 entries, newest first: date, visitor IP and action (`check CV` for a page view, `get Pdf` for a download).
- Entries are stored in a LiteDB file at `Cv:FileDbPath` (default `cv/App_Data/log.db`). To see older entries, open that file with a LiteDB viewer such as LiteDB Studio while the app is stopped.
- Behind a reverse proxy, the app sees the proxy's IP, both in the log and in the owner-IP check.

## PDF Export (Chrome)

PDF export needs Chrome on the server:

- Set `Cv:ChromePath` to an installed Chrome/Chromium, **or**
- Leave it empty: Chrome Headless Shell is downloaded into `cv/App_Data/chrome` on first start (needs internet once; ~120 MB download, ~540 MB on disk) and reused afterwards. Delete that folder to update Chrome. While it downloads, PDF links answer "try again in a minute"; the rest of the site works normally.
- **Linux:** Chrome needs its system libraries (e.g. `libnss3`). In containers (official .NET images set `DOTNET_RUNNING_IN_CONTAINER=true`) and when running as root, Chrome's sandbox can't start, so it is turned off automatically. Set `Cv:ChromeNoSandbox` to `true`/`false` to override (e.g. on other hosts reporting "No usable sandbox").
- If Chrome setup fails (no internet, wrong `ChromePath`), it is retried in the background (after 30 s, 1, 2 and 5 min, then every 10 min). Meanwhile, PDF links show an error page and the cause is logged.
- Behind an outbound proxy (`HTTP(S)_PROXY`), also set `NO_PROXY=localhost,127.0.0.1`: the app talks to Chrome over a local connection.

## Configuration (`cv/appsettings.json`)

All application settings live under the `Cv` section:

| Setting | Description |
| --- | --- |
| `Cv:OwnerIps` | Array of IP addresses permitted to access `/Back/Edit` and `/Back/List`. |
| `Cv:Title` | Site title. |
| `Cv:Footer` | Page footer; `{0}` is replaced by the current year. |
| `Cv:FileName` | Downloaded PDF file name; `{0}` is replaced by the date. |
| `Cv:DateFormat` | Date format used for `{0}` in `Cv:FileName` (default `yyyy-MM-dd`). |
| `Cv:PdfScale` | PDF render scale (default `0.65`). |
| `Cv:PdfInfo` | PDF document properties: `Title`, `Author`, `Subject`, `Keywords`. |
| `Cv:CvPath` | Path to the CV content file (defaults to `App_Data/cv.html`). |
| `Cv:ChromePath` | Path to a pre-installed Chrome/Chromium binary. Leave empty to auto-download Headless Shell into `App_Data/chrome`. |
| `Cv:ChromeNoSandbox` | Overrides Chromium `--no-sandbox` flag (automatically enabled in containers and when running as root). |
| `Cv:FileDbPath` | Path to the LiteDB visitor log database (defaults to `App_Data/log.db`). |
