#!/usr/bin/env bash
# One command for everything that runs on a laptop. Ends with "bond-verify: all green".
#   bash eng/bond-verify.sh          build (netstandard2.1 + net10.0, warnings are errors) and run every test
#   bash eng/bond-verify.sh bench    also print timings
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# A failed build must stop everything: never run tests from an old binary.
build() {
  rm -rf src/*/bin src/*/obj tests/*/bin tests/*/obj
  local log
  log="$(mktemp)"
  # The libraries for both targets (netstandard2.1 is the one Unity uses), then the tests.
  if ! dotnet build src/Bond.Author -c Release -v quiet --nologo "$@" > "$log" 2>&1 \
     || ! dotnet build tests/Bond.Tests -c Release -v quiet --nologo "$@" >> "$log" 2>&1; then
    grep -E "error" "$log" | sort -u | head -20
    rm -f "$log"
    echo "bond-verify: BUILD FAILED"
    exit 1
  fi
  rm -f "$log"
}

# 1. The portable code paths (what the netstandard2.1 build for Unity compiles), forced on .NET 10.
build -p:BondPortable=true
echo "portable code paths (BOND_PORTABLE)"
dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll | tail -1

# 2. The normal build.
build
ls src/Bond.Core/bin/Release/netstandard2.1/Bond.Core.dll src/Bond.Author/bin/Release/netstandard2.1/Bond.Author.dll > /dev/null
echo "built for netstandard2.1 and net10.0"
dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll
if [ "${1:-}" = "bench" ]; then
  echo
  dotnet tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll bench
fi
