import hashlib
import json
import re
import sys
from pathlib import Path

mode, destination = sys.argv[1:]
package = Path(destination)
root = Path(__file__).resolve().parents[1]
host = "Runtime/Core/Host/Mem.cs"
canonical = root / "packages/com.bond.unity"
if not (root / "src/Bond.Core/Host/Mem.cs").is_file() or not (package / host).is_file():
    sys.exit("Bond.Core requires a Mem.cs adapter in each host")
for area in ("Bond.Core", "Bond.Author"):
    for source in (root / "src" / area).rglob("*.cs"):
        if {"bin", "obj"}.intersection(source.relative_to(root).parts):
            continue
        if re.search(r"^\s*(?:using (?:global::)?Unity\.|#.*\bUNITY_\w+)", source.read_text(encoding="utf-8-sig"), re.MULTILINE):
            sys.exit(f"{source}: keep Unity dependencies in the Unity host")

legacy = {}
for line in Path(__file__).with_name("unity-guids.txt").read_text().splitlines():
    guid, path = line.split(maxsplit=1)
    legacy[path] = guid

assets = {line[66:] for line in (package / "SHA256SUMS").read_text().splitlines()}
assets.add(host)
folders = {parent.as_posix() for asset in assets for parent in Path(asset).parents if parent != Path(".")}
for relative in sorted(assets | folders):
    meta = package / (relative + ".meta")
    guid = legacy.get(relative) or hashlib.sha256(("com.bond.unity/" + relative).encode()).hexdigest()[:32]
    if mode == "sync" and not meta.exists() and relative in legacy:
        original = canonical / (relative + ".meta")
        if original.is_file():
            meta.write_bytes(original.read_bytes())
    if mode == "sync" and not meta.exists() and relative not in legacy:
        importer = "folderAsset: yes\nDefaultImporter" if relative in folders else {
            ".cs": "MonoImporter",
            ".asmdef": "AssemblyDefinitionImporter",
            ".json": "TextScriptImporter",
        }.get(meta.with_suffix("").suffix, "DefaultImporter")
        meta.write_text(f"fileFormatVersion: 2\nguid: {guid}\n{importer}:\n  externalObjects: {{}}\n")
    if not meta.is_file() or f"guid: {guid}" not in meta.read_text(encoding="utf-8-sig").splitlines():
        sys.exit(f"missing or changed GUID in {meta}")

seen = set()
for meta in package.rglob("*.meta"):
    if not meta.with_suffix("").exists():
        sys.exit(f"orphan metadata: {meta}")
    match = re.search(r"^guid: ([0-9a-f]{32})$", meta.read_text(encoding="utf-8-sig"), re.MULTILINE)
    if not match or match[1] in seen:
        sys.exit(f"invalid or duplicate GUID in {meta}")
    seen.add(match[1])

for path in package.rglob("*.asmdef"):
    assembly = json.loads(path.read_text(encoding="utf-8-sig"))
    for reference in assembly.get("precompiledReferences", []) + assembly["references"]:
        if reference in {"Gi.dll", "SA.Animation.dll", "SA.Motion.dll", "Tl.Core.dll"}:
            sys.exit(f"{path}: use a source assembly reference for {reference}")
