# Artwork Portal 2.5.0 — guide TVTV.ca automatique

## Import XMLTV automatique (2.5.11)

Artwork Portal 2.5.11 ajoute l'import automatique XMLTV tout en conservant les imports manuels JSON/XMLTV.

### Sources disponibles

- **Fichier serveur** : fichier XMLTV accessible au processus NextPVR dans un répertoire autorisé.
- **URL HTTPS** : téléchargement depuis un hôte explicitement autorisé.
- **Import manuel** : sélection d'un fichier JSON ou XMLTV depuis le navigateur.

Le nom du fichier importé est conservé et assaini (nom de base uniquement, extension `.xml` ou `.xmltv`) au lieu d’être remplacé systématiquement par `epg.xml`. Les noms réservés `tvtv.xml` et `gracenote.xml` sont neutralisés (`local-tvtv.xml`, `local-gracenote.xml`) pour ne jamais écraser les autres sources. Le fichier importé est affiché dans l’état du guide et utilisé pour le nom du téléchargement XMLTV. Pour une source automatique (fichier serveur ou URL HTTPS), un nom de base sûr est dérivé de l’emplacement sans exposer le chemin complet ni les paramètres d’URL. Les chaînes du guide local sont listées, sélectionnables et associables dans le panneau EPG comme celles de TVTV.ca et Gracenote.

Les chemins et hôtes autorisés sont configurés sur le serveur. Aucun chemin personnel n'est nécessaire dans la documentation.

### Configuration

1. Ouvrir NextPVR → Settings → Guide.
2. Sélectionner **Fichier local (JSON)** comme source du guide.
3. Activer la source.
4. Dans **Import XMLTV automatique**, choisir **Fichier accessible au serveur** ou **URL HTTPS autorisée**.
5. Saisir un emplacement autorisé.
6. Configurer une heure quotidienne au format `HH:mm`.
7. Définir le fuseau horaire IANA, par exemple `America/Toronto`.
8. Cliquer sur **Enregistrer le guide local**.

Le planificateur fonctionne en arrière-plan, même lorsque le navigateur est fermé.

### Actualisation et suivi

Le bouton **Actualiser maintenant** permet de lancer l'import sans attendre l'horaire prévu.

Le panneau affiche :
- Dernière tentative.
- Dernier succès.
- Prochaine exécution.
- État de l'import.
- Taille du guide XMLTV.

### Sécurité et compatibilité

- Fichiers locaux et hôtes HTTPS soumis à une liste d'autorisation.
- Taille maximale : **2 Mio pour JSON**, **64 Mio pour XMLTV**.
- Conservation des métadonnées et artworks XMLTV.
- Configurations TVTV.ca, Gracenote et source locale indépendantes.
- Aucun accès direct aux bases NextPVR ni modification des associations existantes.

### Validation

La version 2.5.11 a été validée avec 99 tests .NET et 5 tests JavaScript. Une exécution automatique a été confirmée à l'heure programmée dans un conteneur de test isolé.

---


Cette version ajoute un guide TV **facultatif, désactivé par défaut**, alimenté automatiquement par **TVTV.ca** (API JSON Gracenote/TVTV) selon le code postal canadien, le type de réception et le lineup choisi. Un import JSON local reste disponible comme source secondaire. Les vignettes de l’écran **Sauvegardes** restent inchangées.

## Configuration (source TVTV.ca)

1. Installer cette version **uniquement sur une instance de test** d’Artwork Portal 2.5.0 et ouvrir le portail avec une session NextPVR authentifiée.
2. Dans NextPVR, ouvrir **Settings → Guide** (`settings.html?tab=guide`) : le panneau **Guide TV / EPG** est intégré directement dans la page `/epg.html`, juste sous la section **Schedules Direct**. Il présente deux colonnes : à gauche le formulaire (case **Activer**, bouton **Guide TV (EPG)** ouvrant la fenêtre du portail `artwork-portal/index.html?open=epg`, source **TVTV.ca (automatique)** ou **Fichier local (JSON)**, code postal, type de réception, fournisseur / lineup, puis **Enregistrer et télécharger** et **Télécharger XMLTV**) ; à droite **Mise à jour automatique du guide** (heure quotidienne facultative) et la carte **État du guide** (progression, chaînes, émissions, période, dernière mise à jour, taille). Cocher **Activer** et laisser la source **TVTV.ca (automatique)**.
3. Saisir le **code postal canadien** (`J0J 1R0` ou `J0J1R0`) puis choisir le **type de réception** :
   - **Antenne** : le lineup OTA est déduit du code postal (`CAN-OTA{CP}-DEFAULT`, ex. `CAN-OTAJ0J1R0-DEFAULT`), sans autre saisie.
   - **Câble / Satellite / IPTV** : la liste des fournisseurs TVTV correspondant au code postal est chargée automatiquement ; sélectionner le lineup du fournisseur.
4. Cliquer **Enregistrer et télécharger**. La configuration est sauvegardée puis l’acquisition TVTV démarre immédiatement en arrière-plan : le panneau (ou la fenêtre du portail) affiche la progression (tranches de 6 h), puis le nombre de chaînes, d’émissions, la période couverte et la taille une fois le guide prêt.
5. Le guide est écrit dans `artwork-portal/tvtv.xml`. Dès que ce fichier existe, le panneau **inscrit automatiquement la source XMLTV dans NextPVR** (liste **EPG Sources**) via l’API NextPVR appelée avec la session du navigateur : `setting.epg.sources` vérifie si `XMLTV [/config/artwork-portal/tvtv.xml]` est déjà présent, sinon `setting.xmltv.addlineup` l’ajoute (chemin réel exposé par `GET api/epg/config` dans `tvtvXmltvPath`) et la liste **EPG Sources** de `/epg.html` est rafraîchie. Le bouton **Télécharger XMLTV** (`GET artwork-portal/api/epg/xmltv?source=tvtv`, session NextPVR requise) permet de récupérer le fichier ; ce n’est **pas** une URL publique pour l’ordonnanceur NextPVR. L’association des chaînes XMLTV aux chaînes NextPVR reste à faire dans **Settings → Channels** (le portail n’offre pas d’interface d’association). [Voir la procédure manuelle](#inscription-dans-nextpvr-epg-sources) si l’inscription automatique échoue.

Paramétrage persisté dans le dossier de données NextPVR sous `artwork-portal/epg-settings.json` (`AutoUpdateTime` au format `HH:mm`, `AutoUpdateTimeZone` identifiant IANA du navigateur) ; état de l’acquisition dans `artwork-portal/tvtv-status.json` (`LastAutoAttemptUtc` pour la planification). Un ancien fichier `epg-settings.json` sans ces champs se charge avec une planification vide. L’inscription de la source XMLTV passe par l’API du processus NextPVR (`setting.xmltv.addlineup`), qui persiste lui-même `config.xml` ; le module ne modifie jamais directement `config.xml`, `npvr.db3`, ni les identifiants de production. Une ancienne configuration `epg-settings.json` sans champ `Source` est migrée vers `tvtv` ; si elle est active en antenne, le lineup OTA est déduit et l’acquisition démarre à la première ouverture du panneau ou de la fenêtre, ou au premier appel `GET api/epg/config`.

## Inscription dans NextPVR (EPG Sources)

- **Automatique** : à l’ouverture du panneau `/epg.html` (ou de la fenêtre Guide TV du portail) et dès que `tvtv.xml` est disponible, le navigateur authentifié interroge `setting.epg.sources`, puis ajoute la source absente avec `setting.xmltv.addlineup&url=<tvtvXmltvPath>` et rafraîchit **EPG Sources**. Le panneau affiche « Source XMLTV ajoutée automatiquement… » ou « Source XMLTV inscrite… ».
- **Si l’ajout automatique échoue** (session sans droit d’administration, API NextPVR indisponible, portail en lecture seule) : le panneau affiche le chemin et la procédure manuelle. Dans NextPVR, ouvrir **Settings → Guide** (`settings.html?tab=guide`), section **EPG Sources**, cliquer **Add XMLTV Channel Lineup**, saisir le chemin affiché — par défaut `/config/artwork-portal/tvtv.xml` dans Docker — puis **Add Lineup**.
- Associer ensuite les chaînes dans **Settings → Channels** (modifier une chaîne pour choisir la source XMLTV et le mapping, ou **Advanced Tools → Auto Map**), puis laisser la mise à jour EPG de NextPVR importer le guide.

## Acquisition automatique

- Le guide couvre **14 jours par défaut** (1 à 15 jours acceptés par l’API), téléchargé par tranches de 6 h avec au plus 4 requêtes simultanées et 3 tentatives par tranche en cas d’erreur réseau ou HTTP 429/5xx.
- Le lookup des fournisseurs utilise `getPostalCodeProviders` (Canada) pour les modes câble, satellite et IPTV ; le mode antenne est synthétisé localement.
- Les réponses JSON sont converties en XMLTV : titres, sous-titres, descriptions, classification, saison/épisode, déduplication des chevauchements entre tranches.
- Les identifiants de chaînes XMLTV restent `tvtv.ca.{sourceId}` (ex. `tvtv.ca.73120`, `tvtv.ca.63040`) afin de conserver les associations configurées dans NextPVR (Settings → Channels).
- Le guide est jugé frais pendant **12 h** ; `GET api/epg/config` déclenche automatiquement une nouvelle acquisition s’il est absent, périmé ou associé à un autre lineup. Une sauvegarde de guide existante est remplacée atomiquement en fin d’acquisition.
- Limites : XML généré 192 Mio maximum, 5 000 chaînes et 500 000 émissions.

## Mise à jour automatique quotidienne

- Le champ **Mise à jour automatique du guide** (colonne de droite du panneau `/epg.html`, et aussi dans la fenêtre EPG du portail) accepte une heure `HH:mm` facultative. L’heure choisie est interprétée dans le **fuseau local du navigateur** (par ex. `America/Toronto`) ; cet identifiant IANA est enregistré avec la configuration pour que le serveur, souvent en UTC dans Docker, déclenche le téléchargement à l’heure murale choisie et suive les changements d’heure été/hiver. Si le fuseau est inconnu du serveur, l’heure locale du serveur est utilisée en repli.
- Un service d’arrière-plan (`TvtvAutoUpdateService`) intégré au processus NextPVR vérifie toutes les 15 secondes, même si aucune page n’est ouverte. Une fois l’heure quotidienne passée, il lance **une seule acquisition automatique par jour** si le guide n’a pas déjà été mis à jour depuis cette heure : un rafraîchissement manuel (bouton **Enregistrer et télécharger** ou ouverture de la page après 12 h) effectué **après** l’heure prévue compte comme mise à jour du jour et évite un second téléchargement ; s’il a lieu avant l’heure prévue, la planification télécharge quand même à l’heure choisie. En cas de serveur arrêté à l’heure prévue, l’acquisition est rattrapée le jour même dès le redémarrage.
- Un seul téléchargement à la fois : si une acquisition est déjà en cours, la planification attend le prochain contrôle. La règle de fraîcheur de 12 h continue de s’appliquer aux ouvertures de page ; la planification ne concerne que la source **TVTV.ca (automatique)**.
- L’heure et le fuseau sont validés côté serveur (`400` si invalide) et exposés par `GET/POST api/epg/config` (`autoUpdateTime`, `autoUpdateTimeZone`). Laisser le champ vide désactive la planification.

### API (session NextPVR requise)

| Méthode | Route | Rôle |
| --- | --- | --- |
| `GET` | `artwork-portal/api/epg/config` | Configuration, statut du guide (dont `tvtvXmltvPath` pour l’inscription dans **EPG Sources**) et déclenchement d’un rafraîchissement si nécessaire |
| `POST` | `artwork-portal/api/epg/config` | Enregistre la configuration et lance l’acquisition TVTV (en-têtes `X-Portal-Action: 1` et `Origin` requis) |
| `GET` | `artwork-portal/api/epg/providers?postalCode=…&reception=…` | Liste des lineups TVTV pour le code postal et le type de réception |
| `GET` | `artwork-portal/api/epg/xmltv?source=tvtv` | Téléchargement de `tvtv.xml` |
| `POST` | `artwork-portal/api/epg/import?source=local&filename=…` | Import manuel JSON/XMLTV avec conservation du nom de fichier assaini (source `local` active uniquement) |

Les écritures sont refusées en lecture seule (`PORTAL_READ_ONLY`) et sans les contrôles CSRF/origine.

## Source secondaire : import JSON local

La source **Fichier local (JSON)** reste disponible dans la fenêtre (panneau repliable) : activer le guide, choisir cette source, enregistrer, puis importer un fichier JSON ou XMLTV. Le guide généré porte le nom importé assaini (par défaut `artwork-portal/epg.xml` si aucun nom n’est fourni), est téléchargeable via `api/epg/xmltv?source=local`, et ses chaînes sont configurables dans le panneau EPG.

Le fichier `tests/fixtures/epg-fictif.json` est entièrement fictif ; c’est une donnée de test, pas une grille de TVTV.ca. Format attendu :

```json
{
  "channels": [{"id":"example.1","name":"Chaîne fictive"}],
  "programmes": [{
    "channel":"example.1",
    "start":"2026-12-25T19:30:00-05:00",
    "stop":"2026-12-25T20:00:00-05:00",
    "title":"Exemple fictif",
    "description":"Facultative",
    "category":"Info",
    "language":"fr"
  }]
}
```

Contraintes : horodatages ISO-8601 avec fuseau explicite, `stop > start`, ID de chaîne unique, références valides, 2 Mio maximum, 5 000 chaînes et 30 000 programmes maximum. Textes XML échappés; aucune donnée fournisseur ou programmation ajoutée par le convertisseur.

## Vignettes de sauvegardes

La fenêtre **Sauvegardes et restauration** présente la **miniature de la version sauvegardée** pour chaque entrée contenant une image JPG dans l'archive, à côté de la date, du nom et des fichiers. Les boutons **Restaurer** et **Supprimer** restent inchangés. Si une sauvegarde ne contient que `catalog.xml`, ou si l'image est illisible, un pictogramme neutre s'affiche. Aucun accès à une image vivante en guise de faux aperçu de sauvegarde.

Les miniatures sont générées à la demande via un endpoint authentifié; accès limité au fichier figurant dans le manifeste validé, sans traversal, sans symlinks d'image, et sans écriture dans l'archive. La photo d'origine n'est jamais modifiée.

## Tests et statut

- Tests C# : `dotnet run --project tests/NextPVR.ArtworkPortal.Tests` (**.NET 10 SDK requis**) — configuration/validation TVTV, lookup OTA, parsing des fournisseurs, conversion grille JSON → XMLTV, protections de l’API, planification quotidienne (`TvtvSchedule.IsDue`, validation/persistance de l’heure et du fuseau, API), inscription automatique de la source XMLTV dans NextPVR (`tvtvXmltvPath`, appels `setting.epg.sources` / `setting.xmltv.addlineup` dans le panneau et la fenêtre du portail), injection du panneau Guide et de son script dans `/epg.html`, vignettes et sauvegardes.
- Tests rapides JavaScript indépendants : `node tests/ui-backup-render.test.cjs` et `node tests/ui-backup-behavior.test.cjs` (simulation du rendu : image sauvegardée, placeholder, métadonnées, actions, lecture seule).
- Essai réel OTA `J0J 1R0` : 57 tranches de 6 h en ~17 s, 64 chaînes, ~33 200 émissions, ~13,3 Mio, couverture d’environ 14 jours.

## Limites connues

- L’acquisition dépend de la disponibilité et du format des endpoints TVTV/Gracenote ; en cas d’échec, le dernier guide valide est conservé et l’erreur s’affiche dans la fenêtre.
- Le lineup antenne (`CAN-OTA{CP}-DEFAULT`) est propre au code postal ; changer de zone ou de réception remplace le guide après confirmation par l’enregistrement.
- Les associations de chaînes se font uniquement dans NextPVR (**Settings → Channels**) : le portail ne modifie jamais directement `npvr.db3` ni `config.xml` (seule la source XMLTV est ajoutée via l’API NextPVR `setting.xmltv.addlineup`).
