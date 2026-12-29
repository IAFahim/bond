using System;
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
        PackCommand = 2,
    }

    [Serializable]
    public struct BondCueChoice
    {
        public long PresetKey;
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
        public BondCueChoice Choice;

        public readonly BondCommand ToCommand()
        {
            BondCommand cmd = default;
            cmd.Verb = Verb;
            cmd.Who = Who;
            if (Amount != 0)
            {
                cmd.Presence |= Has.Amount;
                cmd.Amount = Amount;
            }
            if (Frames != 0)
            {
                cmd.Presence |= Has.Frames;
                cmd.Frames = Frames;
            }
            return cmd;
        }

        public static bool Same(in BondCommandClip a, in BondCommandClip b)
        {
            return a.Action == b.Action
                   && a.Choice.PresetKey == b.Choice.PresetKey
                   && (a.Choice.PresetKey != 0 || a.Preset == b.Preset)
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
        internal ushort TrackIndex;
        public sbyte Direction;
    }

    [TlState]
    public partial struct BondCueInbox
    {
        const int PulseLimit = 25;
        public FixedList512Bytes<BondCuePulse> Pulses;
        FixedList512Bytes<BondCuePulse> overflow;

        public int Count => Pulses.Length + overflow.Length;

        public BondCuePulse At(int index) =>
            index < Pulses.Length ? Pulses[index] : overflow[index - Pulses.Length];

        public void Add(in BondCuePulse pulse)
        {
            if (Count >= PulseLimit) return;
            if (Pulses.Length < Pulses.Capacity) Pulses.Add(pulse);
            else overflow.Add(pulse);
        }

        public void Clear()
        {
            Pulses.Clear();
            overflow.Clear();
        }
    }

    [TlKind(Accepts = KindEntries.Pulses, Mode = KindMode.Each)]
    public struct BondCueKind
    {
        public static void Apply(in BondCuePulse pulse, ref BondCueInbox inbox)
        {
            inbox.Add(in pulse);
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
                TrackIndex = frame.TrackIndex,
                Direction = (sbyte)frame.Direction,
            };
        }
    }
}
