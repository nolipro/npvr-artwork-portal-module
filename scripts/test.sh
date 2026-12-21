#!/usr/bin/env bash
# Run the module test suite (config, catalog, images, library, mutations, middleware, NextPVR UI integration, installer).
set -euo pipefail
cd "$(dirname "$0")/.."

DOTNET_BIN="${DOTNET_BIN:-${DOTNET:-dotnet}}"
exec "$DOTNET_BIN" run \
  --project tests/NextPVR.ArtworkPortal.Tests/NextPVR.ArtworkPortal.Tests.csproj \
  -c Release --nologo "$@"
