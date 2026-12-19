using System;
using System.Runtime.InteropServices;

namespace Bond
{

    public enum OpKind : byte
    {
        None = 0,

        Send = 1,
        StatAdd = 2,
        StatRemoveSource = 3,

        GrantOpen = 16,
        GrantClose = 17,
        HeldEnd = 18,

        HostFirst = 64,
    }

    [Flags]
    public enum OpFlags : byte
    {
        None = 0,
        Masked = 1,
        Derived = 2,
        Undo = 4,
        Placed = 8,
    }

    public enum GrantKind : byte
    {
        None = 0,
        Stat = 1,
        Flag = 2,
        Host = 3,
        Reactor = 4,
    }

    public static class BondIds
    {
        public const uint NoSlot = 0xFFFFFFFF;
        public const ushort NoMask = 0xFFFF;
        public const uint NoGrant = 0;
        public const ushort AnyVerb = 0xFFFF;

        public const ushort ReactorIssuer = 255;
        public const int IssuerSlots = 256;

        public const int MaxOpsPerCommand = 64;
        public const int MaxTargets = 16;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 48)]
    public struct BondOp
    {
        public uint Frame;
        public uint Seq;
        public ushort Issuer;
        public byte Sub;
        public OpKind Kind;
        public ushort A;
        public OpFlags Flags;
        public byte Depth;
        public uint Target;
        public uint Source;
        public int Amount;
        public int B;
        public uint Grant;
        public ushort Verb;
        public ushort Mask;

        public uint OwnerArmGrant;
        public uint TriggerSlot;

        public ulong Key { get { return MakeKey(Issuer, Seq, Sub); } }

        public static ulong MakeKey(ushort issuer, uint seq, byte sub)
        {
            return ((ulong)issuer << 40) | ((ulong)seq << 8) | sub;
        }

        public bool IsMasked { get { return (Flags & OpFlags.Masked) != 0; } }

        public static ushort KindChannel(byte kind, byte channel) { return (ushort)((kind << 8) | channel); }
        public byte RecordKind { get { return (byte)(A >> 8); } }
        public byte RecordChannel { get { return (byte)A; } }
        public byte Shape { get { return (byte)B; } }
        public byte Layer { get { return (byte)(B >> 8); } }
    }

    public enum Who : byte
    {
        None = 0,
        Me = 1,
        MyTarget = 2,
        Aimed = 3,
        LastAttacker = 4,
        Selection = 5,
        Named = 6,
        Set = 7,
        Count = 8,
    }

    [Flags]
    public enum Has : uint
    {
        None = 0,
        Amount = 1,
        Frames = 2,
        Arg0 = 4,
        Arg1 = 8,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8, Size = 32)]
    public struct BondCommand
    {
        public ushort Verb;
        public Who Who;
        public byte Reserved;
        public Has Presence;
        public int Amount;
        public int Frames;
        public ulong NameHash;
        public uint Arg0;
        public uint Arg1;
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct BondContext
    {
        public uint SubmitFrame;
        public uint Speaker;
        public uint Target;
        public uint Aimed;
        public uint LastAttacker;
        public ushort SelectionCount;
        public ushort SetMask;
        public fixed uint Selection[BondIds.MaxTargets];
        public int PlaceX, PlaceY, PlaceZ;
        public byte NoPlace;

        public static BondContext Empty(uint frame)
        {
            BondContext c = default;
            c.SubmitFrame = frame;
            c.Speaker = c.Target = c.Aimed = c.LastAttacker = BondIds.NoSlot;
            c.SetMask = BondIds.NoMask;
            return c;
        }
    }

    public enum Mode : byte
    {
        Off = 0,
        Shadow = 1,
        Suggest = 2,
        Auto = 3,
    }

    public enum RiskClass : byte { Read = 0, Low = 1, Medium = 2, High = 3 }

    public enum Verdict : byte
    {
        Rejected = 0,
        Accepted = 1,
        NeedsConfirm = 2,
        Shadowed = 3,
    }

    public enum Reason : byte
    {
        None = 0,
        Disabled,
        UnknownVerb,
        UnknownIssuer,
        IssuerNotAllowed,
        WhoNotAllowed,
        NoTarget,
        AmbiguousTarget,
        TooManyTargets,
        Stale,
        AmountOutOfRange,
        ZeroAmount,
        DurationNotAllowed,
        DurationOutOfRange,
        BadShape,
        BadArgument,
        RateLimited,
        LowConfidence,
        JournalFull,
        FrameFull,
        LedgerFull,
        NothingToRevoke,
        NothingToConfirm,
        TooLate,
        More,
    }

    public struct AdmitResult
    {
        public Verdict Verdict;
        public Reason Reason;
        public ushort Verb;
        public bool Late;
        public uint Frame;
        public uint Seq;
        public uint FirstGrant;
        public int Grants;
        public int Ops;
        public int Targets;
        public uint Target0;
    }

    public enum Recipe : byte
    {
        None = 0,
        Query = 1,
        Send = 2,
        StatGrant = 3,
        FlagGrant = 4,
        HostOp = 5,
        HostGrant = 6,
        Revoke = 7,
        Undo = 8,
        RevokeAll = 9,
        ArmReactor = 10,
        Count = 11,
    }

    [Flags]
    public enum VerbFlags : ushort
    {
        None = 0,
        ClampAmount = 1,
        NeedsTarget = 2,
        SourceIsSpeaker = 4,
        WithPlace = 8,
        OwnOnly = 16,
        AmountAsHostId = 64,
        CausesKnown = 32,
        AmountIsClip = 128,
        EndsItself = 256,
        WithIsOpAmount = 512,
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VerbRow
    {
        public Recipe Recipe;
        public RiskClass Risk;
        public ushort IssuerClasses;
        public ushort WhoMask;
        public VerbFlags Flags;
        public byte RecordKind;
        public byte Channel;
        public byte ChannelOff;
        public byte ShapeMask;
        public byte DefaultShape;
        public byte Layer;
        public OpKind HostKind;
        public OpKind HostUndoKind;
        public ushort A;
        public ushort RevokesVerb;
        public int Min, Max;
        public int DefaultAmount;
        public int MaxFrames;
        public int DefaultFrames;
        public int MaxTargets;
        public int MaxAgeFrames;

        public ulong Causes;

        public ulong CausesAtClose;
    }

    public unsafe struct BondTables
    {
        public VerbRow* Verbs;
        public int VerbCount;

        public byte* IssuerClass;

        public fixed ushort AcceptAt[4];
        public fixed ushort AskAt[4];

        public ulong PackHash;
        public ulong BondHash;

        public uint* CausedEdges;
        public int CausedEdgeCount;
    }

    public struct BondConfig
    {
        public int Window;
        public int KeepBack;
        public int JournalOps;
        public int DerivedOps;
        public int MaxOpsPerFrame;
        public int MaxDerivedPerFrame;
        public int Grants;
        public int ReactorDefs;
        public int ReactorArms;
        public int Masks;
        public int ChunkCount;
        public int Names;
        public int InputDelay;
        public int MaxDefer;
        public int PendingConfirms;
        public int ConfirmFrames;
        public int RateBurst;
        public int RatePer1024Frames;
        public int GrantReserve;
        public byte MaxDepth;
        public byte DepthFrames;

        public static BondConfig Default
        {
            get
            {
                BondConfig c = default;
                c.Window = 256; c.KeepBack = 96;
                c.JournalOps = 16384; c.DerivedOps = 16384;
                c.MaxOpsPerFrame = 4096; c.MaxDerivedPerFrame = 4096;
                c.Grants = 8192; c.ReactorDefs = 256; c.ReactorArms = 512;
                c.Masks = 0; c.ChunkCount = 0; c.Names = 4096;
                c.InputDelay = 0; c.MaxDefer = 4;
                c.PendingConfirms = 8; c.ConfirmFrames = 600;
                c.RateBurst = 0; c.RatePer1024Frames = 0; c.GrantReserve = 64;
                c.MaxDepth = 3; c.DepthFrames = 4;
                return c;
            }
        }
    }

    public struct BondStats
    {
        public long Admitted, Rejected, Asked, Shadowed;
        public long OpsOut;
        public long GrantsOpened, GrantsClosed, GrantsExpired, GrantsDropped;
        public long Fires;
        public long Suppressed;
        public long DerivedDropped;
        public long DerivedRejected;
        public long BadMasks, BadEdges;
    }

    public enum EdgeKind : byte
    {
        None = 0,
        EventEnter = 1,
        EventLeave = 2,
        Input = 3,
        ClipStart = 4,
        ClipEnd = 5,
        AreaEnter = 6,
        AreaLeave = 7,
        ContactEnter = 8,
        ContactLeave = 9,
        TriggerEnter = 10,
        TriggerLeave = 11,
        ValueDrop = 12,
        ValueRise = 13,
        Count = 14,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12)]
    public struct Edge
    {
        public uint Slot;
        public uint Other;
        public ushort Id;
        public EdgeKind Kind;
        public byte Reserved;

        public Edge(EdgeKind kind, ushort id, uint slot, uint other = BondIds.NoSlot)
        {
            Slot = slot; Other = other; Id = id; Kind = kind; Reserved = 0;
        }

    }

    public enum Cmp : byte { Lt = 0, Le = 1, Gt = 2, Ge = 3, Eq = 4, Ne = 5 }

    public enum CondForm : byte
    {
        None = 0,
        ValueConst = 1,
        ValueRatio = 2,
        Level = 3,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 16)]
    public struct Cond
    {
        public CondForm Form;
        public Cmp Op;
        public ushort A;
        public ushort B;
        public ushort Reserved;
        public int Num;
        public int Den;

        public static Cond Value(ushort lane, Cmp op, int value)
        {
            Cond c = default; c.Form = CondForm.ValueConst; c.Op = op; c.A = lane; c.Num = value; c.Den = 1; return c;
        }

        public static Cond Ratio(ushort lane, Cmp op, int num, int den, ushort ofLane)
        {
            Cond c = default; c.Form = CondForm.ValueRatio; c.Op = op; c.A = lane; c.B = ofLane; c.Num = num; c.Den = den; return c;
        }

        public static Cond Level(ushort eventId, bool on)
        {
            Cond c = default; c.Form = CondForm.Level; c.A = eventId; c.Num = on ? 1 : 0; c.Den = 1; return c;
        }
    }

    public enum ClassKind : byte
    {
        Any = 0,
        Unit = 1,
        Template = 2,
        Holds = 3,
    }

    public enum EffectTo : byte { Self = 0, Other = 1 }

    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 16)]
    public struct Effect
    {
        public ushort Verb;
        public EffectTo To;
        public byte Reserved;
        public int Amount;
        public int Frames;
        public uint Arg0;

        public Effect(ushort verb, int amount = 0, int frames = 0, EffectTo to = EffectTo.Self, uint arg0 = 0)
        {
            Verb = verb; To = to; Reserved = 0; Amount = amount; Frames = frames; Arg0 = arg0;
        }
    }

    [Flags]
    public enum ReactorFlags : ushort
    {
        None = 0,
        Once = 1,
        Held = 2,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct ReactorDef
    {
        public EdgeKind Edge;
        public ClassKind Class;
        public byte CondCount;
        public byte EffectCount;
        public ushort EdgeId;
        public ReactorFlags Flags;
        public uint ClassArg;
        public Cond C0, C1, C2, C3;
        public Effect E0, E1, E2, E3;
    }

    public unsafe interface IOpSink
    {
        void Op(ref BondOp op);

        void MaskedOp(ref BondOp op, ulong* words, int chunkCount);
    }

    public interface IStateReader
    {
        int Read(uint slot, ushort lane);
        bool Level(uint slot, ushort eventId);
        int TemplateOf(uint slot);
    }

    public interface IOpVisitor { void Visit(ref BondOp op); }

    public interface ISlotVisitor { void Visit(uint slot); }
}
