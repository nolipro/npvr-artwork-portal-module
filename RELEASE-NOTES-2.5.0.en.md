# Artwork Portal 2.5.0 - Release notes

## What's New

- **Automatic TVTV.ca TV guide**: the **Guide TV (EPG)** settings are now embedded in NextPVR's
  Guide settings page under **Schedules Direct**, with a single **TVTV.ca (automatic)** source
  configured by postal code and reception type. Saving acquires ~14 days of XMLTV in the
  background (6-hour chunks, 4 in parallel, 3 attempts each) into `artwork-portal/tvtv.xml`, with
  live progress, coverage/channel/programme statistics and a download link. An optional daily
  automatic update time (browser timezone) is honoured even when no page is open, and guides older
  than 12 hours are refreshed on demand. The `tvtv.ca.{sourceId}` channel ids are preserved; the
  local JSON import remains available as a secondary source.
- **Automatic EPG source registration**: once `artwork-portal/tvtv.xml` exists, the embedded
  panel registers it as an XMLTV source in NextPVR's **EPG Sources** through NextPVR's
  session-authenticated service API, refreshes the visible list and shows manual instructions if
  automatic registration fails. `config.xml` and `npvr.db3` are never edited directly.
- **TV Guide artwork source**: **Search Online** now offers a third source next to TVmaze and
  TMDB. It reads `EPG_EVENT.title`, `md5` (validated `https://zpmc.tmsimg.com/assets/…` URLs) and
  `start_time` from `npvr.db3` in read-only mode, groups results by show/image (frequency, then
  recency, then URL), proxies bounded JPEG/PNG/WebP previews through `GET /api/grid/preview`, and
  reports `grid.unavailable` without blocking the other sources when the database is missing.
- **TVTV.ca artwork source**: **Search Online** now offers a fourth source, **TVTV.ca**, which
  uses the configured TVTV.ca guide to target the relevant 6-hour windows, fetches TMS thumbnails
  from the TVTV.ca grid and exposes them through `GET /api/tvtv/suggestions` and
  `GET /api/tvtv/preview` (same safeguards as TV Guide). Generated XMLTV also includes `<icon>`
  thumbnails.
- **Backup restore and undo**: `GET /api/backups` lists valid backups (`backups[]`, `count`,
  `bytes`) and `POST /api/backups/restore` restores one after strict folder-name and manifest
  validation with atomic copies. A `pre-restore` backup of the current state is created first
  (`addedFiles`), so a restore can be undone by restoring that backup; files added by the original
  operation are removed and pruning runs after the source copy. The **Backups** dialog exposes
  restore in the UI.
- **Permanent backup deletion**: each row of the **Backups** dialog has a danger **Delete** button
  with an explicit irreversible-action confirmation. `POST /api/backups/delete` applies the same
  strict name/manifest validation as restore, refuses symlinks/reparse points, removes only the
  resolved folder inside `artwork-portal-backups/`, leaves current artwork and catalogs untouched,
  and returns the localized `backup.deleted` message with removed `bytes`. The action is disabled
  in read-only mode.
- **Diagnostics**: `GET /api/diagnostics` returns a redacted JSON report (version, runtime, config,
  storage, TMDB booleans, TV guide, statistics, backups) with a copy button in the UI; no tokens,
  passwords, keys or environment variable names are included.
- **Read-only mode**: `PORTAL_READ_ONLY=1` (also `true`, `yes`, `on`) rejects every API write with
  `403` (`http.readOnly`) after authentication (`401`) and CSRF/origin (`403`) checks, while reads
  remain available. `readOnly` is exposed by `/api/me` and `/api/status`; the UI shows a badge and
  notice and disables mutation actions.
- **Channels grid colours**: Settings → Channels rows now reuse the Settings → Devices list
  palette (rounded navy cards, amber channel names, muted details, green EPG source and
  `--ap-panel-2` hover/selection) instead of grey stripes or coloured overlays.
- **Guide recording highlights**: scheduled, recording, ready, failed and conflict listings keep
  their full background colour in the Artwork theme, including listings without a genre colour
  class (previously only the title text changed colour).
- **UI fixes**: the local JSON file picker now shows a localized button and file name (FR/EN)
  instead of the browser's native text; scheduled guide listings keep white text after changing
  pages; the two `<hr>` separators under the NextPVR login card are hidden.
- **Version bump**: module version is now 2.5.0.

## Security

- EPG endpoints (`GET/POST api/epg/config`, `GET api/epg/providers`, `GET api/epg/xmltv`) remain
  session-protected, with CSRF/origin validation and read-only enforcement.
- Backup restore and deletion enforce authentication, CSRF/origin checks and the read-only gate,
  plus strict folder-name and manifest validation with symlink/reparse-point refusal.
- Diagnostics output is redacted: tokens, passwords, API keys and environment variable names are
  never included, and the TMDB token is never returned to the browser or written to logs.
- NextPVR configuration files (`config.xml`, `npvr.db3`) are never edited directly; EPG source
  registration uses the session-authenticated NextPVR service API.

## Validation

- 80 automated tests passed (configuration, catalog, images, library, mutations, middleware,
  browser/legacy TMDB authorization, NextPVR UI integration, EPG, TVTV.ca artwork source, backup
  restore/delete, diagnostics, read-only mode and installer).
- Docker `linux/amd64` image built and verified in production with NextPVR; module v2.5.0 loads
  without error and the guide recording/state highlight styles were verified in Chrome.

## Documentation

- English and French README files, updated for 2.5.0.
- `EPG-LOCAL.fr.md` for the local TVTV.ca EPG configuration and guide status.
- Updated NextPVR upgrade notes (`MISE-A-JOUR-NEXTPVR.fr.md`).

## Attribution

This product uses the TMDB API but is not endorsed or certified by TMDB.
