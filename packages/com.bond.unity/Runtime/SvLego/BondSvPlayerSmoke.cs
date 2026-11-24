using System;
using System.Globalization;
using Sv.Host;
using Sv.Unity;
using UnityEngine;

namespace Bond.Unity.SvLego
{
    public sealed class BondSvPlayerSmoke : MonoBehaviour
    {
        public const string FramesArg = "-bondSvSmokeFrames";
        const int Dummy = 0, Rifleman = 1, Beast = 2, Vampire = 4, Tank = 7;
        const int ScriptFrames = 60, RewindFrames = 30;

        [Tooltip("Frames the scripted run lasts")]
        [Min(ScriptFrames)] public int Frames = 300;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void HookFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != FramesArg) continue;
                if (!int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int frames) || frames < ScriptFrames) return;
                new GameObject("BondSvPlayerSmoke").AddComponent<BondSvPlayerSmoke>().Frames = frames;
                return;
            }
        }

        void Update()
        {
            var playground = FindAnyObjectByType<BondSvLegoPlayground>();
            if (playground == null)
            {
                Debug.Log("BOND_SV_SMOKE error=no-playground");
                Application.Quit(3);
                enabled = false;
                return;
            }
            if (playground.Session == null) return;
            string line = Run(playground, Frames, out bool sameAfterReplay);
            Debug.Log(line);
            Application.Quit(sameAfterReplay ? 0 : 2);
            enabled = false;
        }

        public static string Run(BondSvLegoPlayground playground, int frames, out bool sameAfterReplay)
        {
            playground.ResetWorld();
            BondSvLegoSession s = playground.Session;
            s.Driver.Paused = true;

            s.ArmPackRule(0, out bool firstRuleHashMatches);
            s.ArmPackRule(1, out bool secondRuleHashMatches);
            StepTo(s, 10);
            s.Say("hit", Beast, 60, 0, BondSvLegoSession.Designer, 10000, Dummy);
            s.Say("stun", Vampire, 0, 120, BondSvLegoSession.Designer, 10000, Dummy);
            s.Say("hit", Tank, 40, 0, BondSvLegoSession.Player, 5000, Dummy);
            s.Confirm(BondSvLegoSession.Player);
            s.PressInput("HitButton", Rifleman);
            StepTo(s, ScriptFrames);

            ulong digestBeforeRewind = s.World.Digest();
            ulong bondBeforeRewind = s.Bond.StateHash();
            sameAfterReplay = s.RewindAndReplay(RewindFrames) && s.World.Digest() == digestBeforeRewind && s.Bond.StateHash() == bondBeforeRewind;
            StepTo(s, frames);

            return string.Format(CultureInfo.InvariantCulture,
                "BOND_SV_SMOKE frame={0} digest=0x{1:X16} bond=0x{2:X16} replay={3} rules={4} fires={5} burst={6} clr={7}",
                s.Frame, s.World.Digest(), s.Bond.StateHash(), sameAfterReplay ? "same" : "DIFFERENT",
                firstRuleHashMatches && secondRuleHashMatches ? "hash-ok" : "hash-differs", s.Driver.FiresTotal, BurstState(s), Environment.Version);
        }

        static void StepTo(BondSvLegoSession s, int frame)
        {
            while (s.Frame < (uint)frame) s.Step();
        }

        static string BurstState(BondSvLegoSession s)
        {
            int burst = 0, managed = 0;
            foreach (FramePhase phase in Enum.GetValues(typeof(FramePhase)))
            {
                int probe = s.World.ProbeOf(phase);
                if (probe == SvProbe.Burst) burst++;
                else if (probe == SvProbe.Managed) managed++;
            }
            return managed > 0 || SvProbe.ManagedRuns > 0 ? "FALLBACK" : burst > 0 ? "ON" : "IDLE";
        }
    }
}
