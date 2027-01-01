# Artwork Portal 2.5.0 - Notes de version

## Nouveautés

- **Guide TVTV.ca automatique** : la configuration **Guide TV (EPG)** est désormais intégrée à la
  page Guide de NextPVR sous **Schedules Direct**, avec une source unique **TVTV.ca (automatique)**
  configurée par code postal et type de réception. L’enregistrement acquiert environ 14 jours de
  XMLTV en arrière-plan (tranches de 6 h, 4 en parallèle, 3 tentatives par tranche) dans
  `artwork-portal/tvtv.xml`, avec progression en direct, statistiques de couverture/chaînes/
  émissions et lien de téléchargement. Une heure de mise à jour automatique quotidienne facultative
  (fuseau du navigateur) est respectée même sans page ouverte, et un guide de plus de 12 h est
  rafraîchi à la demande. Les identifiants `tvtv.ca.{sourceId}` sont conservés ; l’import JSON
  local reste disponible comme source secondaire.
- **Inscription automatique de la source EPG** : dès que `artwork-portal/tvtv.xml` existe, le
  panneau intégré l’inscrit comme source XMLTV dans **EPG Sources** de NextPVR via l’API de service
  authentifiée par la session, rafraîchit la liste visible et affiche la procédure manuelle si
  l’inscription automatique échoue. `config.xml` et `npvr.db3` ne sont jamais modifiés directement.
- **Source Grille TV** : **Rechercher en ligne** propose une troisième source en plus de TVmaze et
  TMDB. Elle lit `EPG_EVENT.title`, `md5` (URL `https://zpmc.tmsimg.com/assets/…` validées) et
  `start_time` dans `npvr.db3` en lecture seule, regroupe les résultats par œuvre/image (fréquence,
  puis récence, puis URL), sert des aperçus JPEG/PNG/WebP bornés via `GET /api/grid/preview`, et
  signale `grid.unavailable` sans bloquer les autres sources si la base est absente ou illisible.
- **Source TVTV.ca pour les artworks** : **Rechercher en ligne** propose une quatrième source
  **TVTV.ca** qui s’appuie sur le guide TVTV.ca configuré pour cibler les fenêtres de 6 h
  pertinentes, récupère les vignettes TMS de la grille TVTV.ca et les expose via
  `GET /api/tvtv/suggestions` et `GET /api/tvtv/preview` (mêmes garde-fous que la Grille TV). Le
  XMLTV généré inclut aussi les vignettes `<icon>`.
- **Restauration et annulation des sauvegardes** : `GET /api/backups` liste les sauvegardes valides
  (`backups[]`, `count`, `bytes`) et `POST /api/backups/restore` en restaure une après validation
  stricte du nom de dossier et du manifeste et copies atomiques. Une sauvegarde `pre-restore` de
  l’état courant est d’abord créée (`addedFiles`), ce qui permet d’annuler la restauration en
  restaurant cette sauvegarde ; les fichiers ajoutés par l’opération d’origine sont supprimés et
  l’élagage intervient après la copie source. La fenêtre **Sauvegardes** expose la restauration
  dans l’interface.
- **Suppression définitive d’une sauvegarde** : chaque ligne de la fenêtre **Sauvegardes** comporte
  un bouton danger **Supprimer** avec une confirmation explicite rappelant que l’action est
  irréversible. `POST /api/backups/delete` applique la même validation stricte du nom de dossier et
  du manifeste que la restauration, refuse les liens symboliques/points de reparse, supprime
  uniquement le dossier résolu sous `artwork-portal-backups/`, laisse les artworks et catalogs
  courants intacts et renvoie le message localisé `backup.deleted` avec les `bytes` supprimés.
  L’action est désactivée en lecture seule.
- **Diagnostic** : `GET /api/diagnostics` renvoie un rapport JSON expurgé (version, runtime,
  configuration, stockage, booléens TMDB, grille TV, statistiques, sauvegardes) avec un bouton
  copier dans l’interface ; aucun jeton, mot de passe, clé ou nom de variable d’environnement.
- **Mode lecture seule** : `PORTAL_READ_ONLY=1` (ou `true`, `yes`, `on`) refuse toute écriture API
  avec `403` (`http.readOnly`) après les contrôles d’authentification (`401`) et CSRF/origine
  (`403`) ; les lectures restent disponibles. `readOnly` est exposé par `/api/me` et `/api/status` ;
  l’interface affiche un badge et un bandeau et désactive les actions de modification.
- **Couleurs de la grille Channels** : dans Settings → Channels, les lignes reprennent la palette
  de Settings → Devices (cartes bleu nuit arrondies, noms de chaînes ambre, détails discrets,
  source EPG verte et `--ap-panel-2` au survol et à la sélection) au lieu des bandes grises ou des
  surbrillances colorées.
- **Surlignage des enregistrements du guide** : les émissions planifiées, en cours d’enregistrement,
  prêtes, en échec ou en conflit conservent leur fond coloré complet dans le thème Artwork, y
  compris sans classe de couleur de genre (auparavant seul le titre changeait de couleur).
- **Correctifs d’interface** : le sélecteur de fichier JSON local affiche désormais un bouton et un
  nom de fichier localisés (FR/EN) au lieu du texte natif du navigateur ; le texte des émissions
  planifiées du guide reste blanc après changement de page ; les deux séparateurs `<hr>` sous la
  carte de connexion NextPVR sont masqués.
- **Version du module** : 2.5.0.

## Sécurité

- Les endpoints EPG (`GET/POST api/epg/config`, `GET api/epg/providers`, `GET api/epg/xmltv`)
  restent protégés par la session, avec contrôle CSRF/origine et application du mode lecture seule.
- La restauration et la suppression de sauvegardes imposent authentification, contrôle CSRF/origine
  et mode lecture seule, ainsi qu’une validation stricte du nom de dossier et du manifeste avec
  refus des liens symboliques et points de reparse.
- La sortie du diagnostic est expurgée : jetons, mots de passe, clés d’API et noms de variables
  d’environnement n’y figurent jamais, et le jeton TMDB n’est jamais renvoyé au navigateur ni
  journalisé.
- Les fichiers de configuration NextPVR (`config.xml`, `npvr.db3`) ne sont jamais modifiés
  directement ; l’inscription de la source EPG passe par l’API de service NextPVR authentifiée par
  la session.

## Validation

- 80 tests automatisés réussis (configuration, catalog, images, bibliothèque, mutations,
  middleware, autorisation TMDB navigateur/ancien mode, intégration à l’interface NextPVR, EPG,
  source d’artworks TVTV.ca, restauration/suppression de sauvegardes, diagnostic, mode lecture
  seule et installateur).
- Image Docker `linux/amd64` construite et vérifiée en production avec NextPVR ; le module v2.5.0
  se charge sans erreur et les styles de surlignage des états du guide ont été validés dans Chrome.

## Documentation

- Fichiers README français et anglais mis à jour pour la 2.5.0.
- `EPG-LOCAL.fr.md` pour la configuration locale de l’EPG TVTV.ca et l’état du guide.
- Notes de mise à jour NextPVR actualisées (`MISE-A-JOUR-NEXTPVR.fr.md`).

## Attribution

This product uses the TMDB API but is not endorsed or certified by TMDB.
