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
                    UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
            }
#else
            Assert.Ignore("editor only");
            yield break;
#endif
        }
    }
}
