#!/usr/bin/env bash
set -euo pipefail
export LC_ALL=C # byte order, so SHA256SUMS is identical on every machine

root=$(cd "$(dirname "$0")/.." && pwd)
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

# The sv glue that has no tl, gi or sa in it: the Unity assembly Bond.Unity.Sv compiles these copies.
sv_glue="SvBondSink.cs SvBondSource.cs SvStateReader.cs IHostBridge.cs BondDriver.cs"
# The gi and sa bridge states: Bond.Unity.Sv.Gi and Bond.Unity.Sv.Sa compile these, so a project without gi or sa still compiles.
gi_glue="GiBondBridge.cs"
sa_glue="SaMotionBridge.cs"

sources() {
  (cd "$root/src/Bond.Core" && find . -name '*.cs' -not -path './bin/*' -not -path './obj/*' | sed 's|^\./||' | sort | sed 's|^|Runtime/Core/|')
  (cd "$root/src/Bond.Author" && find . -name '*.cs' -not -path './bin/*' -not -path './obj/*' | sed 's|^\./||' | sort | sed 's|^|Runtime/Author/|')
  for f in $sv_glue; do printf 'Runtime/Sv/Glue/%s\n' "$f"; done
  for f in $gi_glue; do printf 'Runtime/SvGi/Glue/%s\n' "$f"; done
  for f in $sa_glue; do printf 'Runtime/SvSa/Glue/%s\n' "$f"; done
}

src_of() {
  case "$1" in
    Runtime/Core/*)   printf '%s' "$root/src/Bond.Core/${1#Runtime/Core/}" ;;
    Runtime/Author/*) printf '%s' "$root/src/Bond.Author/${1#Runtime/Author/}" ;;
    Runtime/Sv/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/Sv/Glue/}" ;;
    Runtime/SvGi/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/SvGi/Glue/}" ;;
    Runtime/SvSa/Glue/*) printf '%s' "$root/src/Sv.Bond/${1#Runtime/SvSa/Glue/}" ;;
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

meta_entries() {
  printf 'Runtime/Core/Bond.Core.asmdef\n'
  printf 'Runtime/Core/csc.rsp\n'
  printf 'Runtime/Author/Bond.Author.asmdef\n'
  printf 'Runtime/Author/csc.rsp\n'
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
  mkdir -p "$dest/Runtime/Core" "$dest/Runtime/Author" "$dest/Runtime/Sv/Glue" "$dest/Runtime/SvGi/Glue" "$dest/Runtime/SvSa/Glue"
  for area in Runtime/Core Runtime/Author Runtime/Sv/Glue Runtime/SvGi/Glue Runtime/SvSa/Glue; do
    [ -d "$dest/$area" ] || continue
    (cd "$dest" && find "$area" -type f -name '*.cs' | sort) | while read -r present; do
      if ! printf '%s\n' "$wanted" | grep -qxF "$present"; then
        rm -f "$dest/$present" "$dest/$present.meta"
      fi
    done
  done

  printf '%s\n' "$wanted" | while read -r file; do
    mkdir -p "$dest/$(dirname "$file")"
    tr -d '\r' < "$(src_of "$file")" > "$dest/$file"
  done

  asmdef Bond.Core Bond '"Unity.Burst", "Unity.Collections"' false > "$dest/Runtime/Core/Bond.Core.asmdef"
  rsp_content > "$dest/Runtime/Core/csc.rsp"
  asmdef Bond.Author Bond.Author '"Bond.Core"' true > "$dest/Runtime/Author/Bond.Author.asmdef"
  rsp_content > "$dest/Runtime/Author/csc.rsp"

  printf '%s\n' "$wanted" | sums > "$dest/SHA256SUMS"
  # The last commit that touched the copied sources, not HEAD: HEAD moves with every commit
  # (including the one that records this file), so it would never settle.
  (cd "$root" && {
    c=$(git log -1 --format=%H -- src/Bond.Core src/Bond.Author src/Sv.Bond 2>/dev/null) || c=""
    if [ -z "$c" ]; then printf 'uncommitted\n'
    elif [ -n "$(git status --porcelain -- src/Bond.Core src/Bond.Author src/Sv.Bond)" ]; then printf '%s-dirty\n' "$c"
    else printf '%s\n' "$c"; fi
  }) > "$dest/SOURCE_COMMIT"
  echo "synced $(wc -l < "$dest/SHA256SUMS") files into $dest"
  exit 0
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
    (cd "$dest" && { find Runtime/Core Runtime/Author -type f -not -name '*.meta'; find Runtime/Sv/Glue Runtime/SvGi/Glue Runtime/SvSa/Glue -type f -not -name '*.meta'; } 2>/dev/null | sort)
    cut -c 67- "$dest/SHA256SUMS" | sort
  } | sort | uniq -u
)
if [ -n "$extras" ]; then
  echo "untracked files in synced package directories:" >&2
  printf '%s\n' "$extras" >&2
  exit 1
fi

echo "unity-sync check passed ($(wc -l < "$dest/SHA256SUMS") files matched)"
