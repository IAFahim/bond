using System.Collections;
using Bond.Unity.SvLego;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Bond.Unity.SvNeedle.Tests.PlayMode
{
    public sealed class BondSvNeedlePlayModeTests
    {
        const string WordsScenePath = "Assets/BondSvPlaygroundWords/BondSvPlaygroundWords.unity";
        const int Beast = 2, Tank = 7;

        static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        [UnityTest]
        public IEnumerator ASentenceTypedInTheHudReachesSvThroughTheRealModel()
        {
#if UNITY_EDITOR
            if (!System.IO.File.Exists(WordsScenePath))
                Assert.Ignore("The words scene is not built: run bash eng/needle-unity.sh, then Bond > Build Sv Lego Playground.");
            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                WordsScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(WordsScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var needle = Object.FindAnyObjectByType<BondSvLegoNeedle>();
                Assert.That(needle, Is.Not.Null, "the words scene has the Needle component");
                yield return Wait(0.3f);
                Assert.That(needle.Playground.Panel.Root.Q<TextField>("needle-sentence"), Is.Not.Null, "the words box is on the HUD");
                if (!needle.Ready) Assert.Ignore("No Needle model in StreamingAssets: " + needle.Status);

                var pg = needle.Playground;
                pg.Target = Tank;
                pg.Issuer = BondSvLegoSession.Designer;
                int health = pg.Session.Health(Beast);
                int tankHealth = pg.Session.Health(Tank);
                Assert.That(needle.Say("hit the beast for 30"), Is.True, needle.Status);
                float until = Time.realtimeSinceStartup + 120f;
                while (needle.Waiting && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(needle.Waiting, Is.False, "Needle answered within 120 s");
                Debug.Log("BOND_NEEDLE_READBACK " + string.Join(" | ", needle.LastReadBack));
                Assert.That(needle.LastReadBack, Is.Not.Empty);
                Assert.That(needle.LastReadBack[0], Does.Contain("hit").And.Contain("beast").And.Contain("Accepted"), needle.LastReadBack[0]);
                yield return Wait(0.5f);
                Assert.That(pg.Session.Health(Beast), Is.LessThan(health), "the unit the sentence names was hit");
                Assert.That(pg.Session.Health(Tank), Is.EqualTo(tankHealth), "not the unit the HUD points at");
                pg.Panel.Refresh(1f);
                Assert.That(pg.Panel.Root.Q<Label>("needle-status").text, Is.EqualTo("Done"));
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

        [UnityTest]
        public IEnumerator ASpokenCommandHitsTheBeastInSv()
        {
#if UNITY_EDITOR
            if (!System.IO.File.Exists(WordsScenePath))
                Assert.Ignore("The words scene is not built: run bash eng/needle-unity.sh, then Bond > Build Sv Lego Playground.");
            string clipPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "tests", "audio", "hit-the-beast-for-thirty.wav"));
            if (!System.IO.File.Exists(clipPath)) Assert.Ignore("No command clip at " + clipPath);
            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                WordsScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(WordsScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var needle = Object.FindAnyObjectByType<BondSvLegoNeedle>();
                yield return Wait(0.3f);
                if (!needle.Ready || !needle.CanListen) Assert.Ignore("Needs needle3.cact and whistle.cact in StreamingAssets: " + needle.Status);

                var pg = needle.Playground;
                pg.Target = Tank;
                pg.Issuer = BondSvLegoSession.Designer;
                int health = pg.Session.Health(Beast);
                int tankHealth = pg.Session.Health(Tank);
                Assert.That(needle.HearClip(Needle.Wav.Read(clipPath)), Is.True, "the clip goes in the way the microphone's samples do");
                float until = Time.realtimeSinceStartup + 180f;
                while (needle.Waiting && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(needle.Waiting, Is.False, "Whistle and Needle answered within 180 s");
                Debug.Log("BOND_VOICE_COMMAND heard='" + needle.LastHeard + "' answer=" + string.Join(" | ", needle.LastReadBack));
                Assert.That(needle.LastHeard.ToLowerInvariant(), Does.Contain("hit the beast"), "Whistle wrote down the spoken command");
                Assert.That(needle.LastReadBack, Is.Not.Empty);
                Assert.That(needle.LastReadBack[0], Does.Contain("hit").And.Contain("beast").And.Contain("Accepted"), needle.LastReadBack[0]);
                yield return Wait(0.5f);
                Assert.That(pg.Session.Health(Beast), Is.LessThan(health), "the spoken command hit the beast in sv");
                Assert.That(pg.Session.Health(Tank), Is.EqualTo(tankHealth), "not the unit the HUD points at");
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

        [UnityTest]
        public IEnumerator AClipHeldToTalkIsWrittenDownAndSentToNeedle()
        {
#if UNITY_EDITOR
            if (!System.IO.File.Exists(WordsScenePath))
                Assert.Ignore("The words scene is not built: run bash eng/needle-unity.sh, then Bond > Build Sv Lego Playground.");
            string clipPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "..", "needle-cs", "ref", "audio", "record.wav"));
            if (!System.IO.File.Exists(clipPath)) Assert.Ignore("No recorded clip at " + clipPath + " (needle-cs tools/fetch.sh)");
            var load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                WordsScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(WordsScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var needle = Object.FindAnyObjectByType<BondSvLegoNeedle>();
                yield return Wait(0.3f);
                if (!needle.Ready || !needle.CanListen) Assert.Ignore("Needs needle3.cact and whistle.cact in StreamingAssets: " + needle.Status);
                Assert.That(needle.Playground.Panel.Root.Q<Button>("needle-talk"), Is.Not.Null, "Hold to talk is on the HUD");

                int answersBefore = needle.Answers;
                Assert.That(needle.HearClip(Needle.Wav.Read(clipPath)), Is.True, "the clip goes in the way the microphone's samples do");
                float until = Time.realtimeSinceStartup + 180f;
                while (needle.Waiting && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(needle.Waiting, Is.False, "Whistle and Needle answered within 180 s");
                Debug.Log("BOND_VOICE heard='" + needle.LastHeard + "' answer=" + string.Join(" | ", needle.LastReadBack));
                Assert.That(needle.LastHeard, Does.Contain("speed of sound"), "Whistle wrote down the clip (needle-cs's own test checks the same words)");
                Assert.That(needle.Playground.Panel.Root.Q<TextField>("needle-sentence").value, Is.EqualTo(needle.LastHeard), "the words land in the words box");
                Assert.That(needle.Answers, Is.EqualTo(answersBefore + 1), "the written-down words went to Needle and came back");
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
    }
}
