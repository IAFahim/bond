using System.Collections;
using Bond.Unity.SvLego;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Bond.Unity.Sv.Tests.PlayMode
{
    public sealed class BondSvPlayModeTests
    {
        const string ScenePath = "Assets/BondSvPlayground/BondSvPlayground.unity";

        static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        static IEnumerator WaitForFrame(BondSvLegoSession session, uint past, float timeout = 10f)
        {
            float until = Time.realtimeSinceStartup + timeout;
            while (session.Frame <= past && Time.realtimeSinceStartup < until) yield return null;
        }

        [UnityTest]
        public IEnumerator SvPlaygroundSceneRunsAndTheHudDrivesIt()
        {
#if UNITY_EDITOR
            if (!System.IO.File.Exists(ScenePath))
                Assert.Ignore("Sv playground scene not built in this project (menu Bond > Build Sv Lego Playground).");
            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var pgs = Object.FindObjectsByType<BondSvLegoPlayground>();
                Assert.That(pgs.Length, Is.EqualTo(1));
                var pg = pgs[0];
                yield return Wait(0.3f);
                Assert.That(pg.Session, Is.Not.Null, "the session started");
                Assert.That(pg.UsesEcsWorld, Is.True, "sv steps in SvStepSystem with Bond's systems around it");
                var s = pg.Session;
                uint f0 = s.Frame;
                yield return WaitForFrame(s, f0 + 10u);
                Assert.That(s.Frame, Is.GreaterThan(f0 + 10u), "the world runs on its own");
                Assert.That((long)s.Frame, Is.EqualTo(s.World.Frame), "Bond and sv in step");

                BondSvLegoPanel panel = pg.Panel;
                Assert.That(panel, Is.Not.Null);
                Assert.That(pg.Document.panelSettings, Is.Not.Null, "a UIDocument without panel settings draws nothing");
                Assert.That(panel.UnitRowCount, Is.EqualTo(s.Units.Count), "one HUD row per unit");
                Assert.That(panel.Root.Q<Button>("verb-hit"), Is.Not.Null, "a button per verb");
                var commands = panel.Root.Q<ScrollView>(className: "bond-sv-left");
                Assert.That(commands, Is.Not.Null);
                Assert.That(panel.Root.Q<ScrollView>(className: "bond-sv-right"), Is.Not.Null);
                var verbs = commands.Q("command-verbs");
                var inputs = commands.Q("command-inputs");
                Assert.That(verbs, Is.Not.Null);
                Assert.That(inputs, Is.Not.Null);
                if (inputs.worldBound.height > 0)
                    foreach (var button in verbs.Children())
                        Assert.That(button.worldBound.yMax, Is.LessThanOrEqualTo(inputs.worldBound.yMin + 1f), button.name);
                panel.Refresh(1f);
                Assert.That(panel.FrameText, Does.StartWith("FRAME "));

                var amount = panel.Root.Q<TextField>("command-amount");
                var duration = panel.Root.Q<TextField>("command-duration");
                long notes = s.Driver.NotesWritten;
                amount.value = "2O";
                panel.SayVerb("hit");
                Assert.That(panel.ResultText, Does.Contain("leave Amount blank"));
                amount.value = "";
                duration.value = "3O";
                panel.SayVerb("hit");
                Assert.That(panel.ResultText, Does.Contain("leave Duration blank"));
                Assert.That(s.Driver.NotesWritten, Is.EqualTo(notes));
                duration.value = "";
                Assert.That(panel.Root.Q<Button>("verb-undo").text, Is.EqualTo("Remove My Last Active Grant"));
                Assert.That(panel.Root.Q<Button>("verb-revoke_all").text, Is.EqualTo("Remove All My Active Grants"));

                pg.Target = 2;
                int health = s.Health(2);
                panel.SayVerb("hit");
                Assert.That(panel.ResultText, Does.StartWith("Accepted"), panel.ResultText);
                yield return Wait(0.4f);
                Assert.That(s.Health(2), Is.LessThan(health), "the hit landed in sv");

                panel.SetRuleText("When HitButton is pressed, then boost_power 35 for 180 frames.");
                Assert.That(panel.CheckRule().Ok, Is.True);
                Assert.That(panel.ExactText, Is.EqualTo("WHEN input HitButton THEN boost_power 35 for 180 frames"));
                Assert.That(panel.ArmRule().Verdict, Is.EqualTo(Bond.Verdict.Accepted));
                yield return Wait(0.3f);
                int power = s.Power(1);
                s.PressInput("HitButton", 1);
                yield return Wait(0.4f);
                Assert.That(s.Power(1), Is.EqualTo(power + 35), "the rule fired on the input and the boost is in sv");

                s.Driver.Paused = true;
                ulong digest = s.World.Digest();
                Assert.That(s.RewindAndReplay(30), Is.True);
                Assert.That(s.World.Digest(), Is.EqualTo(digest));

                panel.Root.Q<DropdownField>("speaker").index = 2;
                pg.ResetWorld();
                Assert.That(pg.Speaker, Is.EqualTo(2));
                Assert.That(pg.Panel.Root.Q<DropdownField>("speaker").index, Is.EqualTo(pg.Speaker));
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    unloading = UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
            }
            while (unloading != null && !unloading.isDone) yield return null;
#else
            Assert.Ignore("editor only");
            yield break;
#endif
        }

        static void WritePpm(string path, Color32[] a, int w, int h)
        {
            var header = System.Text.Encoding.ASCII.GetBytes("P6\n" + w + " " + h + "\n255\n");
            var bytes = new byte[header.Length + w * h * 3];
            header.CopyTo(bytes, 0);
            int o = header.Length;
            for (int y = h - 1; y >= 0; y--)
                for (int x = 0; x < w; x++) { var c = a[y * w + x]; bytes[o++] = c.r; bytes[o++] = c.g; bytes[o++] = c.b; }
            System.IO.File.WriteAllBytes(path, bytes);
        }

        [UnityTest]
        public IEnumerator SvPlaygroundScreenshot()
        {
#if UNITY_EDITOR
            string path = System.Environment.GetEnvironmentVariable("BOND_SCREENSHOT");
            if (string.IsNullOrEmpty(path)) Assert.Ignore("set BOND_SCREENSHOT to a .png path to render the playground");
            if (!System.IO.File.Exists(ScenePath)) Assert.Ignore("Sv playground scene not built");
            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var pg = Object.FindAnyObjectByType<BondSvLegoPlayground>();
                yield return Wait(0.5f);
                var s = pg.Session;
                s.ArmPackRule(0, out _);
                s.ArmPackRule(1, out _);
                yield return Wait(0.3f);
                pg.Target = 2;
                s.Say("hit", 2, 60, 0, BondSvLegoSession.Designer, 10000);
                s.Say("stun", 4, 100, 0, BondSvLegoSession.Designer, 10000);
                s.Say("hit", 7, 40, 0, BondSvLegoSession.Player, 5000);
                s.PressInput("HitButton", 1);
                pg.Panel.SetRuleText("When the LowHealth event starts, if Shield is exactly 0, then boost_power 80 for 45 frames.");
                pg.Panel.CheckRule();
                yield return Wait(1.0f);

                const int w = 1920, h = 1080;
                var cam = Camera.main;
                var camRt = new RenderTexture(w, h, 24);
                cam.targetTexture = camRt;
                var uiRt = new RenderTexture(w, h, 24);
                var ps = Object.Instantiate(pg.Document.panelSettings);
                ps.targetTexture = uiRt;
                ps.clearColor = true;
                ps.colorClearValue = new Color(0, 0, 0, 0);
                pg.Document.panelSettings = ps;
                pg.Panel.Refresh(1f);
                for (int i = 0; i < 10; i++) yield return null;
                cam.Render();

                Texture2D Read(RenderTexture rt)
                {
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    t.Apply();
                    RenderTexture.active = prev;
                    return t;
                }
                Texture2D world = Read(camRt), ui = Read(uiRt);
                var a = world.GetPixels32();
                var b = ui.GetPixels32();
                WritePpm(path + ".world.ppm", a, w, h);
                WritePpm(path + ".ui.ppm", b, w, h);
                for (int i = 0; i < a.Length; i++)
                {
                    float k = b[i].a / 255f;
                    a[i] = new Color32((byte)(a[i].r * (1 - k) + b[i].r * k), (byte)(a[i].g * (1 - k) + b[i].g * k), (byte)(a[i].b * (1 - k) + b[i].b * k), 255);
                }
                WritePpm(path, a, w, h);
                cam.targetTexture = null;
                Debug.Log("BOND_SCREENSHOT written: " + path);
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    unloading = UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
            }
            while (unloading != null && !unloading.isDone) yield return null;
#else
            Assert.Ignore("editor only");
            yield break;
#endif
        }

        const string LineForTheDefaultSettings = "BOND_SV_SMOKE frame=300 digest=0xF952A19D3FFBFB14 bond=0xBAD7036EDAA1BA42 replay=same rules=hash-ok fires=1 ";

        [UnityTest]
        public IEnumerator SvSmokeRunGivesTheSameLineTwiceAndReplaysExactly()
        {
#if UNITY_EDITOR
            if (!System.IO.File.Exists(ScenePath))
                Assert.Ignore("Sv playground scene not built in this project (menu Bond > Build Sv Lego Playground).");
            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var pg = Object.FindAnyObjectByType<BondSvLegoPlayground>();
                yield return Wait(0.3f);
                string first = BondSvPlayerSmoke.Run(pg, 300, out bool firstReplayed);
                string second = BondSvPlayerSmoke.Run(pg, 300, out bool secondReplayed);
                Debug.Log(first);
                Assert.That(firstReplayed && secondReplayed, Is.True, "rewind 30 and replay gives the same sv digest and Bond state: " + first);
                Assert.That(second, Is.EqualTo(first), "the scripted run is the same every time");
                Assert.That(first, Does.StartWith(LineForTheDefaultSettings), "plain .NET prints this line for the same script (UnitySmokeParityTests)");
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    unloading = UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
            }
            while (unloading != null && !unloading.isDone) yield return null;
#else
            Assert.Ignore("editor only");
            yield break;
#endif
        }

        static BondSvLegoPlayground MakePlayground(string objectName, BondSvLegoWorldSettings world, BondSvLegoLook look, global::Unity.Entities.World ecsWorld)
        {
            var go = new GameObject(objectName);
            go.SetActive(false);
            var doc = go.AddComponent<UIDocument>();
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            doc.panelSettings = panelSettings;
            var pg = go.AddComponent<BondSvLegoPlayground>();
            pg.WorldSettings = world;
            pg.Look = look;
            pg.Document = doc;
            if (ecsWorld != null) pg.Bind(ecsWorld);
            go.SetActive(true);
            return pg;
        }

        [UnityTest]
        public IEnumerator ADeadBindingWaitsForALiveOwnerOrExplicitDefault()
        {
            var settings = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            var look = ScriptableObject.CreateInstance<BondSvLegoLook>();
            var global = World.DefaultGameObjectInjectionWorld;
            Assert.IsFalse(BondSvEntities.HasDriver(global.EntityManager));
            var first = new World("Bond before start");
            var next = new World("Bond after rebind");
            BondSvLegoPlayground pg = null;
            try
            {
                pg = MakePlayground("pg-bound-lifetime", settings, look, first);
                first.Dispose();
                yield return null;
                Assert.IsNull(pg.Session);
                Assert.IsFalse(pg.IsWaitingForTheScene);
                Assert.IsFalse(BondSvEntities.HasDriver(global.EntityManager));
                pg.Bind(next);
                Assert.IsNotNull(pg.Session);
                Assert.IsTrue(BondSvEntities.HasDriver(next.EntityManager));
                var live = pg.Session;
                pg.Bind(next);
                Assert.AreSame(live, pg.Session);
                next.Dispose();
                yield return null;
                Assert.IsNull(pg.Session);
                Assert.IsFalse(pg.UsesEcsWorld);
                pg.ResetWorld();
                pg.gameObject.SetActive(false);
                pg.gameObject.SetActive(true);
                Assert.IsNull(pg.Session);
                Assert.IsFalse(BondSvEntities.HasDriver(global.EntityManager));
                pg.Bind(null);
                Assert.IsTrue(pg.UsesEcsWorld);
                Assert.IsTrue(BondSvEntities.HasDriver(global.EntityManager));
                Assert.AreNotSame(live, pg.Session);
                yield return WaitForFrame(pg.Session, 1);
                Assert.That(pg.Session.Frame, Is.GreaterThan(1u));
            }
            finally
            {
                if (pg != null) Object.Destroy(pg.gameObject);
                if (first.IsCreated) first.Dispose();
                if (next.IsCreated) next.Dispose();
                Object.Destroy(settings);
                Object.Destroy(look);
            }
            yield return null;
            Assert.IsFalse(BondSvEntities.HasDriver(global.EntityManager));
        }

        [UnityTest]
        public IEnumerator TheSettingsAssetsDriveTheSceneAndTheHudInTwoWorldsSideBySide()
        {
            var world = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            world.Cast = new System.Collections.Generic.List<BondSvLegoCastMember>
            {
                new BondSvLegoCastMember { Template = LegoPackSv.Template.rifleman },
                new BondSvLegoCastMember { Template = LegoPackSv.Template.beast },
                new BondSvLegoCastMember { Template = LegoPackSv.Template.tank, Name = "Boss" },
            };
            world.RewindButtonFrames = 12;
            world.StepsPerSecond = 30;
            world.FastestStepsPerSecond = 90;
            world.Issuer = BondSvLegoSession.Player;
            world.ConfidenceBp = 5000;
            world.StarterRule = "When JumpButton is pressed, then boost_power 5.";
            var look = ScriptableObject.CreateInstance<BondSvLegoLook>();
            look.Healthy = Color.blue;
            look.RingRadius = 3f;
            look.BodyWidth = 2f;

            var second = new global::Unity.Entities.World("bond-second-world");
            DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(second, DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default));
            ScriptBehaviourUpdateOrder.AppendWorldToCurrentPlayerLoop(second);
            BondSvLegoPlayground a = null, b = null;
            try
            {
                Assert.That(BondSvEntities.HasDriver(global::Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager), Is.False,
                    "an earlier test left a playground running in the default world (wait for its scene to unload)");
                a = MakePlayground("pg-default", world, look, null);
                b = MakePlayground("pg-second", world, look, second);
                yield return Wait(0.3f);
                Assert.That(a.Session, Is.Not.Null);
                Assert.That(b.Session, Is.Not.Null);
                Assert.That(a.UsesEcsWorld && b.UsesEcsWorld, Is.True);

                Assert.That(a.Session.Units.Count, Is.EqualTo(3), "the cast from the asset");
                Assert.That(a.Session.Units[2].Name, Is.EqualTo("Boss"));
                Assert.That(a.Panel.UnitRowCount, Is.EqualTo(3));
                Assert.That(a.BodyOf(0).localScale.x, Is.EqualTo(2f), "the body width from the Look");
                Vector3 p = a.BodyOf(0).localPosition;
                Assert.That(new Vector2(p.x, p.z).magnitude, Is.EqualTo(3f).Within(1e-4f), "the ring radius from the Look");
                Color c = a.BodyColourOf(0);
                Assert.That(c.b, Is.GreaterThan(0.99f), "a unit at full health has the Look's Healthy colour");
                Assert.That(c.r + c.g, Is.LessThan(0.01f));
                Assert.That(a.Issuer, Is.EqualTo(BondSvLegoSession.Player));
                Assert.That(a.ConfidenceBp, Is.EqualTo(5000));
                Assert.That(a.Panel.Root.Q<TextField>("rule").value, Is.EqualTo(world.StarterRule));
                Assert.That(a.Panel.Root.Q<SliderInt>("speed").highValue, Is.EqualTo(90));
                Assert.That(a.Panel.Root.Query<Button>().Where(x => x.text == "Rewind 12 & replay").First(), Is.Not.Null, "the rewind button goes back the asset's frames");

                a.Session.Driver.Paused = true;
                uint aFrame = a.Session.Frame, bFrame = b.Session.Frame;
                yield return WaitForFrame(b.Session, bFrame + 5u);
                Assert.That(a.Session.Frame, Is.EqualTo(aFrame), "the paused world stays");
                Assert.That(b.Session.Frame, Is.GreaterThan(bFrame + 5u), "the other world runs on its own");
                Assert.That((long)b.Session.Frame, Is.EqualTo(b.Session.World.Frame));

                ScriptBehaviourUpdateOrder.RemoveWorldFromCurrentPlayerLoop(second);
                second.Dispose();
                second = null;
                yield return null;
                a.Session.Driver.Paused = false;
                yield return Wait(0.3f);
                Assert.That(a.Session.Frame, Is.GreaterThan(aFrame), "the default world still runs after the other one is gone");
            }
            finally
            {
                if (a != null) Object.Destroy(a.gameObject);
                if (b != null) Object.Destroy(b.gameObject);
                if (second != null && second.IsCreated)
                {
                    ScriptBehaviourUpdateOrder.RemoveWorldFromCurrentPlayerLoop(second);
                    second.Dispose();
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AMissingSettingsAssetSaysWhatToAssignAndStartsNothing()
        {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("assign World Settings"));
            var pg = MakePlayground("pg-missing", null, ScriptableObject.CreateInstance<BondSvLegoLook>(), null);
            yield return null;
            yield return null;
            Assert.That(pg.Session, Is.Null);
            Assert.That(pg.enabled, Is.False);
            Object.Destroy(pg.gameObject);
            yield return null;
        }
    }
}
