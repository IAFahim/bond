import argparse
import json
import os
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(root / "eng"))
from unity_versions import check_source_version

parser = argparse.ArgumentParser(description="Resolve BondPlayground packages from sibling source checkouts")
parser.add_argument("--check", action="store_true", help="validate packages and source references without writing")
parser.add_argument("--sa-root", type=Path, help="select a specific SA source checkout")
parser.add_argument("--ui", action="store_true", help="include the Tl UI packages")
parser.add_argument("--scene", action="store_true", help="include SA scene animation")
parser.add_argument("--inbetween", action="store_true", help="include SA scene animation and inbetween packages")
args = parser.parse_args()

manifest = root / "unity/BondPlayground/Packages/manifest.json"
project = json.loads(manifest.read_text())
sa = args.sa_root or root.parent / "sa"
if args.sa_root is None and not sa.exists() and (root.parent / "sa-motion").exists():
    sa = root.parent / "sa-motion"
tl = root.parent / "tl"
packages = [
    root.parent / "grid-influence/unity/com.gi.entities",
    tl / "unity/com.tl.unity",
    tl / "packs/Motion",
    sa / "packages/com.sa.motion.unity",
]
if args.ui:
    packages.extend([tl / "unity/com.tl.ui", tl / "unity/com.tl.unity.ui"])
if args.scene or args.inbetween:
    packages.append(sa / "packages/com.sa.unity")
if args.inbetween:
    for name in ("com.sa.inbetween", "com.sa.inbetween.sa", "com.sa.inbetween.sa.timeline"):
        packages.append(sa / "inbetween/unity" / name)

provided = set()
for folder in packages:
    package = json.loads((folder / "package.json").read_text())
    name = package["name"]
    check_source_version(name, package["version"])
    if folder.parent.name == "packs":
        expected = "com.tl.pack." + folder.name.lower()
    else:
        expected = folder.name
    if name != expected:
        raise SystemExit(f"{folder}: expected {expected}, found {name}")
    for asmdef in folder.rglob("*.asmdef"):
        if not any(part.endswith("~") for part in asmdef.parts):
            provided.add(json.loads(asmdef.read_text(encoding="utf-8-sig"))["name"])
    location = "file:" + Path(os.path.relpath(folder, manifest.parent)).as_posix()
    project["dependencies"][name] = location
    print(name, location)

own = list((root / "packages/com.bond.unity").rglob("*.asmdef"))
provided.update(json.loads(asmdef.read_text())["name"] for asmdef in own)
for asmdef in own:
    for reference in json.loads(asmdef.read_text())["references"]:
        if reference == "SA.Runtime" and not (args.scene or args.inbetween):
            continue
        if (reference.startswith(("Gi.", "Tl.", "SA.")) or reference == "Gi") and reference not in provided:
            raise SystemExit(f"{asmdef}: missing sibling source assembly {reference}")

if not args.check:
    manifest.write_text(json.dumps(project, indent=2) + "\n")
