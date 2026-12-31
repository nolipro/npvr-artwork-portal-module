#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

DOTNET_BIN="${DOTNET_BIN:-${DOTNET:-dotnet}}"
PROJECT="src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj"
PROPS="Directory.Build.props"
DOCKERFILE="Dockerfile"
CONFIG="${CONFIG:-Release}"

fail() {
  echo "ERROR: $*" >&2
  exit 1
}

log() {
  echo "[version-check] $*"
}

[ -f "$PROPS" ] || fail "Missing $PROPS"
[ -f "$PROJECT" ] || fail "Missing $PROJECT"

VERSION="$("$DOTNET_BIN" msbuild "$PROJECT" -getProperty:Version)"
CENTRAL="$("$DOTNET_BIN" msbuild "$PROJECT" -getProperty:ArtworkPortalVersion)"
ASSEMBLY="$("$DOTNET_BIN" msbuild "$PROJECT" -getProperty:AssemblyVersion)"
FILE_VERSION="$("$DOTNET_BIN" msbuild "$PROJECT" -getProperty:FileVersion)"

[ -n "$VERSION" ] || fail "Empty module version"
[ "$VERSION" = "$CENTRAL" ] || fail "MSBuild version mismatch"
[ "$ASSEMBLY" = "$VERSION.0" ] || fail "AssemblyVersion mismatch"
[ "$FILE_VERSION" = "$VERSION.0" ] || fail "FileVersion mismatch"

log "Module version: $VERSION"

grep -q 'getProperty:Version' "$DOCKERFILE" \
  || fail "Dockerfile does not read version dynamically"

if grep -qE -- '--version[[:space:]]+[0-9]+\.[0-9]+\.[0-9]+' "$DOCKERFILE"; then
  fail "Hard-coded Docker dependency version"
fi

log "Docker dependency patch: dynamic"

"$DOTNET_BIN" build "$PROJECT" -c "$CONFIG" --nologo -v quiet

OBJ="src/NextPVR.ArtworkPortal/obj/$CONFIG/net10.0"
GENERATED="$OBJ/PortalVersion.g.cs"
HTML="$OBJ/PortalIndex.g.html"

[ -f "$GENERATED" ] || fail "Generated C# version file missing"
[ -f "$HTML" ] || fail "Generated HTML missing"

grep -Fq "const string Version = \"$VERSION\"" "$GENERATED" \
  || fail "Generated PortalInfo.Version mismatch"

grep -Fq "const string ModuleDependencyVersion = \"$VERSION\"" "$GENERATED" \
  || fail "Generated dependency version mismatch"

if grep -q '__ARTWORK_PORTAL_VERSION__' "$HTML"; then
  fail "Unresolved HTML version marker"
fi

for ASSET in style.css i18n.js detail.js epg.js; do
  grep -Fq "./$ASSET?v=$VERSION" "$HTML" \
    || fail "HTML asset version mismatch: $ASSET"
done

log "Generated C# and HTML: OK"

if [ "${1:-}" = "--tag" ]; then
  [ $# -eq 2 ] || fail "Usage: $0 --tag vX.Y.Z"
  TAG="$2"
  [ "$TAG" = "v$VERSION" ] || fail "Git tag does not match module version"
  git rev-parse -q --verify "refs/tags/$TAG" >/dev/null \
    || fail "Git tag not found: $TAG"
  log "Git tag: $TAG"
elif [ $# -ne 0 ]; then
  fail "Usage: $0 [--tag vX.Y.Z]"
fi

log "All version checks passed"
