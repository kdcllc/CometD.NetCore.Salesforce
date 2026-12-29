#!/usr/bin/env bash
# Usage: create-release.sh <version> <packages-dir> <target-sha>
# Creates (or reuses) the GitHub Release for <version>, notes from CHANGELOG.md,
# and attaches the .nupkg files. Requires gh with GH_TOKEN set.
set -euo pipefail

version="${1:?usage: create-release.sh <version> <packages-dir> <target-sha>}"
pkg_dir="${2:?packages dir required}"
target="${3:?target sha required}"

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

shopt -s nullglob
packages=("$pkg_dir"/*.nupkg)
shopt -u nullglob
if [ "${#packages[@]}" -eq 0 ]; then
  echo "No .nupkg files found in $pkg_dir" >&2
  exit 1
fi

if gh release view "$version" >/dev/null 2>&1; then
  echo "Release $version exists; uploading packages."
  gh release upload "$version" "${packages[@]}" --clobber
  exit 0
fi

notes_flags=(--generate-notes)
rc=0
"$script_dir/changelog-section.sh" "$version" > notes.md || rc=$?
if [ "$rc" -eq 0 ]; then
  notes_flags=(--notes-file notes.md)
elif [ "$rc" -eq 3 ]; then
  echo "No changelog section for $version; generating notes."
  rm -f notes.md
else
  echo "changelog-section.sh failed with exit code $rc" >&2
  exit "$rc"
fi

extra=()
if [[ "$version" == *-* ]]; then
  extra+=(--prerelease)
  help_text="$(gh release create --help 2>&1 || true)"
  if [[ "$help_text" == *"--latest"* ]]; then
    extra+=(--latest=false)
  fi
fi

if gh release create "$version" "${packages[@]}" \
    --title "Release $version" --target "$target" "${notes_flags[@]}" "${extra[@]}"; then
  exit 0
fi

if gh release view "$version" >/dev/null 2>&1; then
  echo "Release $version was created concurrently; uploading packages."
  gh release upload "$version" "${packages[@]}" --clobber
  exit 0
fi
echo "Failed to create release $version" >&2
exit 1
