import json
import re
import stat
import sys
from pathlib import Path

from unity_versions import SOURCE_MINIMUMS


def check_inventory(package, areas):
    expected = set(sys.stdin.read().splitlines())
    folders = {parent.as_posix() for file in expected for parent in Path(file).parents}
    sidecars = {
        Path(asset).with_suffix(suffix).as_posix()
        for asset in expected if asset.endswith(".asmdef")
        for suffix in (".gen.csproj", ".Analyzers.gen.props")
    }
    metadata = {name + ".meta" for name in expected | folders}
    prefixes = tuple(area + "/" for area in areas)
    pending = [package]
    while pending:
        path = pending.pop()
        entry = path.lstat()
        attributes = getattr(entry, "st_file_attributes", 0)
        if stat.S_ISLNK(entry.st_mode) or attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            sys.exit(f"linked package path: {path}")
        relative = path.relative_to(package).as_posix()
        mirrored = relative in areas or relative.startswith(prefixes)
        if stat.S_ISDIR(entry.st_mode):
            if mirrored and relative not in folders:
                sys.exit(f"unexpected mirror directory: {path}")
            pending.extend(path.iterdir())
            continue
        if not stat.S_ISREG(entry.st_mode) or entry.st_nlink != 1:
            sys.exit(f"expected an ordinary unlinked file: {path}")
        if path.suffix.lower() in {".dll", ".exe", ".so", ".dylib", ".a", ".lib", ".bundle"}:
            sys.exit(f"unexpected Unity plugin: {path}")
        if mirrored and relative not in expected and relative not in sidecars and relative not in metadata:
            sys.exit(f"unexpected mirror file: {path}")


mode, destination, *areas = sys.argv[1:]
package = Path(destination)
if mode == "inventory":
    if package.exists() or package.is_symlink():
        check_inventory(package, areas)
    sys.exit(0)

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
for source in (root / "src/Bond.Core/Host").rglob("*.cs"):
    relative = "Runtime/Core/Host/" + source.relative_to(root / "src/Bond.Core/Host").as_posix()
    if not (package / relative).is_file():
        sys.exit(f"missing Unity host adapter: {relative}")
    assets.add(relative)
folders = {parent.as_posix() for asset in assets for parent in Path(asset).parents if parent != Path(".")}
for relative in sorted(assets | folders):
    meta = package / (relative + ".meta")
    guid = legacy.get(relative)
    if mode == "sync" and not meta.exists() and relative in legacy:
        original = canonical / (relative + ".meta")
        if original.is_file():
            meta.write_bytes(original.read_bytes())
    if not meta.is_file():
        sys.exit(f"missing {meta}: import the package once in Unity and commit the generated metadata")
    if guid and f"guid: {guid}" not in meta.read_text(encoding="utf-8-sig").splitlines():
        sys.exit(f"changed GUID in {meta}")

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
    dependencies = {rule["name"] for rule in assembly.get("versionDefines", [])}
    if "Needle.Unity" in assembly["references"] and "Needle.Inference" not in assembly["references"]:
        sys.exit(f"{path}: reference Needle.Inference directly alongside Needle.Unity")
    for name, prefix in (("com.gi.entities", "Gi"), ("com.sa.motion.unity", "SA"), ("com.needle.inference", "Needle")):
        if name not in dependencies and any(ref == prefix or ref.startswith(prefix + ".") for ref in assembly["references"]):
            sys.exit(f"{path}: missing package guard for {name}")
    for rule in assembly.get("versionDefines", []):
        minimum = SOURCE_MINIMUMS.get(rule["name"])
        if minimum and (rule.get("expression") != minimum or rule["define"] not in assembly.get("defineConstraints", [])):
            sys.exit(f"{path}: require {rule['name']} {minimum} or later through a guarded define")
    for reference in assembly.get("precompiledReferences", []) + assembly["references"]:
        if reference.lower().endswith(".dll") and reference != "nunit.framework.dll":
            sys.exit(f"{path}: use a source assembly reference for {reference}")
