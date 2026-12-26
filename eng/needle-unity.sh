#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
project=$root/unity/BondPlayground
manifest=$project/Packages/manifest.json
needle=${NEEDLE_CS:-$root/../needle-cs}
package=$needle/unity/com.needle.inference
model=needle3.cact
speech_model=whistle.cact

set_manifest() {
  python3 - "$manifest" "$1" "$package" <<'PY'
import json, sys, collections, os
path, mode, value = sys.argv[1], sys.argv[2], sys.argv[3]
m = json.load(open(path), object_pairs_hook=collections.OrderedDict)
deps = m['dependencies']
if mode == 'add':
    deps['com.needle.inference'] = 'file:' + os.path.relpath(value, os.path.dirname(path)).replace(os.sep, '/')
else:
    deps.pop('com.needle.inference', None)
open(path, 'w').write(json.dumps(m, indent=2) + '\n')
PY
}

case "${1:-add}" in
  remove)
    set_manifest remove
    git -C "$root" checkout -- unity/BondPlayground/Packages/packages-lock.json 2>/dev/null || true
    echo "needle-unity: com.needle.inference removed from $manifest (the words scene in Assets/BondSvPlaygroundWords stays, unused)"
    exit 0 ;;
  add) ;;
  -h|--help) sed -n 2,7p "$0"; exit 0 ;;
  *) echo "needle-unity: unknown command '$1' (add or remove)" >&2; exit 1 ;;
esac

if [ ! -e "$needle/.git" ]; then
  pin=$(awk '$1=="needle-cs"{print $3}' "$root/eng/siblings.lock")
  echo "needle-unity: needle-cs not found at $needle" >&2
  echo "  git clone https://github.com/iafahim/needle-cs $needle && git -C $needle checkout $pin" >&2
  exit 1
fi

pin=$(awk '$1=="needle-cs"{print $3}' "$root/eng/siblings.lock")
if [ -n "$(git -C "$needle" status --porcelain)" ]; then
  echo "needle-unity: $needle has uncommitted changes; commit or stash them first" >&2
  exit 1
fi
if [ "$(git -C "$needle" rev-parse HEAD)" != "$pin" ] && [ "${BOND_SIBLINGS:-}" != "any" ]; then
  echo "needle-unity: $needle is not at the pinned $pin; run: git -C $needle checkout $pin (or BOND_SIBLINGS=any)" >&2
  exit 1
fi

python3 -B - "$root/eng" "$package" <<'PYTHON'
import json
import sys
from pathlib import Path

sys.path.insert(0, sys.argv[1])
from unity_versions import check_source_version

package = Path(sys.argv[2])
manifest = json.loads((package / "package.json").read_text(encoding="utf-8-sig"))
check_source_version("com.needle.inference", manifest["version"])
assembly = package / "Runtime/Inference/Needle.Inference.asmdef"
if manifest["name"] != "com.needle.inference" or not assembly.is_file() or json.loads(assembly.read_text())["name"] != "Needle.Inference":
    sys.exit(f"needle-unity: missing Needle.Inference source assembly in {package}")
PYTHON

if [ ! -f "$needle/ref/hf/$model" ] || [ ! -f "$needle/ref/hf/whistle/$speech_model" ]; then
  echo "needle-unity: downloading the Needle and Whistle models (Hugging Face, Apache-2.0)"
  (cd "$needle" && bash tools/fetch.sh)
fi

mkdir -p "$project/Assets/StreamingAssets"
cp "$needle/ref/hf/$model" "$project/Assets/StreamingAssets/$model"
cp "$needle/ref/hf/whistle/$speech_model" "$project/Assets/StreamingAssets/$speech_model"
set_manifest add
echo "needle-unity: ready. Open unity/BondPlayground, choose Bond > Build Sv Lego Playground once, then open"
echo "  Assets/BondSvPlaygroundWords/BondSvPlaygroundWords.unity: the sv playground with a 'Say it in words' box."
echo "  Packages/manifest.json now lists com.needle.inference; do not commit that. 'bash eng/needle-unity.sh remove' takes it out."
