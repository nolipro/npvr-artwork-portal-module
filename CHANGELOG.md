# Changelog / Journal des modifications

## Unreleased

### Local guide and guide artwork improvements

- Preserved and sanitized imported local guide filenames instead of always writing `epg.xml`.
- Derived safe guide filenames for automatic file/HTTPS sources without exposing stored paths or URL tokens.
- Displayed the imported filename in guide status and used it for XMLTV downloads.
- Enabled local guide channel listing, selection and NextPVR channel association like TVTV.ca and Gracenote.
- Detected real image orientation for guide thumbnails: vertical images are offered only as Poster and horizontal images only as Landscape/Fanart.
- Prioritized vertical guide posters in automatic artwork search while keeping every other source listed.
- Normalized TMS movie suffixes such as `_MV01249005` when matching guide artwork.
- Validation: 105 automated .NET tests and 7 JavaScript tests passed.

## Non publié (français)

### Améliorations du guide local et des artworks du guide

- Conservation et assainissement du nom de fichier importé au lieu d’écrire systématiquement `epg.xml`.
- Nom de guide sûr dérivé du fichier ou de l’URL pour les sources automatiques, sans exposer le chemin enregistré ni les jetons d’URL.
- Affichage du fichier importé dans l’état du guide et utilisation de ce nom pour le téléchargement XMLTV.
- Activation de la liste, de la sélection et de l’association des chaînes du guide local comme pour TVTV.ca et Gracenote.
- Détection de l’orientation réelle des vignettes du guide : les images verticales sont proposées uniquement pour Affiche, les horizontales uniquement pour Paysage/Fanart.
- Priorité aux affiches verticales du guide dans la recherche automatique d’artworks, tout en conservant toutes les autres sources.
- Normalisation des suffixes de films TMS comme `_MV01249005` pour la correspondance des artworks du guide.
- Validation : 105 tests automatisés .NET et 7 tests JavaScript réussis.

## 2.5.15

### EPG badges and automatic artwork search

- Added complementary LIVE badges using XMLTV Live categories.
- Added Season/Episode badges to the native NextPVR guide.
- Preserved native LIVE and PREM indicators.
- Added automatic badge refresh during navigation.
- Integrated automatic multi-source artwork search history.
- Preserved bilingual translations and TMS artwork classification.
- Validation: 103 automated .NET tests passed.

## 2.5.15 (français)

### Badges EPG et recherche automatique d'images

- Ajout des badges LIVE complémentaires selon les catégories XMLTV.
- Ajout des badges Saison/Épisode dans le guide NextPVR.
- Conservation des indicateurs natifs LIVE et PREM.
- Actualisation automatique des badges.
- Intégration de l'historique de recherche Artwork multisources.
- Conservation des traductions bilingues et de la classification TMS.
- Validation : 103 tests automatisés .NET réussis.

## 2.5.14

### Updater compatibility fix

- Fixed `update-stack.sh` to resolve the module version through MSBuild.
- Prevented literal `$(ArtworkPortalVersion)` values in Docker image tags.
- Added validation of the resolved three-component version.
- Preserved existing Docker Compose update workflows.
- Kept Artwork Portal 2.5.13 features and settings unchanged.
- Validation: 102 automated .NET tests passed.
- Version verification and updater dry-run passed.

## 2.5.14 (français)

### Correction de compatibilité de l'outil de mise à jour

- Correction de `update-stack.sh` pour résoudre la version avec MSBuild.
- Suppression des valeurs littérales `$(ArtworkPortalVersion)` dans les tags Docker.
- Validation de la version à trois composants.
- Conservation des procédures Docker Compose existantes.
- Fonctionnalités et paramètres 2.5.13 inchangés.
- Validation : 102 tests automatisés .NET réussis.
- Vérificateur de version et simulation de mise à jour réussis.



## 2.5.13

### Safe local EPG source removal

- Added **Remove source** for configured local JSON/XML/XMLTV imports.
- Added bilingual confirmation dialogs in both EPG interfaces.
- Added protected `epg/local/remove` API endpoint.
- Clears local import mode, location and automatic schedule.
- Preserves XMLTV files, channel associations and other EPG source settings.
- Blocks removal during active XMLTV imports.
- Prevents stale configurations from restarting imports.
- Validation: 102 automated .NET tests passed.

## 2.5.13 (français)

### Retrait sécurisé des sources EPG locales

- Ajout du bouton **Retirer la source** pour les imports locaux JSON/XML/XMLTV.
- Ajout de confirmations bilingues dans les deux interfaces EPG.
- Ajout de la route API protégée `epg/local/remove`.
- Effacement du mode, du chemin et de la planification automatique.
- Conservation des fichiers XMLTV, des associations et des autres sources EPG.
- Retrait refusé pendant une importation XMLTV active.
- Protection contre les anciennes configurations.
- Validation : 102 tests automatisés .NET réussis.



## 2.5.12

### Module and dependency version corrections

- Fixed the Docker dependency patch version to 2.5.12.
- Aligned module, assembly and dependency versions.
- Updated CSS and JavaScript cache-busting versions.
- Updated automated test version assertions.
- Preserved existing 2.5.11 features and settings.
- Validation: 99 .NET tests passed, JavaScript tests passed,
  Docker linux/amd64 validated, HTTP 302 confirmed.

## 2.5.12 (français)

### Correction des versions du module et des dépendances

- Correction du patch de dépendances Docker vers 2.5.12.
- Alignement des versions du module et de l'assembly.
- Actualisation des versions des ressources CSS et JavaScript.
- Mise à jour des assertions de version des tests.
- Conservation des fonctionnalités et paramètres 2.5.11.
- Validation : 99 tests .NET réussis, tests JavaScript réussis,
  Docker linux/amd64 validé, réponse HTTP 302 confirmée.




## 2.5.11

### Automatic XMLTV import

- Added automatic XMLTV import from server-accessible files and allowlisted HTTPS URLs.
- Added daily scheduling with IANA timezone support.
- Added Refresh now and import status indicators.
- Preserved manual JSON/XMLTV imports and XMLTV metadata/artwork.
- Kept TVTV.ca, Gracenote and local source settings independent.
- Enforced 2 MiB JSON and 64 MiB XMLTV limits.
- Added bilingual UI labels and localized file-size formatting.
- Validation: 99 .NET tests and 5 JavaScript tests passed.

## 2.5.11 (français)

### Import XMLTV automatique

- Ajout de l'import XMLTV automatique depuis un fichier serveur ou une URL HTTPS autorisée.
- Ajout de la planification quotidienne avec fuseau horaire IANA.
- Ajout du bouton Actualiser maintenant et des indicateurs de suivi.
- Conservation des imports manuels JSON/XMLTV et des métadonnées/artworks.
- Paramètres indépendants pour TVTV.ca, Gracenote et la source locale.
- Limites de 2 Mio pour JSON et 64 Mio pour XMLTV.
- Interface bilingue et affichage localisé des tailles.
- Validation : 99 tests .NET et 5 tests JavaScript réussis.

## 2.5.10

### EPG button, language and artwork search fixes

- **Save** (FR: **Enregistrer**) now only saves settings for TVTV.ca and Gracenote; **Refresh guide** starts the download for both sources. Removed the blocking browser confirmation that prevented refresh in embedded NextPVR pages, added missing Refresh translations to the embedded panel, and avoided launching TVTV downloads from status/save requests.
- The embedded NextPVR EPG panel follows the Artwork Portal language (`npvr_portal_lang` / browser language) when Artwork Portal is French.
- Reclassified TMS guide assets by type and orientation: vertical posters/key art (`p`, `v`, `b_v`) are offered only for Poster; horizontal backgrounds (`b_h`) and episode stills (`e`) only for Fanart/Landscape.
- Downloaded guide artwork is now listed before TVTV.ca website extras so a guide poster is the first/default choice when present; other formats keep their existing behavior.
- Updated module and asset cache versions to 2.5.10.
- Validation: 96 automated .NET tests passed.

## 2.5.10 (français)

### Corrections des boutons EPG, de la langue et de la recherche d’artworks

- **Enregistrer** sauvegarde désormais uniquement les réglages pour TVTV.ca et Gracenote ; **Actualiser le guide** lance le téléchargement pour les deux sources. Suppression de la confirmation navigateur bloquante qui empêchait l’actualisation dans les pages NextPVR intégrées, ajout des traductions Actualiser manquantes dans le panneau intégré et arrêt du lancement TVTV depuis les requêtes d’état/enregistrement.
- Le panneau EPG intégré à NextPVR suit désormais la langue d’Artwork Portal (`npvr_portal_lang` / langue du navigateur) lorsque Artwork Portal est en français.
- Reclassement des assets TMS du guide selon le type et l’orientation : affiches/visuels verticaux (`p`, `v`, `b_v`) proposés uniquement pour Affiche ; arrière-plans horizontaux (`b_h`) et photos d’épisodes (`e`) uniquement pour Fanart/Paysage.
- Les artworks du guide téléchargé passent avant les extras du site TVTV.ca afin que l’affiche du guide soit le premier choix par défaut ; la logique des autres formats est conservée.
- Mise à jour des versions du module et du cache des ressources vers 2.5.10.
- Validation : 96 tests automatisés .NET réussis.

## 2.5.9

### EPG channel tiles, localized progress and TVTV.ca artwork

- Added the **Hide unselected** / **Show unselected** channel picker button (portal dialog and embedded NextPVR panel).
- Redesigned compact three-column channel tiles with guide logos, numeric channel IDs and clearer selected/unselected states, fixing the iPad selection-mode overflow; TVTV grid channel icons are now written to XMLTV and older guides reuse matching Gracenote logos.
- Fixed Gracenote guide coverage: selected durations now start at the current grid slot (no yesterday offset) and fetch an extra 3-hour chunk so 14 days cover 14 real days from now.
- Localized TVTV.ca and Gracenote download phases, details and main errors in French or English according to the portal language.
- Added TVTV.ca website artwork URLs (`/api/v2/gn/pi/assets/...`) to TVTV.ca artwork search alongside downloaded guide artwork, and kept series key art as a secondary guide icon.
- Open NextPVR button now targets `guide.html`.
- Added a bilingual Buy Me a Coffee support prompt to `scripts/update-stack.sh`.
- Added generic FR/EN installation and update guides under `docs/` and linked them from the READMEs and migration guide.
- Updated module and asset cache versions to 2.5.9.
- Validation: 95 automated .NET tests passed.

## 2.5.9 (français)

### Tuiles de chaînes EPG, progression localisée et artworks TVTV.ca

- Ajout du bouton **Masquer les non sélectionnées** / **Afficher les non sélectionnées** dans le sélecteur de chaînes (fenêtre du portail et panneau intégré NextPVR).
- Refonte des tuiles de chaînes compactes sur trois colonnes avec logos du guide, identifiants numériques et distinction sélectionnée/non sélectionnée plus claire, avec correction du débordement des modes de sélection sur iPad ; les icônes de chaînes de la grille TVTV sont désormais écrites dans le XMLTV et les anciens guides réutilisent les logos Gracenote correspondants.
- Correction de la couverture du guide Gracenote : les durées sélectionnées démarrent au créneau courant (sans décalage à la veille) et récupèrent un créneau de 3 h supplémentaire pour que 14 jours couvrent 14 jours réels à partir de maintenant.
- Localisation des phases, détails et principales erreurs de téléchargement TVTV.ca et Gracenote en français ou en anglais selon la langue du portail.
- Ajout des URLs d’artworks du site TVTV.ca (`/api/v2/gn/pi/assets/...`) à la recherche TVTV.ca en plus des artworks du guide téléchargé, et conservation de l’image de série comme icône secondaire du guide.
- Le bouton Ouvrir NextPVR pointe désormais vers `guide.html`.
- Ajout d’une invite de soutien bilingue Buy Me a Coffee dans `scripts/update-stack.sh`.
- Ajout des guides génériques FR/EN d’installation et de mise à jour dans `docs/` avec liens depuis les README et le guide de mise à jour.
- Mise à jour des versions du module et du cache des ressources vers 2.5.9.
- Validation : 95 tests automatisés .NET réussis.

## 2.5.8

### TVTV.ca download time

- Persisted the total TVTV.ca acquisition time, exposed it in the guide status, showed it live while running and appended it to **Last updated** on completion (same behavior as Gracenote).
- Updated module and asset cache versions to 2.5.8.
- Validation: 92 automated .NET tests passed.

## 2.5.8 (français)

### Temps de téléchargement TVTV.ca

- Persistance de la durée totale d'acquisition TVTV.ca, exposition dans l'état du guide, affichage en direct pendant le téléchargement et ajout à **Dernière mise à jour** à la fin (même comportement que Gracenote).
- Mise à jour des versions du module et du cache des ressources vers 2.5.8.
- Validation : 92 tests automatisés .NET réussis.

## 2.5.7

### Guide artwork search fixes

- Accepted TMS vertical-poster assets (`p<id>_v_...`) in guide artwork suggestions so French posters such as *Destin de femmes* are found.
- Listed guide sources (Gracenote, TVTV.ca, TV Grid) first in automatic artwork search so localized guide posters such as *Louis Cyr* appear before external English posters.
- Updated `detail.js` and asset cache versions to 2.5.7.
- Validation: 92 automated .NET tests passed.

## 2.5.7 (français)

### Corrections de la recherche d'affiches du guide

- Acceptation des variantes d'affiche verticale TMS (`p<id>_v_...`) dans les suggestions du guide, afin de trouver les affiches françaises comme *Destin de femmes*.
- Affichage des sources du guide (Gracenote, TVTV.ca, Grille TV) en premier dans la recherche automatique pour que les affiches localisées comme *Louis Cyr* passent avant les affiches anglaises externes.
- Mise à jour de `detail.js` et des versions de cache des ressources vers 2.5.7.
- Validation : 92 tests automatisés .NET réussis.

## 2.5.6

### TVTV.ca refresh button and one-click deployment tooling

- Added a manual **Refresh guide** action for TVTV.ca and exposed the same three-button footer as Gracenote: **Save and download**, **Refresh guide**, **Download XMLTV** (both embedded panel and portal dialog).
- Added `scripts/update-stack.sh` with `check`, `update-portal`, `update-nextpvr`, `update-all` and `install` commands, automatic Docker Compose stack detection, `/config` and Compose backups, configuration-preserving redeploy checks and environment-aware installation suggestions.
- Updated `NextPVR.ArtworkPortal` version to 2.5.6 and refreshed embedded asset cache versions.
- Validation: 92 automated .NET tests passed.

## 2.5.6 (français)

### Bouton Actualiser TVTV.ca et outil de déploiement en un clic

- Ajout de l'action manuelle **Actualiser le guide** pour TVTV.ca et du même pied de page à trois boutons que Gracenote : **Enregistrer et télécharger**, **Actualiser le guide**, **Télécharger XMLTV** (panneau intégré et fenêtre du portail).
- Ajout de `scripts/update-stack.sh` avec les commandes `check`, `update-portal`, `update-nextpvr`, `update-all` et `install`, détection automatique de la pile Docker Compose, sauvegardes de `/config` et du fichier Compose, vérifications après redéploiement sans perte de configuration et suggestions d'installation adaptées à l'environnement.
- Mise à jour de la version `NextPVR.ArtworkPortal` vers 2.5.6 et des versions de cache des ressources intégrées.
- Validation : 92 tests automatisés .NET réussis.

## 2.5.5

### Gracenote EPG and guide interface improvements

- Listed every channel of the selected lineup in the Gracenote picker and checked only channels active in NextPVR in active mode, in both the embedded panel and the portal dialog.
- Split the Gracenote duration into total guide days (7/10/14) and enriched-details days (1/7/14, capped to the total), persisted as `detailDays` and passed to the pipeline as `DETAILS_HOURS` (up to 336 hours).
- Avoided repeated programme-detail processing and network requests within a run; reused cached series details from another episode before downloading and kept details cached across runs by default (`DETAILS_MAX_AGE_DAYS=0`).
- Added live progress metadata (downloaded bytes, HTTP requests, elapsed time, guide and detail durations) to Gracenote status and displayed MB + total duration in both progress windows.
- Persisted the total Gracenote download time and displayed it alongside the guide duration in the Guide status card.
- Hid the native Schedules Direct section by default on NextPVR's Guide page with a toggle to show it again; saved credentials remain untouched.
- Harmonized the embedded EPG panel with NextPVR's original theme when that theme is selected or forced.
- Removed the completed-recording green tint so finished listings return to their normal/genre colour.
- Kept TVTV.ca acquisition and progress behaviour unchanged.
- Removed the duplicated automatic EPG update screenshot from the README and updated release documentation.
- Included `NextPVR.ArtworkPortal.deps.json` in the release ZIP alongside the documentation and as a separate asset.
- Updated module and installer versions to 2.5.5.

### Validation

- .NET 10 Release build successful.
- 92 automated .NET tests passed.
- EPG script syntax and Retry-After tests passed.
- Production environment left untouched during preparation.

## 2.5.5 (français)

### Améliorations EPG Gracenote et interface du guide

- Le sélecteur Gracenote liste toutes les chaînes du lineup et ne coche, en mode actif, que les chaînes actives dans NextPVR, dans le panneau intégré comme dans la fenêtre du portail.
- Durée Gracenote fractionnée en durée totale du guide (7/10/14 jours) et durée des détails enrichis (1/7/14 jours, plafonnée au total), persistée dans `detailDays` et transmise au pipeline via `DETAILS_HOURS` (jusqu'à 336 heures).
- Traitement des détails d'un même programme et requêtes réseau redondantes évités pendant une acquisition ; réutilisation des détails de série en cache pour un autre épisode avant tout téléchargement et conservation du cache de détails entre les exécutions par défaut (`DETAILS_MAX_AGE_DAYS=0`).
- Métadonnées de progression live (octets téléchargés, requêtes HTTP, temps écoulé, durées du guide et des détails) ajoutées à l'état Gracenote et affichage des Mo + de la durée totale dans les deux fenêtres de progression.
- Temps total de téléchargement Gracenote persisté et affiché avec la durée du guide dans la carte État du guide.
- Section native Schedules Direct masquée par défaut sur la page Guide de NextPVR avec une case pour la réafficher ; les identifiants enregistrés restent intacts.
- Harmonisation du panneau EPG intégré avec le thème original de NextPVR lorsqu'il est sélectionné ou forcé.
- Suppression de la teinte verte des enregistrements terminés afin que les émissions reprennent leur couleur normale/genre.
- Comportement d'acquisition et de progression TVTV.ca inchangé.
- Suppression de la capture dupliquée des réglages EPG automatiques dans le README et mise à jour de la documentation de version.
- Inclusion du manifeste `NextPVR.ArtworkPortal.deps.json` dans le ZIP de version avec la documentation et comme asset séparé.
- Mise à jour des versions du module et de l'installateur vers 2.5.5.

### Validation

- Compilation Release .NET 10 réussie.
- 92 tests automatisés .NET réussis.
- Tests de syntaxe des scripts EPG et Retry-After réussis.
- Environnement de production laissé intact pendant la préparation.

## 2.5.4

### Gracenote progress bar in the embedded EPG panel

- Added the indeterminate progress bar used by the portal dialog to the EPG panel embedded in NextPVR for Gracenote acquisitions.
- Preserved the determinate progress bar and step counts for TVTV.ca.
- Bumped embedded panel asset versions and refreshed the bundled stylesheet version.
- Updated module and installer versions to 2.5.4.

### Validation

- .NET 10 Release build successful.
- 90 automated tests passed.
- Embedded and portal EPG progress behavior covered by middleware and UI integration tests.

## 2.5.4 (français)

### Barre de progression Gracenote dans le panneau EPG intégré

- Ajout de la barre de progression indéterminée utilisée par la fenêtre du portail dans le panneau EPG intégré à NextPVR pour les acquisitions Gracenote.
- Conservation de la barre de progression chiffrée et des étapes pour TVTV.ca.
- Mise à jour des versions des ressources du panneau intégré et de la feuille de style regroupée.
- Mise à jour des versions du module et de l'installateur vers 2.5.4.

### Validation

- Compilation Release .NET 10 réussie.
- 90 tests automatisés réussis.
- Comportement de progression des panneaux EPG intégré et du portail couvert par les tests d'intégration middleware et UI.

## 2.5.3

### Automatic multi-source artwork search

- Added an Automatic (all sources) mode to online artwork search.
- Aggregated NextPVR metadata plugins (TheTVDB, TVmaze), TMDB, TVmaze and TV guide thumbnails (Gracenote, TVTV.ca, TV Grid).
- Grouped results by source and filtered them by artwork type (poster, fanart, landscape, banner).
- Excluded guide episode stills from poster suggestions; episode and background assets are reserved for fanart/landscape and only guide poster assets can fill a poster slot.
- Upgraded TheTVDB `_t` thumbnails and TVmaze medium portraits to full-size originals.
- Added an authenticated NextPVR artwork options endpoint and an allow-listed preview proxy.
- Localized automatic search labels in English and French.
- Updated module and installer versions to 2.5.3.

### Validation

- .NET 10 Release build successful.
- 90 automated tests passed.
- Automatic search, guide filtering and previews validated in an isolated Docker environment.
- Production environment left untouched during preparation.

## 2.5.3 (français)

### Recherche automatique multi-sources d'artworks

- Ajout d'un mode Automatique (toutes sources) dans la recherche d'artworks en ligne.
- Agrégation des plugins de métadonnées NextPVR (TheTVDB, TVmaze), de TMDB, de TVmaze et des vignettes des guides TV (Gracenote, TVTV.ca, Grille TV).
- Regroupement des résultats par source et filtrage par type d'artwork (poster, fanart, landscape, banner).
- Exclusion des vignettes d'épisodes des suggestions de posters ; les images d'épisodes et de fond sont réservées aux fanarts/landscapes et seules les images poster du guide peuvent remplir un emplacement poster.
- Passage des miniatures TheTVDB `_t` et des portraits moyens TVmaze aux images originales.
- Ajout d'un endpoint authentifié pour les options d'artwork NextPVR et d'un proxy d'aperçu limité à une liste blanche d'hôtes.
- Traduction des libellés de recherche automatique en français et en anglais.
- Mise à jour des versions du module et de l'installateur vers 2.5.3.

### Validation

- Compilation Release .NET 10 réussie.
- 90 tests automatisés réussis.
- Recherche automatique, filtrage des guides et aperçus validés dans un environnement Docker isolé.
- Environnement de production laissé intact pendant la préparation.

## 2.5.2

### Gracenote EPG improvements

- Improved filtering of Gracenote channels to use configured selections.
- Added a 64-channel catalog with natural numeric channel sorting.
- Improved manual channel selection and persistence.
- Preserved separate Gracenote and TVTV.ca channel settings.
- Strengthened XMLTV validation before guide publication.
- Improved Gracenote acquisition and processing.
- Localized empty-channel-selection errors in French and English.
- Updated module and installer versions to 2.5.2.

### Validation

- .NET 10 Release build successful.
- 87 automated tests passed.
- English and French validation messages verified in an isolated Docker environment.
- Existing channel selections preserved after rejected empty selections.

## 2.5.2 (français)

### Améliorations du guide Gracenote

- Amélioration du filtrage Gracenote selon les chaînes configurées.
- Ajout d'un catalogue de 64 chaînes avec tri numérique naturel.
- Amélioration de la sélection manuelle et de sa persistance.
- Conservation des réglages indépendants de Gracenote et TVTV.ca.
- Renforcement de la validation XMLTV avant publication.
- Amélioration de l'acquisition et du traitement Gracenote.
- Traduction des erreurs de sélection vide en français et en anglais.
- Mise à jour du module et de l'installateur vers 2.5.2.

### Validation

- Compilation Release .NET 10 réussie.
- 87 tests automatisés réussis.
- Messages français et anglais validés dans Docker isolé.
- Sélections existantes conservées après refus d'une sélection vide.

## 2.5.1

### Gracenote runtime and cache hardening

- Improved Gracenote runtime paths and separation of bundled scripts from writable data.
- Added configurable request pacing and HTTP 429 Retry-After handling.
- Improved Gracenote acquisition progress reporting.
- Added safe GZIP cache validation using CRC32 and ISIZE.
- Added deterministic series cache reconstruction using seriesId.
- Preserved invalid cache files during non-destructive index reconstruction.
- Strengthened XMLTV validation before publication.
- Updated module and installer version to 2.5.1.

### Validation

- .NET 10 build successful.
- 84 automated module tests passed.
- 7 Retry-After tests passed.
- XMLTV acceptance and rejection scenarios validated.
- 5 GZIP integrity tests passed.
- Series cache reconstruction and deterministic selection validated.

## 2.5.1 (français)

### Fiabilité Gracenote et intégrité du cache

- Amélioration des chemins d'exécution Gracenote et séparation des scripts et données.
- Ajout d'un délai configurable et gestion HTTP 429 Retry-After.
- Amélioration de l'affichage de progression de l'acquisition.
- Validation sécurisée des caches GZIP par CRC32 et ISIZE.
- Reconstruction déterministe du cache par seriesId.
- Conservation des fichiers invalides lors de la reconstruction non destructive.
- Renforcement de la validation XMLTV avant publication.
- Mise à jour du module et de l'installateur vers 2.5.1.

### Validation

- Compilation .NET 10 réussie.
- 84 tests automatisés réussis.
- 7 tests Retry-After réussis.
- Scénarios XMLTV d'acceptation et de refus validés.
- 5 tests d'intégrité GZIP réussis.
- Reconstruction et sélection déterministe du cache validées.


## 2.5.0

- **Automatic TVTV.ca guide**: the **Guide TV (EPG)** dialog is rebuilt around a single
  **TVTV.ca (automatic)** source: postal code + reception type, with the OTA lineup derived
  automatically from the postal code and cable/satellite/IPTV providers looked up from TVTV.
  Saving triggers a background acquisition of ~14 days (6-hour grid chunks, 4 in parallel, 3
  attempts per chunk) written atomically to `artwork-portal/tvtv.xml`, with live progress,
  coverage/channel/programme stats and a download link. `tvtv.ca.{sourceId}` channel ids are
  preserved for existing associations; guides older than 12 hours are refreshed on demand.
  `GET/POST api/epg/config`, `GET api/epg/providers` and `GET api/epg/xmltv` remain
  session-protected (see `EPG-LOCAL.fr.md`). The local JSON import is kept as a secondary source
  (`local`, `epg.xml`), and the former TVTV test panels, scripts and routes are removed. The
  **Guide TV (EPG)** entry is now a button injected under **Schedules Direct** on NextPVR's Guide
  settings page (`/epg.html`, from `settings.html?tab=guide`) that opens the portal with the EPG
  dialog already open (`artwork-portal/index.html?open=epg`). The portal header button and the
  portal-side XMLTV/NextPVR channel-mapping UI, API, storage and tests are removed; channels are
  associated in NextPVR (**Settings → Channels**). The EPG configuration is now embedded directly
  in `/epg.html` under **Schedules Direct** as a two-column panel (form on the left with
  **Enable**, **TV guide (EPG)**, source, postal code, reception, provider/lineup, **Save and
  download** and **Download XMLTV**; **Automatic EPG Update** time and the **Guide status** card on
  the right), served by the new asset `artwork-portal/epg-nextpvr.js`. The optional daily time is
  interpreted in the browser's local timezone (IANA id stored in `epg-settings.json`); the hosted
  `TvtvAutoUpdateService` checks every 15 s and runs at most one automatic download per day, even
  with no page open, catching up later the same day after downtime. A manual refresh after the
  chosen time counts as that day's update (one before it still lets the scheduled download run).
  `autoUpdateTime` / `autoUpdateTimeZone` are exposed by `GET/POST api/epg/config`.
  Once `artwork-portal/tvtv.xml` exists, the embedded panel and the portal EPG dialog automatically
  register it as an XMLTV source in NextPVR's **EPG Sources** through the session-authenticated
  NextPVR service API (`setting.epg.sources` / `setting.xmltv.addlineup`, path exposed as
  `tvtvXmltvPath`), refresh the visible list, and show manual instructions if automatic registration
  fails; `config.xml` and `npvr.db3` are never edited directly.
- **Channels grid colours**: Settings → Channels rows now reuse the Settings → Devices list
  palette: rounded navy cards (`--ap-panel`), amber channel names (`--ap-accent-2`), muted details
  (`--ap-muted`), green EPG source (`--ap-ok`) and `--ap-panel-2` on hover/selection instead of the
  grey stripes or coloured overlays.
- **Guide recording highlights**: scheduled, recording, ready, failed and conflict listings keep
  their full background colour in the Artwork theme, including listings without a genre colour
  class (previously only the title text changed colour).
- **TV Guide artwork source**: **Search Online** now offers a third source next to TVmaze and
  TMDB. It reads `EPG_EVENT.title`, `md5` (validated `https://zpmc.tmsimg.com/assets/…` URLs) and
  `start_time` from `npvr.db3` in read-only mode, groups results by show/image (frequency, then
  recency, then URL), proxies bounded JPEG/PNG/WebP previews through `GET /api/grid/preview`, and
  reports `grid.unavailable` without blocking other sources when the database is missing or
  unreadable.
- **TVTV.ca artwork source**: **Search Online** adds a fourth source, **TVTV.ca**, which uses the
  configured TVTV.ca guide (`artwork-portal/tvtv.xml`) to target 6-hour grid windows, fetches TMS
  thumbnails from `tvlistings.gracenote.com/api/grid`, groups them like TV Guide, proxies previews
  through `GET /api/tvtv/preview` and reports `tvtv.unavailable` when unconfigured or unreachable.
  Generated TVTV.ca XMLTV programmes now include `<icon>` thumbnails. UI fixes: localized
  FR/EN local JSON file picker, white scheduled guide text after page changes, and hidden login
  `<hr>` separators.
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

- **Guide TVTV.ca automatique** : la fenêtre **Guide TV (EPG)** est reconstruite autour d’une
  source unique **TVTV.ca (automatique)** : code postal + type de réception, lineup OTA déduit
  automatiquement du code postal et fournisseurs câble/satellite/IPTV recherchés auprès de TVTV.
  L’enregistrement lance une acquisition en arrière-plan d’environ 14 jours (tranches de 6 h,
  4 en parallèle, 3 tentatives par tranche) écrite atomiquement dans `artwork-portal/tvtv.xml`,
  avec progression en direct, statistiques de couverture/chaînes/émissions et lien de
  téléchargement. Les identifiants `tvtv.ca.{sourceId}` sont conservés pour les associations
  existantes ; un guide de plus de 12 h est rafraîchi à la demande.
  `GET/POST api/epg/config`, `GET api/epg/providers` et `GET api/epg/xmltv` restent protégés par
  la session NextPVR (voir `EPG-LOCAL.fr.md`). L’import JSON local est conservé comme source
  secondaire (`local`, `epg.xml`) et les anciens panneaux, scripts et routes de test TVTV sont
  supprimés. L’entrée **Guide TV (EPG)** est désormais un bouton injecté sous **Schedules Direct**
  dans la page Guide de NextPVR (`/epg.html`, via `settings.html?tab=guide`) qui ouvre le portail
  avec la fenêtre EPG déjà ouverte (`artwork-portal/index.html?open=epg`). Le bouton de l’en-tête
  du portail ainsi que l’interface, l’API, le stockage et les tests d’association XMLTV/NextPVR
  sont supprimés ; les associations se font dans NextPVR (**Settings → Channels**). La
  configuration EPG est désormais intégrée directement dans `/epg.html` sous **Schedules Direct**
  en deux colonnes (à gauche le formulaire **Activer**, **Guide TV (EPG)**, source, code postal,
  réception, fournisseur/lineup, **Enregistrer et télécharger** et **Télécharger XMLTV** ; à droite
  l’heure de **Mise à jour automatique du guide** et la carte **État du guide**), servie par la
  nouvelle ressource `artwork-portal/epg-nextpvr.js`. L’heure quotidienne facultative est
  interprétée dans le fuseau local du navigateur (identifiant IANA enregistré dans
  `epg-settings.json`) ; le service hébergé `TvtvAutoUpdateService` vérifie toutes les 15 s et
  lance au plus un téléchargement automatique par jour, même sans page ouverte, avec rattrapage le
  jour même après un arrêt. Un rafraîchissement manuel après l’heure choisie compte comme mise à
  jour du jour (un rafraîchissement antérieur n’empêche pas le téléchargement planifié).
  `autoUpdateTime` / `autoUpdateTimeZone` sont exposés par `GET/POST api/epg/config`.
  Dès que `artwork-portal/tvtv.xml` existe, le panneau intégré et la fenêtre EPG du portail
  inscrivent automatiquement le fichier comme source XMLTV dans **EPG Sources** de NextPVR via
  l’API du service NextPVR authentifiée par la session (`setting.epg.sources` /
  `setting.xmltv.addlineup`, chemin exposé par `tvtvXmltvPath`), rafraîchissent la liste visible
  et affichent la procédure manuelle si l’inscription automatique échoue ; `config.xml` et
  `npvr.db3` ne sont jamais modifiés directement.
- **Couleurs de la grille Channels** : dans Settings → Channels, les lignes reprennent la palette
  de la liste Settings → Devices : cartes bleu nuit arrondies (`--ap-panel`), noms de chaînes ambre
  (`--ap-accent-2`), détails discrets (`--ap-muted`), source EPG verte (`--ap-ok`) et
  `--ap-panel-2` au survol et à la sélection, au lieu des bandes grises ou des surbrillances
  colorées.
- **Surlignage des enregistrements du guide** : les émissions planifiées, en cours d’enregistrement,
  prêtes, en échec ou en conflit conservent leur fond coloré complet dans le thème Artwork, y
  compris sans classe de couleur de genre (auparavant seul le titre changeait de couleur).
- **Source TVTV.ca pour les artworks** : **Rechercher en ligne** ajoute une quatrième source,
  **TVTV.ca**, qui s’appuie sur le guide TVTV.ca configuré (`artwork-portal/tvtv.xml`) pour cibler
  les fenêtres de grille de 6 h, récupère les vignettes TMS depuis
  `tvlistings.gracenote.com/api/grid`, les regroupe comme la Grille TV, sert les aperçus via
  `GET /api/tvtv/preview` et signale `tvtv.unavailable` si la source est absente ou injoignable.
  Le XMLTV TVTV.ca généré inclut désormais les vignettes `<icon>`. Correctifs d’interface :
  sélecteur de fichier JSON local localisé FR/EN, texte blanc des émissions planifiées du guide
  après changement de page et séparateurs `<hr>` de la connexion masqués.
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
