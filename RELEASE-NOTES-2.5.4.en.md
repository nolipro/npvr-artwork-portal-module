# Artwork Portal 2.5.4 - Release Notes

## Fixes and improvements

- The EPG panel embedded in NextPVR now displays the same indeterminate progress bar as the portal EPG dialog during a Gracenote guide download.
- The status message continues to show the current Gracenote acquisition phase.
- TVTV.ca keeps its existing determinate progress bar and step counters.
- Embedded EPG panel stylesheet and script cache versions were refreshed.
- Updated module and installer versions to 2.5.4.

## Validation

- .NET 10 Release build successful.
- 90 automated tests passed.
- Embedded panel and portal dialog indeterminate progress handling covered by tests.
- Production environment left untouched during preparation.

## Distribution

The release provides three downloadable assets:

- `ArtworkPortal-2.5.4.zip`: the .NET module and its documentation;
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
