using Bond;
using Tl;
using Tl.Unity;
using Unity.Collections;

[assembly: TlMenuEntries]

namespace Bond.Unity.Timeline
{
    public enum BondCueAction : byte
    {
        Command = 0,
        Preset = 1,
    }

    [TlClip("Bond/Command")]
    public struct BondCommandClip
    {
        public BondCueAction Action;
        public ushort Preset;
        public ushort Verb;
        public Who Who;
        public int Amount;
        public int Frames;

        public static bool Same(in BondCommandClip a, in BondCommandClip b)
        {
            return a.Action == b.Action
                   && a.Preset == b.Preset
                   && a.Verb == b.Verb
                   && a.Who == b.Who
                   && a.Amount == b.Amount
                   && a.Frames == b.Frames;
        }
    }

    public struct BondCuePulse
    {
        public BondCommandClip Cue;
        public ushort Tick;
        public sbyte Direction;
    }

    [TlState]
    public partial struct BondCueInbox
    {
        public FixedList512Bytes<BondCuePulse> Pulses;
    }

    [TlKind(Accepts = KindEntries.Pulses, Mode = KindMode.Each)]
    public struct BondCueKind
    {
        public static void Apply(in BondCuePulse pulse, ref BondCueInbox inbox)
        {
            if (inbox.Pulses.Length < inbox.Pulses.Capacity)
                inbox.Pulses.Add(pulse);
        }
    }

    public struct BondCommandTrack : ITlTrack<BondCommandClip>
    {
        [Pulse(typeof(BondCueKind), On = ClipEvent.Start)]
        public static BondCuePulse Cue(in TlFrame<BondCommandClip> frame)
        {
            return new BondCuePulse
            {
                Cue = frame.Clip,
                Tick = frame.Tick,
                Direction = (sbyte)frame.Direction,
            };
        }
    }
}
