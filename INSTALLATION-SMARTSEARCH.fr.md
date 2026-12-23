# Smart Artwork Search : installation publique

TVmaze fonctionne sans identifiants. TMDB est facultatif.

## Configuration sécurisée TMDB

1. Créer un compte sur https://www.themoviedb.org/settings/api et obtenir le **Jeton d’accès en lecture à l’API**.
2. Générer un code administrateur propre à l'installation : `openssl rand -hex 32`.
3. Stocker les valeurs dans un `.env` privé, jamais dans GitHub :

```env
PORTAL_ALLOW_TMDB_WEB_CONFIG=1
PORTAL_TMDB_ADMIN_KEY=VOTRE_CODE_PERSONNEL
```

4. Dans la section `environment:` de votre Compose :

```yaml
PORTAL_ALLOW_TMDB_WEB_CONFIG: "${PORTAL_ALLOW_TMDB_WEB_CONFIG:-0}"
PORTAL_TMDB_ADMIN_KEY: "${PORTAL_TMDB_ADMIN_KEY:-}"
```

5. Recréer le conteneur avec `docker compose up -d --force-recreate nextpvr` après sauvegarde et hors enregistrement.
6. Ouvrir Artwork Portal, Search Online, Configurer TMDB. Fournir le code administrateur puis le jeton TMDB.

Le code administrateur est différent sur chaque installation. Il n'est jamais distribué par le développeur. Si perdu, l'administrateur de l'hôte peut le remplacer dans sa configuration privée.

**Sécurité :** cette protection n'est pas un rôle administrateur natif NextPVR. N'activer la configuration Web que sur un serveur protégé, avec HTTPS pour l'accès distant. Les utilisateurs non autorisés ne doivent pas recevoir le code. Les variables d'environnement peuvent être visibles aux administrateurs Docker ; pour une version ultérieure, envisager Docker secrets.

Pour une installation sans configuration Web, laisser `PORTAL_ALLOW_TMDB_WEB_CONFIG=0` et fournir directement `TMDB_READ_ACCESS_TOKEN` à Docker.
