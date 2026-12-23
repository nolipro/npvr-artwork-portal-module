# Smart Artwork Search : installation publique

TVmaze fonctionne sans identifiants. TMDB est facultatif.

## Configuration TMDB depuis le navigateur (recommandée)

1. Ouvrir Artwork Portal et une fiche d’émission.
2. Cliquer sur **Rechercher en ligne**, puis **Configurer TMDB**.
3. Créer un compte sur https://www.themoviedb.org/settings/api et obtenir le **Jeton d’accès en
   lecture à l’API**.
4. Saisir le **mot de passe administrateur NextPVR**, coller le jeton TMDB, puis cliquer sur
   **Tester et enregistrer**.

Aucun fichier `.env`, aucune variable Docker et aucun redémarrage ne sont nécessaires. Le mot de
passe est vérifié côté serveur contre la configuration NextPVR et n’est jamais enregistré ni
journalisé. Le jeton est validé auprès de TMDB puis enregistré dans
`/config/artwork-portal/tmdb-token.txt` avec permissions propriétaire uniquement ; il n’est jamais
inclus dans l’image ni renvoyé au navigateur.

**Sécurité :** la configuration depuis le navigateur n’est acceptée qu’en HTTPS ou depuis
`localhost`. En accès distant, utilisez HTTPS (ou un reverse proxy qui transmet
`X-Forwarded-Proto: https`). Protégez l’accès administrateur à NextPVR et ne partagez pas ses
identifiants avec des utilisateurs ordinaires. Sauvegardez le volume de configuration.

Pour désactiver cette configuration navigateur : définir `PORTAL_TMDB_BROWSER_SETUP=0`.

## Alternative Docker

Pour fournir directement le jeton via Docker, définir `TMDB_READ_ACCESS_TOKEN` dans
l’environnement du conteneur. Cette variable est prioritaire et verrouille la configuration Web.
Ne jamais committer `.env` ni publier de jeton sur GitHub.

## Ancien mode explicite (compatible)

L’ancien mode à code administrateur distinct reste pris en charge :

- `PORTAL_ALLOW_TMDB_WEB_CONFIG=1`
- `PORTAL_TMDB_ADMIN_KEY` : secret aléatoire personnel d’au moins 24 caractères
  (`openssl rand -hex 32`).

Il nécessite de recréer le conteneur après modification de la configuration ; le mode navigateur
par défaut est plus simple et ne demande ni édition de `.env` ni redémarrage.
