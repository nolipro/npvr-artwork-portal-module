# Artwork Portal 2.5.6 - Release Notes

## Fixes and improvements

- TVTV.ca now exposes the same three-button footer as Gracenote in the embedded EPG panel and portal dialog: **Save and download**, **Refresh guide** and **Download XMLTV**.
- The manual refresh endpoint supports TVTV.ca (`POST /api/epg/refresh?source=tvtv`) with the same enabled/configuration checks as Gracenote.
- Added `scripts/update-stack.sh` for one-click Docker Compose updates: `update-portal`, `update-nextpvr`, `update-all`, `check` and guided `install`.
- The updater detects the active stack from Docker Compose labels, backs up the Compose file and configuration, preserves `/config`, volumes, settings and secrets, and verifies the loaded module after restart.
- Updated module and installer versions to 2.5.6 and refreshed asset cache versions.

## Validation

- .NET 10 Release build successful.
- 92 automated .NET tests passed.
- EPG script syntax, XMLTV validation and Retry-After tests passed.
- Tested in an isolated Docker environment.

## Distribution

The release provides three downloadable assets:

- `ArtworkPortal-2.5.6.zip`: the .NET module, its dependency manifest, documentation and `scripts/update-stack.sh`;
- `NextPVR.ArtworkPortal.dll`: the module assembly alone;
- `NextPVR.ArtworkPortal.deps.json`: the module dependency manifest.

Gracenote scripts are distributed with the Docker image under
`/opt/gracenote/`.

## Precautions

- Back up configuration before upgrading.
- Preserve existing EPG guides and caches.
- Test the new image in an isolated environment.
- Do not replace production without validation.
- Local tests do not replace a complete live acquisition.
