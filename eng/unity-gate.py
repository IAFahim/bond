import argparse
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "unity/BondPlayground"
PACKAGES = PROJECT / "Packages"
OWN = ROOT / "packages/com.bond.unity"
URL = re.compile(r"https://github\.com/IAFahim/([\w.-]+)\.git(?:\?path=/([\w./-]+))?#([0-9a-f]{40})")
COMPANIONS = {"com.gi.entities", "com.sa.motion.unity", "com.sv.engine", "com.sv.unity.v4",
              "com.tl.pack.motion", "com.tl.unity"}
SCREENSHOT = "Bond.Unity.Sv.Tests.PlayMode.BondSvPlayModeTests.SvPlaygroundScreenshot"


NEEDLE = "com.needle.inference"
NEEDLE_SUITES = {
    "EditMode": "Bond.Unity.SvNeedle.Tests.EditMode",
    "PlayMode": "Bond.Unity.SvNeedle.Tests.PlayMode",
}
WORDS_CASES = {
    "ASentenceTypedInTheHudReachesSvThroughTheRealModel",
    "ASpokenCommandHitsTheBeastInSv",
    "AClipHeldToTalkIsWrittenDownAndSentToNeedle",
}


def require(ok, why):
    if not ok:
        raise ValueError(why)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def package_pin(name, url):
    pin = URL.fullmatch(url)
    require(pin, f"{name}: expected immutable GitHub package URL")
    repo, path, revision = pin.groups()
    if name == "com.tl.pack.motion":
        require(repo == "tl.motion" and path is None, f"{name}: expected the tl.motion repository root")
    else:
        require(path, f"{name}: expected a package subdirectory")
    return repo, revision


def pins():
    head = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    require(head == os.environ["GITHUB_SHA"], f"HEAD {head} differs from workflow SHA")
    manifest = read(PACKAGES / "manifest.json")
    deps, lock = manifest["dependencies"], read(PACKAGES / "packages-lock.json")["dependencies"]
    require("com.bond.unity" in manifest["testables"], "Bond tests not enabled")
    local = deps["com.bond.unity"]
    require(local.startswith("file:") and (PACKAGES / local[5:]).resolve() == OWN
            and lock["com.bond.unity"]["source"] == "local" and lock["com.bond.unity"]["version"] == local,
            "Bond must resolve to this checkout")
    remote = {name for name, dep in lock.items() if dep["source"] == "git"}
    require(COMPANIONS <= remote, f"Missing Git package pins: {sorted(COMPANIONS - remote)}")
    require(remote == {name for name, value in deps.items() if "://" in value},
            "Manifest and lock Git package names differ")
    seen = {}
    for name in sorted(remote):
        value = deps[name]
        repo, revision = package_pin(name, value)
        require(lock[name]["version"] == value and lock[name]["hash"] == revision,
                f"{name}: expected identical, immutable manifest and lock pins")
        require(seen.setdefault(repo, revision) == revision, f"Contradictory pins for {repo}")
        print(name, revision)
    print("Bond HEAD", head, flush=True)


def editor():
    version = re.search(r"(?m)^m_EditorVersion: (\S+)", (PROJECT / "ProjectSettings/ProjectVersion.txt").read_text())[1]
    if os.environ.get("UNITY"):
        path = Path(os.environ["UNITY"])
        require(path.is_file(), f"UNITY does not name an installed editor: {path}")
        print(f"Project {version}; using UNITY={path}", flush=True)
        return path
    windows = os.name == "nt"
    binary = Path("Editor") / ("Unity.exe" if windows else "Unity")
    roots = ([Path(os.environ["ProgramFiles"]) / "Unity/Hub/Editor", Path.home() / "Unity/Hub/Editor"] if windows
             else [Path.home() / "Unity/Hub/Editor", Path("/opt/unityhub/Editor"), Path("/opt/Unity/Hub/Editor")])
    for root in roots:
        exact = root / version / binary
        if exact.is_file():
            print(f"Using project editor {exact}", flush=True)
            return exact
    choices = []
    for root in roots:
        for p in root.glob(f"7*/{binary.as_posix()}"):
            m = re.fullmatch(r"(7\d+)\.(\d+)\.(\d+)([abfp])(\d+)", p.parents[1].name)
            if m and p.is_file():
                choices.append(((int(m[1]), int(m[2]), int(m[3]), "abfp".index(m[4]), int(m[5])), p))
    require(choices, f"No installed Unity 7 editor for project {version}; set UNITY")
    fallback = max(choices)[1]
    print(f"Project {version} is not installed; using {fallback}. Project drift fails this gate.", flush=True)
    return fallback


def needle_mode(requested, deps):
    if not requested and NEEDLE not in deps:
        return None
    require(deps.get(NEEDLE), "Needle requested but absent from the manifest. Run bash eng/needle-unity.sh bridge")
    require("com.sv.unity.v4" in deps, "Needle integration requires com.sv.unity.v4")
    return requested or "bridge"


def check_needle_cases(phase, suite, mode):
    if phase == "EditMode":
        required = {"RecordedNeedleCallsGoThroughTheConfidenceGateIntoSv", "ThePlayerSchemaHasEverySpokenVerbAndNoRuleTools"}
    else:
        required = {"RecordedNeedleReplySurvivesBufferReuseAndHitsTheNamedUnit"}
        if mode == "words":
            required.update(WORDS_CASES)
    passed = {case.get("name") for case in suite.iter("test-case") if case.get("result") == "Passed"}
    require(required <= passed, f"{phase}: missing passing Needle cases {sorted(required - passed)}")


def evidence(phase, xml, requested=None):
    deps = read(PACKAGES / "manifest.json")["dependencies"]
    mode = needle_mode(requested, deps)
    root = ET.parse(xml).getroot()
    require(root.tag == "test-run", f"{phase}: missing NUnit test-run")
    total, passed, failed, skipped, inconclusive = (
        int(root.attrib[k]) for k in ("total", "passed", "failed", "skipped", "inconclusive"))
    cases = list(root.iter("test-case"))
    passed_cases = [case for case in cases if case.get("result") == "Passed"]
    exceptional = [case for case in cases if case.get("result") != "Passed"]
    allowed = set()
    if phase == "PlayMode":
        allowed.add(SCREENSHOT)
        if mode == "bridge":
            allowed.update("Bond.Unity.SvNeedle.Tests.PlayMode.BondSvNeedlePlayModeTests." + name for name in WORDS_CASES)
    for case in exceptional:
        name = case.get("fullname")
        require(name in allowed and case.get("result") == "Skipped" and case.get("label") == "Ignored",
                f"{phase}: unexpected {case.get('result')} case {name}")
        allowed.remove(name)
    require(total == len(cases) == passed + skipped and passed == len(passed_cases) > 0 and
            failed == inconclusive == 0 and skipped == len(exceptional), f"{phase}: unexpected failed, skipped or unreported tests")
    require(root.get("result") == "Passed" or (exceptional and root.get("result") == "Skipped:Ignored"),
            f"{phase}: unexpected run result {root.get('result')}")
    expected = set()
    for path in OWN.glob("*/*.asmdef"):
        asm = read(path)
        if "UNITY_INCLUDE_TESTS" not in asm.get("defineConstraints", []):
            continue
        is_edit = "Editor" in asm.get("includePlatforms", [])
        if is_edit != (phase == "EditMode"):
            continue
        if all(d["name"] in deps for d in asm["versionDefines"]):
            expected.add(asm["name"])
    if mode:
        expected.add(NEEDLE_SUITES[phase])
    require(expected, f"{phase}: no expected Bond test assemblies")
    assemblies = {}
    for suite in root.iter("test-suite"):
        if suite.get("type") == "Assembly":
            name = suite.get("name")
            require(name and name not in assemblies, f"{phase}: missing or duplicate assembly name {name}")
            assemblies[name] = suite
    for name in sorted(expected):
        require(name in assemblies, f"{phase}: missing {name}")
        require(any(case.get("result") == "Passed" for case in assemblies[name].iter("test-case")),
                f"{name}: no passing test cases")
    if mode:
        check_needle_cases(phase, assemblies[NEEDLE_SUITES[phase]], mode)
    print(f"{phase}: {passed}/{total} passed, {failed} failed, {skipped} skipped; {len(expected)} Bond assemblies",
          flush=True)


def explain(phase, log, xml, limit=40):
    lines = []
    if log.is_file():
        for line in log.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            if re.search(r"\berror [A-Z][A-Z0-9-]*\d+\b", line) or "Scripts have compiler errors" in line:
                if line not in lines:
                    lines.append(line)
    if xml.is_file():
        try:
            for case in ET.parse(xml).getroot().iter("test-case"):
                if case.get("result") not in ("Passed", "Skipped"):
                    message = case.findtext("failure/message") or ""
                    lines.append(f"{case.get('result')}: {case.get('fullname')}: {' '.join(message.split())[:400]}")
        except ET.ParseError as e:
            lines.append(f"{xml.name}: {e}")
    for line in lines[:limit]:
        print(f"{phase}: {line}", file=sys.stderr, flush=True)
    if len(lines) > limit:
        print(f"{phase}: {len(lines) - limit} more in {log.name}", file=sys.stderr, flush=True)


def test(requested=None):
    mode = needle_mode(requested, read(PACKAGES / "manifest.json")["dependencies"])
    if mode == "words":
        needle = Path(os.environ.get("NEEDLE_CS") or ROOT.parent / "needle-cs")
        for path in (PROJECT / "Assets/StreamingAssets/needle3.cact", PROJECT / "Assets/StreamingAssets/whistle.cact",
                     ROOT / "tests/audio/hit-the-beast-for-thirty.wav", needle / "ref/audio/record.wav"):
            require(path.is_file() and path.stat().st_size > 0, f"Words run requires {path}")
    unity = editor()
    destination = os.environ.get("BOND_REPORTS")
    require(destination, "Set BOND_REPORTS to a fresh directory under artifacts/bond-ci")
    reports = ROOT / destination
    require(reports.resolve().is_relative_to(ROOT / "artifacts/bond-ci"), "Reports must stay inside the checkout")
    reports.mkdir(parents=True, exist_ok=False)
    errors = []
    for phase in ("compile", "EditMode", "PlayMode"):
        log, xml = reports / f"{phase}.log", reports / f"{phase}.xml"
        args = ["-quit"] if phase == "compile" else ["-runTests", "-testPlatform", phase, "-testResults", str(xml)]
        if phase == "compile" and mode == "words":
            args.extend(["-executeMethod", "Bond.Unity.SvLego.Editor.BondSvPlaygroundBuilder.BuildBatch"])
        result = subprocess.run([str(unity), "-batchmode", "-nographics", "-projectPath", str(PROJECT),
                                 "-logFile", str(log), *args], cwd=ROOT)
        if result.returncode != 0:
            explain(phase, log, xml)
        try:
            require(result.returncode == 0, f"{phase}: Unity exit {result.returncode}; see {log.name}")
            output = log.read_text(encoding="utf-8-sig", errors="replace")
            require(re.search(r"(?m)^Initialize engine version: 7\d+\.", output), f"{phase}: missing Unity 7 startup")
            for line in output.splitlines():
                normalized = line.replace("\\", "/")
                require(not re.search(r"\berror [A-Z][A-Z0-9-]*\d+\b", line), line)
                if re.search(r"\bwarning [A-Z][A-Z0-9-]*\d+\b", line):
                    require(not re.search(r"(?:com\.bond\.unity\b|\bAssets/)", normalized), line)
            if phase == "compile" and mode == "words":
                scene = PROJECT / "Assets/BondSvPlaygroundWords/BondSvPlaygroundWords.unity"
                require(scene.is_file(), f"Words builder did not produce {scene}")
            if phase != "compile":
                evidence(phase, xml, mode)
        except (ValueError, OSError, KeyError, ET.ParseError) as e:
            errors.append(str(e))
            print(str(e), file=sys.stderr, flush=True)
    require(not errors, "; ".join(errors))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("pins")
    modes = commands.add_parser("test").add_mutually_exclusive_group()
    modes.add_argument("--needle", action="store_const", const="bridge", dest="mode",
                       help="require the recorded Needle bridge in both suites")
    modes.add_argument("--words", action="store_const", const="words", dest="mode",
                       help="build the Words scene and require typed and speech model tests")
    args = parser.parse_args()
    if args.command == "pins":
        pins()
    else:
        test(args.mode)
