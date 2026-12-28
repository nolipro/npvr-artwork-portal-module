#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
EPG="$ROOT/scripts/epg"

echo "=== Vérification EPG hors réseau ==="

echo "[1/5] Syntaxe Perl : acquisition Gracenote"
perl -c "$EPG/zap2xml_hybrid.pl"

echo "[2/5] Syntaxe Perl : post-traitement"
perl -c "$EPG/epg_postprocess_v2.pl"

echo "[3/5] Syntaxe Perl : validation XMLTV"
perl -c "$EPG/validate_xmltv.pl"

echo "[4/5] Syntaxe Bash : pipeline"
bash -n "$EPG/zap2xml_hybrid.sh"

echo "[5/5] Tests Retry-After"
perl "$EPG/tests/test_retry_after.pl" "$EPG/zap2xml_hybrid.pl"

echo "OK : vérifications EPG et Retry-After réussies."
