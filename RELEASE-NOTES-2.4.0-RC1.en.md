# Artwork Portal 2.4.0 RC1 - Release notes

## Changes
- Smart Artwork Search: TVmaze (no key) and optional TMDB for TV and movie artwork.
- Cleaned title matching, poster and backdrop selection, preview and confirmation before replacement.
- C# API gateway preserves the existing browser Content Security Policy.
- Smaller image galleries and TMDB language/resolution sorting.
- Close search panel with × or Escape.
- Optional TMDB setup via Docker or a separate administrator secret in the Web interface.
- Bilingual setup wizard with generic Mac, Linux and Windows examples and Copy buttons.

## Security
- Never commit `.env`, `config.xml`, `npvr.db3`, API tokens or administrator codes.
- Web token management is disabled by default. Enabling requires both `PORTAL_ALLOW_TMDB_WEB_CONFIG=1` and `PORTAL_TMDB_ADMIN_KEY`.
- The extra secret is not a native NextPVR administrator role.

## Before stable release
- Test permissions, CSRF, secrets storage, HTTP failures and regressions.
- Add an approved TMDB logo to an About/Credits section as required by TMDB.
- Check all visible version strings and installation docs.
- Validate the Docker image and a clean install.

Attribution: This product uses the TMDB API but is not endorsed or certified by TMDB.
