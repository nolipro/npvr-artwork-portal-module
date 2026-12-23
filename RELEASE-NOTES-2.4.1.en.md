# Artwork Portal 2.4.1 - Release notes

## What's New

- **Smart Artwork Search**: search TVmaze (no key required) or optional TMDB from a show's detail
  panel, preview posters, backdrops, landscapes and banners, then add or replace artwork after
  manual confirmation.
- **Browser-only TMDB setup**: confirm the NextPVR administrator password in **Search Online →
  Configure TMDB**, paste the TMDB API Read Access Token and select **Test and save**. No `.env`
  edit, Docker variable or container restart is required.
- **Credits and typography**: About/Credits dialog with TMDB attribution and bundled logo; Search
  Online and the Credits link share the portal's typography (muted link, matching font and size,
  no underline).
- **Demo video**: the Smart Artwork Search demo is available at
  [docs/Search_Online.mp4](https://github.com/nolipro/npvr-artwork-portal-module/blob/main/docs/Search_Online.mp4).
- Bilingual French and English interface and documentation.

## Security

- Browser TMDB setup requires an authenticated NextPVR session, HTTPS or `localhost`, a fresh
  NextPVR administrator password check, CSRF/origin validation and rate-limiting after failed
  attempts.
- The administrator password is never stored or logged. The TMDB token is validated before being
  saved atomically with owner-only permissions (`tmdb-token.txt`), and is never returned to the
  browser or written to logs.
- `TMDB_READ_ACCESS_TOKEN` in the Docker environment remains authoritative and locks Web token
  changes. Browser setup can be disabled with `PORTAL_TMDB_BROWSER_SETUP=0`; the explicit legacy
  env mode (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` + `PORTAL_TMDB_ADMIN_KEY`) remains supported.
- API tokens, `.env` files, NextPVR configuration and administrator credentials are not included
  in the repository or release archive.

## Validation

- 46 automated tests passed (configuration, catalog, images, library, mutations, middleware,
  browser/legacy TMDB authorization, NextPVR UI integration and installer).
- Docker `linux/amd64` image build successful and verified against NextPVR 7.2.0.
- Tested in an isolated NextPVR environment and in Docker_TV.

## Documentation

- English and French README files, updated for 2.4.1.
- TMDB setup guides and administrator security notes.
- Installation and security documentation.

## Attribution

This product uses the TMDB API but is not endorsed or certified by TMDB.
