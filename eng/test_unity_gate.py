import importlib.util
import json
import tempfile
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
from unittest.mock import patch

spec = importlib.util.spec_from_file_location("unity_gate", Path(__file__).with_name("unity-gate.py"))
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


class PackagePinTests(unittest.TestCase):
    def test_playground_takes_motion_from_its_own_root(self):
        dependencies = gate.read(gate.PROJECT / "Packages/manifest.json")["dependencies"]
        motion = dependencies["com.tl.pack.motion"]
        timeline = dependencies["com.tl.unity"]
        self.assertEqual(("tl.motion", motion.split("#")[1]), gate.package_pin("com.tl.pack.motion", motion))
        self.assertEqual(("tl", timeline.split("#")[1]), gate.package_pin("com.tl.unity", timeline))
        self.assertIn("com.unity.entities.graphics", dependencies)

    def test_old_gitlink_and_other_roots_are_rejected(self):
        for package, location in (
            ("com.tl.pack.motion", "tl.git?path=/packs/Motion"),
            ("com.tl.pack.motion", "tl.motion.git?path=/packs/Motion"),
            ("com.tl.pack.motion", "tl.git"),
            ("com.tl.unity", "tl.git"),
            ("com.tl.unity", "tl.motion.git"),
        ):
            with self.subTest(location=location, package=package), self.assertRaises(ValueError):
                gate.package_pin(package, "https://github.com/IAFahim/" + location + "#" + "a" * 40)

    def test_motion_rejects_floating_revisions_and_other_owners(self):
        for owner, revision in (("IAFahim", "main"), ("IAFahim", "a" * 39), ("other", "a" * 40)):
            with self.subTest(owner=owner, revision=revision), self.assertRaises(ValueError):
                gate.package_pin("com.tl.pack.motion", f"https://github.com/{owner}/tl.motion.git#{revision}")


class NeedleEvidenceTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.folder = Path(scratch.name)
        self.package = patch.object(gate, "PACKAGES", self.folder)
        self.package.start()
        self.addCleanup(self.package.stop)
        self.dependencies = gate.read(gate.PROJECT / "Packages/manifest.json")["dependencies"]
        self.dependencies.pop(gate.NEEDLE, None)
        self.install(False)

    def install(self, enabled):
        if enabled:
            self.dependencies[gate.NEEDLE] = "file:../../../../needle-cs/unity/com.needle.inference"
        manifest = self.folder / "manifest.json"
        manifest.write_text(json.dumps({"dependencies": self.dependencies}))

    def report(self, phase, needle_cases=None, ignored=()):
        root = ET.Element("test-run", result="Passed", failed="0", inconclusive="0")
        for path in gate.OWN.glob("*/*.asmdef"):
            assembly = gate.read(path)
            if "UNITY_INCLUDE_TESTS" not in assembly.get("defineConstraints", []):
                continue
            if ("Editor" in assembly.get("includePlatforms", [])) != (phase == "EditMode"):
                continue
            if any(rule["name"] not in self.dependencies for rule in assembly["versionDefines"]):
                continue
            if assembly["name"] == gate.NEEDLE_SUITES[phase]:
                continue
            suite = ET.SubElement(root, "test-suite", type="Assembly", name=assembly["name"])
            ET.SubElement(suite, "test-case", result="Passed")
        if needle_cases is not None:
            suite = ET.SubElement(root, "test-suite", type="Assembly", name=gate.NEEDLE_SUITES[phase])
            for name in needle_cases:
                ET.SubElement(suite, "test-case", result="Passed", name=name)
            for name in ignored:
                ET.SubElement(suite, "test-case", result="Skipped", label="Ignored",
                              fullname="Bond.Unity.SvNeedle.Tests.PlayMode.BondSvNeedlePlayModeTests." + name)
        total = len(list(root.iter("test-case")))
        root.attrib.update(total=str(total), passed=str(total - len(ignored)), skipped=str(len(ignored)))
        xml = self.folder / f"{phase}.xml"
        ET.ElementTree(root).write(xml)
        return xml

    def test_absent_package_is_optional_until_requested(self):
        for phase in gate.NEEDLE_SUITES:
            xml = self.report(phase)
            gate.evidence(phase, xml)
            for mode in ("bridge", "words"):
                with self.assertRaisesRegex(ValueError, "absent from the manifest"):
                    gate.evidence(phase, xml, mode)

    def test_enabled_package_needs_each_assembly_and_a_passing_bridge(self):
        self.install(True)
        for phase, name in gate.NEEDLE_SUITES.items():
            with self.assertRaisesRegex(ValueError, "missing " + name):
                gate.evidence(phase, self.report(phase))
            with self.assertRaisesRegex(ValueError, "no passing test cases"):
                gate.evidence(phase, self.report(phase, []), "bridge")
            with self.assertRaisesRegex(ValueError, "missing passing Needle cases"):
                gate.evidence(phase, self.report(phase, ["UnrelatedTest"]), "bridge")
        recorded = ["RecordedNeedleCallsGoThroughTheConfidenceGateIntoSv"]
        with self.assertRaisesRegex(ValueError, "ThePlayerSchemaHasEverySpokenVerbAndNoRuleTools"):
            gate.evidence("EditMode", self.report("EditMode", recorded), "bridge")
        gate.evidence("EditMode", self.report("EditMode", recorded + ["ThePlayerSchemaHasEverySpokenVerbAndNoRuleTools"]), "bridge")

    def test_bridge_refuses_unexpected_ignores_and_failed_words_cases(self):
        self.install(True)
        passing = ["RecordedNeedleReplySurvivesBufferReuseAndHitsTheNamedUnit"]
        with self.assertRaisesRegex(ValueError, "unexpected Skipped"):
            gate.evidence("PlayMode", self.report("PlayMode", passing, ["UnexpectedIgnore"]), "bridge")
        xml = self.report("PlayMode", passing, gate.WORDS_CASES)
        run = ET.parse(xml)
        case = run.find(".//test-case[@result='Skipped']")
        case.set("result", "Failed")
        run.write(xml)
        with self.assertRaisesRegex(ValueError, "unexpected Failed"):
            gate.evidence("PlayMode", xml, "bridge")

    def test_words_preflight_requires_staged_models_before_starting_unity(self):
        self.install(True)
        with patch.object(gate, "PROJECT", self.folder), patch.object(gate, "editor") as editor:
            with self.assertRaisesRegex(ValueError, "Words run requires"):
                gate.test("words")
            editor.assert_not_called()

    def test_words_requires_all_three_live_cases(self):
        self.install(True)
        recorded = {"RecordedNeedleReplySurvivesBufferReuseAndHitsTheNamedUnit"}
        bridge = self.report("PlayMode", recorded, gate.WORDS_CASES)
        gate.evidence("PlayMode", bridge, "bridge")
        with self.assertRaisesRegex(ValueError, "unexpected Skipped"):
            gate.evidence("PlayMode", bridge, "words")
        for missing in gate.WORDS_CASES:
            xml = self.report("PlayMode", (recorded | gate.WORDS_CASES) - {missing})
            with self.assertRaisesRegex(ValueError, missing):
                gate.evidence("PlayMode", xml, "words")
        gate.evidence("PlayMode", self.report("PlayMode", recorded | gate.WORDS_CASES), "words")


if __name__ == "__main__":
    unittest.main()
