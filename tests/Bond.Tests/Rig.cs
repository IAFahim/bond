using System;
using System.Collections.Generic;
using System.Text;
using Bond.Author;

namespace Bond.Tests
{
    /// <summary>A Bond wired to a toy world, with one verb table shared by all tests.</summary>
    sealed unsafe class Rig : IDisposable
    {
        // verbs
        public const ushort VHit = 0, VHeal = 1, VSpeed = 2, VInvisible = 3, VRevokeInvisible = 4, VUndo = 5, VArm = 6,
                            VMoveTo = 7, VAura = 8, VRevokeAll = 9, VQuery = 10, VVulnerable = 11, VRage = 12, VXyz = 13,
                            VNuke = 14, VRevokeAny = 15, VerbCount = 16;

        // issuers: index -> class
        public const ushort Designer = 0, Dev = 1, Player = 2, Script = 3, Player2 = 4;
        const int ClsDesigner = 0, ClsDev = 1, ClsPlayer = 2, ClsScript = 3, ClsReactor = 7;
        const ushort AllClasses = 1 << ClsDesigner | 1 << ClsDev | 1 << ClsPlayer | 1 << ClsScript | 1 << ClsReactor;
        const ushort Staff = 1 << ClsDesigner | 1 << ClsDev | 1 << ClsScript;

        const ushort AnyWho = 1 << (int)Who.Me | 1 << (int)Who.MyTarget | 1 << (int)Who.Aimed | 1 << (int)Who.LastAttacker
                            | 1 << (int)Who.Selection | 1 << (int)Who.Named | 1 << (int)Who.Set;
        const ushort NoWho = 1 << (int)Who.None;

        public MiniSv World;
        public BondLoop Bond;
        public readonly List<Edge> InputEdges = new List<Edge>();   // injected for the frame that is about to step
        public long ObserveErrors;

        readonly VerbRow* verbs;
        readonly byte* issuerClass;
        readonly uint* causedEdges;
        Edge[] edgeBuffer = new Edge[1024];
        Edge[] edgeScratch = new Edge[1024];

        public Rig(int entities, BondConfig config)
        {
            World = new MiniSv(entities);
            verbs = (VerbRow*)Mem.Alloc((long)VerbCount * sizeof(VerbRow));
            issuerClass = (byte*)Mem.Alloc(BondIds.IssuerSlots);
            issuerClass[Designer] = ClsDesigner | 0x80;      // trusted
            issuerClass[Dev] = ClsDev;
            issuerClass[Player] = ClsPlayer;
            issuerClass[Script] = ClsScript | 0x80;          // trusted: the exact door (console, tests, UI)
            issuerClass[Player2] = ClsPlayer;
            for (int i = 5; i < 255; i++) issuerClass[i] = 15;   // a class nothing allows
            issuerClass[BondIds.ReactorIssuer] = ClsReactor;

            Row(VHit, Recipe.Send, RiskClass.Medium, Staff | 1 << ClsReactor, AnyWho, VerbFlags.NeedsTarget | VerbFlags.SourceIsSpeaker,
                channel: MiniSv.ChPhysical, min: 1, max: 500, maxTargets: 1 << 22, maxAge: 120);
            Row(VHeal, Recipe.Send, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget | VerbFlags.ClampAmount,
                channel: MiniSv.ChHealing, min: 1, max: 500, maxTargets: 16);
            Row(VSpeed, Recipe.StatGrant, RiskClass.Medium, Staff | 1 << ClsReactor, AnyWho, VerbFlags.NeedsTarget,
                a: 1, shapeMask: 1 << MiniSv.Added | 1 << MiniSv.Additive | 1 << MiniSv.Multi, defaultShape: MiniSv.Additive, layer: 1,
                min: -5000, max: 5000, maxFrames: 600, maxTargets: 1 << 22);
            Row(VInvisible, Recipe.FlagGrant, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget | VerbFlags.SourceIsSpeaker,
                channel: MiniSv.ChInvisOn, channelOff: MiniSv.ChInvisOff, maxFrames: 300, maxTargets: 1 << 22);
            Row(VRevokeInvisible, Recipe.Revoke, RiskClass.Low, AllClasses, AnyWho & ~(1 << (int)Who.Set), VerbFlags.NeedsTarget,
                revokes: VInvisible, maxTargets: 16);
            Row(VUndo, Recipe.Undo, RiskClass.Low, AllClasses & ~(1 << ClsReactor), NoWho, VerbFlags.None);
            Row(VArm, Recipe.ArmReactor, RiskClass.Medium, Staff | 1 << ClsReactor, NoWho | 1 << (int)Who.Me, VerbFlags.None, maxFrames: 3600);
            Row(VMoveTo, Recipe.HostOp, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget | VerbFlags.WithPlace,
                hostKind: MiniSv.HostMoveTo, min: int.MinValue, max: int.MaxValue, maxTargets: 16);
            Row(VAura, Recipe.HostGrant, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget,
                hostKind: MiniSv.HostAuraOn, hostUndo: MiniSv.HostAuraOff, min: 1, max: 100, maxFrames: 300, maxTargets: 16);
            Row(VRevokeAll, Recipe.RevokeAll, RiskClass.Medium, Staff, NoWho, VerbFlags.None);
            Row(VQuery, Recipe.Query, RiskClass.Read, AllClasses, AnyWho | NoWho, VerbFlags.None, maxTargets: 16);
            Row(VVulnerable, Recipe.FlagGrant, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget,
                channel: MiniSv.ChVulnOn, channelOff: MiniSv.ChVulnOff, maxFrames: 300, maxTargets: 16);
            Row(VRage, Recipe.FlagGrant, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget,
                channel: MiniSv.ChRageOn, channelOff: MiniSv.ChRageOff, maxFrames: 300, maxTargets: 16);
            Row(VXyz, Recipe.FlagGrant, RiskClass.Low, AllClasses, AnyWho, VerbFlags.NeedsTarget,
                channel: MiniSv.ChXyzOn, channelOff: MiniSv.ChXyzOff, maxFrames: 300, maxTargets: 16);
            Row(VNuke, Recipe.Send, RiskClass.High, Staff, AnyWho, VerbFlags.NeedsTarget,
                channel: MiniSv.ChPhysical, min: 1, max: 100000, maxTargets: 1 << 22);
            Row(VRevokeAny, Recipe.Revoke, RiskClass.Low, AllClasses, AnyWho & ~(1 << (int)Who.Set), VerbFlags.NeedsTarget | VerbFlags.OwnOnly,
                revokes: BondIds.AnyVerb, maxTargets: 16);

            BondTables tables = default;
            tables.Verbs = verbs;
            tables.VerbCount = VerbCount;
            tables.IssuerClass = issuerClass;
            tables.AcceptAt[0] = 0; tables.AcceptAt[1] = 3000; tables.AcceptAt[2] = 6000; tables.AcceptAt[3] = 9000;
            tables.AskAt[0] = 0; tables.AskAt[1] = 1000; tables.AskAt[2] = 3000; tables.AskAt[3] = 5000;
            // The list of edges that verbs can raise is always there. It changes nothing until FillCauses says
            // what each verb causes: before that every verb counts as "may cause any edge".
            uint[] keys = Loops.CausedEdges(ToyCauses);
            causedEdges = (uint*)Mem.Alloc((long)keys.Length * 4);
            for (int i = 0; i < keys.Length; i++) causedEdges[i] = keys[i];
            tables.CausedEdges = causedEdges;
            tables.CausedEdgeCount = keys.Length;
            Tables = tables;
            Bond = BondLoop.Create(config, tables);
        }

        void Row(ushort verb, Recipe recipe, RiskClass risk, int classes, int who, VerbFlags flags,
                 byte channel = 0, byte channelOff = 0, ushort a = 0, byte shapeMask = 0, byte defaultShape = 0, byte layer = 0,
                 OpKind hostKind = OpKind.None, OpKind hostUndo = OpKind.None, ushort revokes = 0,
                 int min = 0, int max = 0, int defaultAmount = 0, int maxFrames = 0, int defaultFrames = 0,
                 int maxTargets = 1, int maxAge = 0)
        {
            VerbRow* r = verbs + verb;
            r->Recipe = recipe; r->Risk = risk; r->IssuerClasses = (ushort)classes; r->WhoMask = (ushort)who; r->Flags = flags;
            r->RecordKind = MiniSv.KindOrder; r->Channel = channel; r->ChannelOff = channelOff;
            r->ShapeMask = shapeMask; r->DefaultShape = defaultShape; r->Layer = layer;
            r->HostKind = hostKind; r->HostUndoKind = hostUndo; r->A = a; r->RevokesVerb = revokes;
            r->Min = min; r->Max = max; r->DefaultAmount = defaultAmount;
            r->MaxFrames = maxFrames; r->DefaultFrames = defaultFrames; r->MaxTargets = maxTargets; r->MaxAgeFrames = maxAge;
        }

        public VerbRow* Verb(ushort verb) { return verbs + verb; }

        public BondTables Tables;

        /// <summary>
        /// Which edges each verb can raise in the toy world. This is what the generator derives from a real
        /// pack. RuleTests checks it against the world itself: every edge the world ever reports must be
        /// explained by a row here.
        /// </summary>
        public static readonly Cause[] ToyCauses =
        {
            new Cause(VHit, EdgeKind.EventEnter, MiniSv.EvLowHealth),
            new Cause(VNuke, EdgeKind.EventEnter, MiniSv.EvLowHealth),
            new Cause(VHeal, EdgeKind.EventLeave, MiniSv.EvLowHealth),
            new Cause(VInvisible, EdgeKind.EventEnter, MiniSv.EvInvisible),
            new Cause(VInvisible, EdgeKind.EventLeave, MiniSv.EvInvisible, atClose: true),
            new Cause(VVulnerable, EdgeKind.EventEnter, MiniSv.EvVulnerable),
            new Cause(VVulnerable, EdgeKind.EventLeave, MiniSv.EvVulnerable, atClose: true),
            new Cause(VRage, EdgeKind.EventEnter, MiniSv.EvRaging),
            new Cause(VRage, EdgeKind.EventLeave, MiniSv.EvRaging, atClose: true),
        };

        /// <summary>Switches this rig from "every verb may cause anything" to the exact cause list.</summary>
        public void FillCauses() { Loops.Fill(verbs, VerbCount, ToyCauses); }

        public int ClassOf(ushort issuer) { return issuer < BondIds.IssuerSlots ? issuerClass[issuer] & 15 : 15; }

        public void Dispose()
        {
            Bond.Dispose();
            Mem.Free(verbs);
            Mem.Free(issuerClass);
            Mem.Free(causedEdges);
        }

        // ------------------------------------------------------------------ commands

        public static BondCommand Cmd(ushort verb, Who who, int amount = 0, int frames = 0, uint arg0 = uint.MaxValue, ulong name = 0)
        {
            BondCommand c = default;
            c.Verb = verb;
            c.Who = who;
            if (amount != 0) { c.Amount = amount; c.Presence |= Has.Amount; }
            if (frames != 0) { c.Frames = frames; c.Presence |= Has.Frames; }
            if (arg0 != uint.MaxValue) { c.Arg0 = arg0; c.Presence |= Has.Arg0; }
            c.NameHash = name;
            return c;
        }

        public BondContext Ctx(uint speaker = BondIds.NoSlot, uint target = BondIds.NoSlot)
        {
            BondContext c = BondContext.Empty(World.Frame);
            c.Speaker = speaker;
            c.Target = target;
            return c;
        }

        /// <summary>Admit on the frame the world is about to run.</summary>
        public AdmitResult Say(ushort issuer, BondCommand cmd, BondContext ctx, int confidenceBp = 10000)
        {
            return Bond.Admit(ref cmd, ref ctx, issuer, confidenceBp, World.Frame);
        }

        public AdmitResult SayTo(ushort issuer, ushort verb, uint target, int amount = 0, int frames = 0, uint arg0 = uint.MaxValue)
        {
            return Say(issuer, Cmd(verb, Who.MyTarget, amount, frames, arg0), Ctx(target: target));
        }

        // ------------------------------------------------------------------ one frame

        /// <summary>Apply, step, observe. Returns the op count the sink saw.</summary>
        public long Frame()
        {
            SvSink sink = new SvSink(World);
            FrameResult applied = Bond.Apply(World.Frame, ref sink);
            if (applied != FrameResult.Ok) throw new InvalidOperationException("Apply: " + applied);
            uint ran = World.Frame;
            World.Step();

            int n = World.EdgeCount + InputEdges.Count;
            if (n > edgeBuffer.Length) { edgeBuffer = new Edge[n * 2]; edgeScratch = new Edge[n * 2]; }
            Array.Copy(World.Edges, edgeBuffer, World.EdgeCount);
            for (int i = 0; i < InputEdges.Count; i++) edgeBuffer[World.EdgeCount + i] = InputEdges[i];
            InputEdges.Clear();
            fixed (Edge* e = edgeBuffer)
            fixed (Edge* scratch = edgeScratch)
            {
                Edges.Sort(e, n, scratch);
                SvReader reader = new SvReader(World);
                if (Bond.Observe(ran, e, n, ref reader) != FrameResult.Ok) ObserveErrors++;
            }
            return sink.Ops;
        }

        public void Frames(int count) { for (int i = 0; i < count; i++) Frame(); }

        public bool Rewind(uint frame)
        {
            if (!Bond.Rewind(frame)) return false;
            if (!World.Rewind(frame)) throw new InvalidOperationException("world cannot rewind to " + frame);
            return true;
        }

        public int Health(uint slot) { return World.Read(slot, MiniSv.Health); }
        public int Speed(uint slot) { return World.Read(slot, MiniSv.MoveSpeed); }
        public int Lane(uint slot, ushort lane) { return World.Read(slot, lane); }

        /// <summary>World digest folded with the Bond's own state hash.</summary>
        public ulong Digest() { return Hash64.Mix(World.Digest() ^ Bond.StateHash()); }
    }

    /// <summary>A small deterministic random source (splitmix64).</summary>
    struct Rng
    {
        ulong state;
        public Rng(ulong seed) { state = seed * 0x9E3779B97F4A7C15UL + 1; }
        public ulong Next() { state += 0x9E3779B97F4A7C15UL; return Hash64.Mix(state); }
        public int Below(int n) { return n <= 0 ? 0 : (int)(Next() % (ulong)n); }
        public int Range(int lo, int hi) { return lo + Below(hi - lo + 1); }
        public bool Chance(int percent) { return Below(100) < percent; }
    }

    /// <summary>The names of the toy world, for the rule text. Some are awkward on purpose.</summary>
    struct ToyNames : IRuleNames
    {
        static readonly string[] Events = { "LowHealth", "Invisible", "Vulnerable", "Raging" };
        static readonly string[] Inputs = { "Hit", "Jump", "Slide Start", "AND", "3rd-button", "of", "Épée", "Jump.Double" };
        static readonly string[] Clips = { "Dash", "Shield Up", "HELD" };
        static readonly string[] Areas = { "Arena", "in" };
        static readonly string[] Lanes = { "Health", "Invisible", "Vulnerable", "FireSword", "CanXyz", "PosX", "PosY", "Aura" };
        static readonly string[] Stats = { "MaxHealth", "MoveSpeed" };
        static readonly string[] Verbs = { "Hit", "Heal", "Speed", "Invisible", "RevokeInvisible", "Undo", "Arm", "MoveTo", "Aura", "RevokeAll",
                                           "Query", "Vulnerable", "Rage", "Xyz", "Nuke", "RevokeAny" };
        static readonly string[] Templates = { "Grunt", "Archer", "Boss Monster" };

        static string Text(NameKind kind, uint id)
        {
            string[] list;
            switch (kind)
            {
                case NameKind.Event: list = Events; break;
                case NameKind.Input: list = Inputs; break;
                case NameKind.Clip: list = Clips; break;
                case NameKind.Area: list = Areas; break;
                case NameKind.Verb: list = Verbs; break;
                case NameKind.Template: list = Templates; break;
                default:
                    if (id >= MiniSv.StatLaneBase) { list = Stats; id -= MiniSv.StatLaneBase; }
                    else list = Lanes;
                    break;
            }
            return id < (uint)list.Length ? list[id] : null;
        }

        public static uint CountOf(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.Event: return (uint)Events.Length;
                case NameKind.Input: return (uint)Inputs.Length;
                case NameKind.Clip: return (uint)Clips.Length;
                case NameKind.Area: return (uint)Areas.Length;
                case NameKind.Verb: return (uint)Verbs.Length;
                case NameKind.Template: return (uint)Templates.Length;
                default: return (uint)Lanes.Length;
            }
        }

        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            string text = Text(kind, id);
            if (text == null) return -1;
            int n = 0;
            foreach (char ch in text)          // the test names are Latin-1; write them as UTF-8 without allocating
            {
                if (ch < 0x80) { if (n + 1 > destination.Length) return -1; destination[n++] = (byte)ch; }
                else { if (n + 2 > destination.Length) return -1; destination[n++] = (byte)(0xC0 | (ch >> 6)); destination[n++] = (byte)(0x80 | (ch & 0x3F)); }
            }
            return n;
        }

        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
        {
            Span<byte> candidate = stackalloc byte[64];
            uint count = kind == NameKind.Lane ? MiniSv.StatLaneBase + (uint)Stats.Length : CountOf(kind);
            for (id = 0; id < count; id++)
            {
                int n = NameOf(kind, id, candidate);
                if (n == name.Length && name.SequenceEqual(candidate.Slice(0, n))) return true;
            }
            id = 0;
            return false;
        }
    }
}
