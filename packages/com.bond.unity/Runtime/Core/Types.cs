using System;
using System.Runtime.InteropServices;

namespace Bond
{
    // =====================================================================================
    //  Ops: what the Bond asks the host (sv, tl, Gi glue) to do.
    // =====================================================================================

    public enum OpKind : byte
    {
        None = 0,

        // Forwarded to the host sink.
        Send = 1,              // a record:  Target, Source, A = kind << 8 | channel, Amount, B = hits
        StatAdd = 2,           // a stat op: Target, A = stat, Amount, B = shape | layer << 8, Grant = source id
        StatRemoveSource = 3,  // a stat op: Target, Grant = source id

        // Bond-internal. They never reach the sink.
        GrantOpen = 16,        // A = GrantKind, Target, Source, Amount = expire frame (0: none), B = kind data, Grant
        GrantClose = 17,       // Grant

        // 64..255 are host-defined and forwarded as they are (spawn, kill, clip start, space request ...).
        HostFirst = 64,
    }

    [Flags]
    public enum OpFlags : byte
    {
        None = 0,
        Masked = 1,   // Target is ignored; Mask names the set of targets
        Derived = 2,  // made by a reactor, not by a command
        Undo = 4,     // emitted because a grant closed
    }

    public enum GrantKind : byte
    {
        None = 0,
        Stat = 1,     // closes with StatRemoveSource(Target, Grant)
        Flag = 2,     // closes with a record on the verb's off channel; Amount holds the count
        Host = 3,     // closes with the verb's host undo op
        Reactor = 4,  // closes by disarming; Amount holds the reactor definition id
    }

    public static class BondIds
    {
        public const uint NoSlot = 0xFFFFFFFF;
        public const ushort NoMask = 0xFFFF;
        public const uint NoGrant = 0;
        public const ushort AnyVerb = 0xFFFF;

        /// <summary>The issuer index used for everything reactors do. Real issuers are 0..254.</summary>
        public const ushort ReactorIssuer = 255;
        public const int IssuerSlots = 256;

        public const int MaxOpsPerCommand = 64;
        public const int MaxTargets = 16;
    }

    /// <summary>
    /// One op. 40 bytes, blittable, little-endian. This is also the wire and file format.
    /// Order inside a frame is the key (Issuer, Seq, Sub). It never depends on arrival order.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 40)]
    public struct BondOp
    {
        public uint Frame;      // the frame it applies at
        public uint Seq;        // the issuer's command counter
        public ushort Issuer;   // who made the command
        public byte Sub;        // index of this op inside its command (set by the journal)
        public OpKind Kind;
        public ushort A;
        public OpFlags Flags;
        public byte Depth;      // reaction depth: 0 for commands
        public uint Target;
        public uint Source;
        public int Amount;
        public int B;
        public uint Grant;
        public ushort Verb;     // the verb table row that made it
        public ushort Mask;     // mask id when Flags has Masked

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

    // =====================================================================================
    //  Commands: what comes in (from Needle through glue, or from a console, a script, a test).
    // =====================================================================================

    /// <summary>Who a command is about. The glue fills a context; the Bond turns the symbol into slots.</summary>
    public enum Who : byte
    {
        None = 0,
        Me = 1,
        MyTarget = 2,
        Aimed = 3,
        LastAttacker = 4,
        Selection = 5,   // up to 16 slots in the context
        Named = 6,       // NameHash, looked up in the name table
        Set = 7,         // a mask in the mask store (context.SetMask): any number of units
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

    /// <summary>The canonical command. 32 bytes, blittable. Glue converts Needle's typed command into this.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 8, Size = 32)]
    public struct BondCommand
    {
        public ushort Verb;      // row in the verb table
        public Who Who;
        public byte Reserved;
        public Has Presence;     // which optional fields were really said
        public int Amount;       // integer units of the verb: basis points, raw units
        public int Frames;       // duration in frames (tl converts seconds)
        public ulong NameHash;   // Hash64.Name of the spoken name, for Who.Named
        public uint Arg0;        // stat verbs: shape. arm_reactor: definition id. revoke_all: issuer.
        public uint Arg1;        // host verbs: copied into B
    }

    /// <summary>What "he", "this" and "there" meant when the sentence was submitted. Filled by the game.</summary>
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
        public int PlaceX, PlaceY, PlaceZ;   // opaque to the Bond; copied into host ops that ask for a place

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
        Off = 0,      // every command is rejected
        Shadow = 1,   // everything is checked and lowered, nothing is applied
        Suggest = 2,  // everything waits for "confirm"
        Auto = 3,     // applied by risk class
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
        More,          // accepted, but the verb has more to do (revoke_all in chunks)
    }

    public struct AdmitResult
    {
        public Verdict Verdict;
        public Reason Reason;
        public ushort Verb;
        public bool Late;        // accepted for a frame that already ran: the host must rewind to Frame
        public uint Frame;       // the frame the ops were stamped with
        public uint Seq;
        public uint FirstGrant;
        public int Grants;
        public int Ops;
        public int Targets;
        public uint Target0;     // first resolved target (useful for questions)
    }

    // =====================================================================================
    //  Tables: generated from the pack and the manifest. The Bond only reads them.
    // =====================================================================================

    public enum Recipe : byte
    {
        None = 0,
        Query = 1,        // no ops; the glue reads state and answers
        Send = 2,         // one record per target (instant, not reversible)
        StatGrant = 3,    // a stat op whose source is the grant id
        FlagGrant = 4,    // +1 on the on channel now, the count back on the off channel at close
        HostOp = 5,       // one host-defined op per target (instant)
        HostGrant = 6,    // a host-defined op now, the host undo op at close
        Revoke = 7,       // close grants on the targets
        Undo = 8,         // close the grants of this issuer's last command
        RevokeAll = 9,    // close every grant of one issuer
        ArmReactor = 10,  // switch a reactor definition on (Arg0 = definition id)
        Count = 11,
    }

    [Flags]
    public enum VerbFlags : ushort
    {
        None = 0,
        ClampAmount = 1,       // out-of-range amounts are clamped instead of rejected
        NeedsTarget = 2,       // at least one target must resolve
        SourceIsSpeaker = 4,   // records carry the speaker as their source
        WithPlace = 8,         // host ops get the context place in Amount, B, Source
        OwnOnly = 16,          // Revoke closes only grants of the same issuer
        AmountAsHostId = 64,
        CausesKnown = 32,      // VerbRow.Causes is complete. Without it the verb counts as "may cause any edge".
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VerbRow
    {
        public Recipe Recipe;
        public RiskClass Risk;
        public ushort IssuerClasses;  // bit c set: issuer class c may say it
        public ushort WhoMask;        // bit (int)Who set: that symbol is allowed
        public VerbFlags Flags;
        public byte RecordKind;       // the sv kind of records this verb sends
        public byte Channel;          // Send and FlagGrant: the channel
        public byte ChannelOff;       // FlagGrant: the channel used at close
        public byte ShapeMask;        // StatGrant: bit s set: shape s is allowed
        public byte DefaultShape;
        public byte Layer;
        public OpKind HostKind;       // HostOp and HostGrant
        public OpKind HostUndoKind;   // HostGrant: sent at close (None: nothing)
        public ushort A;              // StatGrant: stat id. Host verbs: copied into A.
        public ushort RevokesVerb;    // Revoke: the verb whose grants it closes (AnyVerb: all)
        public int Min, Max;          // amount limits, inclusive
        public int DefaultAmount;
        public int MaxFrames;         // 0: this verb takes no duration
        public int DefaultFrames;     // 0: until revoked
        public int MaxTargets;
        public int MaxAgeFrames;      // 0: a command never goes stale

        /// <summary>
        /// Which edges an op of this verb can raise on its target, at once: the OR of
        /// RuleForm.EdgeBit(ref tables, kind, id) over them. For a Revoke verb this includes what closing the revoked
        /// grants raises. Read only with VerbFlags.CausesKnown. A verb with CausesKnown and no causes never
        /// continues a reaction chain. Bond.Author's Loops.Fill computes both fields from the cause list.
        /// </summary>
        public ulong Causes;

        /// <summary>Which edges are raised when a grant of this verb ends ("invisibility ends").</summary>
        public ulong CausesAtClose;
    }

    /// <summary>Pointers to generated, read-only data. The Bond does not own or free them.</summary>
    public unsafe struct BondTables
    {
        public VerbRow* Verbs;
        public int VerbCount;

        /// <summary>256 bytes. Low 4 bits: issuer class. Bit 7: trusted: skips the confidence gate, the rate limit, Suggest mode and the High-risk confirm, and may revoke another issuer's grants.</summary>
        public byte* IssuerClass;

        /// <summary>Per risk class, in basis points of confidence: accept at or above, ask at or above.</summary>
        public fixed ushort AcceptAt[4];
        public fixed ushort AskAt[4];

        public ulong PackHash;
        public ulong BondHash;

        /// <summary>
        /// The edges some verb can raise, as sorted keys (Reactors.KeyOf). Optional; Bond.Author's
        /// Loops.CausedEdges builds it from the cause list. With it, each of the first 64 such edges has a
        /// class of its own (more share classes, which is safe), and an edge that is not listed, such as a
        /// key press, is known to be raised by no verb. Without it (null), edges are put into 64 classes by
        /// a hash: still safe, but unrelated edges can look related.
        /// </summary>
        public uint* CausedEdges;
        public int CausedEdgeCount;
    }

    public struct BondConfig
    {
        public int Window;              // frames the journals keep (power of two)
        public int KeepBack;            // frames behind the current one that stay rewindable
        public int JournalOps;          // capacity of the input journal, in ops
        public int DerivedOps;          // capacity of the derived journal, in ops
        public int MaxOpsPerFrame;      // budget of command ops per frame (a masked op counts its targets)
        public int MaxDerivedPerFrame;  // budget of reactor ops per frame
        public int Grants;              // ledger capacity (live grants plus closed ones still rewindable)
        public int ReactorDefs;
        public int ReactorArms;
        public int Masks;               // mask store capacity; 0: no masks
        public int ChunkCount;          // sv chunks (entities / 64)
        public int Names;
        public int InputDelay;          // frames between admit and apply
        public int MaxDefer;            // extra frames a command may move when a frame is full
        public int PendingConfirms;
        public int ConfirmFrames;       // how long a pending confirm lives
        public int RateBurst;           // commands an issuer may send at once; 0: no rate limit
        public int RatePer1024Frames;   // commands earned back per 1024 frames
        public int GrantReserve;        // ledger entries kept free for reactors
        public byte MaxDepth;           // reaction chain cap
        public byte DepthFrames;        // how many frames back a reactor op marks its target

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
        public long OpsOut;             // ops handed to the sink
        public long GrantsOpened, GrantsClosed, GrantsExpired, GrantsDropped;
        public long Fires;              // reactor fires
        public long Suppressed;         // reactor fires cut by the depth cap
        public long DerivedDropped;     // reactor effects dropped by the per-frame budget
        public long DerivedRejected;    // reactor effects that failed the verb's own limits
        public long BadMasks, BadEdges;
    }

    // =====================================================================================
    //  Edges and reactors.
    // =====================================================================================

    public enum EdgeKind : byte
    {
        None = 0,
        EventEnter = 1,   // an sv event entered on Slot (Id = event)
        EventLeave = 2,
        Input = 3,        // an input symbol on Slot (Id = symbol)
        ClipStart = 4,    // tl
        ClipEnd = 5,
        AreaEnter = 6,    // Gi
        AreaLeave = 7,
        Count = 8,
    }

    /// <summary>A moment. The host hands the Bond this frame's edges in the order (Slot, Kind, Id, Other).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12)]
    public struct Edge
    {
        public uint Slot;
        public uint Other;     // a second unit, or NoSlot
        public ushort Id;
        public EdgeKind Kind;
        public byte Reserved;

        public Edge(EdgeKind kind, ushort id, uint slot, uint other = BondIds.NoSlot)
        {
            Slot = slot; Other = other; Id = id; Kind = kind; Reserved = 0;
        }

        /// <summary>The canonical order. Other is not part of it (ties keep host order, which must be stable).</summary>
        public ulong SortKey { get { return ((ulong)Slot << 24) | ((ulong)Kind << 16) | Id; } }
    }

    public enum Cmp : byte { Lt = 0, Le = 1, Gt = 2, Ge = 3, Eq = 4, Ne = 5 }

    public enum CondForm : byte
    {
        None = 0,
        ValueConst = 1,   // read(A) op Num
        ValueRatio = 2,   // read(A) * Den  op  Num * read(B)      (Den > 0)
        Level = 3,        // level(A) == (Num != 0)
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

        /// <summary>"lane op (num / den) of ofLane", for example Health below 20 / 100 of MaxHealth.</summary>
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
        Unit = 1,       // Slot == ClassArg
        Template = 2,   // TemplateOf(Slot) == ClassArg
        Holds = 3,      // read(Slot, lane ClassArg) > 0   (a card or flag kept as a counter)
    }

    public enum EffectTo : byte { Self = 0, Other = 1 }

    /// <summary>What a reactor does: it runs a verb. So every limit of the verb table applies to reactors too.</summary>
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
        Once = 1,   // the reactor closes itself after its first fire
        Held = 2,   // its grants have no duration of their own: the other reactor of a "while" rule takes them back
    }

    /// <summary>One when / if / then, as data. One edge, a class, up to 4 conditions, up to 4 effects. No loops.</summary>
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

    // =====================================================================================
    //  The seams to the host. Struct-constrained generics: no virtual calls, Burst-friendly.
    // =====================================================================================

    /// <summary>Receives the ops of a frame, in canonical order. The glue turns them into sv, tl and Gi calls.</summary>
    public unsafe interface IOpSink
    {
        void Op(ref BondOp op);

        /// <summary>One op for every set bit, in ascending slot order. Bit i of word c is slot c * 64 + i.</summary>
        void MaskedOp(ref BondOp op, ulong* words, int chunkCount);
    }

    /// <summary>Reads simulation state after Step. The glue maps these to sv's Read and Level.</summary>
    public interface IStateReader
    {
        int Read(uint slot, ushort lane);
        bool Level(uint slot, ushort eventId);
        int TemplateOf(uint slot);
    }

    public interface IOpVisitor { void Visit(ref BondOp op); }

    public interface ISlotVisitor { void Visit(uint slot); }
}
