# Protection administrateur TMDB (expérimentale)

Deux variables sont requises pour modifier le jeton via la page Web :

- `PORTAL_ALLOW_TMDB_WEB_CONFIG=1`
- `PORTAL_TMDB_ADMIN_KEY` : secret aléatoire personnel d’au moins 24 caractères.

Créer le secret sur Mac : `openssl rand -hex 32`. Le conserver hors GitHub, dans un fichier privé.
Le code administrateur est demandé dans le navigateur au moment de la configuration et envoyé uniquement sur une connexion HTTPS (ou localhost pour les essais). Il n'est pas sauvegardé par le navigateur dans le code du module.

**Limite** : ce mécanisme ajoute une autorisation distincte, mais ne constitue pas un rôle administrateur natif NextPVR. Ne l'activer que sur un serveur HTTPS correctement protégé. Ne pas partager le code administrateur avec les utilisateurs ordinaires.

Tests requis : code absent/incorrect = HTTP 403, code valide = modification possible, jeton Docker prioritaire, CSRF, suppression, redémarrage. Vérifier que les journaux ne contiennent aucun secret.
