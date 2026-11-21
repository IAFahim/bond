using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Bond.Unity.Timeline
{
    [Serializable]
    public sealed class BondCommandClip : PlayableAsset, ITimelineClipAsset
    {
        public PresetActionKind ActionKind = PresetActionKind.Command;
        public string PresetId = string.Empty;
        public ushort Verb = BondArenaIds.VerbDamagePulse;
        public Who TargetWho = Who.Set;
        public int Amount = 35;
        public int DurationFrames = 60;
        public ushort ConfidenceBp = 10000;
        public string RuleText = string.Empty;

        public ClipCaps clipCaps => ClipCaps.Blending;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<BondCommandBehaviour>.Create(graph);
            BondCommandBehaviour b = playable.GetBehaviour();
            b.ActionKind = ActionKind;
            b.PresetId = PresetId;
            b.Verb = Verb;
            b.TargetWho = TargetWho;
            b.Amount = Amount;
            b.DurationFrames = DurationFrames;
            b.ConfidenceBp = ConfidenceBp;
            b.RuleText = RuleText;
            b.ClipFired = false;
            return playable;
        }
    }
}
