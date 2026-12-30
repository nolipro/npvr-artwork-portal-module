# Artwork Portal pour NextPVR — Installation et mise à jour

> Guide générique pour les installations avec Docker Compose et le script `scripts/update-stack.sh`. Les chemins, noms de services, versions et contextes Docker présentés ci-dessous sont des exemples à adapter à votre environnement.
>
> [English version](guide-installation-update-en.md) · [Version HTML](guide-installation-mise-a-jour-fr.html)

## Prérequis

- Une installation Docker avec le greffon Docker Compose (`docker compose`) et les droits nécessaires pour gérer les conteneurs.
- Une copie du dépôt Artwork Portal contenant `scripts/update-stack.sh` (ou une archive de version contenant ce script).
- Un environnement NextPVR compatible avec la version d'Artwork Portal sélectionnée.
- Un espace de stockage suffisant pour reconstruire l'image et conserver des sauvegardes. Vérifiez la configuration et faites votre propre sauvegarde avant toute opération sur une instance utilisée.

Les exemples utilisent le **contexte Docker courant**. Sur une machine avec plusieurs contextes (par exemple Docker Desktop, OrbStack ou Colima), vérifiez le contexte actif avec `docker context ls`, puis ajoutez `--docker-context NOM_DU_CONTEXTE` aux commandes du script si nécessaire. Les commandes Docker de vérification peuvent utiliser `docker --context NOM_DU_CONTEXTE ...`.

## 1. Obtenir et préparer le script

Selon la distribution de la version choisie, `update-stack.sh` peut se trouver dans le dépôt (`scripts/update-stack.sh`), dans une archive de publication ou comme fichier joint à une release. Assurez-vous d'utiliser la documentation correspondant à la version du script.

Depuis votre copie locale du dépôt (adaptez le chemin) :

```bash
REPO_DIR="$HOME/projects/npvr-artwork-portal"
cd "$REPO_DIR"
chmod +x scripts/update-stack.sh
./scripts/update-stack.sh --help
```

## 2. Vérifier l'environnement

La sous-commande `check` sert à inspecter l'environnement avant le déploiement :

```bash
./scripts/update-stack.sh check
```

Selon la version du script et la configuration trouvée, elle peut signaler le dossier de la pile Compose, le service NextPVR, le montage `/config`, le port Web (habituellement `8866`), les réglages de langue et de thème, la présence de fichiers d'identifiants et, sous Linux, le périphérique `/dev/dri` pour le transcodage.

Le script peut détecter la présence de fichiers tels que `tmdb-token.txt` et `gracenote-credentials.json` sous `/config/artwork-portal/`. **Ne copiez pas leur contenu dans une issue GitHub, dans les journaux publiés ou dans le dépôt.**

Si la pile n'est pas détectée automatiquement, consultez l'aide et indiquez au besoin son dossier :

```bash
./scripts/update-stack.sh check --stack-dir "$HOME/npvr-stack"
```

## 3. Mettre à jour Artwork Portal

```bash
./scripts/update-stack.sh update-portal
```

Dans la version du script décrite par ce guide, cette action vérifie l'état du dépôt Git, récupère les références distantes, lit la version du module, sauvegarde la configuration et le fichier Compose, reconstruit l'image dérivée `nextpvr-artwork-portal:<version>` et recrée le service sans suppression volontaire des volumes. Elle vérifie également l'intégration du module à NextPVR (assemblage, dépendances et hosting startup).

Pour utiliser un tag, une branche ou un commit précis, remplacez `<release-tag>` par une référence existante, par exemple :

```bash
./scripts/update-stack.sh update-portal --portal-ref "<release-tag>"
```

Le dépôt peut devoir être propre avant la mise à jour : commitez ou mettez de côté vos modifications suivies avant d'exécuter la commande.

## 4. Mettre à jour l'image de base NextPVR

```bash
./scripts/update-stack.sh update-nextpvr
```

Cette action actualise l'image de base et reconstruit l'image d'Artwork Portal. Le guide d'origine utilise `nextpvr/nextpvr_amd64:stable` comme image de base par défaut. Vérifiez que ce dépôt, cette architecture et ce tag conviennent à votre installation avant de les utiliser :

```bash
./scripts/update-stack.sh update-nextpvr \
  --base-image nextpvr/nextpvr_amd64:stable
```

Dans la pile dérivée décrite ici, le service Compose utilise l'image `nextpvr-artwork-portal:<version>` plutôt que l'image NextPVR non modifiée. Conservez les montages, ports, variables et périphériques nécessaires à votre instance.

## 5. Mettre à jour le module et NextPVR

Pour exécuter les deux mises à jour avec le script :

```bash
./scripts/update-stack.sh update-all
```

Cette commande reconstruit et redéploie la pile : prévoyez une interruption temporaire du service et vérifiez les sauvegardes avant de l'exécuter.

## 6. Effectuer une nouvelle installation

Les chemins ci-dessous sont **des exemples**, pas des chemins détectés automatiquement. Commencez par une simulation :

```bash
# Prévisualisation sans application des changements
./scripts/update-stack.sh install \
  --stack-dir "$HOME/npvr-stack" \
  --dry-run

# Installation non interactive (après vérification des paramètres)
./scripts/update-stack.sh install \
  --stack-dir "$HOME/npvr-stack" \
  --config-dir "$HOME/npvr-stack/nextpvr/config" \
  --yes
```

La configuration proposée par le script peut comprendre :

| Élément | Réglage ou contrôle |
| --- | --- |
| Port Web | Lu dans `config.xml` si disponible ; généralement `8866`. |
| Langue | `PORTAL_LANG` : généralement `fr` si la langue de l'hôte commence par `fr`, sinon `en` ; personnalisable avec `--lang`. |
| Thème | Préférence existante conservée si elle est disponible. |
| Volumes | `/config`, enregistrements et répertoire tampon TV selon les besoins. |
| Réseau | `network_mode: host` peut être proposé pour certains besoins de découverte de tuners ; son comportement varie selon la plateforme Docker. |
| Variables | Notamment `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES`, `NEXTPVR_DATADIR_USERDATA`, `NPVR_CONTAINER_SHOWS`, `GRACENOTE_SCRIPT_DIR` ; des valeurs par défaut comme `MAX_UPLOAD_MB=25` et `BACKUP_KEEP=80` peuvent varier selon la version. |
| Transcodage | Accès éventuel à `/dev/dri` sur un hôte Linux compatible. |

Vérifiez attentivement les chemins et montages générés. Ne publiez pas vos fichiers Compose personnalisés sans retirer les informations privées.

## 7. Sauvegardes et retour arrière

Avant les mises à jour, le script décrit dans le guide d'origine crée normalement un dossier du type :

```text
<stack-dir>/backups/artwork-portal-update-<YYYYMMDD-HHMMSS>/
├── docker-compose.yml
├── config/                  # copie de /config
└── container-inspect.json   # métadonnées du conteneur précédent
```

Vérifiez que la sauvegarde existe et qu'elle est exploitable : selon votre installation, les données peuvent être volumineuses et les montages peuvent être situés hors du dossier sauvegardé. Les sauvegardes peuvent contenir des identifiants et doivent rester privées, avec des permissions restrictives. L'option `--no-backup`, si disponible, est déconseillée.

Exemple de restauration du fichier Compose (à adapter) :

```bash
STACK_DIR="$HOME/npvr-stack"
BACKUP_DIR="$STACK_DIR/backups/artwork-portal-update-YYYYMMDD-HHMMSS"
SERVICE_NAME="nextpvr"  # remplacer par le nom du service Compose

# Examiner les différences avant d'écraser le fichier courant
diff -u "$STACK_DIR/docker-compose.yml" "$BACKUP_DIR/docker-compose.yml"
# Après validation, restaurer le fichier Compose
cp "$BACKUP_DIR/docker-compose.yml" "$STACK_DIR/docker-compose.yml"
# Vérifier que l'image précédente existe toujours, puis recréer le service
docker compose -f "$STACK_DIR/docker-compose.yml" up -d --force-recreate "$SERVICE_NAME"
```

Pour restaurer `config/`, **arrêtez d'abord le service**, conservez une copie de l'état courant et restaurez uniquement les données nécessaires depuis une sauvegarde fiable. Une restauration peut annuler des modifications effectuées depuis la sauvegarde.

## 8. Vérifier le déploiement

Adaptez le chemin de la pile et le nom du service aux valeurs de votre fichier Compose :

```bash
STACK_DIR="$HOME/npvr-stack"
SERVICE_NAME="nextpvr"
docker compose -f "$STACK_DIR/docker-compose.yml" ps
docker compose -f "$STACK_DIR/docker-compose.yml" logs --tail=80 "$SERVICE_NAME" \
  | grep -i 'artwork-portal'
```

Recherchez une indication de chargement du module et contrôlez la version réellement déployée. Vérifiez ensuite l'interface Web :

```text
http://<hote-nextpvr>:8866/artwork-portal/index.html
```

Remplacez `<hote-nextpvr>` et `8866` si votre configuration diffère. Dans NextPVR, vérifiez aussi **Settings → Guide** pour le guide électronique (EPG) et **Settings → Theme** pour le thème. Selon la version installée, les fournisseurs TVTV.ca et Gracenote peuvent proposer les actions « Enregistrer et télécharger », « Actualiser le guide » et « Télécharger XMLTV ».

## 9. Dépannage

| Symptôme | Vérification ou correction |
| --- | --- |
| `No deployed stack detected` | Définissez le bon `--stack-dir` ou `--docker-context` ; vérifiez le fichier Compose. |
| Le script utilise le mauvais moteur Docker | Contrôlez `docker context ls` puis choisissez le contexte voulu. |
| `update-portal` est refusé | Cherchez des modifications Git suivies non commitées, puis commitez-les ou mettez-les de côté. |
| Le service pointe vers l'image NextPVR non modifiée | Vérifiez l'image dérivée dans `docker-compose.yml` ; ne remplacez pas aveuglément la configuration existante. |
| Le port Web ne répond pas immédiatement | Attendez l'initialisation et consultez les journaux du service. |
| Erreur Gracenote HTTP 429 | Respectez les limites de requêtes du fournisseur, attendez avant de réessayer et évitez les acquisitions simultanées. |

Pour les options exactes de **votre version** du script :

```bash
./scripts/update-stack.sh --help
```

---

**Note de publication :** Ce document ne contient volontairement ni chemin personnel, ni nom d'hôte réel, ni nom de conteneur privé, ni référence à un déploiement particulier. Les noms de fichiers d'identifiants servent uniquement à identifier les fichiers à protéger. Les comportements décrits proviennent du guide initial relatif à Artwork Portal 2.5.6 ; validez-les avec le code du script et la version distribuée avant publication ou utilisation en production.
