using Tl.Mathematics;

[assembly: Tl.Unity.TlMenuEntries]

namespace Tl.Pack.Influence
{
    [TlState]
    public partial struct Emission
    {
        public int AuraGain;
        public int MarksLeft;
        public int MarkGainSum;
        public int MarkTicksSum;
    }

    [TlClip("Influence/Aura")]
    public struct AuraClip
    {
        [System.ComponentModel.DefaultValue(1)]
        public int Gain;
        public TlCurve Envelope;
    }

    [TlClip("Influence/Mark")]
    public struct MarkClip
    {
        [System.ComponentModel.DefaultValue(1)]
        public int Gain;
        [System.ComponentModel.DefaultValue(60), System.ComponentModel.Description("Duration in ticks (60 ticks = 1 second at 60 Hz).")]
        public int Ticks;
    }

    public struct MarkLeft
    {
        public int Count;
        public int Gain;
        public int Ticks;
    }

    [TlKind]
    public struct InfluenceAura
    {
        public static void Combine(ref int auraGainThisTick, in int nextAuraGain) => auraGainThisTick += nextAuraGain;
        public static void Apply(in int auraGainThisTick, ref Emission emission) => emission.AuraGain = auraGainThisTick;
        public static void Idle(ref Emission emission) => emission.AuraGain = 0;
    }

    [TlKind(Accepts = KindEntries.Pulses, Mode = KindMode.Each)]
    public struct InfluenceMark
    {
        public static void Apply(in MarkLeft mark, ref Emission emission)
        {
            emission.MarksLeft += mark.Count;
            emission.MarkGainSum += mark.Gain;
            emission.MarkTicksSum += mark.Ticks;
        }
    }

    public struct AuraTrack : ITlTrack<AuraClip>
    {
        [Feeds(typeof(InfluenceAura))]
        public static int AuraGainThisTick(in TlFrame<AuraClip> frame)
        {
            var scaled = frame.Clip.Gain * frame.Clip.Envelope.Evaluate(frame.Progress);
            return (int)(scaled >= 0f ? scaled + 0.5f : scaled - 0.5f);
        }
    }

    public struct MarkTrack : ITlTrack<MarkClip>
    {
        [Pulse(typeof(InfluenceMark), On = ClipEvent.Start)]
        public static MarkLeft LeaveMarkAtClipStart(in TlFrame<MarkClip> frame)
            => new MarkLeft { Count = frame.Direction, Gain = frame.Direction * frame.Clip.Gain, Ticks = frame.Direction * frame.Clip.Ticks };
    }
}
