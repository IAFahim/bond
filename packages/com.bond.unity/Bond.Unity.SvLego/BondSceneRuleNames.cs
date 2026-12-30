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
        internal string AmbiguousClipName { get; private set; }

        public BondSceneRuleNames(IReadOnlyList<string> clips)
        {
            pack = default;
            this.clips = clips;
            AmbiguousClipName = null;
        }

        public readonly IReadOnlyList<string> SceneClips => clips ?? Array.Empty<string>();

        public const string MotionPrefix = "motion_";

        public static string MotionName(ushort clip) => MotionPrefix + clip.ToString(System.Globalization.CultureInfo.InvariantCulture);

        internal void ClearAmbiguity() => AmbiguousClipName = null;

        int SceneIndexOf(string name)
        {
            if (clips != null)
                for (int i = 0; i < clips.Count; i++)
                    if (clips[i] == name) return i;
            return -1;
        }

        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            string name = null;
            if (kind == NameKind.Clip && BondPorts.IsSaClipEdge(id))
            {
                name = MotionName((ushort)(id - BondPorts.SaClipEdgeFirst));
                if (SceneIndexOf(name) >= 0) return -1;
            }
            int index = kind == NameKind.Clip ? BondSceneClips.IndexOf(id, SceneClips.Count) : -1;
            if (index >= 0)
            {
                name = clips[index];
                if (name != null && TryMotion(name, out _)) return -1;
            }
            if (name == null) return pack.NameOf(kind, id, destination);
            return Encoding.UTF8.GetByteCount(name) > destination.Length ? -1 : Encoding.UTF8.GetBytes(name, destination);
        }

        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
        {
            ClearAmbiguity();
            if (kind != NameKind.Clip) return pack.Find(kind, name, out id);
            string said = Encoding.UTF8.GetString(name);
            int index = SceneIndexOf(said);
            if (index >= 0)
            {
                if (TryMotion(said, out _))
                {
                    AmbiguousClipName = said;
                    id = 0;
                    return false;
                }
                id = (uint)(BondSceneClips.FirstId + index);
                return true;
            }
            if (pack.Find(kind, name, out id)) return true;
            return TryMotion(said, out id);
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
