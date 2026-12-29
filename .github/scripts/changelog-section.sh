#!/usr/bin/env bash
# Usage: changelog-section.sh <version> [file]
# Prints the body of the "## [<version>]" section of the changelog.
# Prerelease X.Y.Z-label.N falls back to X.Y.Z, then Unreleased.
# Exit 0 with body when a non-empty section is found; exit 3 with no output otherwise.
set -euo pipefail

version="${1:?usage: changelog-section.sh <version> [file]}"
file="${2:-CHANGELOG.md}"

[ -f "$file" ] || { echo "changelog not found: $file" >&2; exit 3; }

extract() {
  # Fixed-string heading comparison (no regex), so dots are literal.
  awk -v v="$1" '
    BEGIN { h = "## [" v "]"; hl = length(h); found = 0; n = 0 }
    {
      line = $0
      sub(/\r$/, "", line)
      if (substr(line, 1, 4) == "## [") {
        if (found) { exit }
        if (line == h || substr(line, 1, hl + 3) == h " - ") { found = 1 }
        next
      }
      if (found) { buf[n++] = line }
    }
    END {
      s = 0; e = n - 1
      while (s <= e && buf[s] ~ /^[[:space:]]*$/) s++
      while (e >= s && buf[e] ~ /^[[:space:]]*$/) e--
      for (i = s; i <= e; i++) print buf[i]
    }
  ' "$file"
}

candidates=("$version")
if [[ "$version" == *-* ]]; then
  candidates=("${version%%-*}" "Unreleased")
fi

for c in "${candidates[@]}"; do
  body="$(extract "$c")"
  if [ -n "$body" ]; then
    printf '%s\n' "$body"
    exit 0
  fi
done
exit 3
