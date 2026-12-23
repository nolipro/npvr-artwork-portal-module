# Protection administrateur TMDB

## Mode par défaut : configuration depuis le navigateur

Aucune variable Docker ni édition de `.env` n’est nécessaire. Après connexion à Artwork Portal :

1. Ouvrir **Rechercher en ligne** > **Configurer TMDB**.
2. Saisir le **mot de passe administrateur NextPVR**, le jeton TMDB, puis **Tester et enregistrer**.

Contrôles de sécurité :

- session NextPVR authentifiée obligatoire ;
- nouveau contrôle du mot de passe administrateur NextPVR à chaque enregistrement ou suppression (comparaison MD5 avec `config.xml`, en temps constant) ; le mot de passe n’est jamais enregistré ni journalisé ;
- HTTPS ou `localhost` obligatoire pour transmettre le mot de passe et le jeton ;
- en-tête CSRF `X-Portal-Action` et contrôle d’origine sur les requêtes POST ;
- limitation à 5 échecs en 5 minutes par session et adresse ;
- jeton validé auprès de TMDB avant écriture, fichier `tmdb-token.txt` en permissions propriétaire uniquement (0600) ;
- `TMDB_READ_ACCESS_TOKEN` reste prioritaire et verrouille la configuration Web ;
- le jeton n’est jamais renvoyé au navigateur et n’apparaît pas dans les journaux.

Le mode navigateur peut être désactivé avec `PORTAL_TMDB_BROWSER_SETUP=0`.

## Ancien mode explicite (compatible)

Deux variables permettent encore l’accès par code administrateur distinct :

- `PORTAL_ALLOW_TMDB_WEB_CONFIG=1`
- `PORTAL_TMDB_ADMIN_KEY` : secret aléatoire personnel d’au moins 24 caractères.

Créer le secret sur Mac : `openssl rand -hex 32`. Le conserver hors GitHub, dans un fichier privé. Le code administrateur est demandé dans le navigateur et envoyé uniquement sur une connexion HTTPS (ou localhost pour les essais).

**Limite** : ni le mode navigateur ni l’ancien mode ne constituent un rôle administrateur natif NextPVR. Ne pas partager l’accès administrateur NextPVR avec des utilisateurs ordinaires. Utiliser HTTPS pour tout accès distant.

Tests requis : session absente = HTTP 401, mot de passe ou code absent/incorrect = HTTP 403, HTTPS/localhost obligatoire, code valide = modification possible, jeton Docker prioritaire, CSRF, suppression, limitation des tentatives, redémarrage. Vérifier que les journaux ne contiennent aucun secret.
