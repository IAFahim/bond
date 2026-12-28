using Tl;
using Tl.Pack.Influence;
using Tl.Unity;
using UnityEngine;

namespace Bond.Influence
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Influence/Aura")]
    public sealed class TlAura : TlBinding<AuraClip>
    {
        int sampled = -1;
        Emission value;

        public ulong SampleVersion { get; private set; }
        public int GainAt(int tick) => tick == sampled ? value.AuraGain : 0;

        protected override void Apply(in AuraClip clip, int tick, int within, int length)
        {
            SampleVersion++;
            if (sampled != tick)
            {
                InfluenceAura.Idle(ref value);
                sampled = tick;
            }
            var frame = new TlFrame<AuraClip>(new Frame<TlNoSettings<AuraClip>, AuraClip>(
                default, in clip, (ushort)tick, (ushort)length, (ushort)within, 0, FrameFlags.None));
            var next = AuraTrack.AuraGainThisTick(in frame);
            InfluenceAura.Combine(ref value.AuraGain, in next);
        }

        public override void ResetState()
        {
            InfluenceAura.Idle(ref value);
            sampled = -1;
        }

        void OnDisable() => ResetState();
    }
}
