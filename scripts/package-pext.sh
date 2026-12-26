#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT/src/DownloadMonitor.Plugin/DownloadMonitor.Plugin.csproj"
OUT="$ROOT/artifacts/plugin"
STAGE="$ROOT/artifacts/pext"
PEXT="$ROOT/artifacts/DownloadMonitor.pext"

export PATH="${HOME}/.dotnet:${PATH}"

dotnet build "$PROJECT" -c Release -o "$OUT"

rm -rf "$STAGE"
mkdir -p "$STAGE"

# Playnite ships Playnite.SDK.dll; do not bundle it.
shopt -s nullglob
for file in "$OUT"/*; do
  name="$(basename "$file")"
  case "$name" in
    Playnite.SDK.dll|Playnite.SDK.xml|*.pdb) continue ;;
  esac
  cp -a "$file" "$STAGE/"
done

rm -f "$PEXT"
(
  cd "$STAGE"
  zip -r -q "$PEXT" .
)

echo "Wrote $PEXT"
unzip -l "$PEXT"
