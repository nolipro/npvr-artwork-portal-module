# Changelog / Journal des modifications

## 2.5.0

- **Channels grid colours**: Settings → Channels rows now reuse the Settings → Devices list
  palette: rounded navy cards (`--ap-panel`), amber channel names (`--ap-accent-2`), muted details
  (`--ap-muted`), green EPG source (`--ap-ok`) and `--ap-panel-2` on hover/selection instead of the
  grey stripes or coloured overlays.
- **TV Guide artwork source**: **Search Online** now offers a third source next to TVmaze and
  TMDB. It reads `EPG_EVENT.title`, `md5` (validated `https://zpmc.tmsimg.com/assets/…` URLs) and
  `start_time` from `npvr.db3` in read-only mode, groups results by show/image (frequency, then
  recency, then URL), proxies bounded JPEG/PNG/WebP previews through `GET /api/grid/preview`, and
  reports `grid.unavailable` without blocking other sources when the database is missing or
  unreadable.
- **Backup restore and undo**: `GET /api/backups` lists valid backups (`backups[]`, `count`,
  `bytes`) and `POST /api/backups/restore` restores one after strict folder-name/manifest
  validation and atomic copies. A `pre-restore` backup of the current state is created first
  (recording recreated files in `addedFiles`), so a restore can be undone by restoring that
  backup; files added by the original operation are deleted, and pruning runs after the source
  copy. The **Backups** dialog exposes this from the UI.
- **Permanent backup deletion**: each row of the **Backups** dialog now has a danger **Delete**
  button with an explicit confirmation warning that deletion is irreversible.
  `POST /api/backups/delete` (`{ "name": "…" }`) runs the same strict folder-name and manifest
  validation as restore, refuses symlinks/reparse points, removes only the resolved folder inside
  `artwork-portal-backups/` and leaves current artwork and catalogs untouched. It is covered by the
  auth (`401`), CSRF/origin (`403`) and read-only (`403 http.readOnly`) gates, disabled in the UI
  when read-only, and returns the localized `backup.deleted` message plus removed `bytes`.
- **Diagnostics**: `GET /api/diagnostics` returns a redacted JSON report (version, runtime, config,
  storage, TMDB booleans, TV guide, stats, backups) with a copy button in the UI; no tokens,
  passwords, keys or environment variable names are included.
- **Read-only mode**: `PORTAL_READ_ONLY=1` (also `true`, `yes`, `on`) rejects every API write with
  `403` (`http.readOnly`) after auth (`401`) and CSRF/origin (`403`) checks; reads stay available.
  `readOnly` is exposed by `/api/me` and `/api/status`; the UI shows a badge and notice and
  disables mutation actions.
- **Version bump**: module version is now 2.5.0.

## 2.5.0 (français)

- **Couleurs de la grille Channels** : dans Settings → Channels, les lignes reprennent la palette
  de la liste Settings → Devices : cartes bleu nuit arrondies (`--ap-panel`), noms de chaînes ambre
  (`--ap-accent-2`), détails discrets (`--ap-muted`), source EPG verte (`--ap-ok`) et
  `--ap-panel-2` au survol et à la sélection, au lieu des bandes grises ou des surbrillances
  colorées.
- **Source Grille TV** : **Rechercher en ligne** propose une troisième source en plus de TVmaze et
  TMDB. Elle lit `EPG_EVENT.title`, `md5` (URL `https://zpmc.tmsimg.com/assets/…` validées) et
  `start_time` dans `npvr.db3` en lecture seule, regroupe les résultats par œuvre/image (fréquence,
  puis récence, puis URL), sert des aperçus JPEG/PNG/WebP bornés via `GET /api/grid/preview`, et
  signale `grid.unavailable` sans bloquer les autres sources si la base est absente ou illisible.
- **Restauration et annulation des sauvegardes** : `GET /api/backups` liste les sauvegardes valides
  (`backups[]`, `count`, `bytes`) et `POST /api/backups/restore` en restaure une après validation
  stricte du nom de dossier et du manifeste et copies atomiques. Une sauvegarde `pre-restore` de
  l’état courant est d’abord créée (fichiers recréés listés dans `addedFiles`), ce qui permet
  d’annuler la restauration en restaurant cette sauvegarde ; les fichiers ajoutés par l’opération
  d’origine sont supprimés et l’élagage intervient après la copie source. La fenêtre
  **Sauvegardes** expose ces actions dans l’interface.
- **Suppression définitive d’une sauvegarde** : chaque ligne de la fenêtre **Sauvegardes** comporte
  désormais un bouton danger **Supprimer** avec une confirmation explicite rappelant que l’action
  est irréversible. `POST /api/backups/delete` (`{ "name": "…" }`) applique la même validation
  stricte du nom de dossier et du manifeste que la restauration, refuse les liens
  symboliques/points de reparse, supprime uniquement le dossier résolu sous
  `artwork-portal-backups/` et laisse les artworks et catalogs courants intacts. L’endpoint est
  soumis aux contrôles d’authentification (`401`), CSRF/origine (`403`) et lecture seule
  (`403 http.readOnly`), le bouton est désactivé en lecture seule, et la réponse renvoie le message
  localisé `backup.deleted` ainsi que les `bytes` supprimés.
- **Diagnostic** : `GET /api/diagnostics` renvoie un rapport JSON expurgé (version, runtime,
  configuration, stockage, booléens TMDB, grille TV, statistiques, sauvegardes) avec un bouton
  copier dans l’interface ; aucun jeton, mot de passe, clé ou nom de variable d’environnement.
- **Mode lecture seule** : `PORTAL_READ_ONLY=1` (ou `true`, `yes`, `on`) refuse toute écriture API
  avec `403` (`http.readOnly`) après les contrôles d’authentification (`401`) et CSRF/origine
  (`403`) ; les lectures restent disponibles. `readOnly` est exposé par `/api/me` et `/api/status` ;
  l’interface affiche un badge et un bandeau et désactive les actions de modification.
- **Version du module** : 2.5.0.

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
