# Artwork Portal 2.5.15

## EPG badges and automatic artwork search

This release improves the native NextPVR TV guide
and consolidates automatic multi-source artwork search.

### Features

- Complementary **LIVE** badge based on the XMLTV `Live` category,
  displayed only when the native indicator is absent.
- **Season/Episode** badges in the TV guide.
- Automatic badge refresh during guide navigation.
- Styling consistent with the dark NextPVR theme.
- Native LIVE and PREM indicators preserved.
- No custom New badge, avoiding excessive visual clutter.

### Artwork Search

- Integrated automatic multi-source artwork search history.
- Sources: NextPVR metadata, TMDB, TVmaze and TV guide thumbnails.
- Preserved TMS artwork classification.
- Preserved French and English translations.

### Validation

- Successful .NET 10 build.
- 103 automated tests passed.
- Visual validation in an isolated Docker environment.
- Verified badge display and guide navigation.

### Local guide and guide artwork updates

- Imported local guide filenames are preserved and sanitized, displayed in status and used for XMLTV downloads.
- Automatic local file/HTTPS sources derive a safe guide filename without exposing stored paths or URL tokens.
- Local guide channels can be listed, selected and associated like TVTV.ca and Gracenote, including automatic NextPVR XMLTV source registration.
- Guide thumbnails are classified by their real orientation: vertical images only for Poster, horizontal images only for Landscape/Fanart.
- Vertical guide posters remain first in automatic artwork search while every other source remains listed.
- TMS movie suffixes such as `_MV01249005` are normalized for guide artwork matching.

### Validation update

- 105 automated .NET tests passed.
- 7 JavaScript tests passed.

### Compatibility

Existing NextPVR functionality is preserved.

No automatic production update.
No installation-specific personal configuration is included.
