#!/usr/bin/env bash
# Bakes the Lego rules into sv rows (issue #13): packs/lego/rules.bond.json plus the test-only
# tests/Sv.Kernels.LegoBaked/coverage.bond.json become edge rows appended to a copy of sv's Lego pack in
# tests/Sv.Kernels.LegoBaked/pack. That project compiles the copy into kernels, and BakeTests plays one
# recorded session with the reactors and with those rows. The sv pack itself is never edited.
# Run after changing packs/lego or the sv Lego pack; commit the result. It prints which rules baked and why
# the others did not.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
sv_pack=${SV_LEGO_PACK:-$root/../sv/packs/lego}
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet run --project "$root/src/Bond.Gen" -c Release -- \
  --pack "$sv_pack" \
  --speak "$root/packs/lego/speak.bond.json" --words "$root/packs/lego/words.bond.json" \
  --rules "$root/packs/lego/rules.bond.json" --rules "$root/tests/Sv.Kernels.LegoBaked/coverage.bond.json" \
  --bake "$root/tests/Sv.Kernels.LegoBaked/pack"
