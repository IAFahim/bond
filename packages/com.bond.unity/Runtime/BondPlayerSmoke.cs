using System;
using System.Globalization;
using UnityEngine;

namespace Bond.Unity
{
    /// <summary>
    /// A fixed, wall-clock-free run of the playground, used to show that a player build steps the
    /// arena the same way the Editor does. Start a player with <c>-bondSmokeFrames N</c> and it runs
    /// <see cref="Run"/> on the scene's controller, prints one <c>BOND_SMOKE</c> line and quits
    /// (exit 0 when the step jobs ran as Burst code, 2 when they fell back to managed code, 3 when
    /// the scene has no controller). The PlayMode test <c>SmokeRunMatchesTheScriptedHash</c> prints
    /// the same line from the Editor, so the two lines can be compared directly.
    /// </summary>
    public sealed class BondPlayerSmoke : MonoBehaviour
    {
        public const string FramesArg = "-bondSmokeFrames";

        public int Frames = 600;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != FramesArg) continue;
                if (!int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 1) return;
                var go = new GameObject("BondPlayerSmoke");
                go.AddComponent<BondPlayerSmoke>().Frames = n;
                return;
            }
        }

        private void Update()
        {
            var ctrl = FindAnyObjectByType<BondLockstepController>();
            if (ctrl == null)
            {
                Debug.Log("BOND_SMOKE error=no-controller");
                Application.Quit(3);
                enabled = false;
                return;
            }

            string line = Run(ctrl, Frames);
            Debug.Log(line);
            Application.Quit(ctrl.LastProbeResult == BondBurstProbe.Burst ? 0 : 2);
            enabled = false;
        }

        /// <summary>
        /// Stops the showcase Timeline and the controller's own stepping, resets the arena and runs a
        /// fixed script: 30 idle frames, the Reactive Thorns preset, the Fireball Barrage preset, then
        /// plain steps up to <paramref name="frames"/>. Returns the <c>BOND_SMOKE</c> line.
        /// </summary>
        public static string Run(BondLockstepController ctrl, int frames)
        {
            var director = FindAnyObjectByType<UnityEngine.Playables.PlayableDirector>();
            if (director != null) director.Stop();

            ctrl.AutoStepInPlayMode = false;
            ctrl.ResetArena();
            ctrl.StepFrames(30);
            ctrl.TriggerPreset("reactive_thorns");
            ctrl.TriggerPreset("fireball_barrage");
            int left = frames - (int)ctrl.CurrentFrame;
            if (left > 0) ctrl.StepFrames(left);

            string burst = ctrl.LastProbeResult == BondBurstProbe.Burst ? "ON"
                : ctrl.LastProbeResult == BondBurstProbe.Managed ? "FALLBACK" : "IDLE";
            return string.Format(CultureInfo.InvariantCulture,
                "BOND_SMOKE frame={0} hash=0x{1:X16} burst={2} ecs={3} clr={4}",
                ctrl.CurrentFrame, ctrl.LastStateHash, burst, ctrl.UseEcsSimulation ? 1 : 0, Environment.Version);
        }
    }
}
