# Sécurité TMDB (état 2.4.1)

- La configuration TMDB depuis le navigateur est le mode par défaut. Elle exige une session
  NextPVR authentifiée et une nouvelle confirmation du mot de passe administrateur NextPVR
  (comparaison MD5 en temps constant avec `config.xml`), jamais enregistré ni journalisé.
- La configuration n’est acceptée qu’en HTTPS ou depuis `localhost`, avec contrôle CSRF/origine et
  limitation des tentatives échouées.
- Le jeton est validé auprès de TMDB avant écriture, puis stocké atomiquement dans
  `<userData>/artwork-portal/tmdb-token.txt` avec permissions propriétaire uniquement (0600). Il
  n’est jamais renvoyé au navigateur ni journalisé.
- `TMDB_READ_ACCESS_TOKEN` dans l’environnement Docker reste prioritaire et verrouille la
  configuration Web.
- La configuration depuis le navigateur peut être désactivée avec `PORTAL_TMDB_BROWSER_SETUP=0`.
  L’ancien mode explicite (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` + `PORTAL_TMDB_ADMIN_KEY`) reste
  disponible pour les installations existantes.
- Tests automatisés : 46/46 réussis, incluant l’absence de session (401), le refus sans
  autorisation (403), l’obligation HTTPS/localhost, la limitation des tentatives (429), la
  suppression, l’ancien mode et la priorité du jeton Docker.

Voir `ADMIN-TMDB.fr.md` et `TMDB-SETUP.fr.md` pour les procédures détaillées. Ne jamais exposer un
conteneur de test sur Internet ni publier de jeton ou de fichier `.env`.
