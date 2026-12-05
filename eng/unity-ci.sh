#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
unity="${UNITY:-$( (ls -d "$HOME"/Unity/Hub/Editor/7*/Editor/Unity 2>/dev/null || true) | sort -V | tail -1)}"
[ -n "$unity" ] && [ -x "$unity" ] || { echo "no Unity 7 editor found; set UNITY" >&2; exit 1; }
version="$(basename "$(dirname "$(dirname "$unity")")")"
probe="${BOND_UNITY_PROBE:-${XDG_CACHE_HOME:-$HOME/.cache}/bond-unity-probe-$version}"
out="${BOND_UNITY_OUT:-$root/artifacts/bond-unity}"
steps="${BOND_UNITY_STEPS:-compile EditMode PlayMode}"
echo "unity $unity ($version), probe $probe, steps: $steps"
if pgrep -af 'Unity' | grep -F -- "-projectPath $probe" >/dev/null; then echo "an Editor already has $probe open" >&2; exit 1; fi
mkdir -p "$out" "$probe"
for part in Assets Packages ProjectSettings; do
  rm -rf "$probe/$part"
  cp -R "$root/unity/BondPlayground/$part" "$probe/$part"
done
sed -i "s#\"file:../../../packages/#\"file:$root/packages/#" "$probe/Packages/manifest.json"
rm -f "$probe/Packages/packages-lock.json"
status=0
count() { if [ -f "$2" ]; then grep -c -- "$1" "$2" || true; else echo missing; fi; }
own_warnings() { if [ -f "$1" ]; then grep -E 'warning CS' "$1" | grep -E 'com\.bond\.unity/|Assets/' | sort -u || true; fi; }
counts() { echo "errorCS=$(count 'error CS' "$1") warningCS=$(count 'warning CS' "$1") errorBC=$(count 'error BC' "$1")"; }
check_log() {
  if [ ! -f "$1" ]; then echo "$1 was not written" >&2; status=1; return; fi
  if [ "$(count 'error CS' "$1")" != 0 ]; then status=1; grep -E 'error CS|error BC' "$1" | sort -u | head -20 >&2; fi
  local warnings; warnings="$(own_warnings "$1")"
  if [ -n "$warnings" ]; then status=1; echo "own code has warnings (AGENTS rule 22):" >&2; printf '%s\n' "$warnings" | head -20 >&2; fi
}
for step in $steps; do
  case "$step" in
    compile)
      log="$out/compile.log"
      code=0; "$unity" -batchmode -nographics -quit -projectPath "$probe" -logFile "$log" || code=$?
      echo "compile exit=$code $(counts "$log")"
      [ $code -eq 0 ] || status=1
      check_log "$log"
      ;;
    EditMode|PlayMode)
      xml="$out/$step.xml"; log="$out/$step.log"; rm -f "$xml"
      code=0; "$unity" -batchmode -nographics -projectPath "$probe" -runTests -testPlatform "$step" -testResults "$xml" -logFile "$log" || code=$?
      run="$(grep -m1 -o '<test-run [^>]*>' "$xml" 2>/dev/null || true)"
      attr() { local value; value="$(printf '%s' "$run" | sed -n "s/.* $1=\"\([0-9]*\)\".*/\1/p")"; echo "${value:-0}"; }
      total="$(attr total)"; failed="$(attr failed)"
      echo "$step exit=$code total=$total passed=$(attr passed) failed=$failed $(counts "$log")"
      if [ $code -ne 0 ] || [ "$total" -eq 0 ] || [ "$failed" -ne 0 ]; then
        status=1
        if [ -f "$log" ]; then grep -E 'error CS|Failed|Exception' "$log" | sort -u | head -20 >&2 || true; fi
      fi
      check_log "$log"
      ;;
    *) echo "unknown step $step" >&2; status=1 ;;
  esac
done
exit $status
