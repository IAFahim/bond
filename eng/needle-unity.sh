#!/usr/bin/env bash
# Adds Needle (commands typed or spoken in words) to bond's Unity project, unity/BondPlayground.
#   bash eng/needle-unity.sh          build needle-cs's Unity plugin, fetch the model if missing, copy it into
#                                     StreamingAssets, and add com.needle.inference to the project's manifest
#   bash eng/needle-unity.sh remove   take com.needle.inference out of the manifest again (the model file stays)
# needle-cs must sit next to bond (../needle-cs). Its Unity package cannot come from a Git URL: the plugin dll it
# compiles against is made by its tools/pack-unity.sh and is not in git; the tracked plugin files it rewrites are put back
# so needle-cs stays clean. Do not commit the manifest while Needle is in. The words scene and its Needle settings live in
# Assets/BondSvPlaygroundWords, which git ignores.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
project=$root/unity/BondPlayground
manifest=$project/Packages/manifest.json
needle=${NEEDLE_CS:-$root/../needle-cs}
package_path=file:../../../../needle-cs/unity/com.needle.inference
model=needle3.cact
speech_model=whistle.cact
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

set_manifest() {
  python3 - "$manifest" "$1" "$package_path" <<'PY'
import json, sys, collections
path, mode, value = sys.argv[1], sys.argv[2], sys.argv[3]
m = json.load(open(path), object_pairs_hook=collections.OrderedDict)
deps = m['dependencies']
if mode == 'add':
    deps['com.needle.inference'] = value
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

if [ -z "$(dotnet --list-sdks 2>/dev/null)" ] && [ -x "$HOME/.dotnet/dotnet" ]; then
  export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH
fi

pin=$(awk '$1=="needle-cs"{print $3}' "$root/eng/siblings.lock")
if [ -n "$(git -C "$needle" status --porcelain)" ]; then
  echo "needle-unity: $needle has uncommitted changes; commit or stash them first (the plugin build rewrites files there)" >&2
  exit 1
fi
if [ "$(git -C "$needle" rev-parse HEAD)" != "$pin" ] && [ "${BOND_SIBLINGS:-}" != "any" ]; then
  echo "needle-unity: $needle is not at the pinned $pin; run: git -C $needle checkout $pin (or BOND_SIBLINGS=any)" >&2
  exit 1
fi

echo "needle-unity: building needle-cs's Unity plugin"
(cd "$needle" && bash tools/pack-unity.sh > /dev/null)
git -C "$needle" checkout -- unity/com.needle.inference/Runtime/Plugins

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
