# Smart Artwork Search : configuration TMDB

TVmaze fonctionne sans clé. TMDB est facultatif.

1. Ouvrir Artwork Portal et une fiche d’émission.
2. Cliquer sur **Rechercher en ligne**, puis **Configurer TMDB**.
3. Obtenir son jeton personnel sur https://www.themoviedb.org/settings/api.
4. Saisir le **mot de passe administrateur NextPVR**, coller le **Jeton d’accès en lecture à l’API TMDB**, puis cliquer sur **Tester et enregistrer**.

Aucun fichier `.env`, aucune variable Docker et aucun redémarrage ne sont nécessaires. Le mot de passe est vérifié côté serveur contre la configuration NextPVR et n’est jamais enregistré ni journalisé. Le jeton est testé auprès de TMDB puis enregistré dans `/config/artwork-portal/tmdb-token.txt` (permissions propriétaire uniquement), jamais dans l’image et jamais renvoyé au navigateur.

Pour des raisons de sécurité, cette configuration est acceptée uniquement en HTTPS ou depuis `localhost`. En cas d’accès distant, utiliser HTTPS (ou un reverse proxy qui transmet `X-Forwarded-Proto: https`).

Alternative Docker : ajouter `TMDB_READ_ACCESS_TOKEN` à l’environnement du conteneur. Cette variable est prioritaire et rend la configuration Web non modifiable.

Pour désactiver la configuration depuis le navigateur : définir `PORTAL_TMDB_BROWSER_SETUP=0`. L’ancien mode explicite (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` + `PORTAL_TMDB_ADMIN_KEY`) reste pris en charge.

Protéger l’accès administrateur à NextPVR et sauvegarder le volume de configuration. Ne jamais publier de fichier `.env` contenant un jeton.

Attribution TMDB obligatoire : le logo TMDB approuvé et la mention sont affichés dans la section Crédits de l’application :
« This product uses the TMDB API but is not endorsed or certified by TMDB. »
