# Smart Artwork Search: TMDB setup

TVmaze works without a token. TMDB is optional.

1. Open Artwork Portal and a show's detail drawer.
2. Select **Search Online**, then **Configure TMDB**.
3. Get your personal token from https://www.themoviedb.org/settings/api.
4. Enter the **NextPVR administrator password**, paste the **TMDB API Read Access Token**, then select **Test and save**.

No `.env` file, Docker variable, or container restart is required. The password is verified server-side against the NextPVR configuration and is never stored or logged. The token is validated with TMDB and then saved to `/config/artwork-portal/tmdb-token.txt` (owner-only permissions), never baked into the image and never returned to the browser.

For security, this setup is accepted only over HTTPS or from `localhost`. For remote access, use HTTPS (or a reverse proxy that sets `X-Forwarded-Proto: https`).

Docker alternative: set `TMDB_READ_ACCESS_TOKEN` in the container environment. It takes precedence and locks Web configuration.

To disable browser-based setup: set `PORTAL_TMDB_BROWSER_SETUP=0`. The explicit legacy mode (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` + `PORTAL_TMDB_ADMIN_KEY`) remains supported.

Protect NextPVR administrator access and back up the configuration volume. Never publish a `.env` file containing a token.

Required TMDB attribution: the approved TMDB logo and notice are shown in the app's Credits section:
“This product uses the TMDB API but is not endorsed or certified by TMDB.”
