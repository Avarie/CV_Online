# CV_Online in a container.
#   docker build -t cv-online .
#   docker run -d -p 8080:8080 -v cv-data:/app/App_Data --name cv-online cv-online
# See "Docker" in README.md.

# --- Build: restore, compile (C# and the TypeScript editor), publish ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so changing the code doesn't download the packages again.
COPY global.json ./
COPY cv/cv.csproj cv/
RUN dotnet restore cv/cv.csproj

COPY cv/ cv/
RUN dotnet publish cv/cv.csproj -c Release -o /app --no-restore

# --- Run ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0

# Libraries and fonts Chrome Headless Shell needs to render the PDF. Chrome itself isn't installed here:
# the app downloads it into App_Data/chrome on the first start and keeps it in the volume.
# Without the fonts, the PDF has no readable text (DejaVu also covers Cyrillic).
RUN apt-get update \
 && apt-get install -y --no-install-recommends \
      ca-certificates \
      libnss3 libnspr4 libdbus-1-3 libexpat1 libglib2.0-0t64 \
      libatk1.0-0t64 libatk-bridge2.0-0t64 libcups2t64 libasound2t64 \
      libdrm2 libgbm1 libxkbcommon0 libx11-6 libxcb1 libxext6 \
      libxcomposite1 libxdamage1 libxfixes3 libxrandr2 \
      libpango-1.0-0 libcairo2 \
      fontconfig fonts-liberation fonts-dejavu-core \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app .

# App_Data (cv.html, cv.pdf, the visitor log and the downloaded Chrome) belongs to the app user, so that a
# new named volume mounted there is writable. It starts empty: the CV shows "Example" until the first Save.
RUN mkdir -p /app/App_Data && chown -R $APP_UID /app/App_Data
USER $APP_UID

# Keep the visitor log in the volume (appsettings.json may point to a Windows path).
ENV Cv__FileDbPath=App_Data/log.db

# ASP.NET Core images listen on 8080.
EXPOSE 8080
ENTRYPOINT ["dotnet", "cv.dll"]
