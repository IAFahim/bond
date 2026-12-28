#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
dest=$scratch/com.bond.unity
cp -R "$root/packages/com.bond.unity" "$dest"
sync="$root/tools/sync-unity.sh"
core=$dest/Runtime/Core
author=$dest/Runtime/Author

reject() {
  local file=$1 mode=${2:---check}
  if bash "$sync" "$mode" "$dest" >"$scratch/check.log" 2>&1 || ! grep -qF "$(basename "$file")" "$scratch/check.log"; then
    cat "$scratch/check.log" >&2
    echo "expected $mode to reject $file" >&2
    exit 1
  fi
}

for area in Core Author; do
  for suffix in gen.csproj Analyzers.gen.props; do
    project="$dest/Runtime/$area/Bond.$area.$suffix"
    printf 'Unity IDE output\r\n' > "$project"
  done
done
bash "$sync" --check "$dest"
bash "$sync" sync "$dest"
cmp "$root/packages/com.bond.unity/SHA256SUMS" "$dest/SHA256SUMS"
grep -qF 'Unity IDE output' "$core/Bond.Core.gen.csproj"

for file in "$core/Extra.cs" "$author/Extra.gen.csproj" "$core/Bond.Author.gen.csproj" \
            "$core/Bond.Core.gen.props" "$core/Host/Bond.Core.gen.csproj" "$core/Bond.Core.gen.csproj.dll" \
            "$dest/Runtime/Sv/Glue/Bond.Core.gen.csproj" "$dest/Runtime/Stale.DLL" "$author/.hidden"; do
  touch "$file"
  reject "$file"
  rm "$file"
done

source=$core/Primitives.cs
meta=$source.meta
cp "$meta" "$core/Bond.Core.gen.csproj.meta"
reject "$core/Bond.Core.gen.csproj.meta"
rm "$core/Bond.Core.gen.csproj.meta"
mv "$meta" "$scratch/saved.meta"
reject "$meta"
mv "$scratch/saved.meta" "$meta"
mv "$source" "$scratch/original.cs"
cp "$scratch/original.cs" "$source"
printf 'drift\n' >> "$source"
reject "$source"
rm "$source"
ln "$scratch/original.cs" "$source"
reject "$source" sync
cmp "$scratch/original.cs" "$root/packages/com.bond.unity/Runtime/Core/Primitives.cs"
rm "$source"
if [ "${OS:-}" != Windows_NT ]; then
  ln -s "$scratch/original.cs" "$source"
  reject "$source" sync
  rm "$source"
  rm "$core/Bond.Core.gen.csproj"
  ln -s "$scratch/original.cs" "$core/Bond.Core.gen.csproj"
  reject "$core/Bond.Core.gen.csproj"
  rm "$core/Bond.Core.gen.csproj"
fi
mv "$scratch/original.cs" "$source"
bash "$sync" --check "$dest"
