# Artwork Portal 2.5.16

## Local guide and guide artwork improvements

This release improves local guide imports and channel controls, and fixes guide artwork classification and priority.

### Local guide

- Preserved and sanitized imported local guide filenames instead of always writing `epg.xml`.
- Neutralized reserved names (`tvtv.xml`, `gracenote.xml`) so the local guide never overwrites another source.
- Derived a safe guide filename from automatic file/HTTPS sources without exposing stored paths or URL tokens.
- Displayed the imported filename in guide status and used it for XMLTV downloads.
- Enabled local guide channel listing, selection and NextPVR channel association like TVTV.ca and Gracenote, including automatic NextPVR XMLTV source registration.
- Preserved automatic scheduling, Refresh now, Remove source and existing XMLTV data.

### Guide artwork

- Detected the real image orientation of guide thumbnails: vertical images are offered only for **Poster** and horizontal images only for **Landscape/Fanart**.
- Prioritized vertical guide posters in automatic artwork search while keeping every other source listed as fallback.
- Normalized TMS movie suffixes such as `_MV01249005` when matching guide artwork.

### Validation

- Successful .NET 10 build.
- 105 automated .NET tests passed.
- 7 JavaScript tests passed.
- EPG verification script passed.
- Isolated Docker validation performed; no production container was modified.

### Compatibility

Existing NextPVR functionality, TVTV.ca/Gracenote settings, schedules and channel mappings are preserved.

No automatic production update.
No installation-specific personal configuration is included.
