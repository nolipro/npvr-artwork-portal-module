# Mettre à jour NextPVR avec Artwork Portal

> **Option automatique (one-click)** : le script `scripts/update-stack.sh` réalise les mises à
> jour décrites dans ce document (module, image de base NextPVR ou les deux) avec sauvegarde
> automatique de la configuration et recréation du conteneur :
>
> ```sh
> ./scripts/update-stack.sh update-all --docker-context orbstack
> ./scripts/update-stack.sh check --docker-context orbstack
> ```
>
> Voir aussi :
> - [One-click update and guided installation script](README.md#one-click-update-and-guided-installation-script) (README anglais) et [Script de mise à jour en un clic et d'installation guidée](README.fr.md#script-de-mise-à-jour-en-un-clic-et-dinstallation-guidée) (README français) ;
> - guide générique pas à pas : [Installation et mise à jour (français)](docs/guide-installation-mise-a-jour-fr.md) · [HTML](docs/guide-installation-mise-a-jour-fr.html) · [Installation and updates (English)](docs/guide-installation-update-en.md) · [HTML](docs/guide-installation-update-en.html) ;
> - `./scripts/update-stack.sh --help`.

Ce tutoriel explique comment mettre à jour NextPVR lorsque le module **Artwork Portal** est
utilisé. La procédure dépend du mode d’installation :

- **Docker** : le module fait partie de l’image personnalisée `nextpvr-artwork-portal:<version>`.
  Il n’y a **pas de réinstallation manuelle** dans NextPVR ; il faut reconstruire l’image à partir
  de la nouvelle image officielle NextPVR, puis recréer le conteneur.
- **Installation native** : NextPVR peut remplacer ses fichiers et son
  `NextPVRServer.deps.json` lors de la mise à jour ; il faut alors réinstaller la DLL du module
  avec `PortalInstaller` et vérifier le patch des dépendances.

Dans les deux cas, les données utilisateur (configuration NextPVR, bibliothèque, artworks,
sauvegardes, cache et jeton TMDB stocké) restent dans le dossier de configuration NextPVR.

> **À ne pas faire en Docker** : ne remplacez pas l’image personnalisée par
> `nextpvr/nextpvr_amd64:stable` dans votre `docker-compose.yml` et ne lancez pas
> `docker compose pull` sur le service NextPVR : cela supprimerait le module. L’image officielle
> sert uniquement de base au `docker build`.

## Avant de commencer

Prérequis :

- Docker et Docker Compose ;
- le dépôt `npvr-artwork-portal-module` disponible localement ;
- votre fichier `docker-compose.yml` NextPVR existant et ses volumes actuels ;
- un peu d’espace disque pour l’ancienne et la nouvelle image.

Repérez les chemins et noms utilisés dans votre installation :

```sh
cd /chemin/vers/docker-tv
docker compose config --services          # nom du service, souvent « nextpvr »
docker compose ps                         # nom et image du conteneur actuel
```

Les exemples ci-dessous supposent :

- dépôt du module : `/chemin/vers/npvr-artwork-portal-module` ;
- pile Docker NextPVR : `/chemin/vers/docker-tv` ;
- service Compose : `nextpvr` ;
- conteneur : `nextpvrHostamd64Doc` ;
- dossier de configuration NextPVR : `./nextpvr/config` monté sur `/config` ;
- version actuelle du module : `2.5.0`.

Adaptez ces valeurs (et le chemin de votre volume `/config`) à votre installation.

## Sauvegardes et retour arrière

Avant de reconstruire l’image, sauvegardez votre configuration Compose et conservez l’image
actuelle sous un tag de secours :

```sh
cd /chemin/vers/docker-tv
cp -p docker-compose.yml "docker-compose.yml.backup-$(date +%Y%m%d-%H%M%S)"
docker tag nextpvr-artwork-portal:2.5.0 nextpvr-artwork-portal:2.5.0-rollback
```

Pour une sauvegarde complète du dossier de configuration NextPVR (celui monté sur `/config`),
arrêtez brièvement le conteneur, copiez le dossier, puis redémarrez-le :

```sh
cd /chemin/vers/docker-tv
docker compose stop nextpvr
cp -a nextpvr/config "nextpvr-config-backup-$(date +%Y%m%d-%H%M%S)"
docker compose start nextpvr
```

Ne copiez jamais de jeton, de fichier `.env` ou d’identifiants dans le dépôt Git ou dans un
message public.

## Mise à jour de NextPVR en Docker

### 1. Reconstruire l’image du portail avec la nouvelle base NextPVR

Placez-vous dans le dépôt du module. Si vous récupérez aussi une nouvelle version du module,
mettez d’abord le dépôt à jour (`git pull --ff-only`) et consultez les notes de version.

```sh
cd /chemin/vers/npvr-artwork-portal-module
docker build --platform linux/amd64 --pull -t nextpvr-artwork-portal:2.5.0 .
```

Ce que fait le build :

- `--pull` récupère la dernière image officielle `nextpvr/nextpvr_amd64:stable` ;
- le `Dockerfile` copie `NextPVR.ArtworkPortal.dll` dans `/app` ;
- il re-patche `NextPVRServer.deps.json` par rapport à la nouvelle base ;
- il définit `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal` ;
- `--platform linux/amd64` est nécessaire sur un hôte ARM (par exemple Apple Silicon) et sans
  effet indésirable sur un hôte x86_64.

Pour dériver d’un tag NextPVR précis plutôt que de `stable`, utilisez l’argument de build
`NEXTPVR_IMAGE` :

```sh
docker build --platform linux/amd64 --pull \
  --build-arg NEXTPVR_IMAGE=nextpvr/nextpvr_amd64:<tag-nextpvr> \
  -t nextpvr-artwork-portal:2.5.0 .
```

Le tag de l’image `nextpvr-artwork-portal:<version>` correspond à la version du **module
Artwork Portal**, pas à celle de NextPVR. Si vous installez une nouvelle version du module (par
exemple `2.5.0`), utilisez ce nouveau tag et mettez à jour `image:` dans votre
`docker-compose.yml` en conséquence.

### 2. Vérifier le fichier Compose

Dans `/chemin/vers/docker-tv/docker-compose.yml`, le service NextPVR doit toujours pointer vers
l’image personnalisée :

```yaml
services:
  nextpvr:
    image: nextpvr-artwork-portal:2.5.0
```

Conservez tous vos réglages existants : `container_name`, `platform`, `network_mode`, volumes,
ports, périphériques, `entrypoint` et variables d’environnement. La variable
`ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` doit contenir `NextPVR.ArtworkPortal` (elle est déjà
définie par l’image, mais peut aussi rester dans Compose).

### 3. Recréer le conteneur

```sh
cd /chemin/vers/docker-tv
docker compose up -d --no-deps --force-recreate nextpvr
```

`--force-recreate` garantit que le conteneur est bien recréé même si le tag de l’image n’a pas
changé mais que son contenu a été reconstruit.

### 4. Vérifier que le module est chargé

Vérifiez l’image, la DLL, le patch des dépendances et la variable d’environnement :

```sh
docker ps --filter name=nextpvrHostamd64Doc --format '{{.Names}}\t{{.Image}}\t{{.Status}}'
docker exec nextpvrHostamd64Doc test -f /app/NextPVR.ArtworkPortal.dll && echo "DLL OK"
docker exec nextpvrHostamd64Doc printenv ASPNETCORE_HOSTINGSTARTUPASSEMBLIES
docker exec nextpvrHostamd64Doc grep -q '"NextPVR.ArtworkPortal/2.5.0"' \
  /app/NextPVRServer.deps.json && echo "deps OK"
```

La ligne `deps OK` doit contenir la version du module installée. Ouvrez ensuite le portail dans
le navigateur :

- `http://<hôte-nextpvr>:8866/artwork-portal/index.html` (adaptez le port si nécessaire) ;
- ou connectez-vous à NextPVR puis cliquez sur **Artwork Portal** dans la navigation ou
  **Settings → Artwork Portal**.

La ligne de journal du module n’est écrite qu’à la première requête au portail (le runtime est
créé à la demande). Après avoir ouvert le portail, vérifiez les journaux :

```sh
docker logs --tail 80 nextpvrHostamd64Doc | grep '\[artwork-portal\]'
```

Vous devez voir une ligne du type :

```text
[artwork-portal] Artwork Portal module v2.5.0 loaded inside NextPVR (catalog 1.2)
```

Contrôles fonctionnels recommandés :

- la page d’accueil et les fiches d’œuvres s’ouvrent ;
- **Rechercher en ligne** (Smart Artwork Search) fonctionne, y compris la source **Grille TV**
  lorsqu’un guide TV est présent dans `npvr.db3` (aperçus et suggestions) ;
- **Settings → Channels** affiche des lignes bleu nuit lisibles (plus de bandes grises) ;
- la fenêtre **Sauvegardes** liste les sauvegardes, la restauration crée une sauvegarde
  `pre-restore` permettant de l’annuler, et le bouton **Supprimer** efface définitivement une
  sauvegarde après confirmation (sans toucher aux œuvres) ;
- le bouton **Diagnostic** produit un rapport JSON sans secret, copiable ;
- si `PORTAL_READ_ONLY` est activé, le bandeau **Lecture seule** s’affiche et les actions de
  modification sont désactivées ;
- la fenêtre **Crédits** affiche le titre `Artwork Portal` et la mention TMDB ;
- **Settings → Thème** permet toujours de basculer entre **Artwork Portal** et **NextPVR
  d’origine** ;
- si vous utilisiez TMDB, **Rechercher en ligne → Configurer TMDB** indique que le jeton est déjà
  configuré.

Une fois la mise à jour validée, vous pouvez supprimer l’image de secours :

```sh
docker image rm nextpvr-artwork-portal:2.5.0-rollback
```

### 5. En cas de problème : revenir à l’image précédente

```sh
docker tag nextpvr-artwork-portal:2.5.0-rollback nextpvr-artwork-portal:2.5.0
cd /chemin/vers/docker-tv
docker compose up -d --no-deps --force-recreate nextpvr
```

> **Attention** : si la nouvelle version de NextPVR a déjà migré des fichiers de configuration ou
> de données, restaurez aussi la sauvegarde du dossier `/config` correspondante avant de relancer
> l’ancienne image. Ne lancez pas une ancienne version de NextPVR sur une configuration migrée
> sans sauvegarde.

## Mise à jour de l’installation native

Une installation native ne bénéficie pas de l’image Docker : après une mise à jour de NextPVR
(qui peut remplacer les fichiers de l’application et `NextPVRServer.deps.json`), réinstallez la
DLL du module et re-patchez les dépendances :

```sh
cd /chemin/vers/npvr-artwork-portal-module

# 1. Construire le module -> dist/NextPVR.ArtworkPortal.dll
./scripts/build-module.sh

# 2. Construire l’outil de déploiement -> dist/installer/PortalInstaller.dll
dotnet publish tools/PortalInstaller/PortalInstaller.csproj -c Release -o dist/installer

# 3. Copier la DLL à côté de NextPVRServer.dll et patcher le deps.json
dotnet dist/installer/PortalInstaller.dll install \
  --source dist \
  --app-dir /chemin/vers/nextpvr \
  --deps /chemin/vers/nextpvr/NextPVRServer.deps.json
```

Vérifiez que le hosting startup est activé **dans l’environnement qui démarre NextPVR** (service
systemd, service Windows, script de lancement…), pas seulement dans un terminal :

```sh
export ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal
```

Si d’autres hosting startups sont déjà utilisés, ajoutez le module à la liste, séparé par `;` ou
une virgule, par exemple :

```sh
export ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=Autre.Startup;NextPVR.ArtworkPortal
```

Pour vérifier le patch sans modifier le fichier :

```sh
dotnet dist/installer/PortalInstaller.dll patch-deps \
  --check --deps /chemin/vers/nextpvr/NextPVRServer.deps.json
```

- code de sortie `0` : le fichier est déjà patché ;
- code de sortie `2` : le patch est nécessaire ;
- code de sortie `1` : erreur (fichier absent ou format inattendu).

Redémarrez ensuite NextPVR et ouvrez `/artwork-portal/index.html`.

## Mettre à jour uniquement le module Artwork Portal

Lorsqu’une nouvelle version du module est publiée sans changement de NextPVR :

1. récupérez la nouvelle version du dépôt et lisez les notes de version ;
2. reconstruisez l’image avec le tag de la nouvelle version du module, par exemple :
   ```sh
   docker build --platform linux/amd64 --pull -t nextpvr-artwork-portal:2.5.0 .
   ```
3. remplacez `image:` dans `docker-compose.yml` par
   `nextpvr-artwork-portal:2.5.0` ;
4. recréez le conteneur :
   ```sh
   docker compose up -d --no-deps --force-recreate nextpvr
   ```
5. validez le fonctionnement et conservez l’ancienne image sous un tag de secours jusqu’à la
   validation.

## Personnalisations locales

Si vous montez un script d’entrypoint local (par exemple `start-patched.sh`) qui ajuste des
fichiers de l’interface NextPVR au démarrage, ce script reste appliqué à chaque création du
conteneur. Après une mise à jour de NextPVR, vérifiez simplement que ses motifs et sélecteurs
correspondent toujours aux fichiers de la nouvelle version. Ne déplacez pas ces personnalisations
dans `/config` si elles doivent rester hors du dépôt ; gardez-les dans un fichier monté en lecture
seule.

## Dépannage après mise à jour

- **`/artwork-portal/index.html` renvoie 404** : le module n’est pas chargé. Vérifiez que
  l’image utilisée est bien `nextpvr-artwork-portal:<version>` et non l’image officielle, que
  `/app/NextPVR.ArtworkPortal.dll` existe, que `NextPVRServer.deps.json` contient
  `NextPVR.ArtworkPortal/<version>` et que `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` contient
  `NextPVR.ArtworkPortal`. Recréez le conteneur après correction.
- **Le build échoue pendant `patch-deps`** : NextPVR a peut-être changé la structure de son
  `deps.json`. Testez avec le tag NextPVR précédent (`--build-arg NEXTPVR_IMAGE=…`) et vérifiez
  si une version plus récente d’Artwork Portal est nécessaire.
- **NextPVR fonctionne mais son interface n’est plus thémée** : rechargez complètement la page
  (Ctrl/Cmd+Shift+R) et vérifiez que
  `/artwork-portal/theme-nextpvr.css?v=2.5.0` répond `200`. Une évolution majeure de l’interface
  NextPVR peut nécessiter une mise à jour du module. En attendant, définissez `NPVR_THEME=off`
  dans l’environnement et recréez le conteneur pour revenir au thème d’origine de NextPVR ; le
  portail reste accessible directement.
- **Les suggestions « Grille TV » sont indisponibles** : vérifiez que `/config/npvr.db3` existe et
  contient la table `EPG_EVENT` avec des URLs `https://zpmc.tmsimg.com/assets/…` dans `md5` ; le
  rapport **Diagnostic** (`GET /api/diagnostics`, section `grid`) indique la présence de la base et
  les compteurs d’événements et d’images exploitables.
- **Les écritures renvoient `403` « Portail en lecture seule »** : l’environnement du conteneur
  définit `PORTAL_READ_ONLY` (`1`, `true`, `yes` ou `on`). Retirez la variable et recréez le
  conteneur pour réactiver les modifications.
- **La configuration TMDB semble absente** : vérifiez que le volume `/config` est toujours monté
  et que `/config/artwork-portal/tmdb-token.txt` existe. Ne l’affichez pas dans un journal ou un
  message public ; au besoin, reconfigurez TMDB depuis **Rechercher en ligne → Configurer TMDB**
  avec le mot de passe administrateur NextPVR.
- **Le conteneur redémarre ou ne démarre pas** : consultez
  `docker compose logs --tail 100 nextpvr`. Si le problème est apparu juste après le build,
  revenez à l’image de secours et vérifiez la compatibilité du module avec la nouvelle base.

## Liste de contrôle rapide

- [ ] `docker-compose.yml` sauvegardé et ancienne image conservée sous un tag de secours ;
- [ ] dépôt du module à jour et notes de version consultées ;
- [ ] image reconstruite avec `docker build --platform linux/amd64 --pull` ;
- [ ] `image:` du Compose pointe toujours vers `nextpvr-artwork-portal:<version>` ;
- [ ] conteneur recréé avec `--force-recreate` ;
- [ ] DLL, `NextPVRServer.deps.json` et `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES` vérifiés ;
- [ ] portail ouvert et ligne `[artwork-portal]` présente dans les journaux ;
- [ ] Smart Artwork Search (dont Grille TV), Crédits, thème et configuration TMDB contrôlés ;
- [ ] grille Settings → Channels, Sauvegardes, Diagnostic et lecture seule contrôlés ;
- [ ] image de secours supprimée après validation.
