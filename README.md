# NextPVR Artwork Portal — NextPVR module

An in-process module for **NextPVR v7.2** (catalog.xml 1.2) providing a web portal for artwork management and selected automated TV guide (EPG) features. Users can browse their library, add or replace posters, fanart, landscapes and banners, repair `catalog.xml` files and clear the thumbnail cache. EPG features also provide configuration options for automatic guide data acquisition. Everything is accessible from a browser without SSH, an additional service, a separate port or another password.

[Version française du README](README.fr.md)

> The web interface is available in **French and English**. Module version: **2.5.11**.

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support%20the%20project-ffdd00?style=flat-square&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/nolipro)

### What's new in 2.5.11

- **Automatic XMLTV import** from a server-accessible file or an allowlisted HTTPS URL.
- **Daily scheduling** with configurable time and IANA timezone.
- **Refresh now** to manually trigger the configured automatic import.
- **Import tracking** with last attempt, last success, next run and current status.
- **Manual import preserved** for JSON and XMLTV files.
- **Metadata preservation** including XMLTV programme information and artwork.
- **Independent sources** for TVTV.ca, Gracenote and local imports.
- **Security** with 2 MiB JSON and 64 MiB XMLTV limits.
- **Bilingual interface** with French and English translations and file-size formatting.
- **Validation**: 99 .NET tests and 5 JavaScript tests passed.

See `RELEASE-NOTES-2.5.11.en.md` for details.

### What's new in 2.5.10

- **EPG buttons fixed**: **Save** (FR: **Enregistrer**) now only saves settings for both TVTV.ca and Gracenote; **Refresh guide** starts the download and works from both the portal dialog and the embedded NextPVR panel (no blocking browser confirmation).
- **Portal language in embedded EPG**: the NextPVR Guide panel now follows the Artwork Portal FR/EN selection and browser language instead of NextPVR's own language setting.
- **Artwork search filtering**: vertical TMS posters/key art (`p`, `v`, `b_v`) are offered only for **Poster**; horizontal backgrounds (`b_h`) and episode stills (`e`) are offered only for **Fanart** and **Landscape**.
- **Guide poster priority**: downloaded-guide artwork is now listed before TVTV.ca website extras, so a poster/key art present in the guide is the first/default choice when available, while the other formats keep their existing logic.
- **Validation**: 96 automated .NET tests passed.

See `RELEASE-NOTES-2.5.10.en.md` for details.

### What's new in 2.5.9

- **EPG channel picker**: added a **Hide unselected** / **Show unselected** button next to **Deselect all**; selected channels remain checked and visible while unselected channels can be hidden or shown again.
- **Channel tiles**: compact three-column channel cards with checkboxes, channel number pills, channel logos from the guide and the numeric guide channel ID under the name (for example `72750` for CHLTDT), preserving the selected/unselected colour distinction without zoom effects and fixing the selection-mode overflow on iPad.
- **Gracenote guide coverage**: when 14 days (or any other duration) is selected, the Gracenote guide now starts at the current grid slot instead of yesterday and fetches one extra 3-hour chunk, so it covers the full requested real duration from now.
- **Localized progress messages**: TVTV.ca and Gracenote download phases and status details now follow the Artwork Portal language (French for FR, English otherwise).
- **TVTV.ca website artwork**: TVTV.ca artwork search now includes the newer website poster/background URLs (`https://www.tvtv.ca/api/v2/gn/pi/assets/...`) alongside the downloaded guide artwork, and series key art is kept as an additional guide icon.
- **Open NextPVR button**: the portal's **Open NextPVR** button now opens NextPVR's `guide.html` page instead of `index.html`.
- **Updater support prompt**: `scripts/update-stack.sh` now displays a bilingual support message with a clickable link to `https://buymeacoffee.com/nolipro` (and an optional macOS dialog).
- **Documentation**: added generic FR/EN installation and update guides in `docs/` and linked them from both READMEs and `MISE-A-JOUR-NEXTPVR.fr.md`.
- **Validation**: 95 automated .NET tests passed.

See `RELEASE-NOTES-2.5.9.en.md` for details.

### What's new in 2.5.8

- **TVTV.ca download time**: the TVTV.ca acquisition now persists its total download duration, shows it live while downloading and appends it to **Last updated** on completion, just like Gracenote.
- **Validation**: 92 automated .NET tests passed.

See `RELEASE-NOTES-2.5.8.en.md` for details.

### What's new in 2.5.7

- **Guide posters**: TMS vertical poster assets (`p<id>_v_...`) are now accepted as posters, fixing missing results such as *Destin de femmes*.
- **Auto artwork search ordering**: guide sources (Gracenote, TVTV.ca, TV Grid) are listed before external providers so localized guide posters (such as *Louis Cyr*) appear first.
- **Validation**: 92 automated .NET tests passed.

See `RELEASE-NOTES-2.5.7.en.md` for details.

### What's new in 2.5.6

- **TVTV.ca 3-button mode**: the TVTV.ca EPG screen shows **Save**, **Refresh guide** and **Download XMLTV**; the manual Refresh action works for TVTV.ca as well as Gracenote.
- **One-click stack updates**: `scripts/update-stack.sh` updates the module commit and/or the NextPVR base image while preserving `/config`, volumes, secrets and settings, with automatic backups and guided environment-aware installation suggestions.
- **Validation**: 92 automated .NET tests passed.

See `RELEASE-NOTES-2.5.6.en.md` for details.

### What's new in 2.5.5

- **Gracenote channel picker**: lists every channel of the selected lineup and checks the channels active in NextPVR in active mode, in both the embedded panel and the portal dialog.
- **Guide duration split**: choose the total Gracenote guide duration (7, 10 or 14 days) separately from the enriched-details duration (1, 7 or 14 days, capped to the total).
- **Faster Gracenote acquisition**: duplicate programme details are processed once, series details cached for another episode are reused before downloading again, and the details cache is no longer age-purged by default (`DETAILS_MAX_AGE_DAYS=0`), while preserving HTTP 429/Retry-After handling.
- **Download progress**: the progress window now shows downloaded MB, total guide/details duration and elapsed time alongside the phase; *Guide status* also shows the guide duration and total download time.
- **Schedules Direct disabled by default**: the native Schedules Direct section is hidden by default on the NextPVR Guide page and can be shown again from the EPG panel; saved credentials are preserved.
- **Original theme harmonization**: when NextPVR's original theme is selected (or forced), the embedded EPG panel switches to the neutral dark/grey NextPVR palette with blue accents and white inputs.
- **Guide colours fixed**: listings whose recording has ended fall back to their normal/genre colour instead of staying green.
- **Documentation**: removed the duplicated NextPVR automatic EPG settings image from the README.
- **Validation**: 92 automated .NET tests passed, plus EPG script syntax and Retry-After tests.

See `RELEASE-NOTES-2.5.5.en.md` for details.

### What's new in 2.5.4

- **Gracenote progress**: the embedded NextPVR EPG panel now shows the same indeterminate progress bar as the portal dialog while a Gracenote guide download is running.
- **TVTV.ca unchanged**: determinate progress remains unchanged for TVTV.ca acquisitions.
- **Validation**: 90 automated .NET tests passed.

See `RELEASE-NOTES-2.5.4.en.md` for details.

### What's new in 2.5.3

- **Automatic search**: new Automatic (all sources) mode aggregating NextPVR plugins, TMDB, TVmaze and TV guides.
- **Artwork types**: results grouped by source and filtered for posters, fanart, landscapes and banners.
- **No cast photos as posters**: guide episode stills are excluded from poster suggestions in TVTV.ca, Gracenote and TV Grid.
- **Full-size images**: TheTVDB thumbnails and TVmaze medium portraits are upgraded to originals.
- **Isolated previews**: authenticated artwork options endpoint and allow-listed image preview proxy.
- **Validation**: 90 automated .NET tests passed.

See `RELEASE-NOTES-2.5.3.en.md` for details.

### What's new in 2.5.2

- **Gracenote channels**: improved filtering based on configured selections.
- **Channel catalog**: 64 channels with natural numeric sorting.
- **Manual selection**: improved persistence of selected channels.
- **Independent guides**: Gracenote and TVTV.ca settings remain separate.
- **XMLTV safety**: stronger validation before publication.
- **Bilingual errors**: English and French channel-selection messages.
- **Validation**: 87 automated .NET tests passed.

See `RELEASE-NOTES-2.5.2.en.md` for details.

### What's new in 2.5.1

- **Gracenote reliability**: improved runtime paths and separation
  of bundled scripts from persistent data.
- **HTTP 429 protection**: configurable request pacing and Retry-After handling.
- **Cache integrity**: CRC32/ISIZE GZIP validation and deterministic
  series cache reconstruction using `seriesId`.
- **XMLTV validation**: stronger checks before publication to reduce
  the risk of replacing a complete guide with an incomplete one.
- **EPG interface**: improved acquisition progress reporting.
- **Validation**: 84 .NET tests passed, together with targeted
  Retry-After, XMLTV and GZIP tests.

See `RELEASE-NOTES-2.5.1.en.md` for details.

### What's new in 2.5.0

- **Automated TVTV.ca guide**: **Settings → Guide** (`/epg.html`) now embeds a two-column guide
  panel under **Schedules Direct** (postal code, reception, provider/lineup, **Save**,
  **Refresh guide**, **Download XMLTV**, plus a status card). An optional daily time downloads TVTV.ca automatically
  at the chosen local time, even when no page is open. `artwork-portal/tvtv.xml` is automatically
  registered as an XMLTV source in **Settings → Guide → EPG Sources** through NextPVR's API, with a
  documented manual fallback; see `EPG-LOCAL.en.md`.
- **Readable Channels grid**: in **Settings → Channels**, channel rows now use the same palette as
  the **Settings → Devices** list — rounded navy cards (`--ap-panel`) on the page background,
  amber channel names (`--ap-accent-2`), muted details (`--ap-muted`), green EPG source
  (`--ap-ok`) and a lighter panel (`--ap-panel-2`) on hover/selection — instead of the grey stripes
  or coloured overlays that clashed with the portal palette.
- **"TV Guide" artwork source**: alongside TVmaze and TMDB, **Search Online** now offers the images
  already referenced by NextPVR's TV guide. The module reads `EPG_EVENT.title`, `md5` (a
  `https://zpmc.tmsimg.com/assets/…` URL) and `start_time` from `npvr.db3` in read-only mode,
  groups results by show and image (frequency first, then recency) and previews them through an
  internal proxy (`api/grid/preview`) restricted to the TMS image host and 5 MB. When the database
  is missing or unreadable, the source stays visible but reports "TV guide unavailable" without
  blocking the other sources.
- **"TVTV.ca" artwork source**: **Search Online** also offers a dedicated **TVTV.ca** source. The
  module locates the 6-hour windows containing the searched title in `artwork-portal/tvtv.xml`,
  queries the matching TVTV.ca grid, extracts TMS thumbnails
  (`https://zpmc.tmsimg.com/assets/…`) and serves previews through `api/tvtv/preview`. The
  generated XMLTV now includes an `<icon>` element when a thumbnail is available.
- **Backups: restore, undo and permanent delete**: the new **Backups** dialog lists folders in
  `artwork-portal-backups/` and restores a backup in one click. Before every restore, a
  `pre-restore` backup of the current state is created (including the `addedFiles` that the restore
  recreates), so the restore can be undone by restoring that backup. Files created by the original
  operation are removed, copies are atomic and folder names/manifests are strictly validated. Each
  backup also has a **Delete** button with an explicit confirmation: `POST /api/backups/delete`
  removes only that backup folder (strict name/manifest validation, symlinks refused) without
  touching the current artwork or catalog.
- **Diagnostics**: the **Diagnostics** button (or `GET /api/diagnostics`) produces a redacted JSON
  report (version, runtime, configuration, paths, stats, TMDB flags as booleans, TV guide, backups)
  that can be copied in one click for support. It never contains tokens, passwords or secrets.
- **Read-only mode**: `PORTAL_READ_ONLY=1` (or `true`, `yes`, `on`) disables all API writes (`403`,
  localized `http.readOnly` message) while keeping read access available; the UI shows a
  "Read-only" badge and notice and disables mutation actions. `readOnly` is exposed by `api/me` and
  `api/status`.
- **Version bump**: module version is now 2.5.0.

### What's new in 2.4.1

- **Smart Artwork Search**: in a show's detail panel, **Search Online** queries TVmaze (no key
  required) or optional TMDB, previews posters/backdrops/landscapes/banners and adds or replaces
  artwork after manual confirmation.
- **Browser-only TMDB setup**: open **Search Online → Configure TMDB**, confirm the NextPVR
  administrator password and paste your TMDB API Read Access Token. No `.env` edit or container
  restart is required. The password is verified server-side and never stored or logged; setup is
  accepted only over HTTPS or `localhost`, with CSRF/origin checks and failed-attempt
  rate-limiting. The token is validated with TMDB, saved owner-only in
  `<userData>/artwork-portal/tmdb-token.txt` and never returned to the browser.
  `TMDB_READ_ACCESS_TOKEN` still takes precedence; set `PORTAL_TMDB_BROWSER_SETUP=0` to disable
  browser setup, and the explicit legacy env mode remains supported.
- **Credits and typography**: the About/Credits dialog shows TMDB attribution and the bundled
  logo; Search Online and the Credits link share the portal's typography (muted link, matching
  font and size, no underline).
- **Version bump**: module version is now 2.4.1.

### EPG documentation

- [TV Guide / EPG (English)](https://github.com/nolipro/npvr-artwork-portal-module/wiki/EN-TV-Guide-EPG)
- [Guide TV / EPG (Français)](https://github.com/nolipro/npvr-artwork-portal-module/wiki/FR-Guide-TV-EPG)

#### NextPVR automatic EPG update settings

![NextPVR automatic EPG update settings](docs/automatic_epg.jpg)

## Demo

[![Artwork Portal screenshot](docs/screenshot.jpg)](docs/screenshot.jpg)

### Artwork Portal demo

https://github.com/user-attachments/assets/f4836aba-674c-41bd-abb3-d6c60b2060b7

The demo video is also available directly in the repository:
[docs/NextPVR_Artwork_Module.mp4](docs/NextPVR_Artwork_Module.mp4).

### Smart Artwork Search demo (TVmaze and TMDB)

https://github.com/user-attachments/assets/14a04430-c25b-4abd-be7c-2e7eec9d52d4

The demo video is also available directly in the repository:
[docs/Search_Online.mp4](docs/Search_Online.mp4) — shows adding artwork through Smart Artwork
Search with TVmaze (no key) and optional TMDB, including preview and confirmation.

### NextPVR theme changer demo

https://github.com/user-attachments/assets/e1e0e23d-108c-422a-a19c-3a0c1db4eca8

The theme changer video is also available directly in the repository:
[docs/NextPVR_Theme_Changer.mp4](docs/NextPVR_Theme_Changer.mp4) — shows NextPVR's web interface
with the harmonized Artwork Portal theme, the **Settings → Theme** switch, and the return to
NextPVR's original theme.

## Self-hosted only

There is **no shared, central, or hosted instance** of this portal. Every user runs the module
inside their own NextPVR server, against their own configuration. This repository contains only
the module source code: no personal portal data, no personal homepage or dashboard, and no
shortcut/tile to someone else's instance.

## Features

- **Runs inside NextPVR**: the portal is served by NextPVR's existing ASP.NET Core process on its
  existing port (8866 by default), at `/artwork-portal/index.html`. No Node.js, no extra container,
  no reverse proxy entry, no separate login.
- **Reuses NextPVR's session**: authentication is NextPVR's own web login; the portal has no
  password store and no login/logout API of its own. Unauthenticated page visits go through
  NextPVR's login page and return to the portal.
- **NextPVR web UI entry**: adds an **Artwork Portal** link before **Help** in NextPVR's top
  navigation bar, a **Theme** entry and an **Artwork Portal** entry before **Logout** in the
  Settings left sidebar by transforming the HTML/JS responses in memory — no NextPVR file is
  edited on disk. Links open in the current window.
- **Matching NextPVR theme**: injects an embedded stylesheet into every NextPVR HTML page
  (login, home, guide, recordings, player, Settings and its iframes) so NextPVR shares the
  portal's palette. NextPVR's per-genre colours in the Guide and Channels pages are preserved.
- **Theme switch in Settings**: the sidebar's **Theme** entry opens a panel to pick **Artwork
  Portal** (default) or **NextPVR original**. The choice is stored server-side in
  `<userData>/artwork-portal-theme.txt` and remembered across sessions and browsers. Setting
  `NPVR_THEME=off` still forces the original theme and locks the switch.
- **Library overview**: scans `media/shows` and lists every show with its poster, fanart, landscape
  and banner, `catalog.xml` state, missing artwork and suspicious images (< 2 KB).
- **Filters and search**: incomplete, no poster, suspicious images, no catalog; accent-insensitive
  search, sorting by title / issues / last change, and pagination.
- **Replace / add artwork**: drag & drop, file picker, or import **directly from a URL**.
  JPEG, PNG, WebP and GIF are accepted. JPEG uploads are stored unchanged; other formats are
  converted to JPEG automatically. Files follow NextPVR naming conventions (`<base>.jpg`,
  `<base>.fanart.jpg`, `<base>.landscape.jpg`, `<base>.banner.jpg`) and are written atomically.
- **Image size guide**: recommended dimensions and aspect ratios for each artwork type, with a
  warning when an existing image has an unusual ratio.
- **catalog.xml tools**: repair paths, create a minimal catalog when missing, delete it so NextPVR
  regenerates it.
- **Thumbnail cache**: generated in the module cache (480 px JPEG, never upscaled); the "clear
  cache" action empties both NextPVR's `thumbs` folder and the module cache.
- **Automatic backups, restore and undo**: before each upload, URL import, artwork deletion,
  catalog action or restore, copies the affected existing files (old artwork and/or previous
  `catalog.xml`) into `artwork-portal-backups/` with a `manifest.json`. The **Backups** dialog
  restores a folder; a `pre-restore` backup of the current state is created first so the restore
  can be undone, and files created by the original operation are removed. Each backup can also be
  deleted permanently from the dialog after an explicit confirmation.
- **Diagnostics**: redacted JSON report (version, runtime, configuration, paths, stats, TMDB flags
  as booleans, TV guide, backups) copyable from the UI; no secrets.
- **Read-only mode**: `PORTAL_READ_ONLY=1` (or `true`, `yes`, `on`) refuses every API write with
  `403` while keeping read access; the UI shows a badge and notice and disables mutation actions.
- **Security**: session-gated API, CSRF header + `Origin` check on every write, strict CSP on the
  page, `nosniff` / `no-referrer` / `X-Frame-Options: DENY` on page, static asset and JSON
  responses (artwork images send `nosniff`), embedded assets only (no CDN).
- **Bilingual interface (FR/EN)**: follows the browser language on first visit, can be switched at
  any time, and remembers the choice. API error and status messages are localized as well.
- **Smart Artwork Search (TVmaze / optional TMDB / TV Guide)**: search online from a show's detail
  panel, preview candidate artwork and add or replace it after confirmation. The **TV Guide**
  source uses images referenced by NextPVR's TV guide (`npvr.db3`, opened read-only) and previews
  them through the module's internal proxy. TMDB can be configured from the browser with the
  NextPVR administrator password (see `TMDB-SETUP.en.md`); no `.env` edit or restart is needed.
  `TMDB_READ_ACCESS_TOKEN` remains supported and takes precedence.
- **Zero extra runtime dependencies**: uses NextPVR's bundled ASP.NET Core runtime and SkiaSharp
  4.153.1 for image handling; the UI is plain embedded HTML/CSS/JS with no build step.

## Requirements

- **NextPVR v7.2** (tested with the official `nextpvr/nextpvr_amd64:stable` image running
  NextPVR 7.2.0, catalog.xml 1.2, .NET 10). NextPVR's application directory must expose
  `NextPVRServer.dll` and `NextPVRServer.deps.json`, and its bundled `SkiaSharp.dll` (4.153.1) must
  be present — the official image satisfies both.
- A NextPVR configuration with **write access** to its user-data directory (the folder containing
  `media/shows/` and `thumbs/`), for the user NextPVR runs as.
- For the provided Docker image: Docker with Linux `amd64` container support (the official NextPVR
  image is `linux/amd64`).
- For building or installing natively: the **.NET 10 SDK** (build and `PortalInstaller`).

NextPVR v7.2 has no official plugin or web-extension API. The module is loaded by the ASP.NET Core
hosting-startup mechanism (`ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal`) and needs
`NextPVRServer.deps.json` to reference its assembly; both are handled for you by the Docker image
and by `PortalInstaller`. It does not replace NextPVR and does not modify any NextPVR file on disk:
the Artwork Portal navigation link and Settings sidebar entry are inserted into the header script
and Settings page responses in memory. NextPVR's assemblies are untouched.

## Quick start with Docker Compose

The `Dockerfile` derives from the official NextPVR image, copies `NextPVR.ArtworkPortal.dll`,
patches `NextPVRServer.deps.json` and enables the hosting startup.

1. Clone or download this repository and enter its directory.
2. Edit `compose.yaml`:
   - point the `/config` volume to your NextPVR config directory (the same host folder NextPVR
     uses as `/config`, i.e. the one that contains `media/shows/` and `thumbs/`);
   - map the web port NextPVR is configured to use (8866 by default; `ports: ["8866:8866"]`);
   - add your usual NextPVR mounts/devices (recordings, live TV buffer, tuners…) if needed; the
     example file is intentionally minimal.
3. Build and start:

   ```sh
   docker compose up -d --build
   ```

4. Open `http://<nextpvr-host>:8866/artwork-portal/index.html`.
   NextPVR redirects you to its usual login page (already in the Artwork Portal palette); once
   signed in you land on the portal.

You can also sign in to NextPVR's own web UI and use the **Artwork Portal** link in the top
navigation bar or the **Artwork Portal** entry in the Settings left sidebar. The direct URL
(`/artwork-portal/index.html`) remains available for bookmarks. NextPVR's own pages use the
Artwork Portal theme by default; switch between **Artwork Portal** and **NextPVR original** from
**Settings → Theme**, or set `NPVR_THEME=off` in the environment to force the original theme.

### Use the image in an existing NextPVR stack

Build the image once (`docker build -t nextpvr-artwork-portal:2.5.0 .`) and point your existing
NextPVR service to `image: nextpvr-artwork-portal:2.5.0` instead of `nextpvr/nextpvr_amd64:stable`,
keeping your existing entrypoint, environment, volumes, ports and devices. The image only adds
`/app/NextPVR.ArtworkPortal.dll`, updates `/app/NextPVRServer.deps.json` and sets
`ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal`.

When NextPVR publishes a new base image, rebuild (`docker compose build --pull`); the build
re-patches the deps file against the new base. To derive from a different tag, pass the
`NEXTPVR_IMAGE` build argument (default `nextpvr/nextpvr_amd64:stable`). For the complete
step-by-step procedure (backup, rebuild, checks, rollback and native install), see
[`MISE-A-JOUR-NEXTPVR.fr.md`](MISE-A-JOUR-NEXTPVR.fr.md) (French).

### One-click update and guided installation script

`scripts/update-stack.sh` automates Docker Compose updates and fresh installs while keeping the
NextPVR `/config` volume and all settings intact. Step-by-step generic tutorial:
[Installation and updates (English)](docs/guide-installation-update-en.md) ·
[HTML](docs/guide-installation-update-en.html) ·
[Installation et mise à jour (français)](docs/guide-installation-mise-a-jour-fr.md) ·
[HTML](docs/guide-installation-mise-a-jour-fr.html).

```sh
# Inspect the detected stack and suggested settings (read-only)
./scripts/update-stack.sh check --docker-context orbstack

# Update the Artwork Portal commit and redeploy
./scripts/update-stack.sh update-portal --docker-context orbstack

# Pull the latest NextPVR base image, rebuild and redeploy the module
./scripts/update-stack.sh update-nextpvr --docker-context orbstack

# Update both in one operation
./scripts/update-stack.sh update-all --docker-context orbstack

# New installation with environment-aware suggested settings
./scripts/update-stack.sh install --stack-dir "$HOME/npvr-stack" --yes --docker-context orbstack
```

- `update-portal` fetches `main` (or `--portal-ref <branch|tag|commit>`) after checking that the
  worktree has no tracked changes, rebuilds `nextpvr-artwork-portal:<module version>` and recreates
  the Compose service.
- `update-nextpvr` rebuilds with `--pull` against `nextpvr/nextpvr_amd64:stable` (or
  `--base-image <image:tag>`), then recreates the service while preserving Compose settings.
- Before any change, the script backs up the Compose file and the configuration directory under
  `<stack-dir>/backups/artwork-portal-update-<timestamp>/` (use `--no-backup` only if you have your
  own backup). The `/config` volume is never deleted or overwritten.
- The script can auto-detect the active stack from Docker Compose labels (`--stack-dir` overrides
  it) and verifies the module DLL, dependency patch and hosting-startup variable after restart.
- `install` detects the existing or new `/config` directory, NextPVR port from `config.xml`, host
  language for `PORTAL_LANG`, theme preference, optional `/dev/dri`, and creates the Compose stack
  with recommended environment variables and mounts (`/config`, recordings, live-TV buffer).
  `--dry-run` prints the plan without changing anything; `--help` lists all options.

### NextPVR's port

NextPVR keeps listening on its own configured port (`WebServer/Port` in its settings, 8866 in this
example). The portal adds **no port**: it is only reachable where NextPVR's web UI is reachable.

## Native install

Only the module DLL is added to the NextPVR application directory; image handling uses NextPVR's
bundled SkiaSharp, so nothing else is copied into the app folder.

```sh
# 1. Build the module -> dist/NextPVR.ArtworkPortal.dll
./scripts/build-module.sh

# 2. Build the deployment helper -> dist/installer/PortalInstaller.dll
dotnet publish tools/PortalInstaller/PortalInstaller.csproj -c Release -o dist/installer

# 3. Copy the module next to NextPVRServer.dll and patch its deps file
dotnet dist/installer/PortalInstaller.dll install \
  --source dist \
  --app-dir /path/to/nextpvr \
  --deps /path/to/nextpvr/NextPVRServer.deps.json
```

Then start NextPVR with the hosting startup enabled:

```sh
export ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal
# start NextPVR as usual (e.g. dotnet /app/NextPVRServer.dll)
```

- If you already use other hosting startups, append the name separated by `;` (for example
  `Other.Startup;NextPVR.ArtworkPortal`).
- `PortalInstaller install` copies the DLL atomically, patches `NextPVRServer.deps.json`
  idempotently and warns if the environment variable is missing.
- `dotnet PortalInstaller.dll patch-deps --check --deps <file>` verifies the deps patch without
  changing anything: exit code `0` = already patched, `2` = patch needed.
- NextPVR's user-data directory is resolved automatically: `NEXTPVR_DATADIR_USERDATA` first, then
  NextPVR's own settings helper, then `NPVR_CONFIG`, `~/.NPVR-data`, `/config`, falling back to
  `~/.NPVR-data`. Check the `[artwork-portal]` log lines after the first portal request; set the
  environment variable if the resolved paths do not match your setup.

## Configuration

| Variable | Default | Description |
|---|---|---|
| `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` | *(not set; `NextPVR.ArtworkPortal` in the Docker image)* | Required: tells ASP.NET Core to load the module inside NextPVR. |
| `NEXTPVR_DATADIR_USERDATA` | NextPVR's value (`/config/` in the official image) | NextPVR user-data directory. The module reads/writes `<dir>/media/shows`, `<dir>/thumbs`, `<dir>/artwork-portal-backups` and `<dir>/artwork-portal-cache`. |
| `NPVR_CONFIG` | *(auto-detected)* | Fallback user-data directory when `NEXTPVR_DATADIR_USERDATA` is unset and NextPVR cannot be queried. |
| `NPVR_CONTAINER_SHOWS` | `<userData>/media/shows` | Path prefix written into `catalog.xml` entries (`/config/media/shows` in the official image). |
| `NPVR_PUBLIC_URL` | `../index.html` | Target of the "Open in NextPVR" button, relative to `/artwork-portal/index.html` or absolute. |
| `NPVR_THEME` | `portal` (enabled) | Artwork Portal theme for NextPVR's web UI. The active theme is chosen in **Settings → Theme** (default Artwork). Set to `off` (also `none`, `classic`, `false`, `0`) to force NextPVR's original theme and lock the Settings switch; any other value allows the Settings choice. |
| `PORTAL_LANG` | system locale (`LC_ALL`/`LC_MESSAGES`/`LANG`), fallback `en` | Language (`fr` or `en`) of the module's log lines. |
| `PORTAL_READ_ONLY` | *(disabled)* | `1` (or `true`, `yes`, `on`) enables read-only mode: every API write returns `403` and the UI disables mutation actions. Reading, backup listing and diagnostics remain available. |
| `MAX_UPLOAD_MB` | `25` | Maximum upload and URL import size in MB. Minimum 1; decimals allowed (e.g. `2.5`). |
| `BACKUP_KEEP` | `80` | Number of backup folders kept under `artwork-portal-backups/`. Minimum 5. |

The web UI language is separate: it follows the browser, is stored in the browser and can be
switched from the top bar (or the session screen). API messages follow `X-Portal-Lang`, then
`Accept-Language`, then default to `fr`.

### NextPVR paths explained

- **User-data directory**: NextPVR's data folder. With the official image it is mounted at
  `/config` and exposed as `NEXTPVR_DATADIR_USERDATA=/config/`. Everything the module writes stays
  inside it:
  - `media/shows/` — artwork files (`*.jpg`) and `*-catalog.xml` (read/write);
  - `thumbs/` — NextPVR's thumbnail cache (emptied by "clear cache");
  - `artwork-portal-backups/` — automatic backups;
  - `artwork-portal-cache/` — module thumbnail cache and temporary upload staging (safe to delete);
  - `artwork-portal-theme.txt` — theme chosen in Settings (`artwork` by default or `original`;
    safe to delete, which resets the choice to Artwork).
  - `npvr.db3` — NextPVR's database, opened **read-only** for the TV Guide source; the module
    never modifies it.
- **`NPVR_CONTAINER_SHOWS`** is the equivalent path **as NextPVR sees it**; it is used when writing
  `Poster` / `FanArt` / `Landscape` / `Banner` entries in `catalog.xml`, for example
  `<Poster>/config/media/shows/My Show_12345678.jpg</Poster>`. With a standard NextPVR Docker
  setup this is `/config/media/shows` (the default).
- Startup log: the first portal request prints the resolved paths to the NextPVR console
  (`docker logs`):

  ```text
  [artwork-portal] Artwork Portal module v2.5.0 loaded inside NextPVR (catalog 1.2)
  [artwork-portal] NextPVR user data: /config
  [artwork-portal] media/shows      : /config/media/shows
  [artwork-portal] thumbs           : /config/thumbs
  [artwork-portal] backups          : /config/artwork-portal-backups
  [artwork-portal] cache            : /config/artwork-portal-cache
  [artwork-portal] containerShows   : /config/media/shows
  [artwork-portal] NextPVR link     : ../index.html
  [artwork-portal] NextPVR theme    : enabled (Artwork Portal palette)
  [artwork-portal] read-only mode  : disabled
  ```

## Artwork guide

| Artwork | NextPVR element | File name | Ideal size | Ratio | Minimum |
|---|---|---|---|---|---|
| Poster | `Poster` | `<base>.jpg` | **680 × 1000 px** | 2:3 portrait | 500 × 750 px |
| Fanart | `FanArt` | `<base>.fanart.jpg` | **1920 × 1080 px** | 16:9 | 1280 × 720 px |
| Landscape | `Landscape` | `<base>.landscape.jpg` | **1920 × 1080 px** | 16:9 | 1280 × 720 px |
| Banner | `Banner` | `<base>.banner.jpg` | **758 × 140 px** | ~5.4:1 wide | — |

Images in other dimensions are still accepted, but NextPVR may crop or stretch them. The portal
shows these values on every artwork slot and flags existing images with an unusual aspect ratio.
A show is counted as **incomplete** when its poster, fanart or landscape is missing; the banner is
reported separately in `missing` and in the statistics.

## How it works

### Integration with NextPVR

- `PortalHostingStartup` registers a singleton runtime and an ASP.NET Core `IStartupFilter` that
  wraps NextPVR's own `Startup.Configure`. NextPVR's pipeline runs first (authentication, session,
  static files, MVC), then the portal middleware is appended and only handles paths under
  `/artwork-portal` and `/artwork-portal/*`. Everything else is unchanged NextPVR behaviour.
- **Theme and UI injection**: a response-capture middleware registered before NextPVR's pipeline
  buffers `GET` responses for root-level `.html` pages and `components/page-header.js`, then
  rewrites them in memory. Every root HTML page (except `/artwork-portal/*`) receives
  `<link id="nextpvr-theme" rel="stylesheet" href="artwork-portal/theme-nextpvr.css?v=2.5.0">`
  before `</head>` when the effective theme is Artwork; `settings.html` receives the **Theme** and
  **Artwork Portal** sidebar entries plus the theme panel (choices, active state and env-forced
  notice are rendered from the saved preference on each request); the shared header script
  receives the nav link and a versioned script URL. The theme stylesheet is embedded in the module
  and served at `/artwork-portal/theme-nextpvr.css`. Rewritten responses are sent uncompressed with
  `no-store` headers. When the saved choice is Original or `NPVR_THEME=off` forces the original
  theme, only the theme link is skipped; the nav link, sidebar entries, theme panel and
  header-script cache-busting still apply. The Settings panel saves through
  `POST /artwork-portal/api/theme` (`{ "theme": "artwork" | "original" }`, session + CSRF header).
- `/artwork-portal` and `/artwork-portal/` redirect to `/artwork-portal/index.html`.
- NextPVR redirects unauthenticated `.html` requests to a **relative** `login.html?salt=…`, which
  from `/artwork-portal/index.html` would resolve inside the portal path. The module therefore
  intercepts `/artwork-portal/login.html` and redirects it to `../login.html` (keeping the query
  string), so the browser lands on NextPVR's real login page and comes back to the portal after a
  successful login.
- The portal uses NextPVR's session (`session_authkey`). Unauthenticated API calls receive a JSON
  `401`; the page itself shows a session notice with a link back to `./index.html` to trigger
  NextPVR's login flow. "Log out" calls NextPVR's own `../service?method=session.logout`, clears
  the `nextpvr_plc` cookie in the browser and returns to the portal index.
- NextPVR's `thumbs` folder is still used by NextPVR itself; the portal's own thumbnails live in
  `artwork-portal-cache/thumbs` and never touch NextPVR's folder until you clear the cache.

### Uploads and URL import

- **Upload**: drag & drop on an artwork slot, or use the button. Maximum 25 MB by default.
- **Import from URL**: the NextPVR server downloads the image itself (http/https only, up to 5
  redirects, 25 s total timeout, same size limit, user agent `NPVR-Artwork-Portal/2.0`), detects
  the real format from the file signature, converts it to JPEG if needed, then runs the same
  pipeline as an upload.
- **Formats**: JPEG, PNG, WebP, GIF. HEIC is not accepted. Uploads are identified by magic bytes,
  not by extension or `Content-Type`; empty, too-small (< 100 bytes), unrecognised or unreadable
  files are rejected with a localized `4xx` error.
- **JPEG uploads** keep their exact bytes (after a readability/dimension check). Other formats are
  decoded, EXIF orientation is applied, transparency is flattened onto white, and the result is
  encoded as JPEG quality 92.
- **Atomic writes**: the file is staged in `media/shows` as `.portal-upload-<id>.tmp` and renamed
  into place. Temporary files are cleaned up on success and failure.
- **catalog.xml**: if a valid catalog exists, the matching `Poster` / `FanArt` / `Landscape` /
  `Banner` entry is updated to `<NPVR_CONTAINER_SHOWS>/<file>`. If the catalog is missing, the image
  is still saved and no catalog is invented; the API returns `catalogUpdated: false` and the UI
  displays a warning (you can create a minimal catalog from the show panel). If the catalog is
  unreadable, it is left untouched and a warning is returned and displayed.
- **URL import caveat**: the NextPVR server fetches arbitrary http/https URLs, so it can reach
  hosts on your network (SSRF). The endpoint requires the NextPVR session and CSRF checks, so only
  give NextPVR web access to people you trust with admin access.

### Thumbnails and cache

- The `/api/art` endpoint serves artwork as JPEG. With `thumb=1`, a thumbnail fitting inside
  480 × 480 px (JPEG quality 72, never upscaled) is created on demand under
  `artwork-portal-cache/thumbs` and cached there.
- Responses carry an `ETag` (`If-None-Match` → `304`). Without `v`, `Cache-Control` is
  `private, no-cache`; with a non-empty `v` query parameter it is
  `private, max-age=31536000, immutable`.
- **Clear thumbnail cache** (button in the header or `POST /api/cache/clear`) recursively removes
  the files inside NextPVR's `thumbs/` folder and inside `artwork-portal-cache/thumbs/`, then
  reports how many files and bytes were removed. Artwork files in `media/shows/` are never touched.

### Backups

Before each upload, URL import, artwork deletion, catalog repair that changes the file, or
catalog deletion, the module creates
`<userData>/artwork-portal-backups/<timestamp>-<action>-<show>-<suffix>/` and writes a
`manifest.json` describing the operation:

| Action | When | Manifest extras |
|---|---|---|
| `upload` | image upload (added or replaced) | `kind`, `source` (`upload`), `previousFile`, `newFile`, `previousSize`, `newSize`, `addedFiles` |
| `import-url` | image imported from a URL | same, with `source: "url"` |
| `delete-art` | artwork deleted | `kind`, `deleted` |
| `fix-catalog` | `catalog.xml` repaired with changes | `changes` (e.g. `["+ Landscape"]`) |
| `delete-catalog` | `catalog.xml` deleted | — |
| `create-catalog` | missing minimal catalog created | `addedFiles` (`[<show>-catalog.xml]`) |
| `pre-restore` | automatic backup before every restore | `restoredBackup` (name of the restored folder), `addedFiles` (files recreated by the restore) |

Creating a missing catalog writes a new file atomically and records a `create-catalog` backup that
lists that file in `addedFiles` (no existing file is replaced).

Each folder contains the files that existed before the mutation (old artwork and/or the previous
`catalog.xml`, possibly none; the `files` array lists them) plus `manifest.json` with `time` (UTC),
`action`, `base`, `files` and `addedFiles` (files created by the operation). Only the newest
`BACKUP_KEEP` folders are kept; older ones are pruned after each new backup (after the source copy
during a restore). Backups live in the NextPVR user-data directory and are ignored by NextPVR.

**Restore and undo**: the **Backups** dialog (`GET /api/backups`) lists valid backups, sorted by
date then name descending. Restoring (`POST /api/backups/restore`, body `{ "name": "<folder>" }`):

1. strictly validates the folder name (`^\d{8}-\d{6}-[\p{L}\p{N}_-]{1,190}\z`) and the manifest
   (fields, sizes, files restricted to `base + suffix` or `base + "-catalog.xml"`, no path
   traversal);
2. first backs up the current state into a `pre-restore` folder (current files in `files`, files
   that the restore will recreate in `addedFiles`);
3. atomically copies each backed-up file into `media/shows/` (`.portal-restore-<id>.tmp` then
   rename);
4. deletes the files listed in the restored folder's `addedFiles` (artwork/catalogs created by the
   original operation);
5. prunes backups beyond `BACKUP_KEEP` and returns `ok`, `base`, `restored`, `removed`, `backup`
   (the `pre-restore` folder name or `null`), `message` and `messageKey`.

To **undo** a restore, simply restore the `pre-restore` backup created in step 2: the state before
the restore is brought back (and a new `pre-restore` backup is created in turn). Manual restore is
still possible by copying files from a folder into `media/shows/`.

**Permanent delete**: each row of the **Backups** dialog has a red **Delete** button that asks for
an explicit confirmation (the action is irreversible). `POST /api/backups/delete`, body
`{ "name": "<folder>" }`, trims and strictly validates the folder name and manifest using the same
rules as restore, refuses symlinks/reparse points, deletes only the resolved folder directly under
`artwork-portal-backups/` and returns `ok`, `name`, `base`, `bytes` (removed), `message` and
`messageKey` (`backup.deleted`). Current artwork files and catalogs are not modified; auth (`401`),
CSRF/origin (`403`) and read-only mode (`403 http.readOnly`) apply.

### TV Guide

The **TV Guide** source in **Search Online** reuses the images already associated with NextPVR's
TV guide programmes:

- the module opens `<userData>/npvr.db3` **read-only** (`Microsoft.Data.Sqlite`, `ReadOnly` mode)
  and reads `EPG_EVENT.title`, `md5` and `start_time`;
- only `md5` values holding a valid URL
  `https://zpmc.tmsimg.com/assets/<name>.(jpg|jpeg|png|webp)` (host, port 443, `/assets/` path, no
  query or fragment, no `..`) are kept;
- titles are normalized (ID/episode/year suffixes, `_`, accents, case) and matched exactly, then
  by prefix, then by substring from 3 characters; results are grouped by URL and sorted by
  descending frequency, then latest airing, then URL, with at most 12 suggestions;
- previews go through `GET /api/grid/preview?url=…` (internal proxy: redirects disabled, JPEG/PNG/
  WebP only, 5 MB maximum, short timeouts, `400`/`413`/`415`/`502`/`504` statuses);
- if `npvr.db3` (or the `EPG_EVENT` table) is missing or unreadable, the response is still `200`
  with `available: false`, `suggestions: []`, `messageKey: "grid.unavailable"` and a localized
  message (the UI shows "TV guide unavailable" without blocking TVmaze/TMDB). Results are cached
  briefly (20 s when available, 8 s when unavailable) and invalidated when the file changes.

### TVTV.ca artwork source

The **TVTV.ca** source in **Search Online** complements **TV Guide** without depending on
`npvr.db3`:

- it reads the configured TVTV.ca guide (`<userData>/artwork-portal/tvtv.xml`) to find the 6-hour
  windows containing the searched title (same normalization and matching as TV Guide; up to 6
  windows closest to now; without a local guide, the next 8 six-hour windows are scanned);
- each window is fetched from the TVTV.ca grid (`tvlistings.gracenote.com/api/grid`); only valid
  TMS thumbnails `https://zpmc.tmsimg.com/assets/<name>.jpg` are kept and grouped by URL
  (frequency, recency, URL; at most 12 suggestions);
- `GET /api/tvtv/suggestions?q=…` returns `available`, `suggestions[]` (`url`, `preview`,
  `count`, `lastSeen`) or `messageKey: "tvtv.unavailable"` when the TVTV.ca source is not
  configured or every window fails;
- previews go through `GET /api/tvtv/preview?url=…` with the same restrictions as
  `api/grid/preview` (TMS host only, JPEG/PNG/WebP, 5 MB maximum);
- generated TVTV.ca XMLTV adds an `<icon src="…">` element to programmes that have a thumbnail.

### Gracenote EPG integration

The Docker image includes the Gracenote scripts in `/opt/gracenote/`:

- `zap2xml_hybrid.pl`: Gracenote acquisition and enrichment.
- `zap2xml_hybrid.sh`: acquisition and publication pipeline.
- `validate_xmltv.pl`: XMLTV validation before publication.
- `epg_postprocess_v2.pl`: XMLTV post-processing.

#### Runtime reliability and cache integrity

The Gracenote integration includes the following improvements:

- **Runtime paths:** bundled scripts remain under `/opt/gracenote/`,
     while runtime data and cache files use separate writable paths.
- **Configurable request delay:** `GRACENOTE_REQUEST_DELAY` controls
     the delay between Gracenote requests to help reduce HTTP 429 errors.
- **Acquisition progress:** the EPG interface displays indeterminate
     progress while Gracenote acquisition is running.
- **Series cache reconstruction:** existing cached programme details
     are indexed by `seriesId` before acquisition.
- **Deterministic reuse:** valid cached details are selected using
     modification time and a stable filename tie-breaker.
- **GZIP integrity:** cached JSON GZIP files are checked using CRC32
     and ISIZE; truncated or corrupted archives are rejected.
- **Non-destructive indexing:** invalid cache files are ignored
     during index reconstruction without deleting the originals.

These improvements were validated in isolated Docker tests.
They do not replace a complete live acquisition validation.

#### HTTP 429 protection

The `.gracenote-retry-after` file persists HTTP 429 deadlines.

Two scopes are supported:

- `details`: suspends enriched programme-detail requests.
- `all`: suspends the entire acquisition.

Exit code 75 indicates a global HTTP 429 rate limit.
Exit code 76 indicates an incomplete acquisition.

#### XMLTV publication protection

The validator applies the following default thresholds:

- Programmes: 80%.
- Temporal coverage: 80%.
- Channels: 95%.
- Per-channel coverage: 75%.

The candidate guide is validated before replacing the previous guide.
The pipeline also verifies XML/GZIP consistency.

#### Validation

EPG verification command:

    bash scripts/verify-epg.sh

C# test command:

    dotnet run --project tests/NextPVR.ArtworkPortal.Tests/NextPVR.ArtworkPortal.Tests.csproj --configuration Release --no-restore

Validation completed with 84 passing C# tests and 7 passing
Retry-After tests. XMLTV acceptance and rejection scenarios were also
validated in isolated Docker containers.

These results do not replace a complete live Gracenote acquisition
or production deployment validation.

### Diagnostics

`GET /api/diagnostics` (NextPVR session required, allowed in read-only mode) returns a secret-free
JSON report, copyable from the UI's **Diagnostics** button:

- `version`, `moduleDependencyVersion`;
- `runtime`: framework, .NET version, OS, architecture;
- `config`: `readOnly`, `themeEnabled`, `themeEnvForced`, `theme`, `maxUploadBytes`, `backupKeep`,
  `lang`, `basePath`;
- `storage`: resolved paths, presence of `media/shows` and `npvr.db3`;
- `tmdb`: booleans only (`configured`, `managedByEnvironment`, `webConfigurationEnabled`,
  `browserSetupAvailable`) — no token, key or environment variable name;
- `grid`: `available`, `databasePresent`, `events`, `assets`;
- `stats` and `scannedAt`, optional `statsError`;
- `backups`: `count` and `bytes`.

### Read-only mode

`PORTAL_READ_ONLY=1` (or `true`, `yes`, `on`) enables a global read-only mode:

- API `POST` requests are refused with `403` and the localized `http.readOnly` message, after
  authentication (`401`) and CSRF/origin (`403`) checks;
- reads (`GET`) remain available, including `api/backups`, `api/diagnostics` and
  `api/grid/suggestions`;
- `readOnly: true` is exposed by `GET /api/me` and `GET /api/status`;
- the UI shows a **Read-only** badge and notice and disables mutation actions (upload, delete, URL
  import, catalog, theme, cache, restore, backup delete, TMDB setup).

### catalog.xml

- **Repair paths**: realigns `Poster` / `Landscape` / `FanArt` / `Banner` on the artwork files that
  exist, adds missing entries, and removes orphan local entries (an entry pointing to a local path
  whose file is gone). Other elements and metadata are left as they are. The result lists each
  change (`+ Element`, `~ Element`, `- Element`).
- **Create minimal catalog** (when missing): `<Catalog>` with `<Version>1.2</Version>` and an
  entry for each artwork file present, in the order poster, landscape, fanart, banner. No title,
  description, genre or episode metadata is created.
- **Delete**: removes the file after a backup so NextPVR regenerates it on next access; local
  artwork files remain in place.

### Security

- **Authentication**: NextPVR's session only; the module stores no password and exposes no local
  login/logout endpoints. It is reachable only where NextPVR's web server is reachable and under
  the same remote-access settings as NextPVR.
- **API gate**: every API endpoint except `GET /api/me` (which only reports
  `{ authed, configured, readOnly }`) returns `401` JSON without a valid NextPVR session. In
  read-only mode, every write returns `403` (`http.readOnly`) after these checks.
- **CSRF**: every API `POST` requires the `X-Portal-Action: 1` header; if an `Origin` header is
  present, its authority must equal the request `Host` (case-insensitive). Missing header or
  mismatch returns `403`. The browser UI sends the header automatically.
- **TMDB token changes**: browser-based TMDB setup requires the authenticated NextPVR session, a
  fresh NextPVR administrator password check over HTTPS or `localhost`, CSRF/origin validation
  and failed-attempt rate limiting; the token is validated with TMDB and stored owner-only under
  `<userData>/artwork-portal/tmdb-token.txt`. The explicit legacy env mode requires
  `PORTAL_ALLOW_TMDB_WEB_CONFIG=1` plus a separate `PORTAL_TMDB_ADMIN_KEY`. Only
  `TMDB_READ_ACCESS_TOKEN` in the container environment takes precedence.
- **Headers**: `index.html` carries a strict Content Security Policy (`default-src 'self';
  img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src
  'self'; font-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none';
  form-action 'self'`). Page, static asset and JSON responses send
  `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` and `X-Frame-Options: DENY`;
  `/api/art` image responses send `X-Content-Type-Options: nosniff`. Redirects use
  `Cache-Control: no-store`. Static assets and the page use `Cache-Control: no-cache`; JSON
  responses use `Cache-Control: no-store`. `413` responses close the connection. All UI assets
  (HTML, CSS, JS, SVG) are embedded in the module: no CDN, no external fonts or scripts.
- **Request limits**: JSON bodies are capped at 128 KiB; uploads and remote images at
  `MAX_UPLOAD_MB` (25 MB by default). API reads and static assets accept only `GET`/`HEAD`, API
  writes only `POST`; other methods return `405`.
- Put NextPVR's web UI behind HTTPS (reverse proxy, VPN or tunnel) when accessed remotely, and do
  not expose it over plain HTTP to the internet.

## API

All endpoints are under `/artwork-portal`. Except for `GET /api/me`, they require the NextPVR
session. `POST` endpoints also require `X-Portal-Action: 1`, and a matching `Origin` when that
header is present. Errors are JSON `{ "error": "…" }` and are localized from `X-Portal-Lang`
(`fr`/`en`), then `Accept-Language`, falling back to `fr`.

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/me` | `{ authed, configured, readOnly }` (public; reports session state and read-only mode only). |
| `GET` | `/api/status` | Library stats, paths, limits, backup stats, `readOnly` (`?refresh=1` to rescan). |
| `GET` | `/api/shows` | Paginated list (`q`, `filter`, `sort`, `page`, `perPage` 12–96, `refresh=1`). |
| `GET` | `/api/show?base=…` | Artwork and catalog details for one show. |
| `GET` | `/api/art?base=…&kind=…` | Artwork image (`thumb=1` for a 480 px thumbnail, `v=…` for immutable caching). |
| `GET` | `/api/theme` | `{ "theme": "artwork" \| "original", "enabled": bool, "envForced": bool }`. |
| `GET` | `/api/grid/suggestions?q=…` | TV guide image suggestions (`available`, `suggestions[]` with `url`, `preview`, `count`, `lastSeen`). |
| `GET` | `/api/grid/preview?url=…` | Proxied preview of a validated `zpmc.tmsimg.com` image. |
| `GET` | `/api/backups` | List of valid backups (`backups[]`, `count`, `bytes`). |
| `GET` | `/api/diagnostics` | Redacted JSON diagnostics report (allowed in read-only mode). |
| `POST` | `/api/theme` | `{ "theme": "artwork" \| "original" }` — saves the Settings theme choice. |
| `POST` | `/api/art?base=…&kind=…` | Upload an image (raw binary body). |
| `POST` | `/api/art/from-url` | `{ "base": "…", "kind": "…", "url": "https://…" }`. |
| `POST` | `/api/art/delete` | `{ "base": "…", "kind": "…" }`. |
| `POST` | `/api/catalog` | `{ "base": "…", "action": "fix" \| "create" \| "delete" }`. |
| `POST` | `/api/cache/clear` | Empties NextPVR `thumbs/` and the module thumbnail cache. |
| `POST` | `/api/backups/restore` | `{ "name": "<backup-folder>" }` — restores a backup (a `pre-restore` backup is created). |
| `POST` | `/api/backups/delete` | `{ "name": "<backup-folder>" }` — permanently deletes a backup folder (shows untouched). |

- `kind` is one of `poster`, `fanart`, `landscape`, `banner`.
- `filter` values: `all` (default), `incomplete`, `no-poster`, `suspect`, `no-catalog`,
  `complete`; `sort`: `title` (default), `updated`, `issues`. Unknown values return `400`.
- Status codes used: `200`, `304` (art), `400` (validation / bad JSON / bad filter / invalid TV
  guide title or URL / invalid backup name or manifest), `401` (no NextPVR session), `403`
  (CSRF/origin, or write in read-only mode), `404` (unknown show, artwork, catalog, backup or
  endpoint), `405` (method), `409` (catalog exists / unreadable), `413` (too large, including a
  TV guide preview over 5 MB), `415` (unrecognised or unreadable image, or TV guide preview that is
  not JPEG/PNG/WebP), `502` (remote URL failure or unreachable preview), `503` (shows directory
  inaccessible), `504` (TV guide preview timeout).
- Example response of `POST /api/art`: `ok`, `show`, `message`, `messageKey`, `catalogUpdated`,
  `warning`, `backup` (folder name or `null`). `POST /api/art/delete` returns `ok`, `show`,
  `message`, `messageKey`. `POST /api/catalog` returns `ok`, `show`, `message`, `messageKey`,
  `changes` (for `fix`) and `messageVars` when the message is pluralized.
  `POST /api/backups/restore` returns `ok`, `base`, `restored`, `removed`, `backup`, `message`,
  `messageKey`; `GET /api/grid/suggestions` returns `available` and `suggestions` (plus
  `messageKey`/`message` when unavailable).

## Limitations

- **Unofficial integration**: NextPVR v7.2 exposes no plugin API for adding pages to its web UI.
  The module relies on ASP.NET Core hosting startup, an idempotent `NextPVRServer.deps.json` patch
  and NextPVR's bundled SkiaSharp 4.153.1. A major NextPVR upgrade may require rebuilding the
  Docker image or re-running `PortalInstaller`.
- **NextPVR menu and theme integration**: added at runtime by matching markers in NextPVR v7.2's
  shared header script (`nav-help`) and Settings page (`logout`), and by overriding the selectors
  used by NextPVR v7.2's own files (Bootstrap 4/Cyborg, `local.css`, `settings.css`, `guide.css`,
  `player.css`). It does not edit NextPVR files on disk; a major NextPVR UI change may require a
  module update. You can disable the theme with `NPVR_THEME=off` or open
  `/artwork-portal/index.html` directly (bookmark it).
- **Single admin context**: anyone who can log in to NextPVR's web interface can use the portal;
  there are no per-user roles.
- **Formats**: JPEG, PNG, WebP and GIF only; HEIC is not supported. Stored artwork is always
  `.jpg`, as NextPVR expects.
- **catalog.xml repair scope**: the four artwork elements and orphan local path entries only;
  other metadata is untouched.
- **URL import**: the NextPVR server can reach http/https hosts on its network (SSRF); this is
  acceptable only when NextPVR web access is limited to trusted admins.
- **TV Guide**: the source depends on `npvr.db3` (NextPVR's TV guide) and on TMS images referenced
  in `EPG_EVENT.md5` (`zpmc.tmsimg.com`); without the database or the `EPG_EVENT` table it simply
  reports that it is unavailable. Previews are fetched from that host through the module proxy,
  never directly from the browser.
- **TVTV.ca artwork source**: the source depends on the TVTV.ca guide configured in
  **Settings → Guide** (`artwork-portal/tvtv.xml`); without a local guide it scans the next 48
  hours. Previews go through the `api/tvtv/preview` proxy, never directly from the browser.
- **Platform**: the provided image is Linux `amd64` (inherited from `nextpvr/nextpvr_amd64:stable`).
- **No hosted service**: see [Self-hosted only](#self-hosted-only).

## Troubleshooting

- **`/artwork-portal/index.html` returns 404 / nothing in logs**: the module is not loaded. Check
  that `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` contains `NextPVR.ArtworkPortal` in NextPVR's
  environment, that `NextPVR.ArtworkPortal.dll` is next to `NextPVRServer.dll`, and that
  `NextPVRServer.deps.json` is patched (`dotnet PortalInstaller.dll patch-deps --check --deps …`).
  Restart NextPVR after fixing. The `[artwork-portal]` log lines are printed on the first portal
  request, because the runtime is created lazily.
- **Wrong folders in the `[artwork-portal]` log**: set `NEXTPVR_DATADIR_USERDATA` (for example
  `/config/`) and restart. Shows come from `<userData>/media/shows`; files must follow NextPVR's
  `.jpg` / `-catalog.xml` naming.
- **Login loop or redirected to NextPVR login again**: open the portal on the same NextPVR
  host/port and scheme you use for NextPVR's web UI, allow NextPVR's session cookie, and keep
  `/login.html` at the NextPVR web root (the portal's login bridge redirects to `../login.html`).
  If a reverse proxy rewrites paths or hosts, make sure `/artwork-portal/…` and `/login.html` stay
  on the same origin.
- **`403` on writes**: direct API calls need `X-Portal-Action: 1` (and an `Origin` matching
  `Host` when sent). A reverse proxy that changes `Host` without changing `Origin` causes this.
  If the message says "Portal is in read-only mode", check `PORTAL_READ_ONLY` in the container
  environment.
- **TV Guide unavailable**: check that `<userData>/npvr.db3` exists and has an `EPG_EVENT` table
  with `https://zpmc.tmsimg.com/assets/…` URLs in `md5`; the diagnostics report
  (`GET /api/diagnostics`, `grid` section) shows database presence and usable event/asset counts.
- **TVTV.ca unavailable (artwork source)**: enable and download the TVTV.ca guide in
  **Settings → Guide**, then check that `artwork-portal/tvtv.xml` exists; otherwise the service
  falls back to scanning the next 48 hours of the TVTV.ca grid.
- **`413`**: file or remote image exceeds `MAX_UPLOAD_MB`.
- **`415`**: image is not JPEG/PNG/WebP/GIF, is corrupt, or JPEG decoding failed.
- **URL import fails (`502`)**: the error message states the localized reason (host not found,
  connection refused, TLS certificate problem, remote HTTP status, too many redirects, timeout…).
  Remember the NextPVR container/server performs the download, so DNS/network/TLS must work from
  its side.
- **Permission denied**: NextPVR's process user needs write access to its user-data folder
  (`media/shows/`, `artwork-portal-backups/`, `artwork-portal-cache/`).
- **Missing nav link, old UI or unthemed NextPVR behind Cloudflare/a CDN**: version 2.5.0 uses
  versioned asset URLs and `no-store` CDN headers. If an old response is still cached by the edge
  or browser, purge the zone cache for the hostname or force a hard reload (Ctrl/Cmd+Shift+R);
  otherwise check that the proxy forwards root `.html` pages (login, index, guide, player,
  settings sub-pages…), `/components/page-header.js` and `/artwork-portal/*` to NextPVR without
  replacing their cache headers.
- **NextPVR is unthemed or only partly themed**: hard-reload once and make sure
  `/artwork-portal/theme-nextpvr.css?v=2.5.0` returns `200` on the same host/port. The theme
  targets NextPVR v7.2 markup; a future NextPVR UI change may need an updated stylesheet. Set
  `NPVR_THEME=off` to compare with the original Cyborg theme — only the theme link is skipped,
  the rest of the module keeps working.
- **Stale images in NextPVR**: use "Clear thumbnail cache" (or `POST /api/cache/clear`) and let
  NextPVR reload the show.
- **Port mismatch in Docker Compose**: map the port configured in NextPVR (`WebServer/Port`,
  8866 by default); the portal has no separate port.

## Development

```sh
./scripts/build-module.sh   # builds dist/NextPVR.ArtworkPortal.dll (prints SHA-256)
./scripts/test.sh           # runs the test suite (84 tests, no external test framework)
docker build -t nextpvr-artwork-portal:2.5.0 .
```

Both scripts need the .NET 10 SDK (`dotnet` on `PATH`, or `DOTNET_BIN=/path/to/dotnet`). The test
suite runs without NextPVR or Docker and covers configuration resolution and fallbacks (including
`PORTAL_READ_ONLY`), `catalog.xml` parsing/editing, image detection/dimensions/conversion/
thumbnails (SkiaSharp, including full-image quadrant rendering), library scan/filter/sort/
pagination/detail/art serving/cache clearing, mutations (upload, conversion, catalog updates,
backups, URL import with redirects and network reason mapping, delete, catalog actions, backup
pruning, backup list/restore/undo and strict backup validation), the TV Guide source (title
normalization, URL validation, read-only SQLite suggestions, missing/corrupt database cases,
preview proxy and limits), middleware (hosting startup registration, startup filter, redirects
and login bridge, static assets and CSP, auth, CSRF/Origin, methods, reads, writes and limits,
read-only mode, redacted diagnostics, backups and grid APIs, language selection, browser/legacy
TMDB administrator authorization), NextPVR UI integration (navigation link, settings sidebar and
theme link transforms on root HTML pages, theme toggle and idempotence, response capture with
compression and conditional-cache handling) and the installer (`patch-deps` idempotency/upgrades,
`install` CLI). The Docker image is also validated end-to-end against NextPVR 7.2.0 (login flow,
uploads, thumbnails, URL import, deletion, catalog actions, backups and logout).

```text
src/NextPVR.ArtworkPortal/          module loaded inside NextPVR
  HostingStartup.cs                 IHostingStartup, startup filter, router, auth/CSRF, static assets
  ArtworkSearchService.cs           TVmaze/TMDB search gateway and candidate normalization
  TmdbSearchService.cs              TMDB API proxy using environment or stored token
  TmdbSettings.cs                   browser/legacy TMDB admin auth and owner-only token storage
  GridSuggestionsService.cs         TV guide suggestions (read-only npvr.db3), preview proxy and grid status
  DiagnosticsService.cs             secret-free JSON diagnostics report
  NextPvrUi.cs                      runtime navigation link, settings sidebar and theme injection
  LibraryService.cs                 scan, search/filter/pagination, artwork/thumbnail serving, cache clear
  MutationsService.cs               upload, URL import, delete, catalog actions, backups, restore/undo
  ImageTools.cs                     magic-byte detection, dimensions, JPEG conversion, thumbnails
  XmlCatalog.cs                     catalog.xml parsing and editing
  PortalConfig.cs                   user-data/paths/limits resolution, read-only mode and startup log
  I18n.cs / PortalLog.cs            server-side FR/EN messages and logging
  PortalUtil.cs / HttpError.cs      helpers and error type
  wwwroot/                          embedded bilingual UI (HTML/CSS/JS, no build step) and NextPVR theme
tools/PortalInstaller/              install + patch-deps CLI and deps patcher
tests/NextPVR.ArtworkPortal.Tests/  test runner and test suites
scripts/                            build-module.sh, test.sh
Dockerfile / compose.yaml           derived NextPVR image and example Compose stack
```

## License

MIT — see [LICENSE](LICENSE).

## Support

If you find this project useful, you can support its development on
[Buy Me a Coffee](https://buymeacoffee.com/nolipro).

## Artwork Portal 2.5.0

See `CHANGELOG.md`, `TMDB-SETUP.en.md`, `ADMIN-TMDB.fr.md`, `MISE-A-JOUR-NEXTPVR.fr.md` and
`TMDB-ATTRIBUTION.md`. The Smart Artwork Search demo is in
[docs/Search_Online.mp4](docs/Search_Online.mp4).
