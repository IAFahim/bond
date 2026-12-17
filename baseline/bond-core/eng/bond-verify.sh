#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

build() {
  rm -rf src/*/bin src/*/obj tests/*/bin tests/*/obj
  local log
  log="$(mktemp)"
  if ! dotnet build src/Bond.Author -c Release -v quiet --nologo "$@" > "$log" 2>&1 \
     || ! dotnet build tests/Bond.Tests -c Release -v quiet --nologo "$@" >> "$log" 2>&1; then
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

build
ls src/Bond.Core/bin/Release/netstandard2.1/Bond.Core.dll src/Bond.Author/bin/Release/netstandard2.1/Bond.Author.dll > /dev/null
echo "built for netstandard2.1 and net10.0"
dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll
if [ "${1:-}" = "bench" ]; then
  echo
  dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll bench
fi
