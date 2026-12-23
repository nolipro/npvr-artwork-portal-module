# TMDB setup (optional)

TVmaze works without a token. TMDB requires your own API Read Access Token.

1. In the directory containing `compose.yaml` or `docker-compose.yml`, create or edit `.env`.
2. Generate a private administrator code (`openssl rand -hex 32` on macOS/Linux). On Windows PowerShell use a cryptographically secure generator, not a shared example value.
3. Add to `.env`:

```dotenv
PORTAL_ALLOW_TMDB_WEB_CONFIG=1
PORTAL_TMDB_ADMIN_KEY=REPLACE_WITH_YOUR_PRIVATE_RANDOM_CODE
```

4. In the Compose service `environment:` section add:

```yaml
PORTAL_ALLOW_TMDB_WEB_CONFIG: "${PORTAL_ALLOW_TMDB_WEB_CONFIG:-0}"
PORTAL_TMDB_ADMIN_KEY: "${PORTAL_TMDB_ADMIN_KEY:-}"
```

5. Recreate only the relevant NextPVR service using its actual Compose service name. Open Artwork Portal > Search Online > Configure TMDB and enter your admin code and TMDB token.

Do not commit `.env`, tokens, or codes. A preconfigured `TMDB_READ_ACCESS_TOKEN` can lock web editing. Use HTTPS and restrict access to trusted users.
