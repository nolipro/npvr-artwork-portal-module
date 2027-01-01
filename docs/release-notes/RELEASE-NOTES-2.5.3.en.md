# Artwork Portal 2.5.3 - Release Notes

## New features and improvements

- Added an **Automatic (all sources)** mode to online artwork search.
- Aggregates the NextPVR metadata plugins (TheTVDB, TVmaze), TMDB, TVmaze and TV guide thumbnails (Gracenote, TVTV.ca, TV Grid).
- Groups results by source and filters them by artwork type (poster, fanart, landscape, banner).
- Excludes guide episode stills from poster suggestions: TVTV.ca, Gracenote and TV Grid no longer offer cast or scene photos as series posters. Only guide poster assets can fill a poster slot.
- Upgrades TheTVDB `_t` thumbnails and TVmaze medium portraits to full-size originals.
- Adds an authenticated NextPVR artwork options endpoint and an allow-listed image preview proxy.
- Localizes the new automatic search labels in English and French.
- Updated module and installer versions to 2.5.3.

## Validation

- .NET 10 Release build successful.
- 90 automated tests passed.
- Automatic search, guide filtering and preview endpoints validated in an isolated Docker environment using a copy of the NextPVR configuration.
- Production environment left untouched during preparation.

## Distribution

The release provides three downloadable assets:

- `ArtworkPortal-2.5.3.zip`: the .NET module and its documentation;
- `NextPVR.ArtworkPortal.dll`: the module assembly alone;
- `NextPVR.ArtworkPortal.deps.json`: the module dependency manifest.

Gracenote scripts are distributed with the Docker image under
`/opt/gracenote/`.

Updating the DLL alone does not replace Gracenote scripts already
included in an existing Docker image. `NextPVRServer.deps.json` must be
patched by `PortalInstaller` (or the Docker image) when installing the
module manually.

## Precautions

- Back up configuration before upgrading.
- Preserve existing EPG guides and caches.
- Test the new image in an isolated environment.
- Do not replace production without validation.
- Local tests do not replace a complete live acquisition.
