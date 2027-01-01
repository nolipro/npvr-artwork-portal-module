# Artwork Portal 2.5.10 - Release Notes

## Fixes

- **EPG Save vs Refresh**: **Save** now only saves settings for TVTV.ca and Gracenote. **Refresh guide** starts the download for both sources, without a blocking browser confirmation dialog, so it works in the embedded NextPVR settings page and the portal dialog.
- **TVTV.ca save**: saving TVTV.ca settings no longer launches a download from the save request; use **Refresh guide** to download explicitly.
- **Embedded panel translations**: added the missing Refresh messages to the embedded NextPVR panel.
- **Embedded panel language**: the EPG panel now follows the Artwork Portal FR/EN language selection (and browser language fallback) instead of NextPVR's own UI language.
- **Artwork search filtering**: TMS poster/key-art assets (`p`, `v`, vertical `b_v`) are offered only for **Poster**; horizontal backgrounds (`b_h`) and episode stills (`e`) are offered only for **Fanart** and **Landscape**.
- **Guide poster priority**: downloaded-guide artwork is listed before TVTV.ca website artwork so a poster present in the guide is the first/default suggestion; other formats keep their existing ordering logic.
- Updated module and asset cache versions to 2.5.10.

## Validation

- .NET 10 Release build successful with no warnings.
- 96 automated .NET tests passed.
- EPG script syntax, XMLTV validation and Retry-After tests passed.
