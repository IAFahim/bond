using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Lego;
using Bond.Unity.Sv;

namespace Bond.Unity.SvLego
{
    public struct BondSceneRuleNames : IRuleNames
    {
        GeneratedRuleNames pack;
        readonly IReadOnlyList<string> clips;

        public BondSceneRuleNames(IReadOnlyList<string> clips)
        {
            pack = default;
            this.clips = clips;
        }

        public readonly IReadOnlyList<string> SceneClips => clips ?? Array.Empty<string>();

        public const string MotionPrefix = "motion_";

        public static string MotionName(ushort clip) => MotionPrefix + clip.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            string name = null;
            if (kind == NameKind.Clip && BondPorts.IsSaClipEdge(id)) name = MotionName((ushort)(id - BondPorts.SaClipEdgeFirst));
            int index = kind == NameKind.Clip ? BondSceneClips.IndexOf(id, SceneClips.Count) : -1;
            if (index >= 0) name = clips[index];
            if (name == null) return pack.NameOf(kind, id, destination);
            return Encoding.UTF8.GetByteCount(name) > destination.Length ? -1 : Encoding.UTF8.GetBytes(name, destination);
        }

        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
        {
            if (kind == NameKind.Clip && clips != null)
            {
                string said = Encoding.UTF8.GetString(name);
                for (int i = 0; i < clips.Count; i++)
                    if (clips[i] == said)
                    {
                        id = (uint)(BondSceneClips.FirstId + i);
                        return true;
                    }
            }
            if (pack.Find(kind, name, out id)) return true;
            return kind == NameKind.Clip && TryMotion(Encoding.UTF8.GetString(name), out id);
        }

        static bool TryMotion(string said, out uint id)
        {
            id = 0;
            if (!said.StartsWith(MotionPrefix, StringComparison.Ordinal)) return false;
            string digits = said.Substring(MotionPrefix.Length);
            if (digits.Length == 0 || digits.Length > 5 || (digits.Length > 1 && digits[0] == '0')) return false;
            foreach (char c in digits)
                if (c < '0' || c > '9') return false;
            int clip = int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
            if (clip > BondPorts.SaClipEdgeLast - BondPorts.SaClipEdgeFirst) return false;
            id = BondPorts.SaClipEdge((ushort)clip);
            return true;
        }

        public bool TakesClip(uint verb) => pack.TakesClip(verb);
    }
}
