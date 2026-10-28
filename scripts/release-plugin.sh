#!/usr/bin/env bash
# Packages the plugin, writes repo.json at the top of this repository and makes the GitHub release for the version's tag.
# Run it on main, with the version tagged.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
repository="${PLUGIN_RELEASE_REPO:-phantasmagoria-xiv/Phantasmagoria}"
home="https://github.com/$repository"

command -v gh >/dev/null || { echo "gh is required" >&2; exit 1; }

[ "$(git -C "$root" branch --show-current)" = "main" ] || { echo "release from main" >&2; exit 1; }
[ -z "$(git -C "$root" status --porcelain)" ] || { echo "commit or stash your changes first" >&2; exit 1; }

version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")"
tag="v${version%.0}"

git -C "$root" rev-parse --quiet --verify "refs/tags/$tag" >/dev/null || { echo "tag $tag first" >&2; exit 1; }
if gh release view "$tag" --repo "$repository" >/dev/null 2>&1; then
  echo "$tag is already released. Raise Version in Directory.Build.props first" >&2
  exit 1
fi

PLUGIN_HOME_URL="$home" \
PLUGIN_DOWNLOAD_URL="$home/releases/download/$tag/Phantasmagoria.zip" \
PLUGIN_ICON_URL="https://raw.githubusercontent.com/$repository/main/Phantasmagoria/images/icon.png" \
  bash "$root/scripts/package-plugin.sh"

cp "$root/dist/plugin/repo.json" "$root/repo.json"
git -C "$root" add repo.json
git -C "$root" commit --quiet -m "repo.json for ${tag#v}"
git -C "$root" push --quiet origin main "$tag"

gh release create "$tag" "$root/dist/plugin/Phantasmagoria.zip" --repo "$repository" --verify-tag --title "Phantasmagoria ${tag#v}" --notes "${RELEASE_NOTES:-New beta build.}"

echo "Released ${tag#v}"
echo "Custom repository address: https://raw.githubusercontent.com/$repository/main/repo.json"
