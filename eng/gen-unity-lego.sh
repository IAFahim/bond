#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
sv_pack=${SV_LEGO_PACK:-$root/../sv/packs/lego}
out=$root/packages/com.bond.unity/Bond.Unity.SvLego/Generated
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
mkdir -p "$out/Bond" "$out/Sv"
dotnet run --project "$root/src/Bond.Gen" -c Release -- \
  --pack "$sv_pack" \
  --speak "$root/packs/lego/speak.bond.json" --words "$root/packs/lego/words.bond.json" --rules "$root/packs/lego/rules.bond.json" \
  --out "$out/Bond" --namespace Bond.Lego \
  --unity-sv "$out/Sv" --sv-namespace LegoPackSv
needle_out=$root/packages/com.bond.unity/Bond.Unity.SvLego.Needle/Generated
mkdir -p "$needle_out"
mv "$out/Bond/SayCommands.g.cs" "$needle_out/SayCommands.g.cs"
rm -f "$out/Bond/SayCommands.g.cs.meta"

needle=${NEEDLE_CS:-$root/../needle-cs}
work=$(mktemp -d)
native() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
root_ref=$(native "$root")
needle_ref=$(native "$needle")
trap 'rm -rf "$work"' EXIT
cp "$needle_out/SayCommands.g.cs" "$work/"
cat > "$work/NeedleSnapshot.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>9</LangVersion>
    <Nullable>disable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
    <CompilerGeneratedFilesOutputPath>generated</CompilerGeneratedFilesOutputPath>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="$root_ref/src/Bond.Core/Bond.Core.csproj" />
    <ProjectReference Include="$needle_ref/src/Needle/Needle.csproj" />
    <ProjectReference Include="$needle_ref/src/Needle.Generators/Needle.Generators.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
</Project>
XML
dotnet build "$work/NeedleSnapshot.csproj" -c Release -v quiet --nologo > "$work/build.log" 2>&1 || { cat "$work/build.log"; exit 1; }
found=0
kept=" SayCommands.g.cs "
while IFS= read -r f; do
  name=$(basename "$f" .g.cs)
  name=${name##*.}.g.cs
  cp "$f" "$needle_out/$name"
  kept="$kept$name "
  found=$((found + 1))
done < <(find "$work/generated" -name '*Tools.g.cs')
[ "$found" -gt 0 ] || { echo "gen-unity-lego: Needle's generator wrote nothing" >&2; exit 1; }
for f in "$needle_out"/*.g.cs; do
  case "$kept" in *" $(basename "$f") "*) ;; *) rm -f "$f" "$f.meta" ;; esac
done

for f in "$out"/Bond/*.g.cs "$out"/Sv/* "$needle_out"/*.g.cs; do tmp=$(mktemp); tr -d '\r' < "$f" | sed '1s/^\xEF\xBB\xBF//' > "$tmp" && mv "$tmp" "$f"; done
echo "gen-unity-lego: $(ls "$out/Bond" | grep -c '\.g\.cs$') Bond files, $(ls "$out/Sv" | grep -vc '\.meta$') sv files, $(ls "$needle_out" | grep -c '\.g\.cs$') Needle files"
