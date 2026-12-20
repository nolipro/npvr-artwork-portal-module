#!/usr/bin/env bash
# Build the NextPVR.ArtworkPortal module and copy the assembly to dist/.
# Only the module DLL is needed: NextPVR already ships SkiaSharp and its native assets.
set -euo pipefail
cd "$(dirname "$0")/.."

DOTNET_BIN="${DOTNET_BIN:-${DOTNET:-dotnet}}"
CONFIG="${CONFIG:-Release}"

"$DOTNET_BIN" build src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj \
  -c "$CONFIG" --nologo -v minimal

mkdir -p dist
cp "src/NextPVR.ArtworkPortal/bin/$CONFIG/net10.0/NextPVR.ArtworkPortal.dll" dist/NextPVR.ArtworkPortal.dll
echo "Built dist/NextPVR.ArtworkPortal.dll"

if command -v sha256sum >/dev/null 2>&1; then
  sha256sum dist/NextPVR.ArtworkPortal.dll
elif command -v shasum >/dev/null 2>&1; then
  shasum -a 256 dist/NextPVR.ArtworkPortal.dll
fi
