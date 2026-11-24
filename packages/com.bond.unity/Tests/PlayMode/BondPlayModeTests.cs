using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Bond.Unity.Tests.PlayMode
{
    public sealed unsafe class BondPlayModeTests
    {
        private GameObject _rig;
        private PanelSettings _panelSettings;

        // C# 9 forbids pointer use inside iterator methods, so [UnityTest] bodies read runtime state through these.
        private static int UnitHealth(BondLockstepController c, int unit) => c.RuntimePtr->Units[unit].Health;
        private static int UnitThorns(BondLockstepController c, int unit) => c.RuntimePtr->Units[unit].Thorns;
        private static int TimeScaleBp(BondLockstepController c) => c.RuntimePtr->TimeScaleBp;
        private static RuleAnalysisResult AnalyzeRule(BondLockstepController c, string rule) => BondAuthorHelper.AnalyzeRule(c.RuntimePtr, rule);

        [TearDown]
        public void TearDown()
        {
            if (_rig != null)
            {
                Object.DestroyImmediate(_rig);
                _rig = null;
            }
            if (_panelSettings != null)
            {
                Object.DestroyImmediate(_panelSettings);
                _panelSettings = null;
            }
        }

        [UnityTest]
        public IEnumerator LockstepControllerStepsRewindsAndTriggersAllPresets()
        {
            _rig = new GameObject("BondTestRig");
            var ctrl = _rig.AddComponent<BondLockstepController>();
            ctrl.AutoStepInPlayMode = false;
            ctrl.UseEcsSimulation = false;
            ctrl.InitializeIfNeeded();

            yield return null;
            Assert.That(ctrl.IsRuntimeReady, Is.True);

            // Step baseline frames and confirm Burst executed without fallback
            ctrl.StepFrames(20);
            Assert.That(ctrl.CurrentFrame, Is.EqualTo(20u));
            Assert.That(ctrl.LastProbeResult, Is.EqualTo(BondBurstProbe.Burst));

            int initialEnemyHp = UnitHealth(ctrl, 1);

            // Preset 1: Fireball Barrage
            Assert.That(ctrl.TriggerPreset("fireball_barrage"), Is.True);
            ctrl.StepFrames(2);
            Assert.That(UnitHealth(ctrl, 1), Is.LessThan(initialEnemyHp));

            // Preset 2: Reactive Thorns (arm rule + trigger Hit)
            Assert.That(ctrl.TriggerPreset("reactive_thorns"), Is.True);
            ctrl.SubmitCommand(BondArenaIds.VerbHit, Who.MyTarget, 10, 0, 10000);
            ctrl.StepFrames(3);
            Assert.That(UnitThorns(ctrl, 0), Is.GreaterThan(0));

            // Preset 3: Low-HP Shield
            Assert.That(ctrl.TriggerPreset("low_hp_shield"), Is.True);
            ctrl.StepFrames(2);

            // Preset 4: Slow-Mo Timeline
            Assert.That(ctrl.TriggerPreset("slowmo_timeline"), Is.True);
            ctrl.StepFrames(2);
            Assert.That(TimeScaleBp(ctrl), Is.EqualTo(250));

            // Preset 5: Loop Trap Demo (Confidence=7500 -> NeedsConfirm + Loop Check)
            Assert.That(ctrl.TriggerPreset("loop_trap_demo"), Is.True);
            Assert.That(ctrl.HasPendingConfirm(), Is.True);
            var loopAnalysis = AnalyzeRule(ctrl,
                "WHEN event LowHealth starts THEN Shield 40 for 30 frames");
            Assert.That(loopAnalysis.HasLoop, Is.True);
            Assert.That(ctrl.CancelPending(), Is.True);

            // Preset 6 / deterministic rewind & replay
            ctrl.StepFrames(35);
            var rewindRes = ctrl.TriggerRewindAndReplay(30);
            Assert.That(rewindRes.Ok, Is.True, $"Rewind parity failed: before=0x{rewindRes.HashBefore:X16} after=0x{rewindRes.HashAfter:X16}");
            Assert.That(rewindRes.HashBefore, Is.EqualTo(rewindRes.HashAfter));
        }

        [UnityTest]
        public IEnumerator EcsModeOnlyStepsWhenTheControllerSteps()
        {
            // ECS path left on (the playground default). Bond's systems run in the player loop, so if the
            // controller left the world auto-stepping, paused frames would still advance the arena.
            _rig = new GameObject("BondEcsTestRig");
            var ctrl = _rig.AddComponent<BondLockstepController>();
            ctrl.AutoStepInPlayMode = false;
            Assert.That(ctrl.UseEcsSimulation, Is.True);
            Assert.That(ctrl.IsRuntimeReady, Is.True);

            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(ctrl.CurrentFrame, Is.EqualTo(0u), "paused arena advanced on its own");

            ctrl.StepFrames(5);
            Assert.That(ctrl.CurrentFrame, Is.EqualTo(5u));
            Assert.That(ctrl.LastProbeResult, Is.EqualTo(BondBurstProbe.Burst));

            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(ctrl.CurrentFrame, Is.EqualTo(5u), "paused arena advanced on its own after a step");
        }

        [UnityTest]
        public IEnumerator HudPanelUxmlLoadsAndBindsToController()
        {
            _rig = new GameObject("BondHudTestRig");
            var uiDoc = _rig.AddComponent<UIDocument>();
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            uiDoc.panelSettings = _panelSettings;

            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.bond.unity/Runtime/UI/BondPanel.uxml");
            var uss = AssetDatabase.LoadAssetAtPath<StyleSheet>("Packages/com.bond.unity/Runtime/UI/BondPanel.uss");
            Assert.That(uxml, Is.Not.Null);
            uiDoc.visualTreeAsset = uxml;

            var panel = _rig.AddComponent<BondPanelController>();
            panel.Document = uiDoc;
            panel.UxmlAsset = uxml;
            panel.StyleAsset = uss;

            var ctrl = _rig.AddComponent<BondLockstepController>();
            ctrl.AutoStepInPlayMode = false;
            ctrl.UseEcsSimulation = false;
            ctrl.Panel = panel;
            panel.Controller = ctrl;
            ctrl.InitializeIfNeeded();

            yield return null;
            panel.Bind(ctrl);

            var root = uiDoc.rootVisualElement;
            Assert.That(root, Is.Not.Null);
            Assert.That(root.Q<TextField>("txt-rule"), Is.Not.Null);
            Assert.That(root.Q<VisualElement>("preset-bar"), Is.Not.Null);
            Assert.That(root.Q<VisualElement>("confirm-card"), Is.Not.Null);
            Assert.That(root.Q<SliderInt>("sld-rewind"), Is.Not.Null);
            Assert.That(root.Q<ScrollView>("list-grants"), Is.Not.Null);
            Assert.That(root.Q<ScrollView>("list-trace"), Is.Not.Null);

            Assert.That(panel.TriggerPreset("reactive_thorns"), Is.True);
            ctrl.StepFrames(10);
            panel.Refresh();

            Assert.That(panel.FrameText, Is.EqualTo("FRAME 10"));
            Assert.That(panel.HashText, Does.StartWith("HASH 0x"));
            Assert.That(panel.CanonicalText, Does.Contain("Thorns"));
            Assert.That(panel.WordsText, Does.StartWith("When Hit is pressed"));
        }

        // The owner's walk: open the built playground scene, press Play, see it run.
        // Nothing is stepped by hand here; the scene's own wiring (ECS mode, auto step, Timeline, HUD) has to do it.
        private const string PlaygroundScenePath = "Assets/BondPlayground/BondPlayground.unity";
        private static int RuntimeUnitCount(BondLockstepController c) => c.RuntimePtr->UnitCount;

        [UnityTest]
        public IEnumerator PlaygroundSceneRunsOnItsOwnWhenPlayed()
        {
            if (!System.IO.File.Exists(PlaygroundScenePath))
                Assert.Ignore("Playground scene not built in this project (menu Bond > Build Playground Scene).");

            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                PlaygroundScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(PlaygroundScenePath);
            try
            {
                var ctrls = Object.FindObjectsByType<BondLockstepController>();
                Assert.That(ctrls.Length, Is.EqualTo(1), "one controller in the scene");
                var ctrl = ctrls[0];
                Assert.That(ctrl.IsRuntimeReady, Is.True);
                Assert.That(ctrl.UseEcsSimulation, Is.True, "the scene ships in ECS mode");

                float until = Time.realtimeSinceStartup + 0.5f;
                while (Time.realtimeSinceStartup < until) yield return null;
                uint f0 = ctrl.CurrentFrame;
                Transform root = ctrl.UnitsVisualRoot;
                Assert.That(root, Is.Not.Null);
                Assert.That(root.childCount, Is.EqualTo(RuntimeUnitCount(ctrl)), "one visual per arena unit");
                var before = new Vector3[root.childCount];
                for (int i = 0; i < before.Length; i++) before[i] = root.GetChild(i).localPosition;

                until = Time.realtimeSinceStartup + 1.5f;
                while (Time.realtimeSinceStartup < until) yield return null;
                uint f1 = ctrl.CurrentFrame;
                Assert.That(f0, Is.GreaterThan(0u), "arena stepped by itself after Play");
                Assert.That(f1, Is.GreaterThan(f0 + 30u), "arena keeps stepping (~60 frames/s)");
                Assert.That(ctrl.LastProbeResult, Is.EqualTo(BondBurstProbe.Burst));

                int moved = 0;
                for (int i = 0; i < before.Length; i++)
                    if ((root.GetChild(i).localPosition - before[i]).sqrMagnitude > 1e-6f) moved++;
                Assert.That(moved, Is.GreaterThan(0), "unit visuals follow the simulation");

                var director = Object.FindAnyObjectByType<UnityEngine.Playables.PlayableDirector>();
                Assert.That(director, Is.Not.Null);
                Assert.That(director.state, Is.EqualTo(UnityEngine.Playables.PlayState.Playing), "showcase Timeline plays on its own");

                var panel = Object.FindAnyObjectByType<BondPanelController>();
                Assert.That(panel, Is.Not.Null);
                Assert.That(panel.Document.panelSettings, Is.Not.Null, "a UIDocument without panel settings draws nothing");
                panel.Refresh();
                Assert.That(panel.FrameText, Does.StartWith("FRAME "));
                Assert.That(panel.FrameText, Is.Not.EqualTo("FRAME 0"));
                Assert.That(panel.Document.rootVisualElement.Q<VisualElement>("preset-bar"), Is.Not.Null);
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
            }
        }

        /// <summary>
        /// The Editor side of the player check (issue #4): the same fixed script a player runs with
        /// -bondSmokeFrames 600, on the real playground scene. Twice in one Editor, from two resets,
        /// it must give the same line; the line is logged so a player run can be compared with it.
        /// </summary>
        [UnityTest]
        public IEnumerator SmokeRunMatchesTheScriptedHash()
        {
            if (!System.IO.File.Exists(PlaygroundScenePath))
                Assert.Ignore("Playground scene not built in this project (menu Bond > Build Playground Scene).");

            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                PlaygroundScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(PlaygroundScenePath);
            try
            {
                yield return null;
                var ctrl = Object.FindAnyObjectByType<BondLockstepController>();
                Assert.That(ctrl, Is.Not.Null);
                string first = BondPlayerSmoke.Run(ctrl, 600);
                string second = BondPlayerSmoke.Run(ctrl, 600);
                Debug.Log(first);
                Assert.That(second, Is.EqualTo(first), "the scripted run is the same from every reset");
                Assert.That(first, Does.StartWith("BOND_SMOKE frame=600 "));
                Assert.That(first, Does.Contain(" burst=ON "));
                Assert.That(first, Does.Not.Contain("hash=0x0000000000000000"));
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
            }
        }
    }
}
