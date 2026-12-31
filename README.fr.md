# NextPVR Artwork Portal — module NextPVR

Module intégré à **NextPVR v7.2** (catalog.xml 1.2) qui propose un portail web pour gérer les artworks et automatiser certaines fonctions du guide TV (EPG). Il permet de parcourir la bibliothèque, d'ajouter ou remplacer affiches, fanarts, paysages et bannières, de réparer les fichiers `catalog.xml` et de vider le cache des miniatures. Les fonctions EPG permettent également de configurer l'acquisition automatique des données du guide TV. Le tout est accessible depuis un navigateur, sans SSH, service supplémentaire, port distinct ni mot de passe additionnel.

[English README](README.md)

> L’interface web est disponible en **français et en anglais**. Version du module : **2.5.11**.

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support%20the%20project-ffdd00?style=flat-square&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/nolipro)

### Nouveautés de la 2.5.11

- **Import XMLTV automatique** : fichier accessible au serveur ou URL HTTPS autorisée.
- **Planification quotidienne** : heure configurable et fuseau horaire IANA.
- **Actualiser maintenant** : lancement manuel de l'import automatique configuré.
- **Suivi des imports** : dernière tentative, dernier succès, prochaine exécution et état.
- **Import manuel conservé** : compatibilité JSON et XMLTV.
- **Métadonnées préservées** : conservation des informations et artworks XMLTV.
- **Sources indépendantes** : TVTV.ca, Gracenote et source locale conservent leurs paramètres.
- **Sécurité** : limites de 2 Mio pour JSON et 64 Mio pour XMLTV.
- **Interface bilingue** : traductions FR/EN et affichage des tailles.
- **Validation** : 99 tests .NET et 5 tests JavaScript réussis.

Voir `RELEASE-NOTES-2.5.11.fr.md` pour les détails.

### Nouveautés de la 2.5.10

- **Boutons EPG corrigés** : **Enregistrer** sauvegarde désormais uniquement les réglages pour TVTV.ca et Gracenote ; **Actualiser le guide** lance le téléchargement et fonctionne dans la fenêtre du portail comme dans le panneau intégré NextPVR (sans confirmation navigateur bloquante).
- **Langue du portail dans le panneau EPG intégré** : le panneau Guide de NextPVR suit désormais le choix FR/EN d’Artwork Portal et la langue du navigateur au lieu de la langue propre à NextPVR.
- **Filtrage de la recherche d’artworks** : les affiches/visuels verticaux TMS (`p`, `v`, `b_v`) ne sont proposés que pour **Affiche** ; les arrière-plans horizontaux (`b_h`) et photos d’épisodes (`e`) ne sont proposés que pour **Fanart** et **Paysage**.
- **Priorité à l’affiche du guide** : les artworks du guide téléchargé passent avant les extras du site TVTV.ca, afin que l’affiche présente dans le guide soit le premier choix par défaut ; la logique des autres formats est conservée.
- **Validation** : 96 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.10.fr.md` pour les détails.

### Nouveautés de la 2.5.9

- **Sélecteur de chaînes EPG** : ajout du bouton **Masquer les non sélectionnées** / **Afficher les non sélectionnées** à droite de **Tout désélectionner** ; les chaînes cochées restent visibles et conservées, les non sélectionnées peuvent être masquées puis réaffichées.
- **Tuiles de chaînes** : cartes compactes sur trois colonnes avec cases à cocher, pastille de numéro de chaîne, logo de la chaîne issu du guide et identifiant numérique du guide sous le nom (par exemple `72750` pour CHLTDT), en conservant la distinction de couleur sélectionnée/non sélectionnée sans effet de zoom et en corrigeant le débordement des modes de sélection sur iPad.
- **Couverture du guide Gracenote** : lorsque 14 jours (ou toute autre durée) est sélectionné, le guide Gracenote démarre désormais au créneau courant au lieu de la veille et récupère un créneau supplémentaire de 3 h, afin de couvrir la durée réelle demandée à partir de maintenant.
- **Messages de progression localisés** : les phases et détails de téléchargement TVTV.ca et Gracenote suivent désormais la langue d’Artwork Portal (français en FR, anglais sinon).
- **Artworks du site TVTV.ca** : la recherche TVTV.ca inclut maintenant les URLs d’affiches/arrière-plans plus récentes du site (`https://www.tvtv.ca/api/v2/gn/pi/assets/...`) en plus des artworks du guide téléchargé, et l’image de série est conservée comme icône supplémentaire du guide.
- **Bouton Ouvrir NextPVR** : le bouton **Ouvrir NextPVR** du portail ouvre désormais la page `guide.html` de NextPVR au lieu de `index.html`.
- **Invite de soutien du script de mise à jour** : `scripts/update-stack.sh` affiche un message bilingue de soutien avec lien cliquable vers `https://buymeacoffee.com/nolipro` (et une boîte de dialogue macOS facultative).
- **Documentation** : ajout des guides génériques FR/EN d’installation et de mise à jour dans `docs/` et liens depuis les deux README et `MISE-A-JOUR-NEXTPVR.fr.md`.
- **Validation** : 95 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.9.fr.md` pour les détails.

### Nouveautés de la 2.5.8

- **Temps de téléchargement TVTV.ca** : l’acquisition TVTV.ca conserve désormais sa durée totale, l’affiche en direct pendant le téléchargement et l’ajoute à **Dernière mise à jour** à la fin, comme Gracenote.
- **Validation** : 92 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.8.fr.md` pour les détails.

### Nouveautés de la 2.5.7

- **Affiches du guide** : les variantes verticales TMS (`p<id>_v_...`) sont désormais acceptées comme affiches, corrigeant l’absence de résultat pour *Destin de femmes*.
- **Ordre de la recherche automatique** : les sources du guide (Gracenote, TVTV.ca, Grille TV) passent avant les fournisseurs externes afin que les affiches localisées du guide (comme *Louis Cyr*) apparaissent en premier.
- **Validation** : 92 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.7.fr.md` pour les détails.

### Nouveautés de la 2.5.6

- **Mode 3 boutons TVTV.ca** : l’écran EPG TVTV.ca affiche **Enregistrer**, **Actualiser le guide** et **Télécharger XMLTV** ; l’action manuelle Actualiser fonctionne pour TVTV.ca comme pour Gracenote.
- **Mise à jour en un clic** : `scripts/update-stack.sh` met à jour le commit du module et/ou l’image de base NextPVR en conservant `/config`, volumes, secrets et réglages, avec sauvegardes automatiques et suggestions de réglages selon l’environnement.
- **Validation** : 92 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.6.fr.md` pour les détails.

### Nouveautés de la 2.5.5

- **Sélecteur de chaînes Gracenote** : affiche toutes les chaînes du lineup et coche celles actives dans NextPVR en mode actif, dans le panneau intégré comme dans la fenêtre du portail.
- **Durée du guide fractionnée** : durée totale du guide Gracenote (7, 10 ou 14 jours) et durée des détails enrichis (1, 7 ou 14 jours, plafonnée au total) réglées séparément.
- **Acquisition Gracenote plus rapide** : les détails d’un même programme ne sont traités qu’une fois, les détails de série déjà en cache pour un autre épisode sont réutilisés avant tout nouveau téléchargement et le cache de détails n’est plus purgé par âge par défaut (`DETAILS_MAX_AGE_DAYS=0`), tout en conservant la gestion HTTP 429/Retry-After.
- **Progression du téléchargement** : la fenêtre de progression affiche désormais les Mo téléchargés, la durée totale du guide et des détails ainsi que le temps écoulé en plus de la phase ; l’*État du guide* affiche aussi la durée du guide et le temps total de téléchargement.
- **Schedules Direct désactivé par défaut** : la section native Schedules Direct est masquée par défaut sur la page Guide de NextPVR et peut être réaffichée depuis le panneau EPG ; les identifiants enregistrés sont conservés.
- **Harmonisation avec le thème d’origine** : lorsque le thème original de NextPVR est sélectionné (ou forcé), le panneau EPG intégré adopte la palette neutre sombre/grise de NextPVR, avec accents bleus et champs blancs.
- **Couleurs du guide corrigées** : les émissions dont l’enregistrement est terminé reprennent leur couleur normale/genre au lieu de rester vertes.
- **Documentation** : suppression de l’image dupliquée des réglages de mise à jour automatique EPG de NextPVR dans le README.
- **Validation** : 92 tests automatisés .NET réussis, ainsi que les tests de syntaxe EPG et Retry-After.

Voir `RELEASE-NOTES-2.5.5.fr.md` pour les détails.

### Nouveautés de la 2.5.4

- **Progression Gracenote** : le panneau EPG intégré à NextPVR affiche désormais la même barre de progression indéterminée que la fenêtre du portail pendant un téléchargement de guide Gracenote.
- **TVTV.ca inchangé** : la progression chiffrée reste inchangée pour les acquisitions TVTV.ca.
- **Validation** : 90 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.4.fr.md` pour les détails.

### Nouveautés de la 2.5.3

- **Recherche automatique** : nouveau mode Automatique (toutes sources) agrégeant les plugins NextPVR, TMDB, TVmaze et les guides TV.
- **Types d'artworks** : résultats regroupés par source et filtrés pour posters, fanarts, landscapes et bannières.
- **Fini les photos de casting en poster** : les vignettes d'épisodes des guides TVTV.ca, Gracenote et Grille TV sont exclues des suggestions de posters.
- **Images en pleine taille** : les miniatures TheTVDB et les portraits moyens TVmaze passent aux originaux.
- **Aperçus isolés** : endpoint authentifié pour les options d'artwork NextPVR et proxy d'aperçu limité à une liste blanche.
- **Validation** : 90 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.3.fr.md` pour les détails.

### Nouveautés de la 2.5.2

- **Chaînes Gracenote** : filtrage amélioré selon les sélections configurées.
- **Catalogue** : 64 chaînes avec tri numérique naturel.
- **Sélection manuelle** : meilleure persistance des chaînes choisies.
- **Guides indépendants** : réglages distincts pour Gracenote et TVTV.ca.
- **Sécurité XMLTV** : validation renforcée avant publication.
- **Erreurs bilingues** : messages français et anglais pour la sélection.
- **Validation** : 87 tests automatisés .NET réussis.

Voir `RELEASE-NOTES-2.5.2.fr.md` pour les détails.

### Nouveautés de la 2.5.1

- **Fiabilité Gracenote** : amélioration des chemins d'exécution et
  séparation des scripts et des données persistantes.
- **Protection HTTP 429** : délai configurable et gestion de Retry-After.
- **Intégrité du cache** : vérification GZIP CRC32/ISIZE et reconstruction
  déterministe des détails par `seriesId`.
- **Validation XMLTV** : contrôles renforcés avant publication afin
  de réduire le risque de remplacer un guide complet par un guide incomplet.
- **Interface EPG** : amélioration de l'affichage de progression.
- **Validation** : 84 tests .NET réussis, ainsi que les tests ciblés
  Retry-After, XMLTV et GZIP.

Voir `RELEASE-NOTES-2.5.1.fr.md` pour les détails.

### Nouveautés de la 2.5.0

- **Guide TVTV.ca automatique** : **Settings → Guide** (`/epg.html`) intègre désormais un panneau
  en deux colonnes sous **Schedules Direct** (code postal, réception, fournisseur/lineup,
  **Enregistrer**, **Actualiser le guide**, **Télécharger XMLTV** et carte d’état). Une heure quotidienne
  facultative télécharge TVTV.ca automatiquement à l’heure locale choisie, même sans page
  ouverte. Le fichier `artwork-portal/tvtv.xml` est automatiquement inscrit comme source XMLTV
  dans **Settings → Guide → EPG Sources** via l’API NextPVR, avec procédure manuelle de repli
  documentée ; voir `EPG-LOCAL.fr.md`.
- **Grille Channels lisible** : dans **Settings → Channels**, les lignes du tableau des chaînes
  reprennent la palette de la liste **Settings → Devices** — cartes bleu nuit arrondies
  (`--ap-panel`) sur le fond de page, noms de chaînes ambre (`--ap-accent-2`), détails discrets
  (`--ap-muted`), source EPG verte (`--ap-ok`) et panneau plus clair (`--ap-panel-2`) au survol et
  à la sélection — au lieu des bandes grises ou des surbrillances colorées qui juraient avec la
  palette du portail.
- **Source « Grille TV » pour les artworks** : en plus de TVmaze et TMDB, **Rechercher en ligne**
  propose les images déjà référencées par le guide TV de NextPVR. Le module lit en lecture seule
  `EPG_EVENT.title`, `md5` (URL `https://zpmc.tmsimg.com/assets/…`) et `start_time` dans
  `npvr.db3`, regroupe les résultats par œuvre et par image (tri par fréquence, puis récence),
  et affiche les aperçus via un proxy interne (`api/grid/preview`) limité à l’hôte d’images TMS et
  à 5 Mo. Si la base est absente ou illisible, la source reste visible mais indique
  « Grille TV indisponible » sans bloquer les autres sources.
- **Source « TVTV.ca » pour les artworks** : **Rechercher en ligne** propose aussi une source
  dédiée **TVTV.ca**. Le module repère dans `artwork-portal/tvtv.xml` les fenêtres de 6 h qui
  contiennent le titre recherché, interroge la grille TVTV.ca correspondante, extrait les
  vignettes TMS (`https://zpmc.tmsimg.com/assets/…`) et sert les aperçus via
  `api/tvtv/preview`. Le XMLTV généré inclut désormais un élément `<icon>` lorsqu’une vignette est
  disponible.
- **Sauvegardes : restauration, annulation (undo) et suppression définitive** : la nouvelle
  fenêtre **Sauvegardes** liste les dossiers de `artwork-portal-backups/` et permet de restaurer une
  sauvegarde en un clic. Avant toute restauration, une sauvegarde `pre-restore` de l’état courant
  est créée (avec la liste `addedFiles` des fichiers recréés), ce qui permet d’annuler la
  restauration en restaurant cette sauvegarde. Les fichiers ajoutés par l’opération d’origine sont
  supprimés, les copies sont atomiques et les noms/manifestes sont validés strictement. Chaque
  sauvegarde dispose aussi d’un bouton **Supprimer** avec confirmation explicite :
  `POST /api/backups/delete` efface uniquement ce dossier de sauvegarde (validation stricte du
  nom/manifeste, liens symboliques refusés) sans toucher aux artworks ni au catalog courants.
- **Diagnostic** : le bouton **Diagnostic** (ou `GET /api/diagnostics`) produit un rapport JSON
  expurgé (version, runtime, configuration, chemins, statistiques, état TMDB en booléens, grille TV,
  sauvegardes) copiable en un clic pour le support. Aucun jeton, mot de passe ou secret n’y figure.
- **Mode lecture seule** : `PORTAL_READ_ONLY=1` (ou `true`, `yes`, `on`) désactive toutes les
  écritures API (`403`, message localisé `http.readOnly`) tout en laissant la consultation
  disponible ; l’interface affiche un badge et un bandeau « Lecture seule » et désactive les
  actions de modification. `readOnly` est exposé par `api/me` et `api/status`.
- **Version du module** : 2.5.0.

### Nouveautés de la 2.4.1

- **Smart Artwork Search** : dans la fiche d’une œuvre, **Rechercher en ligne** interroge TVmaze
  (sans clé) ou TMDB en option, affiche un aperçu des affiches/fanarts/paysages/bannières et
  ajoute ou remplace l’artwork après confirmation manuelle.
- **Configuration TMDB depuis le navigateur uniquement** : ouvrez **Rechercher en ligne →
  Configurer TMDB**, confirmez le mot de passe administrateur NextPVR et collez votre jeton
  d’accès en lecture à l’API TMDB. Aucune modification de `.env` ni redémarrage du conteneur
  n’est nécessaire. Le mot de passe est vérifié côté serveur et n’est jamais enregistré ni
  journalisé ; la configuration n’est acceptée qu’en HTTPS ou depuis `localhost`, avec contrôle
  CSRF/origine et limitation des tentatives échouées. Le jeton est validé auprès de TMDB,
  enregistré avec permissions propriétaire uniquement dans
  `<userData>/artwork-portal/tmdb-token.txt` et jamais renvoyé au navigateur.
  `TMDB_READ_ACCESS_TOKEN` reste prioritaire ; `PORTAL_TMDB_BROWSER_SETUP=0` désactive la
  configuration depuis le navigateur, et l’ancien mode explicite par variables reste pris en
  charge.
- **Crédits et typographie** : la fenêtre À propos / Crédits affiche l’attribution TMDB et le logo
  embarqué ; Rechercher en ligne et le lien Crédits partagent la typographie du portail (lien
  discret, police et taille identiques, sans soulignement).
- **Version du module** : 2.4.1.

### Documentation du guide TV (EPG)

- [Guide TV / EPG (français)](https://github.com/nolipro/npvr-artwork-portal-module/wiki/FR-Guide-TV-EPG)
- [TV Guide / EPG (anglais)](https://github.com/nolipro/npvr-artwork-portal-module/wiki/EN-TV-Guide-EPG)


## Démonstration

[![Capture d’écran de l’Artwork Portal](docs/screenshot.jpg)](docs/screenshot.jpg)

### Démonstration de l’Artwork Portal

https://github.com/user-attachments/assets/f4836aba-674c-41bd-abb3-d6c60b2060b7

La vidéo de démonstration est aussi disponible directement dans le dépôt :
[docs/NextPVR_Artwork_Module.mp4](docs/NextPVR_Artwork_Module.mp4).

### Démo de la recherche d’artworks (TVmaze et TMDB)

https://github.com/user-attachments/assets/14a04430-c25b-4abd-be7c-2e7eec9d52d4

La vidéo de démonstration est aussi disponible directement dans le dépôt :
[docs/Search_Online.mp4](docs/Search_Online.mp4) — montre l’ajout d’artworks via Smart Artwork
Search avec TVmaze (sans clé) et TMDB en option, avec aperçu et confirmation.

### Démo du changement de thème NextPVR

https://github.com/user-attachments/assets/e1e0e23d-108c-422a-a19c-3a0c1db4eca8

La vidéo du changement de thème est aussi disponible directement dans le dépôt :
[docs/NextPVR_Theme_Changer.mp4](docs/NextPVR_Theme_Changer.mp4) — montre l’interface web de
NextPVR avec le thème Artwork Portal harmonisé, le choix **Settings → Thème** et le retour au
thème d’origine de NextPVR.

## Auto-hébergement uniquement

Il n’existe **aucune instance partagée, centrale ou hébergée** de ce portail. Chaque utilisateur
exécute le module à l’intérieur de son propre serveur NextPVR, avec sa propre configuration. Ce
dépôt ne contient que le code source du module : aucune donnée de portail personnel, aucune page
d’accueil ou tableau de bord personnel, et aucun raccourci ni tuile vers l’instance de quelqu’un
d’autre.

## Fonctionnalités

- **Chargé dans NextPVR** : le portail est servi par le processus ASP.NET Core existant de NextPVR,
  sur son port habituel (8866 par défaut), à l’adresse `/artwork-portal/index.html`. Pas de
  Node.js, pas de conteneur supplémentaire, pas d’entrée de reverse proxy, pas de connexion
  séparée.
- **Réutilise la session NextPVR** : l’authentification est celle de l’interface web de NextPVR ;
  le portail n’a ni stockage de mot de passe, ni API de connexion/déconnexion propre. Une visite
  non authentifiée passe par la page de connexion de NextPVR puis revient au portail.
- **Accès dans l’interface NextPVR** : ajoute un lien **Artwork Portal** avant **Help** dans sa
  barre de navigation supérieure, une entrée **Thème** et une entrée **Artwork Portal** avant
  **Logout** dans le menu de gauche de Settings en transformant les réponses HTML/JS en mémoire —
  aucun fichier de NextPVR n’est modifié sur disque. Les liens s’ouvrent dans la fenêtre courante.
- **Thème assorti pour NextPVR** : injecte une feuille de style embarquée dans chaque page HTML de
  NextPVR (connexion, accueil, guide, enregistrements, lecteur, Settings et ses iframes) pour que
  NextPVR partage la palette du portail. Les couleurs par genre du guide et des chaînes sont
  préservées.
- **Choix du thème dans Settings** : l’entrée **Thème** du menu latéral ouvre un panneau pour
  choisir **Artwork Portal** (par défaut) ou **NextPVR d’origine**. Le choix est enregistré côté
  serveur dans `<userData>/artwork-portal-theme.txt` et mémorisé entre sessions et navigateurs.
  `NPVR_THEME=off` force toujours le thème d’origine et verrouille l’interrupteur.
- **Vue d’ensemble** : scan de `media/shows`, liste des œuvres avec affiche, fanart, paysage et
  bannière, état du `catalog.xml`, artworks manquants et images suspectes (< 2 Ko).
- **Filtres et recherche** : incomplètes, sans affiche, images suspectes, sans catalog ; recherche
  insensible aux accents, tri par titre / problèmes / dernière modification, pagination.
- **Remplacer / ajouter un artwork** : glisser-déposer, sélecteur de fichier ou import **depuis
  une URL**. Les formats JPEG, PNG, WebP et GIF sont acceptés. Les JPEG envoyés sont conservés
  tels quels ; les autres formats sont convertis automatiquement en JPEG. Les fichiers suivent la
  nomenclature NextPVR (`<base>.jpg`, `<base>.fanart.jpg`, `<base>.landscape.jpg`,
  `<base>.banner.jpg`) et sont écrits de façon atomique.
- **Guide des tailles** : dimensions et ratios conseillés pour chaque type d’artwork, avec alerte
  lorsqu’une image existante a un ratio inhabituel.
- **Outils catalog.xml** : réparer les chemins, créer un catalog minimal s’il manque, le supprimer
  pour que NextPVR le régénère.
- **Cache des miniatures** : générées dans le cache du module (JPEG 480 px, jamais agrandies) ;
  l’action « vider le cache » vide à la fois le dossier `thumbs` de NextPVR et le cache du module.
- **Sauvegardes automatiques, restauration et undo** : avant chaque upload, import URL,
  suppression d’artwork, action catalog ou restauration, copie les fichiers existants concernés
  (ancien artwork et/ou `catalog.xml` précédent) dans `artwork-portal-backups/` avec un
  `manifest.json`. La fenêtre **Sauvegardes** permet de restaurer un dossier ; une sauvegarde
  `pre-restore` de l’état courant est créée au préalable pour pouvoir annuler la restauration, et
  les fichiers créés par l’opération d’origine sont supprimés. Chaque sauvegarde peut aussi être
  supprimée définitivement depuis la fenêtre après une confirmation explicite.
- **Diagnostic** : rapport JSON expurgé (version, runtime, configuration, chemins, statistiques,
  état TMDB en booléens, grille TV, sauvegardes) copiable depuis l’interface ; aucun secret.
- **Mode lecture seule** : `PORTAL_READ_ONLY=1` (ou `true`, `yes`, `on`) bloque toutes les
  écritures API en `403` tout en conservant la consultation ; l’interface affiche un badge et un
  bandeau et désactive les actions de modification.
- **Sécurité** : API conditionnée à la session, en-tête CSRF + contrôle de l’`Origin` sur chaque
  écriture, CSP stricte sur la page, `nosniff` / `no-referrer` / `X-Frame-Options: DENY` sur les
  réponses de la page, des ressources statiques et de l’API JSON (les images d’artwork envoient
  `nosniff`), ressources embarquées uniquement (aucun CDN).
- **Interface bilingue (FR/EN)** : suit la langue du navigateur à la première visite, peut être
  basculée à tout moment et mémorise le choix. Les messages d’erreur et de statut de l’API sont
  localisés eux aussi.
- **Smart Artwork Search (TVmaze / TMDB facultatif / Grille TV)** : recherche en ligne depuis la
  fiche d’une œuvre, aperçu des artworks candidats puis ajout ou remplacement après confirmation.
  La source **Grille TV** s’appuie sur les images référencées par le guide TV de NextPVR
  (`npvr.db3`, lu en lecture seule) et affiche ses aperçus via le proxy interne du module. TMDB
  peut être configuré depuis le navigateur avec le mot de passe administrateur NextPVR (voir
  `TMDB-SETUP.fr.md`) ; aucune modification de `.env` ni redémarrage n’est nécessaire.
  `TMDB_READ_ACCESS_TOKEN` reste pris en charge et prioritaire.
- **Zéro dépendance d’exécution supplémentaire** : utilise le runtime ASP.NET Core et SkiaSharp
  4.153.1 fournis avec NextPVR pour les images ; l’interface est en HTML/CSS/JS embarqué, sans
  étape de build.

## Prérequis

- **NextPVR v7.2** (testé avec l’image officielle `nextpvr/nextpvr_amd64:stable` exécutant
  NextPVR 7.2.0, catalog.xml 1.2, .NET 10). Le dossier d’application de NextPVR doit contenir
  `NextPVRServer.dll` et `NextPVRServer.deps.json`, et son `SkiaSharp.dll` intégré (4.153.1) doit
  être présent — l’image officielle remplit ces conditions.
- Une configuration NextPVR avec **accès en écriture** au dossier de données utilisateur (celui
  qui contient `media/shows/` et `thumbs/`), pour l’utilisateur sous lequel NextPVR s’exécute.
- Pour l’image Docker fournie : Docker avec support des conteneurs Linux `amd64` (l’image
  officielle NextPVR est en `linux/amd64`).
- Pour compiler ou installer en natif : le **SDK .NET 10** (build et `PortalInstaller`).

NextPVR v7.2 n’offre pas d’API officielle de plugin ou d’extension web. Le module est chargé par
le mécanisme de hosting startup d’ASP.NET Core
(`ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal`) et nécessite que
`NextPVRServer.deps.json` référence son assembly ; l’image Docker et `PortalInstaller` s’occupent
des deux. Il ne remplace pas NextPVR et ne modifie aucun fichier de NextPVR sur disque : le lien
de navigation Artwork Portal et l’entrée du menu de gauche de Settings sont insérés dans les
réponses du script d’en-tête et de la page Settings en mémoire. Les assemblies de NextPVR ne sont
pas modifiées.

## Démarrage rapide avec Docker Compose

Le `Dockerfile` dérive de l’image officielle NextPVR, copie `NextPVR.ArtworkPortal.dll`, patche
`NextPVRServer.deps.json` et active le hosting startup.

1. Clonez ou téléchargez ce dépôt et entrez dans son dossier.
2. Modifiez `compose.yaml` :
   - pointez le volume `/config` vers votre dossier de configuration NextPVR (le même dossier hôte
     que NextPVR utilise comme `/config`, c’est-à-dire celui qui contient `media/shows/` et
     `thumbs/`) ;
   - mappez le port web sur lequel NextPVR est configuré (8866 par défaut ; `ports: ["8866:8866"]`) ;
   - ajoutez vos montages/périphériques NextPVR habituels (enregistrements, tampon live TV,
     tuners…) si besoin ; le fichier d’exemple est volontairement minimal.
3. Construisez et démarrez :

   ```sh
   docker compose up -d --build
   ```

4. Ouvrez `http://<hôte-nextpvr>:8866/artwork-portal/index.html`.
   NextPVR vous redirige vers sa page de connexion habituelle (déjà dans la palette Artwork
   Portal) ; une fois connecté, vous arrivez sur le portail.

Vous pouvez aussi vous connecter à l’interface web de NextPVR et utiliser le lien
**Artwork Portal** dans la barre de navigation supérieure ou l’entrée **Artwork Portal** du menu de
gauche de Settings. L’adresse directe (`/artwork-portal/index.html`) reste disponible pour les
favoris. Les pages de NextPVR utilisent le thème Artwork Portal par défaut ; basculez entre
**Artwork Portal** et **NextPVR d’origine** depuis **Settings → Thème**, ou définissez
`NPVR_THEME=off` dans l’environnement pour forcer le thème d’origine.

### Utiliser l’image dans une pile NextPVR existante

Construisez l’image une fois (`docker build -t nextpvr-artwork-portal:2.5.0 .`), puis faites
pointer votre service NextPVR existant vers `image: nextpvr-artwork-portal:2.5.0` au lieu de
`nextpvr/nextpvr_amd64:stable`, en conservant votre entrypoint, votre environnement, vos volumes,
vos ports et vos périphériques actuels. L’image ajoute seulement
`/app/NextPVR.ArtworkPortal.dll`, met à jour `/app/NextPVRServer.deps.json` et définit
`ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal`.

Quand NextPVR publie une nouvelle image de base, reconstruisez (`docker compose build --pull`) :
le build re-patche le fichier de dépendances par rapport à la nouvelle base. Pour dériver d’un
autre tag, passez l’argument de build `NEXTPVR_IMAGE` (par défaut
`nextpvr/nextpvr_amd64:stable`). Pour la procédure pas à pas complète (sauvegarde, reconstruction,
vérifications, retour arrière et installation native), voir
[`MISE-A-JOUR-NEXTPVR.fr.md`](MISE-A-JOUR-NEXTPVR.fr.md).

### Script de mise à jour en un clic et d'installation guidée

`scripts/update-stack.sh` automatise la mise à jour Docker Compose et les nouvelles installations
sans toucher au volume NextPVR `/config` ni aux réglages. Guide générique pas à pas :
[Installation et mise à jour (français)](docs/guide-installation-mise-a-jour-fr.md) ·
[HTML](docs/guide-installation-mise-a-jour-fr.html) ·
[Installation and updates (English)](docs/guide-installation-update-en.md) ·
[HTML](docs/guide-installation-update-en.html).

```sh
# Inspecter la pile détectée et les réglages suggérés (lecture seule)
./scripts/update-stack.sh check --docker-context orbstack

# Mettre à jour le commit Artwork Portal et redéployer
./scripts/update-stack.sh update-portal --docker-context orbstack

# Récupérer la dernière image NextPVR, reconstruire et redéployer le module
./scripts/update-stack.sh update-nextpvr --docker-context orbstack

# Mettre à jour les deux en une opération
./scripts/update-stack.sh update-all --docker-context orbstack

# Nouvelle installation avec réglages suggérés selon l'environnement
./scripts/update-stack.sh install --stack-dir "$HOME/npvr-stack" --yes --docker-context orbstack
```

- `update-portal` récupère `main` (ou `--portal-ref <branche|tag|commit>`) après vérification
  qu'aucune modification suivie n'est en cours, reconstruit `nextpvr-artwork-portal:<version>` et
  recrée le service Compose.
- `update-nextpvr` reconstruit avec `--pull` depuis `nextpvr/nextpvr_amd64:stable` (ou
  `--base-image <image:tag>`), puis recrée le service en conservant les réglages Compose.
- Avant toute modification, le script sauvegarde le fichier Compose et le dossier de configuration
  dans `<stack-dir>/backups/artwork-portal-update-<horodatage>/` (`--no-backup` seulement si vous
  avez votre propre sauvegarde). Le volume `/config` n'est jamais supprimé ni écrasé.
- Le script détecte la pile active via les labels Docker Compose (`--stack-dir` permet de forcer)
  et vérifie après redémarrage la DLL du module, le patch des dépendances et la variable de
  hosting startup.
- `install` détecte le dossier `/config` existant ou nouveau, le port NextPVR depuis `config.xml`,
  la langue de l'hôte pour `PORTAL_LANG`, la préférence de thème, `/dev/dri` éventuel, puis crée la
  pile Compose avec les variables et montages recommandés (`/config`, enregistrements, tampon TV).
  `--dry-run` affiche le plan sans rien modifier ; `--help` liste toutes les options.

### Port de NextPVR

NextPVR continue d’écouter sur son propre port configuré (`WebServer/Port` dans ses réglages,
8866 dans cet exemple). Le portail n’ajoute **aucun port** : il n’est accessible que là où
l’interface web de NextPVR l’est.

## Installation native

Seule la DLL du module est ajoutée au dossier d’application de NextPVR ; le traitement des images
utilise le SkiaSharp fourni avec NextPVR, donc rien d’autre n’est copié dans le dossier de
l’application.

```sh
# 1. Construire le module -> dist/NextPVR.ArtworkPortal.dll
./scripts/build-module.sh

# 2. Construire l’outil de déploiement -> dist/installer/PortalInstaller.dll
dotnet publish tools/PortalInstaller/PortalInstaller.csproj -c Release -o dist/installer

# 3. Copier le module à côté de NextPVRServer.dll et patcher son fichier de dépendances
dotnet dist/installer/PortalInstaller.dll install \
  --source dist \
  --app-dir /chemin/vers/nextpvr \
  --deps /chemin/vers/nextpvr/NextPVRServer.deps.json
```

Démarrez ensuite NextPVR avec le hosting startup activé :

```sh
export ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal
# démarrez NextPVR comme d’habitude (p. ex. dotnet /app/NextPVRServer.dll)
```

- Si vous utilisez déjà d’autres hosting startups, ajoutez le nom précédé d’un `;` (par exemple
  `Other.Startup;NextPVR.ArtworkPortal`).
- `PortalInstaller install` copie la DLL de façon atomique, patche `NextPVRServer.deps.json` de
  manière idempotente et prévient si la variable d’environnement est absente.
- `dotnet PortalInstaller.dll patch-deps --check --deps <fichier>` vérifie le patch sans rien
  modifier : code de sortie `0` = déjà patché, `2` = patch nécessaire.
- Le dossier de données utilisateur de NextPVR est résolu automatiquement :
  `NEXTPVR_DATADIR_USERDATA` d’abord, puis l’utilitaire de réglages de NextPVR, puis
  `NPVR_CONFIG`, `~/.NPVR-data`, `/config`, avec repli sur `~/.NPVR-data`. Vérifiez les lignes
  `[artwork-portal]` des journaux après la première requête au portail ; définissez la variable
  d’environnement si les chemins résolus ne correspondent pas à votre installation.

## Configuration

| Variable | Défaut | Rôle |
|---|---|---|
| `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` | *(non définie ; `NextPVR.ArtworkPortal` dans l’image Docker)* | Obligatoire : demande à ASP.NET Core de charger le module dans NextPVR. |
| `NEXTPVR_DATADIR_USERDATA` | valeur de NextPVR (`/config/` dans l’image officielle) | Dossier de données utilisateur de NextPVR. Le module lit/écrit `<dir>/media/shows`, `<dir>/thumbs`, `<dir>/artwork-portal-backups` et `<dir>/artwork-portal-cache`. |
| `NPVR_CONFIG` | *(auto-détecté)* | Dossier de données utilisateur de repli quand `NEXTPVR_DATADIR_USERDATA` est absente et que NextPVR ne peut pas être interrogé. |
| `NPVR_CONTAINER_SHOWS` | `<userData>/media/shows` | Préfixe écrit dans les entrées du `catalog.xml` (`/config/media/shows` dans l’image officielle). |
| `NPVR_PUBLIC_URL` | `../index.html` | Cible du bouton « Ouvrir dans NextPVR », relative à `/artwork-portal/index.html` ou absolue. |
| `NPVR_THEME` | `portal` (activé) | Thème Artwork Portal pour l’interface web de NextPVR. Le thème actif se choisit dans **Settings → Thème** (Artwork par défaut). Mettez `off` (ou `none`, `classic`, `false`, `0`) pour forcer le thème d’origine de NextPVR et verrouiller l’interrupteur Settings ; toute autre valeur autorise le choix dans Settings. |
| `PORTAL_LANG` | locale système (`LC_ALL`/`LC_MESSAGES`/`LANG`), sinon `en` | Langue (`fr` ou `en`) des lignes de journal du module. |
| `PORTAL_READ_ONLY` | *(désactivé)* | `1` (ou `true`, `yes`, `on`) active le mode lecture seule : toutes les écritures API renvoient `403` et l’interface désactive les actions de modification. La consultation, les sauvegardes (liste) et le diagnostic restent disponibles. |
| `MAX_UPLOAD_MB` | `25` | Taille maximale d’un upload ou d’un import par URL, en Mo. Minimum 1 ; décimales acceptées (p. ex. `2.5`). |
| `BACKUP_KEEP` | `80` | Nombre de dossiers de sauvegarde conservés dans `artwork-portal-backups/`. Minimum 5. |

La langue de l’interface web est distincte : elle suit le navigateur, est stockée dans le
navigateur et peut être changée depuis la barre supérieure (ou l’écran de session). Les messages
de l’API suivent `X-Portal-Lang`, puis `Accept-Language`, puis `fr` par défaut.

### Comprendre les chemins NextPVR

- **Dossier de données utilisateur** : dossier de données de NextPVR. Avec l’image officielle, il
  est monté sur `/config` et exposé par `NEXTPVR_DATADIR_USERDATA=/config/`. Tout ce que le module
  écrit reste à l’intérieur :
  - `media/shows/` — fichiers d’artworks (`*.jpg`) et `*-catalog.xml` (lecture/écriture) ;
  - `thumbs/` — cache des miniatures de NextPVR (vidé par « vider le cache ») ;
  - `artwork-portal-backups/` — sauvegardes automatiques ;
  - `artwork-portal-cache/` — cache de miniatures du module et fichiers temporaires d’upload
    (supprimable sans risque) ;
  - `artwork-portal-theme.txt` — thème choisi dans Settings (`artwork` par défaut ou `original` ;
    le supprimer réinitialise le choix sur Artwork).
  - `npvr.db3` — base de NextPVR **lue en lecture seule** pour la source Grille TV ; le module ne
    la modifie jamais.
- **`NPVR_CONTAINER_SHOWS`** est le chemin équivalent **tel que NextPVR le voit** ; il sert à
  écrire les entrées `Poster` / `FanArt` / `Landscape` / `Banner` dans `catalog.xml`, par exemple
  `<Poster>/config/media/shows/Ma Série_12345678.jpg</Poster>`. Avec une installation Docker
  NextPVR standard, c’est `/config/media/shows` (la valeur par défaut).
- Journal de démarrage : la première requête au portail affiche les chemins résolus dans la console
  de NextPVR (`docker logs`) :

  ```text
  [artwork-portal] Artwork Portal module v2.5.0 loaded inside NextPVR (catalog 1.2)
  [artwork-portal] NextPVR user data: /config
  [artwork-portal] media/shows      : /config/media/shows
  [artwork-portal] thumbs           : /config/thumbs
  [artwork-portal] backups          : /config/artwork-portal-backups
  [artwork-portal] cache            : /config/artwork-portal-cache
  [artwork-portal] containerShows   : /config/media/shows
  [artwork-portal] NextPVR link     : ../index.html
  [artwork-portal] NextPVR theme    : enabled (Artwork Portal palette)
  [artwork-portal] read-only mode  : disabled
  ```

## Guide des tailles d’images

| Artwork | Élément NextPVR | Nom de fichier | Taille idéale | Ratio | Minimum |
|---|---|---|---|---|---|
| Affiche | `Poster` | `<base>.jpg` | **680 × 1000 px** | Portrait 2:3 | 500 × 750 px |
| Fanart | `FanArt` | `<base>.fanart.jpg` | **1920 × 1080 px** | 16:9 | 1280 × 720 px |
| Paysage | `Landscape` | `<base>.landscape.jpg` | **1920 × 1080 px** | 16:9 | 1280 × 720 px |
| Bannière | `Banner` | `<base>.banner.jpg` | **758 × 140 px** | Large ~5,4:1 | — |

Les images d’autres dimensions restent acceptées, mais NextPVR peut les recadrer ou les déformer.
Le portail affiche ces valeurs sur chaque emplacement et signale les images existantes au ratio
inhabituel. Une œuvre est comptée comme **incomplète** quand son affiche, son fanart ou son paysage
manque ; la bannière est signalée à part dans `missing` et dans les statistiques.

## Fonctionnement

### Intégration à NextPVR

- `PortalHostingStartup` enregistre un singleton et un `IStartupFilter` ASP.NET Core qui enveloppe
  le `Startup.Configure` de NextPVR. Le pipeline de NextPVR s’exécute d’abord (authentification,
  session, fichiers statiques, MVC), puis le middleware du portail est ajouté et ne traite que les
  chemins `/artwork-portal` et `/artwork-portal/*`. Tout le reste est le comportement NextPVR
  inchangé.
- **Injection du thème et de l’interface** : un middleware de capture de réponses enregistré
  avant le pipeline de NextPVR met en mémoire tampon les réponses `GET` des pages `.html` à la
  racine et de `components/page-header.js`, puis les réécrit en mémoire. Chaque page HTML racine
  (sauf `/artwork-portal/*`) reçoit
  `<link id="nextpvr-theme" rel="stylesheet" href="artwork-portal/theme-nextpvr.css?v=2.5.0">`
  avant `</head>` lorsque le thème effectif est Artwork ; `settings.html` reçoit les entrées
  **Thème** et **Artwork Portal** du menu latéral ainsi que le panneau de thème (choix, état actif
  et mention de verrouillage par l’environnement sont rendus depuis la préférence enregistrée à
  chaque requête) ; le script d’en-tête partagé reçoit le lien de navigation et une URL de script
  versionnée. La feuille de style du thème est embarquée dans le module et servie à
  `/artwork-portal/theme-nextpvr.css`. Les réponses réécrites sont envoyées non compressées avec
  des en-têtes `no-store`. Quand le choix enregistré est Original ou que `NPVR_THEME=off` force le
  thème d’origine, seul le lien du thème est omis ; le lien de navigation, les entrées du menu, le
  panneau de thème et le cache-busting du script d’en-tête restent actifs. Le panneau Settings
  enregistre via `POST /artwork-portal/api/theme` (`{ "theme": "artwork" | "original" }`, session +
  en-tête CSRF).
- `/artwork-portal` et `/artwork-portal/` redirigent vers `/artwork-portal/index.html`.
- NextPVR redirige les requêtes `.html` non authentifiées vers un `login.html?salt=…` **relatif**,
  qui depuis `/artwork-portal/index.html` pointerait à l’intérieur du portail. Le module
  intercepte donc `/artwork-portal/login.html` et redirige vers `../login.html` (en conservant la
  query string), pour que le navigateur arrive sur la vraie page de connexion NextPVR puis revienne
  au portail après connexion.
- Le portail utilise la session de NextPVR (`session_authkey`). Les appels API non authentifiés
  reçoivent un `401` JSON ; la page affiche un avis de session avec un lien vers `./index.html`
  pour déclencher le flux de connexion NextPVR. « Déconnexion » appelle le
  `../service?method=session.logout` de NextPVR, efface le cookie `nextpvr_plc` dans le navigateur
  et revient à l’index du portail.
- Le dossier `thumbs` de NextPVR reste utilisé par NextPVR lui-même ; les miniatures du portail
  vivent dans `artwork-portal-cache/thumbs` et ne touchent pas le dossier de NextPVR tant que vous
  ne videz pas le cache.

### Upload et import par URL

- **Upload** : glisser-déposer sur un emplacement ou bouton dédié. 25 Mo maximum par défaut.
- **Import depuis une URL** : c’est le serveur NextPVR qui télécharge l’image (http/https
  uniquement, jusqu’à 5 redirections, délai total 25 s, même limite de taille, user agent
  `NPVR-Artwork-Portal/2.0`), détecte le vrai format via la signature du fichier, la convertit en
  JPEG si besoin, puis suit exactement le même pipeline qu’un upload.
- **Formats** : JPEG, PNG, WebP, GIF. HEIC n’est pas accepté. Les envois sont identifiés par leur
  signature binaire, pas par l’extension ni le `Content-Type` ; les fichiers vides, trop petits
  (< 100 octets), non reconnus ou illisibles sont refusés avec une erreur `4xx` localisée.
- **Les JPEG envoyés** conservent leurs octets exacts (après vérification de lisibilité et de
  dimensions). Les autres formats sont décodés, l’orientation EXIF est appliquée, la transparence
  est aplatie sur fond blanc, puis le résultat est encodé en JPEG qualité 92.
- **Écriture atomique** : le fichier est préparé dans `media/shows` sous
  `.portal-upload-<id>.tmp` puis renommé à sa place. Les fichiers temporaires sont nettoyés en cas
  de succès comme d’échec.
- **catalog.xml** : s’il existe un catalog valide, l’entrée `Poster` / `FanArt` / `Landscape` /
  `Banner` correspondante est mise à jour vers `<NPVR_CONTAINER_SHOWS>/<fichier>`. Si le catalog
  est absent, l’image est quand même enregistrée et aucun catalog n’est inventé ; l’API renvoie
  `catalogUpdated: false` et l’interface affiche un avertissement (vous pouvez créer un catalog
  minimal depuis la fiche). S’il est illisible, il n’est pas modifié et un avertissement est
  renvoyé puis affiché.
- **Import URL — remarque** : comme le serveur NextPVR télécharge n’importe quelle URL http/https,
  il peut atteindre des hôtes de votre réseau local (SSRF). L’endpoint exige la session NextPVR et
  les contrôles CSRF : ne donnez l’accès web à NextPVR qu’à des personnes de confiance ayant accès
  à l’administration.

### Miniatures et cache

- L’endpoint `/api/art` sert les artworks en JPEG. Avec `thumb=1`, une miniature tenant dans
  480 × 480 px (JPEG qualité 72, jamais agrandie) est créée à la demande sous
  `artwork-portal-cache/thumbs` puis mise en cache.
- Les réponses portent un `ETag` (`If-None-Match` → `304`). Sans `v`, `Cache-Control` vaut
  `private, no-cache` ; avec un paramètre `v` non vide, il vaut
  `private, max-age=31536000, immutable`.
- **Vider le cache des miniatures** (bouton dans l’en-tête ou `POST /api/cache/clear`) supprime
  récursivement les fichiers du dossier `thumbs/` de NextPVR et de
  `artwork-portal-cache/thumbs/`, puis indique le nombre de fichiers et d’octets libérés. Les
  artworks dans `media/shows/` ne sont jamais touchés.

### Sauvegardes

Avant chaque upload, import URL, suppression d’artwork, réparation du catalog qui modifie le
fichier ou suppression du catalog, le module crée
`<userData>/artwork-portal-backups/<horodatage>-<action>-<œuvre>-<suffixe>/` et y écrit un
`manifest.json` décrivant l’opération :

| Action | Quand | Champs supplémentaires du manifest |
|---|---|---|
| `upload` | envoi d’image (ajout ou remplacement) | `kind`, `source` (`upload`), `previousFile`, `newFile`, `previousSize`, `newSize`, `addedFiles` |
| `import-url` | image importée depuis une URL | idem, avec `source: "url"` |
| `delete-art` | suppression d’un artwork | `kind`, `deleted` |
| `fix-catalog` | réparation de `catalog.xml` avec changements | `changes` (p. ex. `["+ Landscape"]`) |
| `delete-catalog` | suppression de `catalog.xml` | — |
| `create-catalog` | création d’un catalog minimal absent | `addedFiles` (`[<œuvre>-catalog.xml]`) |
| `pre-restore` | sauvegarde automatique avant chaque restauration | `restoredBackup` (nom du dossier restauré), `addedFiles` (fichiers recréés par la restauration) |

La création d’un catalog absent écrit un nouveau fichier de façon atomique et enregistre une
sauvegarde `create-catalog` qui liste ce fichier dans `addedFiles` (aucun fichier existant n’est
remplacé).

Chaque dossier contient les fichiers qui existaient avant la modification (ancien artwork et/ou
`catalog.xml` précédent, éventuellement aucun ; le tableau `files` les liste) ainsi que
`manifest.json` avec `time` (UTC), `action`, `base`, `files` et `addedFiles` (fichiers créés par
l’opération). Seuls les `BACKUP_KEEP` dossiers les plus récents sont conservés ; les plus anciens
sont élagués après chaque nouvelle sauvegarde (après la copie source lors d’une restauration). Les
sauvegardes vivent dans le dossier de données utilisateur de NextPVR, qui les ignore.

**Restauration et annulation (undo)** : la fenêtre **Sauvegardes** (`GET /api/backups`) liste les
sauvegardes valides, triées par date puis nom décroissants. La restauration
(`POST /api/backups/restore`, corps `{ "name": "<dossier>" }`) :

1. valide strictement le nom du dossier
   (`^\d{8}-\d{6}-[\p{L}\p{N}_-]{1,190}\z`) et le manifeste (champs, tailles, fichiers limités à
   `base + suffixe` ou `base + "-catalog.xml"`, sans traversée de chemin) ;
2. sauvegarde d’abord l’état courant dans un dossier `pre-restore` (fichiers actuels dans `files`,
   fichiers qui seront recréés dans `addedFiles`) ;
3. recopie chaque fichier sauvegardé dans `media/shows/` de façon atomique
   (`.portal-restore-<id>.tmp` puis renommage) ;
4. supprime les fichiers listés dans `addedFiles` du dossier restauré (artworks/catalogs créés par
   l’opération d’origine) ;
5. élague les sauvegardes au-delà de `BACKUP_KEEP` et renvoie `ok`, `base`, `restored`, `removed`,
   `backup` (nom du dossier `pre-restore` ou `null`), `message` et `messageKey`.

Pour **annuler** une restauration, restaurez simplement la sauvegarde `pre-restore` créée à
l’étape 2 : l’état d’avant la restauration est rétabli (et une nouvelle sauvegarde `pre-restore`
est créée à son tour). La restauration manuelle reste possible en recopiant les fichiers d’un
dossier dans `media/shows/`.

**Suppression définitive** : chaque ligne de la fenêtre **Sauvegardes** comporte un bouton rouge
**Supprimer** qui demande une confirmation explicite (l’action est irréversible).
`POST /api/backups/delete`, corps `{ "name": "<dossier>" }`, trime puis valide strictement le nom
du dossier et le manifeste avec les mêmes règles que la restauration, refuse les liens
symboliques/points de reparse, supprime uniquement le dossier résolu directement sous
`artwork-portal-backups/` et renvoie `ok`, `name`, `base`, `bytes` (octets supprimés), `message` et
`messageKey` (`backup.deleted`). Les artworks et catalogs courants ne sont pas modifiés ;
l’authentification (`401`), le CSRF/origine (`403`) et le mode lecture seule
(`403 http.readOnly`) s’appliquent.

### Grille TV

La source **Grille TV** de **Rechercher en ligne** réutilise les images déjà associées aux
programmes du guide TV de NextPVR :

- le module ouvre `<userData>/npvr.db3` en **lecture seule** (`Microsoft.Data.Sqlite`, mode
  `ReadOnly`) et lit `EPG_EVENT.title`, `md5` et `start_time` ;
- seules les valeurs `md5` contenant une URL valide
  `https://zpmc.tmsimg.com/assets/<nom>.(jpg|jpeg|png|webp)` (hôte, port 443, chemin `/assets/`,
  sans paramètre ni fragment, sans `..`) sont retenues ;
- les titres sont normalisés (suffixes d’identifiant/épisode/année, `_`, accents, casse) puis
  comparés exactement, par préfixe, puis par sous-chaîne à partir de 3 caractères ; les résultats
  sont regroupés par URL et triés par fréquence décroissante, puis par dernière diffusion, puis par
  URL, avec au plus 12 suggestions ;
- les aperçus passent par `GET /api/grid/preview?url=…` (proxy interne : redirections désactivées,
  types JPEG/PNG/WebP uniquement, 5 Mo maximum, délais courts, statuts `400`/`413`/`415`/`502`/`504`) ;
- si `npvr.db3` (ou la table `EPG_EVENT`) est absent ou illisible, la réponse reste `200` avec
  `available: false`, `suggestions: []`, `messageKey: "grid.unavailable"` et un message localisé
  (l’interface affiche « Grille TV indisponible » sans bloquer TVmaze/TMDB). Les résultats sont
  mis en cache brièvement (20 s si disponible, 8 s en cas d’indisponibilité) et invalidés quand le
  fichier change.

### TVTV.ca (source d’artworks)

La source **TVTV.ca** de **Rechercher en ligne** complète **Grille TV** sans dépendre de
`npvr.db3` :

- elle lit le guide TVTV.ca configuré (`<userData>/artwork-portal/tvtv.xml`) pour trouver les
  fenêtres de 6 h contenant le titre recherché (normalisation et correspondance identiques à
  Grille TV ; au plus 6 fenêtres, les plus proches de maintenant ; sans guide local, les 8
  prochaines fenêtres de 6 h sont balayées) ;
- chaque fenêtre est récupérée depuis la grille TVTV.ca (`tvlistings.gracenote.com/api/grid`) et
  seules les vignettes TMS valides `https://zpmc.tmsimg.com/assets/<nom>.jpg` sont conservées puis
  regroupées par URL (fréquence, récence, URL ; 12 suggestions maximum) ;
- `GET /api/tvtv/suggestions?q=…` renvoie `available`, `suggestions[]` (`url`, `preview`,
  `count`, `lastSeen`) ou `messageKey: "tvtv.unavailable"` si la source TVTV.ca n’est pas
  configurée ou si toutes les fenêtres échouent ;
- les aperçus passent par `GET /api/tvtv/preview?url=…`, avec les mêmes restrictions que
  `api/grid/preview` (hôte TMS uniquement, JPEG/PNG/WebP, 5 Mo maximum) ;
- le XMLTV TVTV.ca généré ajoute un élément `<icon src="…">` aux émissions qui ont une vignette.

### Intégration EPG Gracenote

L'image Docker inclut les scripts Gracenote dans `/opt/gracenote/` :

- `zap2xml_hybrid.pl` : acquisition et enrichissement Gracenote.
- `zap2xml_hybrid.sh` : pipeline d'acquisition et de publication.
- `validate_xmltv.pl` : validation XMLTV avant publication.
- `epg_postprocess_v2.pl` : post-traitement XMLTV.

#### Fiabilité d'exécution et intégrité du cache

L'intégration Gracenote comprend les améliorations suivantes :

- **Chemins d'exécution :** les scripts fournis restent dans
     `/opt/gracenote/`, tandis que les données et caches utilisent
     des chemins distincts accessibles en écriture.
- **Délai configurable :** `GRACENOTE_REQUEST_DELAY` règle le délai
     entre les requêtes Gracenote afin de réduire les erreurs HTTP 429.
- **Progression de l'acquisition :** l'interface EPG affiche une
     progression indéterminée pendant l'acquisition Gracenote.
- **Reconstruction du cache :** les détails existants sont indexés
     par `seriesId` avant l'acquisition.
- **Réutilisation déterministe :** les détails valides sont sélectionnés
     selon leur date de modification, puis leur nom de fichier en cas
     d'égalité.
- **Intégrité GZIP :** les archives JSON GZIP sont vérifiées par CRC32
     et ISIZE ; les archives tronquées ou corrompues sont rejetées.
- **Indexation non destructive :** les fichiers invalides sont ignorés
     pendant la reconstruction sans suppression des originaux.

Ces améliorations ont été validées dans Docker isolé.
Elles ne remplacent pas une acquisition réelle complète.

#### Protection HTTP 429

Le fichier `.gracenote-retry-after` conserve les échéances HTTP 429.

Deux portées sont prises en charge :

- `details` : suspend les requêtes de détails enrichis.
- `all` : suspend l'acquisition complète.

Le code de sortie 75 indique une limitation HTTP 429 globale.
Le code 76 indique une acquisition incomplète.

#### Protection XMLTV

Le validateur applique les seuils par défaut suivants :

- Programmes : 80 %.
- Couverture temporelle : 80 %.
- Chaînes : 95 %.
- Couverture par chaîne : 75 %.

Le candidat est validé avant le remplacement du guide précédent.
Le pipeline vérifie également la cohérence XML/GZIP.

#### Validation

Commande de vérification EPG :

    bash scripts/verify-epg.sh

Commande des tests C# :

    dotnet run --project tests/NextPVR.ArtworkPortal.Tests/NextPVR.ArtworkPortal.Tests.csproj --configuration Release --no-restore

Les validations ont réussi avec 84 tests C# et 7 tests Retry-After.
Les scénarios XMLTV ont également été validés dans Docker isolé.

Ces résultats ne remplacent pas une acquisition Gracenote réelle complète
ni une validation de déploiement en production.

### Diagnostic

`GET /api/diagnostics` (session NextPVR requise, autorisé en lecture seule) renvoie un rapport JSON
sans secret, copiable depuis le bouton **Diagnostic** de l’interface :

- `version`, `moduleDependencyVersion` ;
- `runtime` : framework, version .NET, OS, architecture ;
- `config` : `readOnly`, `themeEnabled`, `themeEnvForced`, `theme`, `maxUploadBytes`,
  `backupKeep`, `lang`, `basePath` ;
- `storage` : chemins résolus, existence de `media/shows` et de `npvr.db3` ;
- `tmdb` : booléens uniquement (`configured`, `managedByEnvironment`, `webConfigurationEnabled`,
  `browserSetupAvailable`) — aucun jeton, aucune clé ni variable d’environnement ;
- `grid` : `available`, `databasePresent`, `events`, `assets` ;
- `stats` et `scannedAt`, `statsError` éventuel ;
- `backups` : `count` et `bytes`.

### Mode lecture seule

`PORTAL_READ_ONLY=1` (ou `true`, `yes`, `on`) active un mode lecture seule global :

- les requêtes `POST` de l’API sont refusées avec `403` et le message localisé `http.readOnly`,
  après les contrôles d’authentification (`401`) et CSRF/origine (`403`) ;
- les lectures (`GET`) restent disponibles, y compris `api/backups`, `api/diagnostics` et
  `api/grid/suggestions` ;
- `readOnly: true` est exposé par `GET /api/me` et `GET /api/status` ;
- l’interface affiche un badge et un bandeau **Lecture seule** et désactive les actions de
  modification (upload, suppression, import URL, catalog, thème, cache, restauration, suppression
  de sauvegarde, configuration TMDB).

### catalog.xml

- **Réparer les chemins** : réaligne `Poster` / `Landscape` / `FanArt` / `Banner` sur les fichiers
  d’artworks présents, ajoute les entrées manquantes et retire les entrées locales orphelines (une
  entrée pointant vers un chemin local dont le fichier a disparu). Les autres éléments et
  métadonnées ne sont pas modifiés. Le résultat liste chaque changement (`+ Élément`,
  `~ Élément`, `- Élément`).
- **Créer un catalog minimal** (s’il manque) : `<Catalog>` avec `<Version>1.2</Version>` et une
  entrée pour chaque fichier d’artwork présent, dans l’ordre affiche, paysage, fanart, bannière.
  Aucune métadonnée de titre, description, genre ou épisode n’est créée.
- **Supprimer** : retire le fichier après sauvegarde pour que NextPVR le régénère au prochain
  accès ; les fichiers d’artworks locaux restent en place.

### Sécurité

- **Authentification** : uniquement la session NextPVR ; le module ne stocke aucun mot de passe et
  n’expose aucun endpoint local de connexion/déconnexion. Il n’est accessible que là où le serveur
  web de NextPVR l’est, et sous les mêmes réglages d’accès distant que NextPVR.
- **Garde de l’API** : tous les endpoints sauf `GET /api/me` (qui indique seulement
  `{ authed, configured, readOnly }`) renvoient un `401` JSON sans session NextPVR valide. En mode
  lecture seule, toute écriture renvoie `403` (`http.readOnly`) après ces contrôles.
- **CSRF** : chaque `POST` de l’API exige l’en-tête `X-Portal-Action: 1` ; si un en-tête `Origin`
  est présent, son autorité doit être égale au `Host` de la requête (insensible à la casse).
  En-tête absent ou non concordant → `403`. L’interface du navigateur envoie l’en-tête
  automatiquement.
- **Modification du jeton TMDB** : la configuration TMDB depuis le navigateur exige la session
  NextPVR authentifiée, une nouvelle vérification du mot de passe administrateur NextPVR en HTTPS
  ou depuis `localhost`, le contrôle CSRF/origine et une limitation des tentatives échouées ; le
  jeton est validé auprès de TMDB puis stocké avec permissions propriétaire uniquement dans
  `<userData>/artwork-portal/tmdb-token.txt`. L’ancien mode explicite par variables exige
  `PORTAL_ALLOW_TMDB_WEB_CONFIG=1` et un `PORTAL_TMDB_ADMIN_KEY` distinct. Seul
  `TMDB_READ_ACCESS_TOKEN` dans l’environnement du conteneur reste prioritaire.
- **En-têtes** : `index.html` porte une Content Security Policy stricte (`default-src 'self';
  img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src
  'self'; font-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none';
  form-action 'self'`). Les réponses de la page, des ressources statiques et de l’API JSON
  envoient `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` et
  `X-Frame-Options: DENY` ; les images servies par `/api/art` envoient
  `X-Content-Type-Options: nosniff`. Les redirections utilisent `Cache-Control: no-store`. Les
  ressources statiques et la page utilisent `Cache-Control: no-cache` ; les réponses JSON
  `Cache-Control: no-store`. Les réponses `413` ferment la connexion. Toutes les ressources de
  l’UI (HTML, CSS, JS, SVG) sont embarquées dans le module : aucun CDN, aucune police ni script
  externe.
- **Limites des requêtes** : corps JSON limités à 128 Kio ; uploads et images distantes limités à
  `MAX_UPLOAD_MB` (25 Mo par défaut). Les lectures API et les ressources statiques n’acceptent que
  `GET`/`HEAD`, les écritures API que `POST` ; les autres méthodes renvoient `405`.
- Placez l’interface web de NextPVR derrière HTTPS (reverse proxy, VPN ou tunnel) en accès
  distant, et ne l’exposez pas en HTTP clair sur Internet.

## API

Tous les endpoints sont sous `/artwork-portal`. Sauf `GET /api/me`, ils exigent la session
NextPVR. Les endpoints `POST` exigent aussi `X-Portal-Action: 1`, et un `Origin` concordant
lorsque cet en-tête est présent. Les erreurs sont des JSON `{ "error": "…" }` localisés selon
`X-Portal-Lang` (`fr`/`en`), puis `Accept-Language`, avec `fr` par défaut.

| Méthode | Endpoint | Description |
|---|---|---|
| `GET` | `/api/me` | `{ authed, configured, readOnly }` (public ; indique seulement l’état de session et le mode lecture seule). |
| `GET` | `/api/status` | Statistiques, chemins, limites, statistiques de sauvegardes, `readOnly` (`?refresh=1` pour rescanner). |
| `GET` | `/api/shows` | Liste paginée (`q`, `filter`, `sort`, `page`, `perPage` 12–96, `refresh=1`). |
| `GET` | `/api/show?base=…` | Détail artworks et catalog d’une œuvre. |
| `GET` | `/api/art?base=…&kind=…` | Image d’un artwork (`thumb=1` pour une miniature 480 px, `v=…` pour un cache immuable). |
| `GET` | `/api/theme` | `{ "theme": "artwork" \| "original", "enabled": bool, "envForced": bool }`. |
| `GET` | `/api/grid/suggestions?q=…` | Suggestions d’images issues de la grille TV (`available`, `suggestions[]` avec `url`, `preview`, `count`, `lastSeen`). |
| `GET` | `/api/grid/preview?url=…` | Aperçu proxifié d’une image `zpmc.tmsimg.com` validée. |
| `GET` | `/api/backups` | Liste des sauvegardes valides (`backups[]`, `count`, `bytes`). |
| `GET` | `/api/diagnostics` | Rapport de diagnostic JSON expurgé (autorisé en lecture seule). |
| `POST` | `/api/theme` | `{ "theme": "artwork" \| "original" }` — enregistre le choix de thème de Settings. |
| `POST` | `/api/art?base=…&kind=…` | Envoi d’une image (corps binaire brut). |
| `POST` | `/api/art/from-url` | `{ "base": "…", "kind": "…", "url": "https://…" }`. |
| `POST` | `/api/art/delete` | `{ "base": "…", "kind": "…" }`. |
| `POST` | `/api/catalog` | `{ "base": "…", "action": "fix" \| "create" \| "delete" }`. |
| `POST` | `/api/cache/clear` | Vide `thumbs/` de NextPVR et le cache de miniatures du module. |
| `POST` | `/api/backups/restore` | `{ "name": "<dossier-de-sauvegarde>" }` — restaure une sauvegarde (sauvegarde `pre-restore` créée). |
| `POST` | `/api/backups/delete` | `{ "name": "<dossier-de-sauvegarde>" }` — supprime définitivement un dossier de sauvegarde (œuvres intactes). |

- `kind` vaut `poster`, `fanart`, `landscape` ou `banner`.
- Valeurs de `filter` : `all` (défaut), `incomplete`, `no-poster`, `suspect`, `no-catalog`,
  `complete` ; `sort` : `title` (défaut), `updated`, `issues`. Les valeurs inconnues renvoient
  `400`.
- Codes de statut utilisés : `200`, `304` (art), `400` (validation / JSON invalide / filtre
  invalide / titre ou URL de grille invalide / nom ou manifeste de sauvegarde invalide), `401` (pas
  de session NextPVR), `403` (CSRF/origine, ou écriture en mode lecture seule), `404` (œuvre,
  artwork, catalog, sauvegarde ou endpoint inconnu), `405` (méthode), `409` (catalog déjà présent /
  illisible), `413` (trop volumineux, y compris aperçu de grille > 5 Mo), `415` (image non reconnue
  ou illisible, ou aperçu de grille non JPEG/PNG/WebP), `502` (échec d’URL distante ou aperçu
  injoignable), `503` (dossier shows inaccessible), `504` (délai dépassé pour l’aperçu de grille).
- Exemple de réponse de `POST /api/art` : `ok`, `show`, `message`, `messageKey`,
  `catalogUpdated`, `warning`, `backup` (nom du dossier ou `null`). `POST /api/art/delete` renvoie
  `ok`, `show`, `message`, `messageKey`. `POST /api/catalog` renvoie `ok`, `show`, `message`,
  `messageKey`, `changes` (pour `fix`) et `messageVars` quand le message est pluralisé.
  `POST /api/backups/restore` renvoie `ok`, `base`, `restored`, `removed`, `backup`, `message`,
  `messageKey` ; `GET /api/grid/suggestions` renvoie `available` et `suggestions` (plus
  `messageKey`/`message` si indisponible).

## Limites

- **Intégration non officielle** : NextPVR v7.2 n’expose pas d’API de plugin pour ajouter des pages
  à son interface web. Le module s’appuie sur le hosting startup d’ASP.NET Core, un patch
  idempotent de `NextPVRServer.deps.json` et le SkiaSharp 4.153.1 fourni par NextPVR. Une mise à
  jour majeure de NextPVR peut nécessiter de reconstruire l’image Docker ou de relancer
  `PortalInstaller`.
- **Intégration aux menus et au thème NextPVR** : ajoutée à l’exécution en repérant des marqueurs
  du script d’en-tête partagé (`nav-help`) et de la page Settings (`logout`) de NextPVR v7.2, et en
  surchargeant les sélecteurs de ses propres fichiers (Bootstrap 4/Cyborg, `local.css`,
  `settings.css`, `guide.css`, `player.css`). Elle ne modifie aucun fichier NextPVR sur disque ;
  une évolution majeure de l’interface NextPVR peut nécessiter une mise à jour du module. Vous
  pouvez désactiver le thème avec `NPVR_THEME=off` ou ouvrir `/artwork-portal/index.html`
  directement (ajoutez-le à vos favoris).
- **Contexte admin unique** : toute personne pouvant se connecter à l’interface web de NextPVR
  peut utiliser le portail ; il n’y a pas de rôles par utilisateur.
- **Formats** : JPEG, PNG, WebP et GIF uniquement ; HEIC n’est pas pris en charge. Les artworks
  enregistrés sont toujours en `.jpg`, comme NextPVR l’attend.
- **Portée de la réparation `catalog.xml`** : les quatre éléments d’artwork et les entrées locales
  orphelines uniquement ; les autres métadonnées ne sont pas touchées.
- **Import URL** : le serveur NextPVR peut atteindre des hôtes http/https de son réseau (SSRF) ;
  acceptable uniquement si l’accès web à NextPVR est réservé à des administrateurs de confiance.
- **Grille TV** : la source dépend de `npvr.db3` (guide TV NextPVR) et des images TMS référencées
  dans `EPG_EVENT.md5` (`zpmc.tmsimg.com`) ; sans base ou sans table `EPG_EVENT`, elle indique
  simplement qu’elle est indisponible. Les aperçus sont chargés depuis cet hôte via le proxy du
  module, jamais depuis le navigateur.
- **TVTV.ca (artworks)** : la source dépend du guide TVTV.ca configuré dans **Settings → Guide**
  (`artwork-portal/tvtv.xml`) ; sans guide local, le service balaie les 48 prochaines heures. Les
  aperçus passent par le proxy `api/tvtv/preview`, jamais directement depuis le navigateur.
- **Plateforme** : l’image fournie est Linux `amd64` (héritée de
  `nextpvr/nextpvr_amd64:stable`).
- **Aucun service hébergé** : voir [Auto-hébergement uniquement](#auto-hébergement-uniquement).

## Dépannage

- **`/artwork-portal/index.html` renvoie 404 / rien dans les journaux** : le module n’est pas
  chargé. Vérifiez que `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` contient `NextPVR.ArtworkPortal` dans
  l’environnement de NextPVR, que `NextPVR.ArtworkPortal.dll` est à côté de `NextPVRServer.dll` et
  que `NextPVRServer.deps.json` est patché
  (`dotnet PortalInstaller.dll patch-deps --check --deps …`). Redémarrez NextPVR après correction.
  Les lignes `[artwork-portal]` ne s’affichent qu’à la première requête au portail, car le runtime
  est créé paresseusement.
- **Mauvais dossiers dans le journal `[artwork-portal]`** : définissez
  `NEXTPVR_DATADIR_USERDATA` (par exemple `/config/`) et redémarrez. Les œuvres viennent de
  `<userData>/media/shows` ; les fichiers doivent suivre la nomenclature NextPVR (`.jpg` /
  `-catalog.xml`).
- **Boucle de connexion ou retour à la connexion NextPVR** : ouvrez le portail sur le même
  hôte/port et le même schéma que l’interface web de NextPVR, autorisez le cookie de session
  NextPVR, et gardez `/login.html` à la racine web de NextPVR (le pont de connexion du portail
  redirige vers `../login.html`). Si un reverse proxy réécrit chemins ou hôtes, assurez-vous que
  `/artwork-portal/…` et `/login.html` restent sur la même origine.
- **`403` sur les écritures** : les appels API directs exigent `X-Portal-Action: 1` (et un `Origin`
  correspondant au `Host` lorsqu’il est envoyé). Un reverse proxy qui change le `Host` sans changer
  l’`Origin` provoque ce refus. Si le message est « Portail en lecture seule », vérifiez
  `PORTAL_READ_ONLY` dans l’environnement du conteneur.
- **Grille TV indisponible** : vérifiez que `<userData>/npvr.db3` existe et contient la table
  `EPG_EVENT` avec des URLs `https://zpmc.tmsimg.com/assets/…` dans `md5` ; le diagnostic
  (`GET /api/diagnostics`, section `grid`) indique la présence de la base et le nombre d’événements
  et d’images exploitables.
- **TVTV.ca indisponible (artworks)** : activez et téléchargez le guide TVTV.ca dans
  **Settings → Guide**, puis vérifiez que `artwork-portal/tvtv.xml` existe ; le service bascule
  sinon sur les 48 prochaines heures de la grille TVTV.ca.
- **`413`** : fichier ou image distante supérieure à `MAX_UPLOAD_MB`.
- **`415`** : image qui n’est pas JPEG/PNG/WebP/GIF, corrompue, ou décodage JPEG impossible.
- **Échec d’import URL (`502`)** : le message indique la raison localisée (hôte introuvable,
  connexion refusée, problème de certificat TLS, statut HTTP distant, trop de redirections,
  délai dépassé…). Rappelez-vous que c’est le conteneur/le serveur NextPVR qui effectue le
  téléchargement : DNS, réseau et TLS doivent fonctionner de son côté.
- **Permission refusée** : l’utilisateur du processus NextPVR doit pouvoir écrire dans son dossier
  de données utilisateur (`media/shows/`, `artwork-portal-backups/`, `artwork-portal-cache/`).
- **Lien absent, ancienne interface ou NextPVR sans thème derrière Cloudflare/un CDN** : la
  version 2.5.0 utilise des URLs de ressources versionnées et des en-têtes CDN `no-store`. Si une
  ancienne réponse est encore en cache côté edge ou navigateur, purgez le cache de la zone pour
  l’hôte ou forcez un rechargement complet (Ctrl/Cmd+Shift+R) ; sinon vérifiez que le proxy
  transmet les pages `.html` racine (connexion, index, guide, lecteur, sous-pages de settings…),
  `/components/page-header.js` et `/artwork-portal/*` à NextPVR sans remplacer leurs en-têtes de
  cache.
- **NextPVR sans thème ou partiellement thémé** : rechargez complètement une fois et vérifiez que
  `/artwork-portal/theme-nextpvr.css?v=2.5.0` renvoie `200` sur le même hôte/port. Le thème cible
  le balisage de NextPVR v7.2 ; une future évolution de l’interface NextPVR pourra nécessiter une
  mise à jour de la feuille de style. Mettez `NPVR_THEME=off` pour comparer avec le thème Cyborg
  d’origine — seul le lien du thème est alors omis, le reste du module continue de fonctionner.
- **Images obsolètes dans NextPVR** : utilisez « Vider le cache thumbs » (ou `POST
  /api/cache/clear`) puis laissez NextPVR recharger l’œuvre.
- **Port incorrect dans Docker Compose** : mappez le port configuré dans NextPVR (`WebServer/Port`,
  8866 par défaut) ; le portail n’a pas de port séparé.

## Développement

```sh
./scripts/build-module.sh   # construit dist/NextPVR.ArtworkPortal.dll (affiche le SHA-256)
./scripts/test.sh           # lance la suite de tests (84 tests, sans framework externe)
docker build -t nextpvr-artwork-portal:2.5.0 .
```

Les deux scripts nécessitent le SDK .NET 10 (`dotnet` dans le `PATH`, ou
`DOTNET_BIN=/chemin/vers/dotnet`). La suite de tests fonctionne sans NextPVR ni Docker et couvre la
résolution et les replis de configuration (y compris `PORTAL_READ_ONLY`), la lecture/édition de
`catalog.xml`, la détection/dimensions/conversion/miniatures d’images (SkiaSharp, y compris le
rendu complet des quadrants), le scan/filtre/tri/pagination/détail/sert des artworks/vidage du
cache de la bibliothèque, les mutations (upload, conversion, mise à jour des catalog, sauvegardes,
import URL avec redirections et correspondance des raisons réseau, suppression, actions catalog,
élagage des sauvegardes, liste/restauration/annulation et validation stricte des sauvegardes), la
source Grille TV (normalisation des titres, validation d’URL, suggestions SQLite en lecture seule,
cas base/table absente ou corrompue, proxy d’aperçu et limites), le middleware (enregistrement du
hosting startup, startup filter, redirections et pont de connexion, ressources statiques et CSP,
authentification, CSRF/Origin, méthodes, lectures, écritures et limites, mode lecture seule,
diagnostic expurgé, API sauvegardes et grille, choix de langue, autorisation administrateur TMDB
navigateur et ancien mode), l’intégration à l’interface NextPVR (lien de navigation, entrée du
menu de gauche de Settings et lien du thème sur les pages HTML racine, interrupteur de thème et
idempotence, capture des réponses avec compression et gestion du cache conditionnel) et
l’installateur (idempotence/mise à niveau de `patch-deps`, CLI `install`). L’image Docker est
également validée de bout en bout contre NextPVR 7.2.0 (flux de connexion, uploads, miniatures,
import URL, suppression, actions catalog, sauvegardes et déconnexion).

```text
src/NextPVR.ArtworkPortal/          module chargé dans NextPVR
  HostingStartup.cs                 IHostingStartup, startup filter, routeur, auth/CSRF, ressources statiques
  ArtworkSearchService.cs           passerelle de recherche TVmaze/TMDB et normalisation des candidats
  TmdbSearchService.cs              proxy API TMDB avec jeton d’environnement ou stocké
  TmdbSettings.cs                   autorisation admin TMDB navigateur/ancien mode et stockage propriétaire du jeton
  GridSuggestionsService.cs         suggestions Grille TV (npvr.db3 en lecture seule), proxy d’aperçu et état grille
  DiagnosticsService.cs             rapport de diagnostic JSON expurgé
  NextPvrUi.cs                      injection à l’exécution du lien de navigation, de l’entrée Settings et du thème
  LibraryService.cs                 scan, recherche/filtres/pagination, envoi artworks/miniatures, vidage du cache
  MutationsService.cs               upload, import URL, suppression, actions catalog, sauvegardes, restauration/undo
  ImageTools.cs                     détection par signature, dimensions, conversion JPEG, miniatures
  XmlCatalog.cs                     lecture et édition de catalog.xml
  PortalConfig.cs                   résolution données/chemins/limites, lecture seule et journal de démarrage
  I18n.cs / PortalLog.cs            messages serveur FR/EN et journalisation
  PortalUtil.cs / HttpError.cs      utilitaires et type d’erreur
  wwwroot/                          interface bilingue embarquée (HTML/CSS/JS, sans build) et thème NextPVR
tools/PortalInstaller/              CLI install + patch-deps et patcheur de deps
tests/NextPVR.ArtworkPortal.Tests/  lanceur de tests et suites de tests
scripts/                            build-module.sh, test.sh
Dockerfile / compose.yaml           image NextPVR dérivée et exemple de pile Compose
```

## Licence

MIT — voir [LICENSE](LICENSE).

## Soutenir le projet

Si vous trouvez ce projet utile, vous pouvez soutenir son développement sur
[Buy Me a Coffee](https://buymeacoffee.com/nolipro).

## Artwork Portal 2.5.0

Voir `CHANGELOG.md`, `TMDB-SETUP.fr.md`, `ADMIN-TMDB.fr.md`, `MISE-A-JOUR-NEXTPVR.fr.md` et
`TMDB-ATTRIBUTION.md`. La démo de la recherche d’artworks est dans
[docs/Search_Online.mp4](docs/Search_Online.mp4).
