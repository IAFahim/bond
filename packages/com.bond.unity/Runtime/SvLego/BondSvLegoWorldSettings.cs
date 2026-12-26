using System;
using System.Collections.Generic;
using LegoPackSv;
using UnityEngine;

namespace Bond.Unity.SvLego
{
    [Serializable]
    public struct BondSvLegoCastMember
    {
        [Tooltip("The name the HUD and the trace show. Empty: the template's name.")]
        public string Name;
        [Tooltip("The sv Lego template this unit is spawned from (sv packs/lego)")]
        public Template Template;

        public string ShownName => string.IsNullOrEmpty(Name) ? Template.ToString() : Name;
    }

    [CreateAssetMenu(menuName = "Bond/Sv Lego World Settings", fileName = "BondSvLegoWorld")]
    public sealed class BondSvLegoWorldSettings : ScriptableObject
    {
        public const int SlotsPerSvChunk = 64;
        public const int MinHistoryFrames = 8;
        public const int MaxHistoryFrames = 500;

        [Header("Cast")]
        [Tooltip("The units spawned at frame 0, in this order, on a ring. Reset (HUD) or Play again to see a change.")]
        public List<BondSvLegoCastMember> Cast = new List<BondSvLegoCastMember>
        {
            new BondSvLegoCastMember { Template = Template.dummy },
            new BondSvLegoCastMember { Template = Template.rifleman },
            new BondSvLegoCastMember { Template = Template.beast },
            new BondSvLegoCastMember { Template = Template.shielded },
            new BondSvLegoCastMember { Template = Template.vampire },
            new BondSvLegoCastMember { Template = Template.thorny },
            new BondSvLegoCastMember { Template = Template.phoenix },
            new BondSvLegoCastMember { Template = Template.tank },
        };

        [Header("Time")]
        [Tooltip("sv frames per second while the world runs")]
        [Range(1, 240)] public int StepsPerSecond = 20;
        [Tooltip("The top of the HUD's speed slider, in sv frames per second")]
        [Range(1, 240)] public int FastestStepsPerSecond = 60;
        [Tooltip("Start paused: nothing moves until Run or Step")]
        public bool StartPaused;
        [Tooltip("How many frames back a rewind can reach. sv keeps a snapshot of every frame for this long and Bond keeps what was said.")]
        [Range(MinHistoryFrames, MaxHistoryFrames)] public int HistoryFrames = 64;
        [Tooltip("How many frames the HUD's Rewind and Back buttons go back. At most History Frames.")]
        [Min(1)] public int RewindButtonFrames = 30;

        [Header("Physics (py)")]
        [Tooltip("A BondPyStageSettings asset (Create > Bond > Py Stage Settings): the ground, the trigger pad, the teleport anchors and each unit's box. Used only when the py package (com.iafahim.py) is installed. Empty: listen to Bond Py Surfaces in the ECS scene.")]
        public ScriptableObject PhysicsStage;
        [Header("Saving rules")]
        [Tooltip("Where the HUD's Export armed rules button adds the armed rules, relative to the Unity project folder. The default is the Lego pack's rules.bond.json in the bond repo; run bash eng/gen-unity-lego.sh there to make them pack rules.")]
        public string ArmedRulesFile = "../../packs/lego/rules.bond.json";

        [Header("HUD starts with")]
        [Tooltip("Who speaks the HUD's commands at start: 0 Designer, 1 Dev, 2 Player, 3 Script")]
        [Range(0, 3)] public int Issuer = BondSvLegoSession.Designer;
        [Tooltip("The confidence the HUD's commands carry at start, in basis points (10000 = sure)")]
        [Range(0, 10000)] public int ConfidenceBp = 10000;
        [Tooltip("The rule in the rule box at start: exact text or words")]
        [TextArea(2, 5)] public string StarterRule = "When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames.";

        public int EntityCapacity => SlotsPerSvChunk * Math.Max(1, Cast.Count);

        public int RewindFrames => Math.Max(1, Math.Min(RewindButtonFrames, HistoryFrames));

        public List<string> Problems()
        {
            var problems = new List<string>();
            if (Cast.Count == 0) problems.Add("The cast is empty: the playground has no units to try rules on.");
            if (RewindButtonFrames > HistoryFrames) problems.Add("Rewind Button Frames is more than History Frames: the buttons go back " + HistoryFrames + " frames.");
            if (PhysicsStage != null && PhysicsStage.GetType().FullName != "Bond.Unity.Sv.Py.BondPyStageSettings")
                problems.Add("Physics Stage is a " + PhysicsStage.GetType().Name + ", not a BondPyStageSettings (Create > Bond > Py Stage Settings): no physics.");
            if (FastestStepsPerSecond < StepsPerSecond) problems.Add("Fastest Steps Per Second is below Steps Per Second: the slider cannot show the start speed.");
            return problems;
        }
    }
}
