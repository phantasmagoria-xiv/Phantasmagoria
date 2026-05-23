#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
repository="${PLUGIN_RELEASE_REPO:-Liquidize/PhantasmagoriaPlugin}"
home="https://github.com/$repository"
checkout="$root/dist/release"

command -v gh >/dev/null || { echo "gh is required" >&2; exit 1; }

PLUGIN_HOME_URL="$home" \
PLUGIN_DOWNLOAD_URL="$home/releases/latest/download/Phantasmagoria.zip" \
PLUGIN_ICON_URL="https://raw.githubusercontent.com/$repository/main/icon.png" \
  bash "$root/scripts/package-plugin.sh"

version="$(jq -r '.[0].AssemblyVersion' < "$root/dist/plugin/repo.json")"
tag="v$version"

if gh release view "$tag" --repo "$repository" >/dev/null 2>&1; then
  echo "$tag is already released. Raise Version in Directory.Build.props first" >&2
  exit 1
fi

[ -d "$checkout/.git" ] || gh repo clone "$repository" "$checkout"
git -C "$checkout" pull --quiet --ff-only 2>/dev/null || true
cp "$root/dist/plugin/repo.json" "$checkout/repo.json"
cp "$root/dist/plugin/icon.png" "$checkout/icon.png"

author="$(gh api user --jq '(.id|tostring) + "+" + .login + "@users.noreply.github.com"')"
git -C "$checkout" add repo.json icon.png
GIT_AUTHOR_NAME=Kaliya GIT_AUTHOR_EMAIL="$author" \
GIT_COMMITTER_NAME=Kaliya GIT_COMMITTER_EMAIL="$author" \
  git -C "$checkout" commit --quiet -m "Release $version"
git -C "$checkout" push --quiet origin HEAD

gh release create "$tag" "$root/dist/plugin/Phantasmagoria.zip" --repo "$repository" --title "Phantasmagoria $version" --notes "${RELEASE_NOTES:-New beta build.}"

echo "Released $version"
echo "Custom repository address: https://raw.githubusercontent.com/$repository/main/repo.json"
