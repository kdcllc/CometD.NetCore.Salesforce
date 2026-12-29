#!/usr/bin/env bash
# Tests for changelog-section.sh and create-release.sh. Offline: gh is stubbed.
# Override the scripts under test with CHANGELOG_SECTION_SCRIPT / CREATE_RELEASE_SCRIPT
# (absolute, or relative to the repo root).
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"

resolve() { case "$1" in /*) printf '%s' "$1" ;; *) printf '%s' "$repo_root/$1" ;; esac; }
section_script="$(resolve "${CHANGELOG_SECTION_SCRIPT:-.github/scripts/changelog-section.sh}")"
release_script="$(resolve "${CREATE_RELEASE_SCRIPT:-.github/scripts/create-release.sh}")"

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

mkdir "$tmp/bin"
cat > "$tmp/bin/gh" <<'STUB'
#!/usr/bin/env bash
# Logs one line per call, each argument terminated by "|".
{ printf '%s|' "$@"; printf '\n'; } >> "$GH_LOG"
case "${1:-} ${2:-}" in
  "release view")
    [ "${GH_RELEASE_EXISTS:-0}" = 1 ] && exit 0
    [ -f "$GH_LOG.created" ] && exit 0
    exit 1 ;;
  "release create")
    if [ "${3:-}" = --help ]; then echo "      --latest   Mark this release as Latest"; exit 0; fi
    case "${GH_CREATE_MODE:-ok}" in
      fail) exit 1 ;;
      race) : > "$GH_LOG.created"; exit 1 ;;
    esac
    exit 0 ;;
  "release upload") exit 0 ;;
esac
echo "unexpected gh call: $*" >&2
exit 99
STUB
chmod +x "$tmp/bin/gh"
export PATH="$tmp/bin:$PATH"

# ---- assertions -------------------------------------------------------------

die() { echo "  assertion: $*"; exit 1; }
assert_rc() { [ "$rc" -eq "$1" ] || die "exit code $rc, expected $1"; }
assert_has() { grep -qF -- "$2" "$1" || die "'$2' not found in $1: $(cat "$1")"; }
assert_lacks() { if grep -qF -- "$2" "$1"; then die "'$2' unexpectedly in $1: $(cat "$1")"; fi; }
assert_stdout() { # expected lines as arguments, compared byte for byte
  printf '%s\n' "$@" > expected
  cmp -s expected out || die "stdout differs: $(diff expected out || true)"
}

# Runs changelog-section.sh; sets rc, writes ./out and ./err.
section() { rc=0; bash "$section_script" "$@" > out 2> err || rc=$?; }

# ---- changelog-section.sh ---------------------------------------------------

fixture() {
  cat > CHANGELOG.md <<'MD'
# Changelog

## [Unreleased]

* pending change

## [3.1.0]

* stable entry

## [3.0.3] - 2021-04-06

* dated entry

## [3.0.2]

* older entry
MD
}

t_exact_section() {
  fixture
  section 3.0.2
  assert_rc 0; assert_stdout "* older entry"
}

t_dated_heading() {
  fixture
  section 3.0.3 CHANGELOG.md
  assert_rc 0; assert_stdout "* dated entry"
}

t_prerelease_base_section() {
  fixture
  section 3.1.0-x.1
  assert_rc 0; assert_stdout "* stable entry"
}

t_prerelease_unreleased_fallback() {
  fixture
  section 3.2.0-x.1
  assert_rc 0; assert_stdout "* pending change"
}

t_stable_no_unreleased_fallback() {
  fixture
  section 3.2.0
  assert_rc 3
  [ ! -s out ] || die "stdout not empty: $(cat out)"
}

t_missing_file() {
  section 3.1.0 does-not-exist.md
  assert_rc 3
  [ ! -s out ] || die "stdout not empty: $(cat out)"
}

t_literal_dots() {
  printf '## [3x1x0]\n\n* wrong section\n' > CHANGELOG.md
  section 3.1.0
  assert_rc 3
  [ ! -s out ] || die "stdout not empty: $(cat out)"
}

t_blank_lines_trimmed() {
  printf '## [1.0.0]\n\n   \n* first\n\n* second\n\t\n\n## [0.9.0]\n* old\n' > CHANGELOG.md
  section 1.0.0
  assert_rc 0; assert_stdout "* first" "" "* second"
}

t_crlf() {
  printf '## [1.0.0]\r\n\r\n* windows entry\r\n\r\n## [0.9.0]\r\n* old\r\n' > CHANGELOG.md
  section 1.0.0
  assert_rc 0
  [ "$(tr -d '\r' < out)" = "* windows entry" ] || die "body: $(od -c out)"
}

t_real_changelog_prerelease() {
  section 3.1.0-feature.1 "$repo_root/CHANGELOG.md"
  assert_rc 0
  grep -q '[^[:space:]]' out || die "empty section"
  assert_lacks out "## ["
}

# ---- create-release.sh ------------------------------------------------------

release_setup() {
  mkdir scripts pkgs
  cp "$release_script" scripts/create-release.sh
  cp "$section_script" scripts/changelog-section.sh
  chmod +x scripts/*.sh
  : > pkgs/a.1.nupkg
  : > pkgs/b.1.nupkg
  fixture
  export GH_LOG="$PWD/gh.log"
  : > "$GH_LOG"
}

# Runs create-release.sh from the case dir; sets rc, writes ./out.
release() { rc=0; bash scripts/create-release.sh "$1" pkgs abc123 > out 2>&1 || rc=$?; }

create_line() { grep '^release|create|' "$GH_LOG" | grep -v -- '|--help|' > create || die "no create call: $(cat "$GH_LOG")"; }

t_release_no_packages() {
  release_setup
  rm pkgs/*.nupkg
  release 3.1.0
  assert_rc 1
  assert_has out "No .nupkg files found"
  [ ! -s "$GH_LOG" ] || die "gh was called: $(cat "$GH_LOG")"
}

t_release_with_notes() {
  release_setup
  release 3.1.0
  assert_rc 0
  create_line
  assert_has create "release|create|3.1.0|pkgs/a.1.nupkg|pkgs/b.1.nupkg|"
  assert_has create "|--title|Release 3.1.0|--target|abc123|"
  assert_has create "|--notes-file|notes.md|"
  assert_lacks create "--generate-notes"
  assert_lacks create "--prerelease"
  assert_lacks create "--latest"
  [ "$(cat notes.md)" = "* stable entry" ] || die "notes.md: $(cat notes.md)"
}

t_release_generate_notes() {
  release_setup
  release 9.9.9
  assert_rc 0
  create_line
  assert_has create "|--generate-notes|"
  assert_lacks create "--notes-file"
  [ ! -e notes.md ] || die "notes.md left behind"
}

t_release_prerelease() {
  release_setup
  release 3.1.0-x.1
  assert_rc 0
  create_line
  assert_has create "|--prerelease|"
  assert_has create "|--latest=false|"
}

t_release_existing_uploads() {
  release_setup
  GH_RELEASE_EXISTS=1 release 3.1.0
  assert_rc 0
  assert_has "$GH_LOG" "release|upload|3.1.0|pkgs/a.1.nupkg|pkgs/b.1.nupkg|--clobber|"
  assert_lacks "$GH_LOG" "release|create|"
}

t_release_concurrent_create_uploads() {
  release_setup
  GH_CREATE_MODE=race release 3.1.0
  assert_rc 0
  assert_has "$GH_LOG" "release|upload|3.1.0|pkgs/a.1.nupkg|pkgs/b.1.nupkg|--clobber|"
}

t_release_create_failure() {
  release_setup
  GH_CREATE_MODE=fail release 3.1.0
  assert_rc 1
  assert_has out "Failed to create release 3.1.0"
  assert_lacks "$GH_LOG" "release|upload|"
}

t_release_notes_script_failure() {
  release_setup
  printf '#!/usr/bin/env bash\nexit 7\n' > scripts/changelog-section.sh
  release 3.1.0
  assert_rc 7
  assert_lacks "$GH_LOG" "release|create|"
}

# ---- runner -----------------------------------------------------------------

passed=0
failed=0
for name in $(compgen -A function t_); do
  mkdir "$tmp/$name"
  # Not inside if/||, so errexit stays active within the case.
  set +e
  ( set -e; cd "$tmp/$name"; "$name" ) > "$tmp/$name.log" 2>&1
  status=$?
  set -e
  if [ "$status" -eq 0 ]; then
    passed=$((passed + 1))
    echo "PASS ${name#t_}"
  else
    failed=$((failed + 1))
    echo "FAIL ${name#t_}"
    cat "$tmp/$name.log"
  fi
done

echo "$passed passed, $failed failed"
[ "$failed" -eq 0 ]
