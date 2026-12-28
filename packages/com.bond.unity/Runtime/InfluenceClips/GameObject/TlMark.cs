using System;
using Tl;
using Tl.Pack.Influence;
using Tl.Unity;
using UnityEngine;

namespace Bond.Influence
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Influence/Mark")]
    public sealed class TlMark : TlBinding<MarkClip>
    {
        Emission value;
        public Emission Current => value;
        public event Action<int> MarksChanged;

        protected override void Apply(in MarkClip clip, int tick, int within, int length)
        {
            if (within != 0)
                return;
            var frame = new TlFrame<MarkClip>(new Frame<TlNoSettings<MarkClip>, MarkClip>(
                default, in clip, (ushort)tick, (ushort)length, 0, 0, FrameFlags.ClipStart));
            var pulse = MarkTrack.LeaveMarkAtClipStart(in frame);
            InfluenceMark.Apply(in pulse, ref value);
            MarksChanged?.Invoke(tick);
        }

        public override void ResetState()
        {
            value = default;
            MarksChanged?.Invoke(-1);
        }

        void OnDisable() => ResetState();
    }
}
