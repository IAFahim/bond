#!/usr/bin/env bash
# Adds py's Unity package (../py/unity/com.iafahim.py) to unity/BondPlayground, or takes it out with "remove".
# With it in, Bond.Unity.Sv.Py compiles and the sv playground gets py physics. Never commit the manifest while it is in.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
manifest=$root/unity/BondPlayground/Packages/manifest.json
py=${PY_REPO:-$root/../py}
package_path=file:../../../../py/unity/com.iafahim.py

set_manifest() {
  python3 - "$manifest" "$1" "$package_path" <<'PY'
import json, sys, collections
path, mode, value = sys.argv[1], sys.argv[2], sys.argv[3]
m = json.load(open(path), object_pairs_hook=collections.OrderedDict)
deps = m['dependencies']
if mode == 'add':
    deps['com.iafahim.py'] = value
else:
    deps.pop('com.iafahim.py', None)
open(path, 'w').write(json.dumps(m, indent=2) + '\n')
PY
}

case "${1:-add}" in
  remove)
    set_manifest remove
    git -C "$root" checkout -- unity/BondPlayground/Packages/packages-lock.json 2>/dev/null || true
    echo "py-unity: com.iafahim.py removed from $manifest"
    exit 0 ;;
  add) ;;
  -h|--help) sed -n 2,3p "$0"; exit 0 ;;
  *) echo "py-unity: unknown command '$1' (add or remove)" >&2; exit 1 ;;
esac

if [ ! -f "$py/unity/com.iafahim.py/package.json" ]; then
  pin=$(awk '$1=="py"{print $3}' "$root/eng/siblings.lock")
  echo "py-unity: py not found at $py" >&2
  echo "  git clone https://github.com/IAFahim/py.git $py && git -C $py checkout $pin" >&2
  exit 1
fi
set_manifest add
echo "py-unity: com.iafahim.py added to $manifest ($package_path); open unity/BondPlayground and run Bond > Build Sv Lego Playground"
