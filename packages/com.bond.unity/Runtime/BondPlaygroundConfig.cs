using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Bond.Unity
{
    [StructLayout(LayoutKind.Sequential)]
    public struct BondArenaParams
    {
        public int UnitCount;
        public float ArenaHalfExtent;
        public int RingHistoryFrames;
        public float FixedDeltaTime;
        public int InitialHp;
        public int MaxHp;
        public int BaseMoveSpeed;
        public int LowHealthThresholdPercent;
        public int LowHealthChannelThreshold;
        public ushort DefaultConfidenceBp;
        public ushort RewindDeltaFrames;
        public int SlowMoScaleBp;
        public int SlowMoFrames;
        public uint UnitSeed;
        public int HitMin;
        public int HitMax;
        public int HitDefault;
        public int HealMin;
        public int HealMax;
        public int HealDefault;
        public int ShieldMin;
        public int ShieldMax;
        public int ShieldDefault;
        public int ShieldDefaultFrames;
        public int ThornsMin;
        public int ThornsMax;
        public int ThornsDefault;
        public int ThornsDefaultFrames;
        public int SpeedMin;
        public int SpeedMax;
        public int SpeedDefault;
        public int SpeedDefaultFrames;
        public int InvisibleMaxFrames;
        public int InvisibleDefaultFrames;
        public int NukeMin;
        public int NukeMax;
        public int NukeDefault;
        public int SlowMoMin;
        public int SlowMoMax;
        public int VerbMaxFrames;
        public int VerbMaxTargets;
        public int DepthCap;
        public int ReactorCapacity;
        public int LedgerCapacity;
    }

    [Serializable]
    public struct ArenaSettings
    {
        public int UnitCount;
        public float ArenaHalfExtent;
        public int RingHistoryFrames;
        public float FixedDeltaTime;
        public int InitialHp;
        public int MaxHp;
        public int BaseMoveSpeed;
        public int LowHealthThresholdPercent;
        public int LowHealthChannelThreshold;
        public int DefaultConfidenceBp;
        public int DefaultRewindDeltaFrames;
        public float TimelineBaseSpeed;
        public float SlowMoSpeedFactor;
        public int SlowMoFrames;
        public int DepthCap;
        public int ReactorCapacity;
        public int LedgerCapacity;
        public uint UnitSeed;

        public static ArenaSettings Default()
        {
            return new ArenaSettings
            {
                UnitCount = 24,
                ArenaHalfExtent = 12f,
                RingHistoryFrames = 512,
                FixedDeltaTime = 1f / 60f,
                InitialHp = 100,
                MaxHp = 100,
                BaseMoveSpeed = 100,
                LowHealthThresholdPercent = 25,
                LowHealthChannelThreshold = 25,
                DefaultConfidenceBp = 10000,
                DefaultRewindDeltaFrames = 30,
                TimelineBaseSpeed = 1f,
                SlowMoSpeedFactor = 0.25f,
                SlowMoFrames = 120,
                DepthCap = 4,
                ReactorCapacity = 128,
                LedgerCapacity = 1024,
                UnitSeed = 0x9E3779B9u
            };
        }
    }

    [Serializable]
    public struct VerbSpecSettings
    {
        public int HitMin;
        public int HitMax;
        public int HitDefault;
        public int HealMin;
        public int HealMax;
        public int HealDefault;
        public int ShieldMin;
        public int ShieldMax;
        public int ShieldDefault;
        public int ShieldDefaultFrames;
        public int ThornsMin;
        public int ThornsMax;
        public int ThornsDefault;
        public int ThornsDefaultFrames;
        public int SpeedMin;
        public int SpeedMax;
        public int SpeedDefault;
        public int SpeedDefaultFrames;
        public int InvisibleMaxFrames;
        public int InvisibleDefaultFrames;
        public int NukeMin;
        public int NukeMax;
        public int NukeDefault;
        public int SlowMoMin;
        public int SlowMoMax;
        public int VerbMaxFrames;
        public int VerbMaxTargets;

        /// <summary>Most units one command may touch. Covers the default arena's whole enemy team
        /// (24 units, 23 on team 1) so the set-mask AoE preset is admitted instead of TooManyTargets.</summary>
        public const int DefaultVerbMaxTargets = 32;

        public static VerbSpecSettings Default()
        {
            return new VerbSpecSettings
            {
                HitMin = 1,
                HitMax = 500,
                HitDefault = 25,
                HealMin = 1,
                HealMax = 500,
                HealDefault = 25,
                ShieldMin = 1,
                ShieldMax = 500,
                ShieldDefault = 50,
                ShieldDefaultFrames = 60,
                ThornsMin = 1,
                ThornsMax = 500,
                ThornsDefault = 35,
                ThornsDefaultFrames = 120,
                SpeedMin = -80,
                SpeedMax = 500,
                SpeedDefault = 60,
                SpeedDefaultFrames = 120,
                InvisibleMaxFrames = 300,
                InvisibleDefaultFrames = 90,
                NukeMin = 1,
                NukeMax = 1000,
                NukeDefault = 25,
                SlowMoMin = 50,
                SlowMoMax = 2000,
                VerbMaxFrames = 600,
                VerbMaxTargets = DefaultVerbMaxTargets
            };
        }
    }

    [CreateAssetMenu(menuName = "Bond/Playground Config", fileName = "BondPlaygroundConfig")]
    public sealed class BondPlaygroundConfig : ScriptableObject
    {
        [SerializeField] ArenaSettings settings = ArenaSettings.Default();
        [SerializeField] VerbSpecSettings verbs = VerbSpecSettings.Default();

        public ArenaSettings Settings
        {
            get => settings;
            set => settings = value;
        }

        public VerbSpecSettings Verbs
        {
            get => verbs;
            set => verbs = value;
        }

        public static BondPlaygroundConfig CreateRuntimeDefault()
        {
            var cfg = CreateInstance<BondPlaygroundConfig>();
            cfg.ResetDefaults();
            return cfg;
        }

        public void ResetDefaults()
        {
            settings = ArenaSettings.Default();
            verbs = VerbSpecSettings.Default();
        }

        public BondArenaParams ToUnmanagedParams()
        {
            int ring = settings.RingHistoryFrames < 64 ? 64 : settings.RingHistoryFrames;
            // Round up to power of two for bitmask indexing.
            int pow = 64;
            while (pow < ring && pow < 4096) pow <<= 1;

            int unitCount = settings.UnitCount < 1 ? 1 : (settings.UnitCount > 256 ? 256 : settings.UnitCount);
            int maxHp = settings.MaxHp < 1 ? 100 : settings.MaxHp;
            int initHp = settings.InitialHp < 1 ? maxHp : (settings.InitialHp > maxHp ? maxHp : settings.InitialHp);
            int slowBp = (int)Math.Round(Mathf.Clamp(settings.SlowMoSpeedFactor, 0.05f, 2f) * 1000f);

            return new BondArenaParams
            {
                UnitCount = unitCount,
                ArenaHalfExtent = settings.ArenaHalfExtent > 1f ? settings.ArenaHalfExtent : 12f,
                RingHistoryFrames = pow,
                FixedDeltaTime = settings.FixedDeltaTime > 0.001f ? settings.FixedDeltaTime : (1f / 60f),
                InitialHp = initHp,
                MaxHp = maxHp,
                BaseMoveSpeed = settings.BaseMoveSpeed > 0 ? settings.BaseMoveSpeed : 100,
                LowHealthThresholdPercent = Mathf.Clamp(settings.LowHealthThresholdPercent, 1, 99),
                LowHealthChannelThreshold = settings.LowHealthChannelThreshold > 0 ? settings.LowHealthChannelThreshold : 25,
                DefaultConfidenceBp = (ushort)Mathf.Clamp(settings.DefaultConfidenceBp, 0, 10000),
                RewindDeltaFrames = (ushort)Mathf.Clamp(settings.DefaultRewindDeltaFrames, 1, pow / 2),
                SlowMoScaleBp = slowBp,
                SlowMoFrames = Mathf.Clamp(settings.SlowMoFrames, 1, verbs.VerbMaxFrames > 0 ? verbs.VerbMaxFrames : 600),
                UnitSeed = settings.UnitSeed != 0u ? settings.UnitSeed : 0x9E3779B9u,
                HitMin = verbs.HitMin,
                HitMax = verbs.HitMax,
                HitDefault = verbs.HitDefault,
                HealMin = verbs.HealMin,
                HealMax = verbs.HealMax,
                HealDefault = verbs.HealDefault,
                ShieldMin = verbs.ShieldMin,
                ShieldMax = verbs.ShieldMax,
                ShieldDefault = verbs.ShieldDefault,
                ShieldDefaultFrames = verbs.ShieldDefaultFrames,
                ThornsMin = verbs.ThornsMin,
                ThornsMax = verbs.ThornsMax,
                ThornsDefault = verbs.ThornsDefault,
                ThornsDefaultFrames = verbs.ThornsDefaultFrames,
                SpeedMin = verbs.SpeedMin,
                SpeedMax = verbs.SpeedMax,
                SpeedDefault = verbs.SpeedDefault,
                SpeedDefaultFrames = verbs.SpeedDefaultFrames,
                InvisibleMaxFrames = verbs.InvisibleMaxFrames,
                InvisibleDefaultFrames = verbs.InvisibleDefaultFrames,
                NukeMin = verbs.NukeMin,
                NukeMax = verbs.NukeMax,
                NukeDefault = verbs.NukeDefault,
                SlowMoMin = verbs.SlowMoMin,
                SlowMoMax = verbs.SlowMoMax,
                VerbMaxFrames = verbs.VerbMaxFrames > 1 ? verbs.VerbMaxFrames : 600,
                VerbMaxTargets = verbs.VerbMaxTargets > 1 ? verbs.VerbMaxTargets : VerbSpecSettings.DefaultVerbMaxTargets,
                DepthCap = Mathf.Clamp(settings.DepthCap, 1, 15),
                ReactorCapacity = settings.ReactorCapacity >= 16 ? settings.ReactorCapacity : 128,
                LedgerCapacity = settings.LedgerCapacity >= 64 ? settings.LedgerCapacity : 1024
            };
        }
    }
}
