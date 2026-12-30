# Artwork Portal for NextPVR — Installation and updates

> Generic guide for Docker Compose installations using the `scripts/update-stack.sh` script. Paths, service names, versions, and Docker contexts shown below are examples and must be adjusted for your setup.
>
> [Version française](guide-installation-mise-a-jour-fr.md) · [HTML version](guide-installation-update-en.html)

## Prerequisites

- A working Docker installation with the Docker Compose plugin (`docker compose`) and permissions to manage containers.
- A copy of the Artwork Portal repository containing `scripts/update-stack.sh` (or a release archive that includes the script).
- A NextPVR environment compatible with your selected Artwork Portal release.
- Sufficient storage for rebuilding images and keeping backups. Review the configuration and make an independent backup before changing a running instance.

The examples use the **current Docker context**. If you have multiple contexts (such as Docker Desktop, OrbStack, or Colima), check the active context with `docker context ls`, and append `--docker-context CONTEXT_NAME` to script commands when required. Docker inspection commands can use `docker --context CONTEXT_NAME ...`.

## 1. Obtain and prepare the script

Depending on the release, `update-stack.sh` may be available in the repository (`scripts/update-stack.sh`), in a release archive, or as a separate release attachment. Use documentation that matches the script version you are running.

From your local repository copy (adjust the path):

```bash
REPO_DIR="$HOME/projects/npvr-artwork-portal"
cd "$REPO_DIR"
chmod +x scripts/update-stack.sh
./scripts/update-stack.sh --help
```

## 2. Check the environment

The `check` subcommand inspects the environment before deployment:

```bash
./scripts/update-stack.sh check
```

Depending on the script version and the setup detected, the output may show the Compose stack directory, the NextPVR service, the `/config` mount, the web port (typically `8866`), language and theme settings, whether credential files exist, and the `/dev/dri` device for hardware transcoding on Linux.

The script may detect files such as `tmdb-token.txt` and `gracenote-credentials.json` under `/config/artwork-portal/`. **Do not share their contents in GitHub issues, public logs, or source control.**

If the stack is not detected automatically, consult the help output and supply the stack directory if needed:

```bash
./scripts/update-stack.sh check --stack-dir "$HOME/npvr-stack"
```

## 3. Update Artwork Portal

```bash
./scripts/update-stack.sh update-portal
```

In the script version described by the source guide, this action checks Git working-tree status, fetches remote references, reads the module version, backs up the Compose configuration and `/config`, rebuilds the derived `nextpvr-artwork-portal:<version>` image, and recreates the service without intentionally removing volumes. It also checks the module's NextPVR integration (assembly, dependencies, and hosting startup).

To select a specific tag, branch, or commit, replace `<release-tag>` with an existing reference, for example:

```bash
./scripts/update-stack.sh update-portal --portal-ref "<release-tag>"
```

The repository may need to have a clean working tree before the update: commit or stash tracked changes first.

## 4. Update the NextPVR base image

```bash
./scripts/update-stack.sh update-nextpvr
```

This action updates the base image and rebuilds the Artwork Portal image. The source guide uses `nextpvr/nextpvr_amd64:stable` as the default base image. Confirm that this repository, architecture, and tag fit your deployment before using them:

```bash
./scripts/update-stack.sh update-nextpvr \
  --base-image nextpvr/nextpvr_amd64:stable
```

For the derived stack described here, the Compose service uses `nextpvr-artwork-portal:<version>` instead of the unmodified NextPVR image. Preserve the mounts, ports, environment variables, and devices your instance needs.

## 5. Update both Artwork Portal and NextPVR

Use the combined script action to update both components:

```bash
./scripts/update-stack.sh update-all
```

This command rebuilds and redeploys the stack. Expect a temporary service interruption and verify your backups first.

## 6. Perform a new installation

These are **example paths**, not automatically detected paths. Start with a dry run:

```bash
# Preview without applying changes
./scripts/update-stack.sh install \
  --stack-dir "$HOME/npvr-stack" \
  --dry-run

# Non-interactive installation (after reviewing the settings)
./scripts/update-stack.sh install \
  --stack-dir "$HOME/npvr-stack" \
  --config-dir "$HOME/npvr-stack/nextpvr/config" \
  --yes
```

The script may suggest the following configuration:

| Item | Setting or check |
| --- | --- |
| Web port | Read from `config.xml` if present; commonly `8866`. |
| Language | `PORTAL_LANG`: generally `fr` if the host locale begins with `fr`, otherwise `en`; override with `--lang`. |
| Theme | Existing preference retained when available. |
| Volumes | `/config`, recordings, and live-TV buffer as required. |
| Network | `network_mode: host` may be suggested for tuner discovery; its behavior varies across Docker platforms. |
| Environment | Includes `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES`, `NEXTPVR_DATADIR_USERDATA`, `NPVR_CONTAINER_SHOWS`, and `GRACENOTE_SCRIPT_DIR`; defaults such as `MAX_UPLOAD_MB=25` and `BACKUP_KEEP=80` may vary by version. |
| Transcoding | Optional `/dev/dri` device access on a compatible Linux host. |

Review generated paths and mounts carefully. Do not publish a customized Compose file without first removing private information.

## 7. Backups and rollback

Before updates, the script described in the source guide normally creates a directory similar to:

```text
<stack-dir>/backups/artwork-portal-update-<YYYYMMDD-HHMMSS>/
├── docker-compose.yml
├── config/                  # copy of /config
└── container-inspect.json   # previous container metadata
```

Verify that the backup exists and is usable: depending on the deployment, data may be large and mounts may exist outside the backed-up directory. Backups may contain credentials and should remain private and access-restricted. The `--no-backup` option, if available, is not recommended.

Example: restore the Compose file (adapt before running):

```bash
STACK_DIR="$HOME/npvr-stack"
BACKUP_DIR="$STACK_DIR/backups/artwork-portal-update-YYYYMMDD-HHMMSS"
SERVICE_NAME="nextpvr"  # replace with the Compose service name

# Review differences before overwriting the current file
diff -u "$STACK_DIR/docker-compose.yml" "$BACKUP_DIR/docker-compose.yml"
# After reviewing, restore the Compose file
cp "$BACKUP_DIR/docker-compose.yml" "$STACK_DIR/docker-compose.yml"
# Verify the previous image still exists, then recreate the service
docker compose -f "$STACK_DIR/docker-compose.yml" up -d --force-recreate "$SERVICE_NAME"
```

To restore `config/`, **stop the service first**, keep a copy of the current state, and restore only the necessary data from a trusted backup. Restoring a backup can overwrite changes made since it was created.

## 8. Verify the deployment

Adjust the stack path and service name to match your Compose file:

```bash
STACK_DIR="$HOME/npvr-stack"
SERVICE_NAME="nextpvr"
docker compose -f "$STACK_DIR/docker-compose.yml" ps
docker compose -f "$STACK_DIR/docker-compose.yml" logs --tail=80 "$SERVICE_NAME" \
  | grep -i 'artwork-portal'
```

Look for a successful module load message and confirm the actual deployed version. Then check the web UI:

```text
http://<nextpvr-host>:8866/artwork-portal/index.html
```

Replace `<nextpvr-host>` and `8866` if your configuration differs. In NextPVR, also check **Settings → Guide** for the electronic program guide (EPG) and **Settings → Theme** for the theme. Depending on the installed version, the TVTV.ca and Gracenote providers may offer the actions “Save and download”, “Refresh guide”, and “Download XMLTV”.

## 9. Troubleshooting

| Symptom | Check or solution |
| --- | --- |
| `No deployed stack detected` | Supply the correct `--stack-dir` or `--docker-context`, and check your Compose file. |
| The script uses the wrong Docker engine | Inspect `docker context ls`, then select the intended context. |
| `update-portal` is rejected | Check for uncommitted tracked Git changes, then commit or stash them. |
| The service uses the unmodified NextPVR image | Check the derived image in `docker-compose.yml`; do not blindly overwrite an existing deployment. |
| Web port is not immediately reachable | Allow startup time and inspect the service logs. |
| Gracenote HTTP 429 error | Observe provider rate limits, wait before retrying, and avoid concurrent requests. |

For the exact options in **your script version**:

```bash
./scripts/update-stack.sh --help
```

---

**Publication note:** This document intentionally contains no personal paths, real hostnames, private container names, or claims about a particular deployment. Credential filenames appear only to identify files that must be protected. The behaviors described originate from the Artwork Portal 2.5.6 source tutorial; validate them against the actual script and distributed release before publishing or using in production.
