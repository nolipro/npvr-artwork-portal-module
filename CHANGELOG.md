# Changelog / Journal des modifications

## 2.4.1

- **Smart Artwork Search**: in a show's detail panel, **Search Online** queries TVmaze (no key
  required) or optional TMDB, previews posters/backdrops/landscapes/banners and adds or replaces
  artwork after manual confirmation.
- **Browser-only TMDB setup**: confirm the NextPVR administrator password in **Search Online →
  Configure TMDB**, paste the TMDB API Read Access Token, and select **Test and save**. No `.env`
  edit, Docker variable or container restart is required. The password is verified server-side
  against NextPVR's configuration, never stored or logged; HTTPS or `localhost` is required, with
  CSRF/origin checks and failed-attempt rate limiting. The token is validated with TMDB and saved
  owner-only under `<userData>/artwork-portal/tmdb-token.txt`, never returned to the browser.
  `TMDB_READ_ACCESS_TOKEN` remains authoritative; `PORTAL_TMDB_BROWSER_SETUP=0` disables browser
  setup, and the explicit legacy env mode (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` +
  `PORTAL_TMDB_ADMIN_KEY`) remains supported.
- **Credits and typography**: About/Credits dialog with TMDB attribution and bundled logo; Search
  Online and the Credits link share the portal's typography (muted color, matching font/size, no
  underline).
- **Demo**: added the Smart Artwork Search demo video (`docs/Search_Online.mp4`) to the repository
  and README files.
- **Version bump**: module version is now 2.4.1.

## 2.4.1 (français)

- **Smart Artwork Search** : dans la fiche d’une œuvre, **Rechercher en ligne** interroge TVmaze
  (sans clé) ou TMDB en option, affiche un aperçu des affiches/fanarts/paysages/bannières et
  ajoute ou remplace l’artwork après confirmation manuelle.
- **Configuration TMDB depuis le navigateur** : confirmez le mot de passe administrateur NextPVR
  dans **Rechercher en ligne → Configurer TMDB**, collez le jeton d’accès en lecture à l’API TMDB
  puis cliquez sur **Tester et enregistrer**. Aucune modification de `.env`, aucune variable
  Docker et aucun redémarrage du conteneur ne sont nécessaires. Le mot de passe est vérifié côté
  serveur contre la configuration NextPVR, jamais enregistré ni journalisé ; HTTPS ou `localhost`
  est obligatoire, avec contrôle CSRF/origine et limitation des tentatives échouées. Le jeton est
  validé auprès de TMDB puis enregistré avec permissions propriétaire uniquement dans
  `<userData>/artwork-portal/tmdb-token.txt`, jamais renvoyé au navigateur.
  `TMDB_READ_ACCESS_TOKEN` reste prioritaire ; `PORTAL_TMDB_BROWSER_SETUP=0` désactive la
  configuration depuis le navigateur, et l’ancien mode explicite par variables
  (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` + `PORTAL_TMDB_ADMIN_KEY`) reste pris en charge.
- **Crédits et typographie** : fenêtre À propos / Crédits avec attribution TMDB et logo embarqué ;
  Rechercher en ligne et le lien Crédits partagent la typographie du portail (couleur discrète,
  police et taille identiques, sans soulignement).
- **Démo** : ajout de la vidéo de démonstration Smart Artwork Search
  (`docs/Search_Online.mp4`) au dépôt et aux fichiers README.
- **Version du module** : 2.4.1.
