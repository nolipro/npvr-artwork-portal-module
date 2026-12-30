# Artwork Portal 2.5.5 - Release Notes

## Fixes and improvements

- The Gracenote channel picker now lists every channel of the selected lineup and checks active NextPVR channels in active mode in both the embedded panel and the portal dialog.
- Added separate Gracenote duration selectors: total guide duration (7, 10 or 14 days) and enriched details (1, 7 or 14 days, capped to the total). The pipeline accepts `DETAILS_HOURS` up to 336 hours.
- Reduced Gracenote acquisition work by processing each programme's details once per run, reusing cached series details from another episode before issuing a new request, and keeping the details cache across runs by default (`DETAILS_MAX_AGE_DAYS=0`), while preserving HTTP 429/Retry-After protection.
- The download progress window now shows downloaded MB, total guide/details duration and elapsed time in addition to the current phase.
- The native Schedules Direct section is hidden by default on NextPVR's Guide page and can be shown again with the "Show Schedules Direct" checkbox; saved credentials are not modified.
- The embedded EPG panel now harmonizes with NextPVR's original theme (neutral dark/grey palette, blue accents, white inputs) when that theme is selected or forced.
- Completed recordings no longer keep the green `guide-listing-ready` tint and fall back to their normal/genre colour.
- Kept TVTV.ca acquisition and progress behaviour unchanged.
- Fixed the duplicated NextPVR automatic EPG update image in the README.
- Updated module and installer versions to 2.5.5.

## Validation

- .NET 10 Release build successful.
- 92 automated .NET tests passed.
- EPG script syntax, XMLTV validation and Retry-After tests passed.
- Tested in an isolated Docker environment; production was left untouched during preparation.

## Distribution

The release provides three downloadable assets:

- `ArtworkPortal-2.5.5.zip`: the .NET module, its dependency manifest and its documentation;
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
