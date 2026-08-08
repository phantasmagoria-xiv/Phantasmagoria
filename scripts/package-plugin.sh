#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
public_url="${LANTERN_PUBLIC_URL:-https://phantasmagoria.kaliya.io}"
public_url="${public_url%/}"
project="$root/Phantasmagoria"
built="$project/bin/Release/Phantasmagoria"
out="$root/dist/plugin"

command -v dotnet >/dev/null || PATH="$PATH:/c/Program Files/dotnet"
command -v jq >/dev/null || { echo "jq is required" >&2; exit 1; }

rm -f "$built/latest.zip" "$built/Phantasmagoria.json"
dotnet build "$project/Phantasmagoria.csproj" --configuration Release --nologo --verbosity quiet

mkdir -p "$out"
cp "$built/latest.zip" "$out/Phantasmagoria.zip"
cp "$project/images/icon.png" "$out/icon.png"

jq --arg home "${PLUGIN_HOME_URL:-$public_url}" \
   --arg link "${PLUGIN_DOWNLOAD_URL:-$public_url/plugin/Phantasmagoria.zip}" \
   --arg icon "${PLUGIN_ICON_URL:-$public_url/plugin/icon.png}" \
   --argjson now "$(date +%s)" \
   --arg changelog "${RELEASE_NOTES:-}" \
   '[{
      Author,
      Name,
      InternalName,
      AssemblyVersion,
      Description,
      Punchline,
      ApplicableVersion,
      RepoUrl: (.RepoUrl // $home),
      IconUrl: $icon,
      Tags,
      DalamudApiLevel,
      IsHide: false,
      IsTestingExclusive: false,
      LastUpdate: $now,
      Changelog: (if $changelog == "" then null else $changelog end),
      DownloadLinkInstall: $link,
      DownloadLinkUpdate: $link,
      DownloadLinkTesting: $link
    }]' < "$built/Phantasmagoria.json" > "$out/repo.json"

echo "Packaged $(jq -r '.[0].AssemblyVersion' < "$out/repo.json") into $out"
