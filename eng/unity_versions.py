import re

SOURCE_MINIMUMS = {
    "com.gi.entities": "0.2.1",
    "com.needle.inference": "0.2.1",
    "com.sa.motion.unity": "0.1.4",
}


def check_source_version(name, version):
    minimum = SOURCE_MINIMUMS.get(name)
    if not minimum:
        return
    match = re.fullmatch(r"(\d+\.\d+\.\d+)(-[\w.-]+)?(?:\+[\w.-]+)?", version)
    if match:
        actual = tuple(map(int, match[1].split(".")))
        required = tuple(map(int, minimum.split(".")))
        if actual > required or (actual == required and not match[2]):
            return
    raise SystemExit(f"{name} {version} requires a source package at {minimum} or later")
