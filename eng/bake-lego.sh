#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
sv_pack=${SV_LEGO_PACK:-$root/../sv/packs/lego}
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet run --project "$root/src/Bond.Gen" -c Release -- \
  --pack "$sv_pack" \
  --speak "$root/packs/lego/speak.bond.json" --words "$root/packs/lego/words.bond.json" \
  --rules "$root/packs/lego/rules.bond.json" --rules "$root/tests/Sv.Kernels.LegoBaked/coverage.bond.json" \
  --bake "$root/tests/Sv.Kernels.LegoBaked/pack"
