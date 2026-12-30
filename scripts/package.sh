#!/usr/bin/env bash
# Builds dist/jellyfin-discord-presence_<version>.zip. Usage: scripts/package.sh 1.2.3
set -euo pipefail
cd "$(dirname "$0")/.."

version="${1:?usage: scripts/package.sh <major.minor.patch>}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "invalid version: $version" >&2; exit 1; }

out=dist/build
rm -rf "$out"
dotnet build src/Jellyfin.Plugin.DiscordPresence -c Release --nologo -p:Version="$version.0" -o "$out"
python3 - "$out/Jellyfin.Plugin.DiscordPresence.dll" "dist/jellyfin-discord-presence_$version.0.zip" <<'PY'
import sys, zipfile
with zipfile.ZipFile(sys.argv[2], "w", zipfile.ZIP_DEFLATED) as z:
    z.write(sys.argv[1], "Jellyfin.Plugin.DiscordPresence.dll")
print("created", sys.argv[2])
PY
