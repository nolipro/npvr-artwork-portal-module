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

### Compatibility

Existing NextPVR functionality is preserved.

No automatic production update.
No installation-specific personal configuration is included.
