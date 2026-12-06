using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Bond.Unity
{
    public enum PresetActionKind : byte
    {
        Command = 0,
        Rule = 1,
        LoopTrap = 2,
        RewindDemo = 3,
        SlowMoTimeline = 4
    }

    [Serializable]
    public struct BondPresetEntry
    {
        public string Id;
        public string Label;
        public string Subtitle;
        public PresetActionKind Kind;
        public string RuleText;
        public string SecondaryRuleText;
        public ushort VerbId;
        public byte TargetWho;
        public int Amount;
        public int Frames;
        public ushort ConfidenceBp;
        public int RewindDeltaFrames;
        public float TimelineSpeed;
    }

    [CreateAssetMenu(menuName = "Bond/Preset Library", fileName = "BondPresetLibrary")]
    public sealed class BondPresetLibrary : ScriptableObject
    {
        [SerializeField] List<BondPresetEntry> presets = new List<BondPresetEntry>();

        public IReadOnlyList<BondPresetEntry> Presets => presets;

        public static long PresetKey(string id)
        {
            return string.IsNullOrWhiteSpace(id) ? 0 : unchecked((long)Hash64.Name(Encoding.UTF8.GetBytes(id)));
        }

        public static BondPresetLibrary CreateRuntimeDefault()
        {
            var lib = CreateInstance<BondPresetLibrary>();
            lib.PopulateDefaults();
            return lib;
        }

        public void PopulateDefaults()
        {
            presets.Clear();
            presets.Add(new BondPresetEntry
            {
                Id = "fireball_barrage",
                Label = "Fireball Barrage",
                Subtitle = "AoE / set mask strike dealing 45 damage across active targets",
                Kind = PresetActionKind.Command,
                VerbId = BondArenaIds.VerbHit,
                TargetWho = (byte)Who.Set,
                Amount = 45,
                Frames = 0,
                ConfidenceBp = 10000
            });

            presets.Add(new BondPresetEntry
            {
                Id = "reactive_thorns",
                Label = "Reactive Thorns",
                Subtitle = "WHEN input Hit THEN Thorns 35 for 180 frames",
                Kind = PresetActionKind.Rule,
                RuleText = "WHEN input Hit THEN Thorns 35 for 180 frames",
                ConfidenceBp = 10000
            });

            presets.Add(new BondPresetEntry
            {
                Id = "low_hp_shield",
                Label = "Low-HP Shield",
                Subtitle = "WHEN event LowHealth starts IF Shield = 0 THEN Shield 80 for 45 frames",
                Kind = PresetActionKind.Rule,
                RuleText = "WHEN event LowHealth starts IF Shield = 0 THEN Shield 80 for 45 frames",
                ConfidenceBp = 10000
            });

            presets.Add(new BondPresetEntry
            {
                Id = "slowmo_timeline",
                Label = "Slow-Mo Timeline",
                Subtitle = "Host grant via BondPorts.TlSetSpeed (0.25x for 120 frames)",
                Kind = PresetActionKind.SlowMoTimeline,
                VerbId = BondArenaIds.VerbSlowMo,
                TargetWho = (byte)Who.Me,
                Amount = 250,
                Frames = 120,
                ConfidenceBp = 10000,
                TimelineSpeed = 0.25f
            });

            presets.Add(new BondPresetEntry
            {
                Id = "loop_trap_demo",
                Label = "Loop Trap Demo",
                Subtitle = "2-rule causal cycle caught by Loops.Check before arming",
                Kind = PresetActionKind.LoopTrap,
                RuleText = "WHEN event LowHealth starts THEN Shield 80 for 30 frames",
                SecondaryRuleText = "WHEN event Shielded starts THEN Nuke 25",
                ConfidenceBp = 7500
            });

            presets.Add(new BondPresetEntry
            {
                Id = "rewind_replay",
                Label = "Rewind -30f & Replay",
                Subtitle = "Deterministic time-travel -30 frames and replay to same StateHash",
                Kind = PresetActionKind.RewindDemo,
                RewindDeltaFrames = 30
            });
        }

        public int PresetIndexOf(string id)
        {
            if (presets != null)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    if (string.Equals(presets[i].Id, id, StringComparison.Ordinal))
                        return i;
                }
            }
            return -1;
        }

        public bool TryFindById(string id, out BondPresetEntry entry)
        {
            if (presets != null)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    if (string.Equals(presets[i].Id, id, StringComparison.Ordinal))
                    {
                        entry = presets[i];
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }
    }
}
