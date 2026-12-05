using System.IO;
using Tl.Generated;
using Tl.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;

namespace Bond.Unity.Timeline.Editor
{
    public static class BondShowcaseTimelineBuilder
    {
        public static TimelineAsset CreateOrUpdate(string timelinePath)
        {
            bool hasLegacySubAssets = File.Exists(timelinePath) &&
                                      File.ReadAllText(timelinePath).Contains("Bond.Unity.Timeline::");
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(timelinePath);
            if (timeline != null && !hasLegacySubAssets)
            {
                foreach (var outputTrack in timeline.GetOutputTracks())
                {
                    if (outputTrack is TlTrack tlTrack && tlTrack.Template is Bond_Unity_Timeline_BondCommandClip_TlData)
                        return timeline;
                }
            }

            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, timelinePath);

            timeline.editorSettings.frameRate = 60.0;
            var track = timeline.CreateTrack<TlTrack>(null, "Bond Showcase Commands");
            track.Template = new Bond_Unity_Timeline_BondCommandClip_TlData();

            AddCommandClip(track, 0.2, 0.8, "Shield Boost", BondArenaIds.VerbShield, Who.Me, 80, 120);
            AddPresetClip(track, 1.2, 1.0, "Arm Reactive Thorns", presetIndex: 1);
            AddCommandClip(track, 2.5, 0.8, "Fireball Barrage", BondArenaIds.VerbDamagePulse, Who.Set, 45, 0);
            AddCommandClip(track, 4.0, 1.5, "Slow-Mo Surge", BondArenaIds.VerbSlowMo, Who.Me, 250, 120);

            EditorUtility.SetDirty(track);
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        public static void AddCommandClip(TlTrack track, double start, double duration, string displayName,
            ushort verb, Who who, int amount, int frames)
        {
            TimelineClip clip = track.CreateClip<TlClip>();
            clip.displayName = displayName;
            clip.start = start;
            clip.duration = duration;
            var data = (Bond_Unity_Timeline_BondCommandClip_TlData)((TlClip)clip.asset).Data;
            data.Action = BondCueAction.Command;
            data.Preset = 0;
            data.Verb = verb;
            data.Who = who;
            data.Amount = amount;
            data.Frames = frames;
            EditorUtility.SetDirty((Object)clip.asset);
        }

        public static void AddPresetClip(TlTrack track, double start, double duration, string displayName, ushort presetIndex)
        {
            TimelineClip clip = track.CreateClip<TlClip>();
            clip.displayName = displayName;
            clip.start = start;
            clip.duration = duration;
            var data = (Bond_Unity_Timeline_BondCommandClip_TlData)((TlClip)clip.asset).Data;
            data.Action = BondCueAction.Preset;
            data.Preset = presetIndex;
            data.Verb = 0;
            data.Who = Who.Me;
            data.Amount = 0;
            data.Frames = 0;
            EditorUtility.SetDirty((Object)clip.asset);
        }
    }
}
