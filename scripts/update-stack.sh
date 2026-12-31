#!/usr/bin/env bash
# One-click updater / installer for a NextPVR Artwork Portal Docker Compose stack.
# - Updates the module checkout (commit/tag) and/or the NextPVR base image.
# - Preserves the existing Compose configuration, volumes and /config data.
# - Creates a timestamped backup of the Compose file and configuration before changes.
# - Suggests environment-aware settings and can create a fresh Compose stack.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
DEFAULT_REPO_DIR="$(cd "$SCRIPT_DIR/.." && pwd -P)"
DOCKER_CONTEXT="${DOCKER_CONTEXT:-}"
BASE_IMAGE="nextpvr/nextpvr_amd64:stable"
PORTAL_REF="main"
STACK_DIR=""
REPO_DIR="$DEFAULT_REPO_DIR"
COMPOSE_FILE=""
SERVICE=""
CONFIG_DIR=""
CONTAINER_NAME=""
LANG_OVERRIDE=""
DRY_RUN=0
ASSUME_YES=0
BACKUP=1
PULL_BASE=1
FORCE=0
COMMAND=""

usage() {
    cat <<'EOF'
Usage: scripts/update-stack.sh <command> [options]

Commands:
  check            Show environment, detected stack and suggested settings (read-only).
  update-portal    Update the Artwork Portal repository to a commit/ref and redeploy the image.
  update-nextpvr   Pull a new NextPVR base image, rebuild the custom image and redeploy.
  update-all       Update the portal checkout and the NextPVR base image in one operation.
  install          Create a new Docker Compose stack with environment-aware suggested settings.

Options:
  --repo-dir DIR          Artwork Portal repository (default: parent of this script).
  --stack-dir DIR         Directory containing the NextPVR docker-compose.yml.
  --compose-file FILE     Explicit Compose file path.
  --service NAME          Compose service name (auto-detected).
  --config-dir DIR        NextPVR configuration directory mounted at /config.
  --container-name NAME   Container name for a new installation.
  --portal-ref REF        Git branch/tag/commit for update-portal (default: main).
  --base-image IMAGE      NextPVR base image (default: nextpvr/nextpvr_amd64:stable).
  --lang fr|en            PORTAL_LANG for a new installation.
  --docker-context NAME   Docker context (for example: orbstack).
  --no-pull               Do not pull the NextPVR base image while rebuilding.
  --no-backup             Skip the configuration/Compose backup (not recommended).
  --yes, -y               Non-interactive: accept suggested settings.
  --force                 Allow overwriting an existing compose file on install.
  --dry-run               Print actions without changing anything.
  -h, --help              Show this help.

Environment:
  SUPPORT_DIALOG=0        Skip the optional macOS support reminder dialog.

Examples:
  ./scripts/update-stack.sh update-portal --stack-dir /path/to/your/docker-stack --docker-context orbstack
  ./scripts/update-stack.sh update-nextpvr --stack-dir /path/to/your/docker-stack --docker-context orbstack
  ./scripts/update-stack.sh update-all --stack-dir /path/to/your/docker-stack --docker-context orbstack
  ./scripts/update-stack.sh install --stack-dir "$HOME/npvr-stack" --config-dir /path/to/nextpvr/config --yes
  ./scripts/update-stack.sh check --stack-dir /path/to/your/docker-stack --docker-context orbstack

The script never deletes or overwrites the NextPVR /config directory. Before an update it
copies the Compose file and /config to <stack-dir>/backups/artwork-portal-update-<timestamp>/.
EOF
}

log()  { printf '[artwork-portal-update] %s\n' "$*"; }
warn() { printf '[artwork-portal-update] WARNING: %s\n' "$*" >&2; }
fail() { printf '[artwork-portal-update] ERROR: %s\n' "$*" >&2; exit 1; }

show_support_prompt() {
    local url="https://buymeacoffee.com/nolipro"
    local link="$url"
    if [ -t 1 ] && [ "${TERM:-}" != "dumb" ]; then
        link="$(printf '\033]8;;%s\033\\%s\033]8;;\033\\' "$url" "$url")"
    fi
    printf '\n'
    if [ -t 1 ] && [ "${TERM:-}" != "dumb" ]; then
        printf '  \033[43m\033[30m\033[1m ☕ Buy Me a Coffee \033[0m  \033[1mSoutenir Artwork Portal / Support Artwork Portal\033[0m\n'
    else
        printf '  [☕ Buy Me a Coffee] Soutenir Artwork Portal / Support Artwork Portal\n'
    fi
    printf '  FR : Merci d’utiliser Artwork Portal ! Si le projet vous aide, vous pouvez soutenir son développement : %s\n' "$link"
    printf '  EN : Thanks for using Artwork Portal! If it helps you, you can support its development: %s\n' "$link"
    printf '  Lien / Link : %s\n' "$url"
    if [ "${SUPPORT_DIALOG:-1}" = 1 ] && [ "$ASSUME_YES" != 1 ] && [ -t 0 ] && [ -t 1 ] && [ "$DRY_RUN" = 0 ] && command -v osascript >/dev/null 2>&1; then
        local answer
        answer="$(osascript <<'APPLESCRIPT' 2>/dev/null || true
display dialog "☕ Buy Me a Coffee — Soutenir Artwork Portal / Support Artwork Portal\n\nMerci d’utiliser Artwork Portal ! Si le projet vous est utile, vous pouvez soutenir son développement.\nThanks for using Artwork Portal! If it helps you, you can support its development.\n\nhttps://buymeacoffee.com/nolipro" buttons {"Plus tard / Later", "☕ Buy Me a Coffee"} default button "☕ Buy Me a Coffee" with title "Artwork Portal" giving up response
button returned of result
APPLESCRIPT
)"
        case "$answer" in
            *"Buy Me a Coffee"*) open "$url" >/dev/null 2>&1 || true ;;
        esac
    fi
}

while [ $# -gt 0 ]; do
    case "$1" in
        check|update-portal|update-nextpvr|update-all|install)
            [ -z "$COMMAND" ] || fail "Multiple commands specified"
            COMMAND="$1"; shift ;;
        --repo-dir) REPO_DIR="${2:?}"; shift 2 ;;
        --stack-dir) STACK_DIR="${2:?}"; shift 2 ;;
        --compose-file) COMPOSE_FILE="${2:?}"; shift 2 ;;
        --service) SERVICE="${2:?}"; shift 2 ;;
        --config-dir) CONFIG_DIR="${2:?}"; shift 2 ;;
        --container-name) CONTAINER_NAME="${2:?}"; shift 2 ;;
        --portal-ref) PORTAL_REF="${2:?}"; shift 2 ;;
        --base-image) BASE_IMAGE="${2:?}"; shift 2 ;;
        --lang) LANG_OVERRIDE="${2:?}"; shift 2 ;;
        --docker-context) DOCKER_CONTEXT="${2:?}"; shift 2 ;;
        --no-pull) PULL_BASE=0; shift ;;
        --no-backup) BACKUP=0; shift ;;
        --yes|-y) ASSUME_YES=1; shift ;;
        --force) FORCE=1; shift ;;
        --dry-run) DRY_RUN=1; shift ;;
        -h|--help) usage; exit 0 ;;
        *) fail "Unknown argument: $1 (use --help)" ;;
    esac
done

[ -n "$COMMAND" ] || { usage; exit 1; }

if [ -n "$DOCKER_CONTEXT" ]; then
    DOCKER=(docker --context "$DOCKER_CONTEXT")
else
    DOCKER=(docker)
fi

run_docker() {
    if [ "$DRY_RUN" = 1 ]; then
        printf '[dry-run] docker'
        for arg in "${DOCKER[@]:1}"; do printf ' %q' "$arg"; done
        for arg in "$@"; do printf ' %q' "$arg"; done
        printf '\n'
        return 0
    fi
    "${DOCKER[@]}" "$@"
}


command -v docker >/dev/null 2>&1 || fail "docker command not found"
if [ "$DRY_RUN" = 0 ]; then
    "${DOCKER[@]}" version >/dev/null 2>&1 || fail "Docker is not reachable for context '${DOCKER_CONTEXT:-default}'"
fi

# Resolve defaults without touching the filesystem.
REPO_DIR="$(cd "$REPO_DIR" 2>/dev/null && pwd -P || printf '%s' "$REPO_DIR")"
if [ -z "$STACK_DIR" ]; then
    # Prefer the Compose project of an existing Artwork Portal container
    # (Docker Compose labels), so one-click updates target the live stack.
    detected_c=""
    detected_wd=""
    detected_cf=""
    while IFS= read -r cname; do
        [ -n "$cname" ] || continue
        cimg="$("${DOCKER[@]}" inspect -f '{{.Config.Image}}' "$cname" 2>/dev/null || true)"
        case "$cimg" in
            nextpvr-artwork-portal:*)
                detected_wd="$("${DOCKER[@]}" inspect -f '{{index .Config.Labels "com.docker.compose.project.working_dir"}}' "$cname" 2>/dev/null || true)"
                detected_cf="$("${DOCKER[@]}" inspect -f '{{index .Config.Labels "com.docker.compose.project.config_files"}}' "$cname" 2>/dev/null || true)"
                if [ -n "$detected_wd" ] || [ -n "$detected_cf" ]; then
                    detected_c="$cname"
                    break
                fi
                ;;
        esac
    done <<EOC
$("${DOCKER[@]}" ps -a --format '{{.Names}}' 2>/dev/null || true)
EOC
    if [ -n "$detected_c" ]; then
        if [ -n "$detected_wd" ]; then
            STACK_DIR="$detected_wd"
        elif [ -n "$detected_cf" ]; then
            detected_cf="${detected_cf%%,*}"
            STACK_DIR="$(dirname "$detected_cf")"
        fi
        if [ -z "$COMPOSE_FILE" ] && [ -n "$detected_cf" ]; then
            detected_cf="${detected_cf%%,*}"
            COMPOSE_FILE="$detected_cf"
        fi
    fi
fi
[ -n "$STACK_DIR" ] || STACK_DIR="$PWD"
STACK_DIR="$(cd "$STACK_DIR" 2>/dev/null && pwd -P || printf '%s' "$STACK_DIR")"
if [ -z "$COMPOSE_FILE" ]; then
    if [ -f "$STACK_DIR/docker-compose.yml" ]; then
        COMPOSE_FILE="$STACK_DIR/docker-compose.yml"
    elif [ -f "$STACK_DIR/compose.yaml" ]; then
        COMPOSE_FILE="$STACK_DIR/compose.yaml"
    else
        COMPOSE_FILE="$STACK_DIR/docker-compose.yml"
    fi
fi
if [ "$COMMAND" != "install" ] && [ "$STACK_DIR" = "$REPO_DIR" ]; then
    fail "No deployed stack detected. Specify --stack-dir <directory> (or --docker-context orbstack) so the updater does not target the repository's example compose.yaml."
fi

detect_config_dir() {
    if [ -n "$CONFIG_DIR" ]; then
        printf '%s\n' "$CONFIG_DIR"
        return
    fi
    local candidate
    for candidate in \
        "$STACK_DIR/nextpvr/config" \
        "$STACK_DIR/config" \
        "$STACK_DIR/nextpvr-config"
    do
        if [ -d "$candidate" ]; then
            printf '%s\n' "$candidate"
            return
        fi
    done
    # Try the /config bind source from an existing Compose file.
    if [ -f "$COMPOSE_FILE" ]; then
        local source
        source="$(awk '
            /^[[:space:]]*-[[:space:]]*/ {
                line=$0
                sub(/^[[:space:]]*-[[:space:]]*/, "", line)
                sub(/^["'\'']/, "", line)
                sub(/["'\'']$/, "", line)
                if (line ~ /:\/config(:|$)/) {
                    sub(/:\/config(:|$).*/, "", line)
                    print line
                    exit
                }
            }' "$COMPOSE_FILE" 2>/dev/null || true)"
        if [ -n "$source" ] && [ -d "$source" ]; then
            printf '%s\n' "$source"
            return
        fi
    fi
    printf '%s\n' "$STACK_DIR/nextpvr/config"
}
CONFIG_DIR="$(detect_config_dir)"

read_port() {
    local cfg="$CONFIG_DIR/config.xml"
    if [ -f "$cfg" ]; then
        local p
        p="$(sed -n 's:.*<Port>\([0-9][0-9]*\)</Port>.*:\1:p' "$cfg" | head -1)"
        [ -n "$p" ] && { printf '%s\n' "$p"; return; }
    fi
    printf '8866\n'
}
PORT="$(read_port)"

read_lang() {
    if [ -n "$LANG_OVERRIDE" ]; then
        case "$LANG_OVERRIDE" in
            fr|en) printf '%s\n' "$LANG_OVERRIDE" ;;
            *) fail "--lang must be fr or en" ;;
        esac
        return
    fi
    local value="${LC_ALL:-${LC_MESSAGES:-${LANG:-}}}"
    value="$(printf '%s' "$value" | tr '[:upper:]' '[:lower:]')"
    case "$value" in
        fr*) printf 'fr\n' ;;
        *) printf 'en\n' ;;
    esac
}
SUGGESTED_LANG="$(read_lang)"

read_theme() {
    local pref="$CONFIG_DIR/artwork-portal-theme.txt"
    if [ -f "$pref" ]; then
        local value
        value="$(tr -d '[:space:]' < "$pref" | tr '[:upper:]' '[:lower:]')"
        case "$value" in
            artwork|original) printf '%s\n' "$value"; return ;;
        esac
    fi
    printf 'artwork (default)\n'
}

read_module_version() {
    local csproj="$REPO_DIR/src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj"
    [ -f "$csproj" ] || fail "Module project not found: $csproj"
    local version
    local dotnet_bin="${DOTNET_BIN:-${DOTNET:-dotnet}}"
    command -v "$dotnet_bin" >/dev/null 2>&1 || fail "dotnet CLI not found: $dotnet_bin"
    version="$("$dotnet_bin" msbuild "$csproj" -getProperty:Version)" || fail "Unable to evaluate module version"
    [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || fail "Invalid module version: $version"
    [ -n "$version" ] || fail "Unable to read module version from $csproj"
    printf '%s\n' "$version"
}
MODULE_VERSION="$(read_module_version)"
IMAGE_TAG="nextpvr-artwork-portal:$MODULE_VERSION"

service_name() {
    if [ -n "$SERVICE" ]; then
        printf '%s\n' "$SERVICE"
        return
    fi
    if [ -f "$COMPOSE_FILE" ]; then
        local detected
        detected="$(cd "$STACK_DIR" && "${DOCKER[@]}" compose -f "$COMPOSE_FILE" config --services 2>/dev/null | head -1 || true)"
        if [ -n "$detected" ]; then
            printf '%s\n' "$detected"
            return
        fi
    fi
    printf 'nextpvr\n'
}

container_name() {
    if [ -n "$CONTAINER_NAME" ]; then
        printf '%s\n' "$CONTAINER_NAME"
        return
    fi
    if [ -f "$COMPOSE_FILE" ]; then
        local detected
        detected="$(awk '/^[[:space:]]*container_name:[[:space:]]*/ { sub(/^[^:]*:[[:space:]]*/, ""); gsub(/["'\'']/, ""); print; exit }' "$COMPOSE_FILE" 2>/dev/null || true)"
        if [ -n "$detected" ]; then
            printf '%s\n' "$detected"
            return
        fi
    fi
    service_name
}

show_environment() {
    local arch context theme
    arch="$(uname -m)"
    context="${DOCKER_CONTEXT:-$("${DOCKER[@]}" context show 2>/dev/null || printf 'default')}"
    theme="$(read_theme)"
    printf '\n=== Suggested settings ===\n'
    printf 'Repository              : %s\n' "$REPO_DIR"
    printf 'Module version          : %s\n' "$MODULE_VERSION"
    printf 'Image                   : %s\n' "$IMAGE_TAG"
    printf 'NextPVR base image      : %s\n' "$BASE_IMAGE"
    printf 'Docker context          : %s\n' "$context"
    printf 'Host architecture       : %s (build uses --platform linux/amd64)\n' "$arch"
    printf 'Stack directory         : %s\n' "$STACK_DIR"
    printf 'Compose file            : %s\n' "$COMPOSE_FILE"
    printf 'NextPVR config (/config): %s%s\n' "$CONFIG_DIR" "$([ -d "$CONFIG_DIR" ] && printf ' (existing)' || printf ' (new)')"
    printf 'NextPVR web port        : %s\n' "$PORT"
    printf 'Suggested PORTAL_LANG   : %s\n' "$SUGGESTED_LANG"
    printf 'Theme preference        : %s\n' "$theme"
    printf 'Recommended environment : ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal\n'
    printf '                          NEXTPVR_DATADIR_USERDATA=/config/\n'
    printf '                          NPVR_CONTAINER_SHOWS=/config/media/shows\n'
    printf '                          PORTAL_LANG=%s\n' "$SUGGESTED_LANG"
    printf '                          GRACENOTE_SCRIPT_DIR=/opt/gracenote\n'
    printf '                          MAX_UPLOAD_MB=25\n'
    printf '                          BACKUP_KEEP=80\n'
    printf 'Preserved files         : media/shows, thumbs, artwork-portal-backups, artwork-portal-cache,\n'
    printf '                          artwork-portal-theme.txt, artwork-portal/tmdb-token.txt,\n'
    printf '                          artwork-portal/gracenote.xml and gracenote-credentials.json\n'
    if [ -f "$CONFIG_DIR/artwork-portal/tmdb-token.txt" ]; then
        printf 'Detected secret         : tmdb-token.txt present (kept in place, never copied to the repo)\n'
    fi
    if [ -f "$CONFIG_DIR/artwork-portal/gracenote-credentials.json" ]; then
        printf 'Detected secret         : gracenote-credentials.json present (kept in place)\n'
    fi
    if [ -e /dev/dri ]; then
        printf 'Optional device         : /dev/dri detected (can be mounted for hardware transcoding)\n'
    else
        printf 'Optional device         : /dev/dri not detected (CPU transcoding)\n'
    fi
    if [ "$DRY_RUN" = 1 ]; then printf 'Mode                    : DRY RUN (no changes)\n'; fi
    printf '===========================\n\n'
}

copy_tree() {
    local src="$1" dst="$2"
    if [ "$(uname -s)" = "Darwin" ] && cp -cR "$src" "$dst" 2>/dev/null; then
        return 0
    fi
    cp -a "$src" "$dst"
}

make_backup() {
    [ "$BACKUP" = 1 ] || { warn "Backup disabled (--no-backup)"; return 0; }
    local stamp backup
    stamp="$(date +%Y%m%d-%H%M%S)"
    backup="$STACK_DIR/backups/artwork-portal-update-$stamp"
    if [ "$DRY_RUN" = 1 ]; then
        log "[dry-run] would back up $COMPOSE_FILE and $CONFIG_DIR to $backup"
        return 0
    fi
    mkdir -p "$backup"
    chmod 700 "$backup"
    if [ -f "$COMPOSE_FILE" ]; then
        cp -p "$COMPOSE_FILE" "$backup/$(basename "$COMPOSE_FILE")"
    fi
    if [ -d "$CONFIG_DIR" ]; then
        copy_tree "$CONFIG_DIR" "$backup/config"
    fi
    if [ "${#DOCKER[@]}" -gt 0 ]; then
        local cname
        cname="$(container_name)"
        "${DOCKER[@]}" inspect "$cname" > "$backup/container-inspect.json" 2>/dev/null || true
    fi
    log "Backup created: $backup"
    LAST_BACKUP="$backup"
}

update_portal_checkout() {
    [ -d "$REPO_DIR/.git" ] || fail "Not a Git repository: $REPO_DIR"
    if [ "$DRY_RUN" = 1 ]; then
        log "[dry-run] would fetch origin and update $REPO_DIR to '$PORTAL_REF'"
        return 0
    fi
    if ! git -C "$REPO_DIR" diff --quiet || ! git -C "$REPO_DIR" diff --cached --quiet; then
        fail "Tracked local changes in $REPO_DIR; commit/stash them or update manually"
    fi
    log "Fetching tags and commits from origin..."
    git -C "$REPO_DIR" fetch --tags --prune origin
    local current
    current="$(git -C "$REPO_DIR" branch --show-current || true)"
    if git -C "$REPO_DIR" show-ref --verify --quiet "refs/remotes/origin/$PORTAL_REF"; then
        if [ "$current" != "$PORTAL_REF" ]; then
            git -C "$REPO_DIR" checkout "$PORTAL_REF"
        fi
        git -C "$REPO_DIR" merge --ff-only "origin/$PORTAL_REF"
    else
        git -C "$REPO_DIR" rev-parse --verify --quiet "$PORTAL_REF^{commit}" >/dev/null \
            || fail "Unknown portal ref: $PORTAL_REF"
        git -C "$REPO_DIR" checkout "$PORTAL_REF"
    fi
    MODULE_VERSION="$(read_module_version)"
    IMAGE_TAG="nextpvr-artwork-portal:$MODULE_VERSION"
    log "Portal checkout updated: $(git -C "$REPO_DIR" rev-parse --short HEAD) (module $MODULE_VERSION)"
}

build_image() {
    local build_args=(build --platform linux/amd64 -t "$IMAGE_TAG" -f "$REPO_DIR/Dockerfile")
    if [ "$PULL_BASE" = 1 ]; then
        build_args+=(--pull)
    fi
    if [ "$BASE_IMAGE" != "nextpvr/nextpvr_amd64:stable" ]; then
        build_args+=(--build-arg "NEXTPVR_IMAGE=$BASE_IMAGE")
    fi
    build_args+=("$REPO_DIR")
    log "Building $IMAGE_TAG (base: $BASE_IMAGE)..."
    run_docker "${build_args[@]}"
}

update_compose_image() {
    local file="$COMPOSE_FILE"
    [ -f "$file" ] || fail "Compose file not found: $file"
    if [ "$DRY_RUN" = 1 ]; then
        log "[dry-run] would update image tag in $file to $IMAGE_TAG"
        return 0
    fi
    local tmp
    tmp="$(mktemp "${file}.tmp.XXXXXX")"
    if ! awk -v image="$IMAGE_TAG" '
        /^[[:space:]]*image:[[:space:]]*nextpvr-artwork-portal:/ {
            match($0, /^[[:space:]]*image:[[:space:]]*/)
            prefix=substr($0, 1, RLENGTH)
            print prefix image
            next
        }
        { print }
    ' "$file" > "$tmp"; then
        rm -f "$tmp"
        fail "Unable to update Compose file: $file"
    fi
    if ! grep -q "image:[[:space:]]*$IMAGE_TAG" "$tmp"; then
        rm -f "$tmp"
        fail "Compose file does not contain an image: nextpvr-artwork-portal:* entry: $file"
    fi
    mv "$tmp" "$file"
    log "Compose image updated to $IMAGE_TAG"
}

recreate_service() {
    local svc
    svc="$(service_name)"
    log "Recreating Compose service '$svc' (configuration and volumes preserved)..."
    if [ "$DRY_RUN" = 1 ]; then
        log "[dry-run] would run: docker compose -f $COMPOSE_FILE up -d --no-deps --force-recreate $svc"
        return 0
    fi
    (cd "$STACK_DIR" && "${DOCKER[@]}" compose -f "$COMPOSE_FILE" up -d --no-deps --force-recreate "$svc")
}

verify_deployment() {
    [ "$DRY_RUN" = 1 ] && { log "[dry-run] verification skipped"; return 0; }
    local cname status attempts=0
    cname="$(container_name)"
    while [ "$attempts" -lt 20 ]; do
        status="$("${DOCKER[@]}" inspect -f '{{.State.Status}}' "$cname" 2>/dev/null || true)"
        [ "$status" = "running" ] && break
        attempts=$((attempts + 1))
        sleep 1
    done
    if [ "$status" != "running" ]; then
        fail "Container '$cname' is not running (status: ${status:-unknown}). Backup: ${LAST_BACKUP:-none}"
    fi
    "${DOCKER[@]}" exec "$cname" test -f /app/NextPVR.ArtworkPortal.dll \
        || fail "Module DLL missing in '$cname'. Backup: ${LAST_BACKUP:-none}"
    "${DOCKER[@]}" exec "$cname" sh -c "grep -q '\"NextPVR.ArtworkPortal/$MODULE_VERSION\"' /app/NextPVRServer.deps.json" \
        || fail "Dependency patch for module $MODULE_VERSION missing. Backup: ${LAST_BACKUP:-none}"
    local hosted
    hosted="$("${DOCKER[@]}" exec "$cname" printenv ASPNETCORE_HOSTINGSTARTUPASSEMBLIES 2>/dev/null || true)"
    case "$hosted" in
        *NextPVR.ArtworkPortal*) ;;
        *) fail "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES does not contain NextPVR.ArtworkPortal in '$cname'" ;;
    esac
    log "Container '$cname' is running with module $MODULE_VERSION."
    log "Portal URL: http://<nextpvr-host>:$PORT/artwork-portal/index.html"
    log "Logs: ${DOCKER[*]} logs --tail 80 $cname | grep '\\[artwork-portal\\]'"
    if [ -n "${LAST_BACKUP:-}" ]; then
        log "Rollback: restore $LAST_BACKUP/$(basename "$COMPOSE_FILE") if needed; the previous image remains available."
    fi
}

run_update() {
    local update_portal="$1" update_base="$2"
    [ -f "$COMPOSE_FILE" ] || fail "Compose file not found: $COMPOSE_FILE (run 'install' for a new installation)"
    show_environment
    make_backup
    if [ "$update_portal" = 1 ]; then
        update_portal_checkout
    fi
    if [ "$update_base" = 1 ]; then
        log "Rebuilding against NextPVR base image: $BASE_IMAGE"
    fi
    build_image
    update_compose_image
    recreate_service
    verify_deployment
}

install_stack() {
    log "Fresh installation mode"
    if [ -f "$COMPOSE_FILE" ] && [ "$FORCE" != 1 ]; then
        fail "Compose file already exists: $COMPOSE_FILE. Use update-portal/update-nextpvr, or --force to overwrite."
    fi
    if [ ! -d "$REPO_DIR/src/NextPVR.ArtworkPortal" ] || [ ! -f "$REPO_DIR/Dockerfile" ]; then
        fail "Repository not found: $REPO_DIR"
    fi
    show_environment
    if [ "$ASSUME_YES" != 1 ] && [ -t 0 ]; then
        printf 'Create/update the stack in %s with these settings? [y/N] ' "$STACK_DIR"
        read -r answer
        case "$answer" in y|Y|yes|YES) ;; *) log "Cancelled."; exit 0 ;; esac
    fi
    if [ "$DRY_RUN" = 1 ]; then
        log "[dry-run] would create $CONFIG_DIR, $STACK_DIR/{recordings/TV,recordings/movies,livetv}, $COMPOSE_FILE"
        log "[dry-run] would build $IMAGE_TAG and start the service"
        return 0
    fi
    mkdir -p "$CONFIG_DIR/media/shows" "$CONFIG_DIR/thumbs" \
        "$STACK_DIR/recordings/TV" "$STACK_DIR/recordings/movies" "$STACK_DIR/livetv"
    if [ "$FORCE" = 1 ] && [ -f "$COMPOSE_FILE" ]; then
        make_backup
    fi
    local svc cname
    svc="${SERVICE:-nextpvr}"
    cname="${CONTAINER_NAME:-nextpvr-artwork-portal}"
    if [ -f "$COMPOSE_FILE" ] && [ "$FORCE" = 1 ]; then
        update_compose_image
    else
        cat > "$COMPOSE_FILE" <<EOF
services:
  $svc:
    image: $IMAGE_TAG
    container_name: $cname
    platform: linux/amd64
    network_mode: "host"
    restart: unless-stopped
    environment:
      ASPNETCORE_HOSTINGSTARTUPASSEMBLIES: "NextPVR.ArtworkPortal"
      NEXTPVR_DATADIR_USERDATA: "/config/"
      NPVR_CONTAINER_SHOWS: "/config/media/shows"
      PORTAL_LANG: "$SUGGESTED_LANG"
      GRACENOTE_SCRIPT_DIR: "/opt/gracenote"
      MAX_UPLOAD_MB: "25"
      BACKUP_KEEP: "80"
    volumes:
      - "$CONFIG_DIR:/config"
      - "$STACK_DIR/recordings/TV:/nextpvr/recordings/TV"
      - "$STACK_DIR/recordings/movies:/nextpvr/recordings/movies"
      - "$STACK_DIR/livetv:/nextpvr/buffer"
    # Optional hardware transcoding:
    # devices:
    #   - /dev/dri:/dev/dri
EOF
        log "Created $COMPOSE_FILE"
    fi
    build_image
    log "Starting container..."
    (cd "$STACK_DIR" && "${DOCKER[@]}" compose -f "$COMPOSE_FILE" up -d)
    verify_deployment
    log "Next steps: open the portal URL, sign in with NextPVR, then configure tuners/PIN and EPG sources in Settings."
    log "Existing configuration in $CONFIG_DIR was preserved; secrets stay in $CONFIG_DIR/artwork-portal/."
}

case "$COMMAND" in
    check)
        show_environment
        ;;
    update-portal)
        run_update 1 0
        ;;
    update-nextpvr)
        run_update 0 1
        ;;
    update-all)
        run_update 1 1
        ;;
    install)
        install_stack
        ;;
    *)
        usage
        exit 1
        ;;
esac
show_support_prompt
