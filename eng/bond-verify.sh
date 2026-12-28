#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
mode="${1:-}"

siblings() {
  local bad=0 name url pin head
  while read -r name url pin; do
    case "$name" in ''|'#'*) continue ;; esac
    if [ "$name" = sa ] && [ ! -d ../sa ] && [ -d ../sa-motion ]; then name=sa-motion; fi
    if [ ! -e "../$name/.git" ]; then
      echo "sibling $name: MISSING - clone it next to this repo: git clone $url ../$name && git -C ../$name checkout $pin"
      bad=1; continue
    fi
    head="$(git -C "../$name" rev-parse HEAD)"
    if [ -n "$(git -C "../$name" status --porcelain)" ]; then
      echo "sibling $name: $head DIRTY (uncommitted changes or untracked files, which get compiled too) - commit, stash or remove them first"; bad=1
    elif [ "$head" != "$pin" ] && [ "${BOND_SIBLINGS:-}" != "any" ]; then
      echo "sibling $name: $head, pinned $pin - run: git -C ../$name checkout $pin (or BOND_SIBLINGS=any, then pin)"; bad=1
    else
      if [ "$head" = "$pin" ]; then echo "sibling $name: $head (pinned)"; else echo "sibling $name: $head (NOT the pinned $pin)"; fi
    fi
  done < eng/siblings.lock
  if [ "$bad" != 0 ]; then echo "bond-verify: SIBLINGS NOT READY"; exit 1; fi
}

if [ "$mode" = "pin" ]; then
  tmp="$(mktemp)"
  while IFS= read -r line; do
    case "$line" in ''|'#'*) echo "$line"; continue ;; esac
    read -r name url _ <<< "$line"
    [ -e "../$name/.git" ] || { echo "sibling $name missing" >&2; rm -f "$tmp"; exit 1; }
    printf '%-17s%-46s%s\n' "$name" "$url" "$(git -C "../$name" rev-parse HEAD)"
  done < eng/siblings.lock > "$tmp"
  mv "$tmp" eng/siblings.lock
  cat eng/siblings.lock
  exit 0
fi
if [ "$mode" = "integration" ]; then siblings; fi

build() {
  rm -rf src/*/bin src/*/obj tests/*/bin tests/*/obj
  local log
  log="$(mktemp)"
  if ! dotnet build src/Bond.Author -c Release -v quiet --nologo "$@" > "$log" 2>&1 \
     || ! dotnet build tests/Bond.Tests -c Release -v quiet --nologo "$@" >> "$log" 2>&1 \
     || ! dotnet build tests/Bond.Bind.Tests -c Release -v quiet --nologo "$@" >> "$log" 2>&1; then
    grep -E "error" "$log" | sort -u | head -20
    rm -f "$log"
    echo "bond-verify: BUILD FAILED"
    exit 1
  fi
  rm -f "$log"
}

build -p:BondPortable=true
echo "portable code paths (BOND_PORTABLE)"
dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll | tail -1
dotnet tests/Bond.Bind.Tests/bin/Release/net10.0/Bond.Bind.Tests.dll | tail -1

build
ls src/Bond.Core/bin/Release/netstandard2.1/Bond.Core.dll src/Bond.Author/bin/Release/netstandard2.1/Bond.Author.dll > /dev/null
echo "built for netstandard2.1 and net10.0"
dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll
dotnet tests/Bond.Bind.Tests/bin/Release/net10.0/Bond.Bind.Tests.dll
if [ "$mode" = "bench" ]; then
  echo
  dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll bench
  if [ -e ../sv/.git ] && [ -e ../grid-influence/.git ] && [ -e ../py/.git ]; then
    echo
    dotnet build samples/Elements -c Release -v quiet --nologo > /dev/null
    dotnet samples/Elements/bin/Release/net10.0/Elements.dll bench packs/elements
  fi
fi

if [ "$mode" = "integration" ]; then
  log="$(mktemp)"
  if ! dotnet build tests/Bond.Integration.Tests -c Release -v quiet --nologo > "$log" 2>&1; then
    grep -E "error" "$log" | sort -u | head -20; rm -f "$log"
    echo "bond-verify: INTEGRATION BUILD FAILED"; exit 1
  fi
  if ! dotnet test tests/Bond.Integration.Tests -c Release --no-build --nologo > "$log" 2>&1; then
    grep -E "Failed |error|Assert" "$log" | head -30; rm -f "$log"
    echo "bond-verify: INTEGRATION TESTS FAILED"; exit 1
  fi
  grep -E "Passed!|Total tests|Passed:" "$log" | tail -1
  if ! dotnet build src/Bond.Elements -c Release -v quiet --nologo -warnaserror > "$log" 2>&1 \
     || ! dotnet build tests/Bond.Elements.Tests -c Release -v quiet --nologo -warnaserror >> "$log" 2>&1 \
     || ! dotnet build samples/Elements -c Release -v quiet --nologo -warnaserror >> "$log" 2>&1; then
    grep -E "error" "$log" | sort -u | head -20; rm -f "$log"
    echo "bond-verify: ELEMENTS BUILD FAILED"; exit 1
  fi
  if ! dotnet test tests/Bond.Elements.Tests -c Release --no-build --nologo > "$log" 2>&1; then
    tail -n 60 "$log"; rm -f "$log"
    echo "bond-verify: ELEMENTS TESTS FAILED"; exit 1
  fi
  grep -E "Passed!|Total tests|Passed:" "$log" | tail -1
  if ! dotnet samples/Elements/bin/Release/net10.0/Elements.dll packs/elements 900 60 > "$log" 2>&1; then
    tail -3 "$log"; rm -f "$log"
    echo "bond-verify: ELEMENTS SAMPLE REWIND MISMATCH"; exit 1
  fi
  tail -1 "$log"
  rm -f "$log"
  echo "bond-verify: integration green against the siblings above"
fi
echo "bond-verify: all green"
