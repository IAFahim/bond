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

        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            int index = kind == NameKind.Clip ? BondSceneClips.IndexOf(id, SceneClips.Count) : -1;
            if (index < 0) return pack.NameOf(kind, id, destination);
            string name = clips[index];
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
            return pack.Find(kind, name, out id);
        }

        public bool TakesClip(uint verb) => pack.TakesClip(verb);
    }
}
