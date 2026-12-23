# TMDB attribution / Crédits TMDB

This product uses the TMDB API but is not endorsed or certified by TMDB.

Official requirements: https://developer.themoviedb.org/docs/faq

**Release blocker:** Download an approved, unmodified TMDB logo from TMDB's official branding resources. Save it as `src/NextPVR.ArtworkPortal/wwwroot/tmdb-logo-approved.svg` only if the supplied approved asset is SVG, or adjust the `img` path to the actual approved file format. Do not recreate or recolor the logo. Verify that the file is included in the Docker build and displayed in the About/Credits dialog before publishing. The UI hides the logo area if the file is absent.

The logo must be less prominent than the Artwork Portal brand. Confirm applicable API terms, especially for commercial usage.
