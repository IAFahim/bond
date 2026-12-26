#!/usr/bin/env bash
set -euo pipefail
export LC_ALL=C

root=$(cd "$(dirname "$0")/.." && pwd)
python=python
if [ "${OS:-}" != Windows_NT ] && command -v python3 >/dev/null; then python=python3; fi
mode=sync
dest=""

for arg in "$@"; do
  case "$arg" in
    sync) mode=sync ;;
    check|--check) mode=check ;;
    -h|--help)
      echo "usage: eng/unity-sync.sh [sync|check|--check] [packages/com.bond.unity]" >&2
      exit 0 ;;
    *)
      if [ -n "$dest" ]; then
        echo "unexpected argument: $arg" >&2
        exit 2
      fi
      dest=$arg ;;
  esac
done

dest=${dest:-packages/com.bond.unity}
case "$dest" in
  /*) ;;
  *) dest="$root/$dest" ;;
esac

sv_glue="SvBondSink.cs SvBondSource.cs SvStateReader.cs IHostBridge.cs BondDriver.cs ValueWatch.cs"
gi_glue="GiBondBridge.cs"
sa_glue="SaMotionBridge.cs"
py_glue="PyBondBridge.cs"
el_glue="ElementsData.cs ElementsJson.cs ElementsPack.cs ElementsSession.cs"
el_data="elements.sv.json materials.json glue.json scene.json"

host_files() {
  (cd "$root/src/Bond.Core/Host" && find . -type f -name '*.cs' | sed 's|^\./|Runtime/Core/Host/|' | sort)
}

hosts=$(host_files)
while IFS= read -r file; do
  if [ ! -f "$root/packages/com.bond.unity/$file" ]; then
    echo "missing Unity host adapter: $file" >&2
    exit 1
  fi
done <<< "$hosts"

sources() {
  (cd "$root/src/Bond.Core" && find . -name '*.cs' -not -path './Host/*' -not -path './bin/*' -not -path './obj/*' | sed 's|^\./||' | sort | sed 's|^|Runtime/Core/|')
  (cd "$root/src/Bond.Author" && find . -name '*.cs' -not -path './bin/*' -not -path './obj/*' | sed 's|^\./||' | sort | sed 's|^|Runtime/Author/|')
  for f in $sv_glue; do printf 'Runtime/Sv/Glue/%s\n' "$f"; done
  for f in $gi_glue; do printf 'Runtime/SvGi/Glue/%s\n' "$f"; done
  for f in $sa_glue; do printf 'Runtime/SvSa/Glue/%s\n' "$f"; done
  for f in $py_glue; do printf 'Runtime/SvPy/Glue/%s\n' "$f"; done
  for f in $el_glue; do printf 'Runtime/Elements/Glue/%s\n' "$f"; done
  for f in $el_data; do printf 'Runtime/Elements/Data/%s\n' "$f"; done
}

src_of() {
  case "$1" in
    Runtime/Core/*)   printf '%s' "$root/src/Bond.Core/${1#Runtime/Core/}" ;;
    Runtime/Author/*) printf '%s' "$root/src/Bond.Author/${1#Runtime/Author/}" ;;
    Runtime/Sv/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/Sv/Glue/}" ;;
    Runtime/SvGi/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/SvGi/Glue/}" ;;
    Runtime/SvSa/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/SvSa/Glue/}" ;;
    Runtime/SvPy/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/SvPy/Glue/}" ;;
    Runtime/Elements/Glue/*) printf '%s' "$root/src/Bond.Elements/${1#Runtime/Elements/Glue/}" ;;
    Runtime/Elements/Data/*) printf '%s' "$root/packs/elements/${1#Runtime/Elements/Data/}" ;;
    *) return 1 ;;
  esac
}

asmdef() {
  local name=$1 ns=$2 references=$3 engine=$4
  cat <<JSON
{
  "name": "$name",
  "rootNamespace": "$ns",
  "references": [$references],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": true,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": $engine
}
JSON
}

rsp_content() {
  printf '%s\n%s\n' "-define:BOND_PORTABLE" "-nullable:disable"
}

areas=(Runtime/Core Runtime/Author Runtime/Sv/Glue Runtime/SvGi/Glue Runtime/SvSa/Glue Runtime/SvPy/Glue Runtime/Elements/Glue Runtime/Elements/Data)

unity_files() {
  (cd "$dest" && find "${areas[@]}" -type f -not -name '*.meta' | sort)
}

sums() {
  {
    while read -r file; do
      printf '%s  %s\n' "$(tr -d '\r' < "$(src_of "$file")" | sha256sum | cut -d' ' -f1)" "$file"
    done
    printf '%s  %s\n' "$(asmdef Bond.Core Bond '"Unity.Burst", "Unity.Collections"' false | tr -d '\r' | sha256sum | cut -d' ' -f1)" "Runtime/Core/Bond.Core.asmdef"
    printf '%s  %s\n' "$(rsp_content | tr -d '\r' | sha256sum | cut -d' ' -f1)" "Runtime/Core/csc.rsp"
    printf '%s  %s\n' "$(asmdef Bond.Author Bond.Author '"Bond.Core"' true | tr -d '\r' | sha256sum | cut -d' ' -f1)" "Runtime/Author/Bond.Author.asmdef"
    printf '%s  %s\n' "$(rsp_content | tr -d '\r' | sha256sum | cut -d' ' -f1)" "Runtime/Author/csc.rsp"
  } | sort -k2
}

if [ "$mode" = sync ]; then
  wanted=$(sources)
  while IFS= read -r file; do
    [ -f "$(src_of "$file")" ] || { echo "missing source for $file" >&2; exit 1; }
  done <<< "$wanted"
  for area in "${areas[@]}"; do
    mkdir -p "$dest/$area"
  done
  if [ ! "$dest" -ef "$root/packages/com.bond.unity" ]; then
    while IFS= read -r file; do
      mkdir -p "$dest/$(dirname "$file")"
      cp "$root/packages/com.bond.unity/$file" "$dest/$file"
    done <<< "$hosts"
  fi
  expected=$(printf '%s\n' "$wanted" | sums)
  expected_files=$(printf '%s\n' "$hosts" "$(cut -c 67- <<< "$expected")")
  unity_files | while IFS= read -r present; do
    if ! grep -qxF "$present" <<< "$expected_files"; then
      echo "stale file: $present; review and remove it and its meta before syncing" >&2
      exit 1
    fi
  done

  printf '%s\n' "$wanted" | while read -r file; do
    mkdir -p "$dest/$(dirname "$file")"
    tr -d '\r' < "$(src_of "$file")" > "$dest/$file"
  done

  asmdef Bond.Core Bond '"Unity.Burst", "Unity.Collections"' false > "$dest/Runtime/Core/Bond.Core.asmdef"
  rsp_content > "$dest/Runtime/Core/csc.rsp"
  asmdef Bond.Author Bond.Author '"Bond.Core"' true > "$dest/Runtime/Author/Bond.Author.asmdef"
  rsp_content > "$dest/Runtime/Author/csc.rsp"

  printf '%s\n' "$expected" > "$dest/SHA256SUMS"
  (cd "$root" && {
    c=$(git log -1 --format=%H -- src/Bond.Core src/Bond.Author src/Sv.Bond src/Bond.Elements packs/elements 2>/dev/null) || c=""
    if [ -z "$c" ]; then printf 'uncommitted\n'
    elif [ -n "$(git status --porcelain -- src/Bond.Core src/Bond.Author src/Sv.Bond src/Bond.Elements packs/elements)" ]; then printf '%s-dirty\n' "$c"
    else printf '%s\n' "$c"; fi
  }) > "$dest/SOURCE_COMMIT"
  echo "synced $(wc -l < "$dest/SHA256SUMS") files into $dest"
fi

[ -f "$dest/SHA256SUMS" ] || { echo "missing $dest/SHA256SUMS; run eng/unity-sync.sh sync" >&2; exit 1; }
wanted=$(sources | sums)
if ! printf '%s\n' "$wanted" | cmp -s - "$dest/SHA256SUMS"; then
  echo "package SHA256SUMS differs from Bond sources; run eng/unity-sync.sh sync" >&2
  exit 1
fi

while read -r sum file; do
  [ -f "$dest/$file" ] || { echo "missing $file in package" >&2; exit 1; }
  [ "$(tr -d '\r' < "$dest/$file" | sha256sum | cut -d' ' -f1)" = "$sum" ] || { echo "drift in $file" >&2; exit 1; }
done < "$dest/SHA256SUMS"

extras=$(
  {
    unity_files
    printf '%s\n' "$hosts"
    cut -c 67- "$dest/SHA256SUMS" | sort
  } | sort | uniq -u
)
if [ -n "$extras" ]; then
  echo "untracked files in synced package directories:" >&2
  printf '%s\n' "$extras" >&2
  exit 1
fi

"$python" -B "$root/eng/unity-assets.py" "$mode" "$dest"
echo "unity-sync check passed ($(wc -l < "$dest/SHA256SUMS") files matched)"
