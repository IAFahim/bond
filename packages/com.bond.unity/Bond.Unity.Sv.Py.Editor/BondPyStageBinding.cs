using System;
using System.Linq;
using Bond.Lego;
using Bond.Unity.SvLego.Editor;
using UnityEngine;

namespace Bond.Unity.Sv.Py.Editor
{
    public sealed class BondPyStageBinding : ILegoStageBinding
    {
        public object Read(ScriptableObject settings)
        {
            if (!(settings is BondPyStageSettings stage)) throw new ArgumentException("Assign a Bond Py Stage Settings asset.");
            if (stage.Anchors == null) throw new ArgumentException("Repair the teleport anchors list.");
            var problems = stage.Problems();
            if (problems.Count > 0) throw new ArgumentException(string.Join("\n", problems));
            if (stage.MetresPerPlace < 0.01f || stage.UnitMass < 0.01f || stage.BodyCapacity < 16)
                throw new ArgumentException("Check metres per place, unit mass and body capacity on the physics stage.");
            return new
            {
                stage.MetresPerPlace, stage.CentrePlace, unitHalfSize = Vec(stage.UnitHalfSize), stage.UnitMass,
                groundHalfSize = new { stage.GroundHalfSize.x, stage.GroundHalfSize.y }, groundTouch = PackName(NameKind.Touch, stage.GroundTouch),
                padCentre = Vec(stage.PadCentre), padHalfSize = Vec(stage.PadHalfSize), padTrigger = PackName(NameKind.Trigger, stage.PadTrigger),
                anchors = stage.Anchors.Select(Vec), gravity = Vec(stage.Gravity), stage.BodyCapacity
            };
        }

        static object Vec(Vector3 v) => new { v.x, v.y, v.z };

        static string PackName(NameKind kind, int id)
        {
            if (id == -1) return null;
            var names = new GeneratedRuleNames();
            Span<byte> buffer = stackalloc byte[128];
            int length = names.NameOf(kind, (uint)id, buffer);
            if (id < 0 || length < 1) throw new ArgumentException($"Unknown Lego {kind} {id}. Choose a pack ID or -1.");
            return System.Text.Encoding.UTF8.GetString(buffer.Slice(0, length));
        }
    }
}
