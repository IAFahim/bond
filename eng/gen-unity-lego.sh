#!/usr/bin/env bash
# Regenerates the Lego pack code that packages/com.bond.unity/Runtime/SvLego compiles:
#   Generated/Bond: the verb table, rule names and the checked rule rows (Bond.Gen, from packs/lego/*.bond.json)
#   Generated/Sv:   sv's kernels, Burst phase jobs and PackWorld for Unity (sv's HostEmitter.Unity, from ../sv/packs/lego)
# Run after changing packs/lego or the sv Lego pack; commit the result. A bad rule row stops it.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
sv_pack=${SV_LEGO_PACK:-$root/../sv/packs/lego}
out=$root/packages/com.bond.unity/Runtime/SvLego/Generated
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
mkdir -p "$out/Bond" "$out/Sv"
dotnet run --project "$root/src/Bond.Gen" -c Release -- \
  --pack "$sv_pack" \
  --speak "$root/packs/lego/speak.bond.json" --words "$root/packs/lego/words.bond.json" --rules "$root/packs/lego/rules.bond.json" \
  --out "$out/Bond" --namespace Bond.Lego \
  --unity-sv "$out/Sv" --sv-namespace LegoPackSv
rm -f "$out/Bond/SayCommands.g.cs" "$out/Bond/SayCommands.g.cs.meta"   # Needle's tool interfaces: not used in Unity
for f in "$out"/Bond/*.g.cs "$out"/Sv/*; do tmp=$(mktemp); tr -d '\r' < "$f" | sed '1s/^\xEF\xBB\xBF//' > "$tmp" && mv "$tmp" "$f"; done
echo "gen-unity-lego: $(ls "$out/Bond" | grep -c '\.g\.cs$') Bond files, $(ls "$out/Sv" | grep -vc '\.meta$') sv files in $out"
