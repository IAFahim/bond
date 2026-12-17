using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    public enum FrameResult : byte
    {
        Ok = 0,
        WrongFrame = 1,      // Apply and Observe must be called for consecutive frames (or after Rewind)
        EdgesNotSorted = 2,  // Observe needs the edges in canonical order; nothing was scheduled
    }

    /// <summary>
    /// The Bond. One frame is:
    ///
    ///     Admit ...            any number of commands (from Needle, a console, a script, the network)
    ///     Apply(f, sink)       hands the host every op of frame f, in canonical order
    ///     (the host steps sv)
    ///     Observe(f, edges)    reactors look at the edges of frame f and schedule ops for frame f + 1
    ///
    /// What is input and what is derived
    ///   Input   : commands. They live in the input journal and survive a rewind.
    ///   Derived : reactor ops and expiries. They are recomputed, so a rewind throws away the ones after
    ///             the rewound frame and the replay makes them again.
    ///   State   : the ledger (grants, armed reactors). Rewound exactly by frame stamps.
    ///
    /// Order inside Apply(f): expiries by grant id, then commands by (issuer, seq, sub), then reactor ops
    /// by (seq, sub). None of it depends on arrival order, thread timing or which machine runs it.
    ///
    /// The struct is a handle (one pointer). Copying it is safe.
    /// </summary>
    public readonly unsafe struct BondLoop
    {
        // ---------------------------------------------------------------------------------
        //  State
        // ---------------------------------------------------------------------------------

        [StructLayout(LayoutKind.Sequential)]
        struct PendingSlot
        {
            public int Used;
            public ushort Issuer, Verb;
            public uint Expires, Seq, FirstGrant, Target0;
            public int Count, Grants, Targets, More;
        }

        /// <summary>The marks on one slot in one frame: for each of the 64 edge classes, the deepest op that can raise it.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct TaintEntry
        {
            public uint SlotPlus1;
            public byte Any;               // the deepest op whose verb says nothing about its causes
            public fixed byte Level[32];   // one nibble per edge class

            public void Mark(ulong causes, int depth)
            {
                if (depth > 15) depth = 15;
                if (causes == ulong.MaxValue) { if (depth > Any) Any = (byte)depth; return; }
                while (causes != 0)
                {
                    int cls = Bits.Tzcnt(causes);
                    causes &= causes - 1;
                    int shift = (cls & 1) * 4;
                    int old = (Level[cls >> 1] >> shift) & 15;
                    if (depth > old) Level[cls >> 1] = (byte)((Level[cls >> 1] & ~(15 << shift)) | (depth << shift));
                }
            }

            /// <summary>cls -1: an edge no verb raises. Only the ops that say nothing about their causes count for it.</summary>
            public int DepthFor(int cls)
            {
                if (cls < 0) return Any;
                int d = (Level[cls >> 1] >> ((cls & 1) * 4)) & 15;
                return d > Any ? d : Any;
            }
        }

        struct FrameReleases
        {
            public int DerivedOps, Grants;
        }

        struct State
        {
            public BondConfig Config;
            public BondTables Tables;
            public Journal Input, Derived;
            public Ledger Ledger;
            public Reactors Reactors;
            public MaskStore Masks;
            public NameTable Names;
            public BondStats Stats;
            public Mode Mode;
            public byte Started;
            public uint First;               // the first frame ever applied
            public uint Next;                // the frame Apply expects
            public uint DerivedSeq;
            public int PendingCount;
            public uint* IssuerSeq;          // [256] next command seq per issuer
            public uint* GrantCounter;       // [256] last grant counter per issuer
            public long* RateTokens;         // [256] in 1/1024 of a command
            public uint* RateFrame;          // [256]
            public uint* ReactorCounterAt;   // [Window] the reactor grant counter at the start of each frame
            public PendingSlot* Pending;     // [PendingConfirms]
            public BondOp* PendingOps;       // [PendingConfirms * MaxOpsPerCommand]
            public int* PendingWeights;
            public int* PendingRel;
            public TaintEntry* Taint;        // [TaintFrames * TaintCap] a cache over the derived journal
            public uint* TaintTag;           // [TaintFrames] frame + 1; 0: not built
            public TaintEntry* TaintWide;    // [TaintFrames] marks that count for every slot of the frame
            public int TaintFrames, TaintCap;
            public int* Scratch;
            public FrameReleases* Releases;
            public uint* PurgedGrantIds;
            public uint FurthestApplied;
            public int PurgedGrantHead, RetainedGrants, RetainedDerivedOps;
        }

        readonly State* s;

        BondLoop(State* state) { s = state; }

        public static BondLoop Create(BondConfig config, BondTables tables)
        {
            if (!Bits.IsPow2(config.Window) || config.Window < 8)
                throw new ArgumentException("Window must be a power of two, 8 or more");
            if (config.KeepBack < 1 || config.InputDelay < 0 || config.MaxDefer < 0
                || (long)config.KeepBack + config.InputDelay + config.MaxDefer + 2 > config.Window)
                throw new ArgumentException("KeepBack + InputDelay + MaxDefer + 2 must fit in Window");
            if (tables.Verbs == null || tables.VerbCount < 1 || tables.VerbCount > 65535 || tables.IssuerClass == null)
                throw new ArgumentException("tables are missing");
            if (config.MaxDepth > 15) config.MaxDepth = 15;      // a depth mark is four bits
            if (config.MaxDepth < 1 || config.DepthFrames < 1 || config.PendingConfirms < 1 || config.Grants < 1)
                throw new ArgumentException("MaxDepth, DepthFrames, PendingConfirms and Grants must be 1 or more");

            int derivedKeepBack = (int)Math.Min((long)config.KeepBack + config.DepthFrames - 1, config.Window - 2);
            Journal.ValidateConfig(config.JournalOps, config.Window, config.KeepBack, config.MaxOpsPerFrame);
            Journal.ValidateConfig(config.DerivedOps, config.Window, derivedKeepBack, config.MaxDerivedPerFrame);

            State* p = (State*)Mem.Alloc(sizeof(State));
            var loop = new BondLoop(p);
            try
            {
                Initialize(p, config, tables, derivedKeepBack);
                return loop;
            }
            catch
            {
                loop.Dispose();
                throw;
            }
        }

        static void Initialize(State* p, BondConfig config, BondTables tables, int derivedKeepBack)
        {
            p->Config = config;
            p->Tables = tables;
            p->Mode = Mode.Auto;
            p->Input = Journal.Create(config.JournalOps, config.Window, config.KeepBack, config.MaxOpsPerFrame);
            p->Derived = Journal.Create(config.DerivedOps, config.Window, derivedKeepBack, config.MaxDerivedPerFrame);
            p->Ledger = Ledger.Create(config.Grants, 1024);
            p->Reactors = Reactors.Create(config.ReactorDefs, config.ReactorArms);
            p->Masks = MaskStore.Create(config.Masks, config.ChunkCount);
            p->Names = NameTable.Create(config.Names);
            p->IssuerSeq = (uint*)Mem.Alloc(BondIds.IssuerSlots * 4);
            p->GrantCounter = (uint*)Mem.Alloc(BondIds.IssuerSlots * 4);
            p->RateTokens = (long*)Mem.Alloc(BondIds.IssuerSlots * 8);
            p->RateFrame = (uint*)Mem.Alloc(BondIds.IssuerSlots * 4);
            for (int i = 0; i < BondIds.IssuerSlots; i++) p->RateTokens[i] = (long)config.RateBurst * 1024;
            p->ReactorCounterAt = (uint*)Mem.Alloc((long)config.Window * 4);
            p->Pending = (PendingSlot*)Mem.Alloc((long)config.PendingConfirms * sizeof(PendingSlot));
            long pendingOps = (long)config.PendingConfirms * BondIds.MaxOpsPerCommand;
            p->PendingOps = (BondOp*)Mem.Alloc(pendingOps * sizeof(BondOp));
            p->PendingWeights = (int*)Mem.Alloc(pendingOps * 4);
            p->PendingRel = (int*)Mem.Alloc(pendingOps * 4);
            p->TaintFrames = Bits.CeilPow2(config.DepthFrames + 2);
            p->TaintCap = Bits.CeilPow2(Math.Max(16, config.MaxDerivedPerFrame * 2));
            p->Taint = (TaintEntry*)Mem.Alloc((long)p->TaintFrames * p->TaintCap * sizeof(TaintEntry));
            p->TaintTag = (uint*)Mem.Alloc((long)p->TaintFrames * 4);
            p->TaintWide = (TaintEntry*)Mem.Alloc((long)p->TaintFrames * sizeof(TaintEntry));
            p->Scratch = (int*)Mem.Alloc((long)config.Grants * 2 * sizeof(int));
            p->Releases = (FrameReleases*)Mem.Alloc((long)config.Window * sizeof(FrameReleases));
            p->PurgedGrantIds = (uint*)Mem.Alloc((long)config.Grants * sizeof(uint));
        }

        public void Dispose()
        {
            if (s == null) return;
            s->Input.Dispose(); s->Derived.Dispose(); s->Ledger.Dispose(); s->Reactors.Dispose();
            s->Masks.Dispose(); s->Names.Dispose();
            Mem.Free(s->IssuerSeq); Mem.Free(s->GrantCounter); Mem.Free(s->RateTokens); Mem.Free(s->RateFrame);
            Mem.Free(s->ReactorCounterAt); Mem.Free(s->Pending); Mem.Free(s->PendingOps);
            Mem.Free(s->PendingWeights); Mem.Free(s->PendingRel);
            Mem.Free(s->Taint); Mem.Free(s->TaintTag); Mem.Free(s->TaintWide); Mem.Free(s->Scratch);
            Mem.Free(s->Releases); Mem.Free(s->PurgedGrantIds);
            Mem.Free(s);
        }

        public bool IsCreated { get { return s != null; } }
        public Mode Mode { get { return s->Mode; } set { s->Mode = value; } }
        public NameTable Names { get { return s->Names; } }
        public MaskStore Masks { get { return s->Masks; } }
        public Ledger Ledger { get { return s->Ledger; } }
        public Journal Input { get { return s->Input; } }
        public Journal Derived { get { return s->Derived; } }
        public Reactors Reactors { get { return s->Reactors; } }
        public BondStats Stats { get { return s->Stats; } }
        public BondConfig Config { get { return s->Config; } }

        /// <summary>The frame the next Apply must be called with (after the first Apply).</summary>
        public uint NextFrame { get { return s->Next; } }

        // ---------------------------------------------------------------------------------
        //  Small visitors
        // ---------------------------------------------------------------------------------

        struct ReleaseOpMasks : IOpVisitor
        {
            public MaskStore Masks;
            public void Visit(ref BondOp op) { if (op.IsMasked) Masks.Release(op.Mask); }
        }

        struct LogThenRelease<TLog> : IOpVisitor where TLog : struct, IOpVisitor
        {
            public MaskStore Masks;
            public TLog Log;
            public void Visit(ref BondOp op)
            {
                Log.Visit(ref op);
                if (op.IsMasked) Masks.Release(op.Mask);
            }
        }

        struct ReleaseGrantMasks : IGrantVisitor
        {
            public MaskStore Masks;
            public void Freed(ref Grant grant) { if (grant.Mask != BondIds.NoMask) Masks.Release(grant.Mask); }
        }

        struct RecordPurgedGrants : IGrantVisitor
        {
            public State* Loop;
            public void Freed(ref Grant grant)
            {
                if (grant.Mask != BondIds.NoMask) Loop->Masks.Release(grant.Mask);
                Loop->PurgedGrantIds[Loop->PurgedGrantHead] = grant.Id;
                if (++Loop->PurgedGrantHead == Loop->Config.Grants) Loop->PurgedGrantHead = 0;
            }
        }

        struct NoLog : IOpVisitor
        {
            public void Visit(ref BondOp op) { }
        }

        struct OpBuffer
        {
            public BondOp* Ops;
            public int* Weights;
            public int* Rel;       // for GrantOpen: the duration in frames, until Insert knows the frame
            public int Count;

            public bool Push(ref BondOp op, int weight, int rel)
            {
                if (Count >= BondIds.MaxOpsPerCommand) return false;
                Ops[Count] = op;
                Weights[Count] = weight;
                Rel[Count] = rel;
                Count++;
                return true;
            }
        }

        // ---------------------------------------------------------------------------------
        //  Reactor definitions
        // ---------------------------------------------------------------------------------

        public static bool ReactorMayUse(Recipe recipe)
        {
            switch (recipe)
            {
                case Recipe.Send:
                case Recipe.StatGrant:
                case Recipe.FlagGrant:
                case Recipe.HostOp:
                case Recipe.HostGrant:
                case Recipe.Revoke:
                case Recipe.ArmReactor:
                    return true;
                default:
                    return false;
            }
        }

        bool ReactorVerbOk(ushort verb)
        {
            if (verb >= s->Tables.VerbCount) return false;
            VerbRow* row = s->Tables.Verbs + verb;
            int cls = s->Tables.IssuerClass[BondIds.ReactorIssuer] & 15;
            return ReactorMayUse(row->Recipe) && ((row->IssuerClasses >> cls) & 1) != 0;
        }

        /// <summary>
        /// Would a rule be allowed to run this effect? These are the checks a fire makes that do not depend
        /// on the state of the game: the verb exists, a rule may use it, and the amount and the duration are
        /// inside the verb's limits. The rule builder calls this, so a bad rule is refused when it is said,
        /// not when it first fires.
        /// </summary>
        public static Reason CheckEffect(ref BondTables tables, ref Effect fx)
        {
            if (fx.Verb >= tables.VerbCount) return Reason.UnknownVerb;
            VerbRow* row = tables.Verbs + fx.Verb;
            int cls = tables.IssuerClass[BondIds.ReactorIssuer] & 15;
            if (!ReactorMayUse(row->Recipe) || ((row->IssuerClasses >> cls) & 1) == 0) return Reason.IssuerNotAllowed;
            if (fx.To > EffectTo.Other) return Reason.BadShape;
            if (row->Recipe == Recipe.StatGrant)
            {
                uint shape = fx.Arg0 != 0 ? fx.Arg0 : row->DefaultShape;
                if (shape > 7 || ((row->ShapeMask >> (int)shape) & 1) == 0) return Reason.BadShape;
            }
            int amount, frames;
            return Limits(row, fx.Amount != 0, fx.Amount, fx.Frames != 0, fx.Frames, out amount, out frames);
        }

        /// <summary>
        /// Stores a reactor definition. It is rejected (-1) when it is malformed, or when one of its effects
        /// is a verb that the reactor issuer class may not use. Default deny holds for reactors too.
        /// </summary>
        /// <summary>The id of a definition with the same bytes that is stored already, or -1. Arm that id
        /// instead of defining the same rule again, so repeated attempts do not use up the definition slots.</summary>
        public int FindReactor(ref ReactorDef def)
        {
            return s->Reactors.Find(ref def);
        }

        public int DefineReactor(ref ReactorDef def)
        {
            if (!Reactors.IsWellFormed(ref def) || RuleForm.CheckHeld(ref def, ref s->Tables) != RuleReason.None) return -1;
            fixed (Effect* e = &def.E0)
            {
                for (int i = 0; i < def.EffectCount; i++)
                    if (!ReactorVerbOk(e[i].Verb)) return -1;
            }
            return s->Reactors.Define(ref def);
        }

        /// <summary>
        /// The longest chain of fires through this rule if it were defined now, or -1 when it would close a
        /// loop (RuleForm.ChainWith with this Bond's rules, tables and DepthFrames). A result from 1 to
        /// MaxDepth means the depth cap will never cut it. Ask before DefineReactor; what to do with a -1
        /// (refuse, or accept and let the cap bound it) is the caller's policy.
        /// </summary>
        public int ChainWith(ref ReactorDef def)
        {
            return RuleForm.ChainWith(s->Reactors, ref def, ref s->Tables, s->Config.DepthFrames);
        }

        /// <summary>A replica stores a definition under the id the issuer's machine chose.</summary>
        public bool DefineReactorAt(int id, ref ReactorDef def)
        {
            if (!Reactors.IsWellFormed(ref def) || RuleForm.CheckHeld(ref def, ref s->Tables) != RuleReason.None) return false;
            fixed (Effect* e = &def.E0)
            {
                for (int i = 0; i < def.EffectCount; i++)
                    if (!ReactorVerbOk(e[i].Verb)) return false;
            }
            return s->Reactors.DefineAt(id, ref def);
        }

        /// <summary>Frees a definition. Refused while any grant, live or still rewindable, refers to it.</summary>
        public bool UndefineReactor(int id)
        {
            Ledger ledger = s->Ledger;
            for (int e = 0; e < ledger.Capacity; e++)
            {
                Grant* g = ledger.At(e);
                if (g->Id != 0 && g->Kind == GrantKind.Reactor && g->Amount == id) return false;
            }
            for (int slot = 0; slot < s->Config.PendingConfirms; slot++)
            {
                if (s->Pending[slot].Used == 0) continue;
                BondOp* ops = s->PendingOps + (long)slot * BondIds.MaxOpsPerCommand;
                for (int i = 0; i < s->Pending[slot].Count; i++) if (Arms(ops + i, id)) return false;
            }
            if (HasArmFor(s->Input, id) || HasArmFor(s->Derived, id)) return false;
            return s->Reactors.Undefine(id);
        }

        static bool HasArmFor(Journal journal, int id)
        {
            for (uint frame = journal.BaseFrame; journal.InWindow(frame); frame++)
                for (int node = journal.First(frame); node >= 0; node = journal.Next(node))
                    if (Arms(journal.Op(node), id)) return true;
            return false;
        }

        static bool Arms(BondOp* op, int id)
        {
            return op->Kind == OpKind.GrantOpen && op->A == (ushort)GrantKind.Reactor && op->B == id;
        }

        // ---------------------------------------------------------------------------------
        //  Admit: check, resolve, lower, journal
        // ---------------------------------------------------------------------------------

        AdmitResult Reject(ref AdmitResult r, Reason reason)
        {
            r.Verdict = Verdict.Rejected;
            r.Reason = reason;
            s->Stats.Rejected++;
            return r;
        }

        /// <summary>
        /// Takes one command. Total: every possible value of cmd and ctx gives a verdict, never an exception,
        /// and never an op outside the verb's limits.
        /// </summary>
        /// <param name="issuer">0..254</param>
        /// <param name="confidenceBp">0..10000, see Fixed.ConfidenceToBasisPoints</param>
        /// <param name="now">the frame the simulation is about to run</param>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        public AdmitResult Admit(ref BondCommand cmd, ref BondContext ctx, ushort issuer, int confidenceBp, uint now)
        {
            AdmitResult r = default;
            r.Verb = cmd.Verb;
            r.Target0 = BondIds.NoSlot;

            if (s->Mode == Mode.Off) return Reject(ref r, Reason.Disabled);
            if (cmd.Verb >= s->Tables.VerbCount) return Reject(ref r, Reason.UnknownVerb);
            VerbRow* row = s->Tables.Verbs + cmd.Verb;
            if (row->Recipe == Recipe.None || row->Recipe >= Recipe.Count) return Reject(ref r, Reason.UnknownVerb);
            if (issuer >= BondIds.ReactorIssuer) return Reject(ref r, Reason.UnknownIssuer);
            byte cls = s->Tables.IssuerClass[issuer];
            bool trusted = (cls & 0x80) != 0;
            if (((row->IssuerClasses >> (cls & 15)) & 1) == 0) return Reject(ref r, Reason.IssuerNotAllowed);

            // A new sentence from this issuer replaces whatever was waiting for "confirm".
            if (s->PendingCount != 0) CancelPending(issuer);

            if (cmd.Who >= Who.Count || ((row->WhoMask >> (int)cmd.Who) & 1) == 0) return Reject(ref r, Reason.WhoNotAllowed);
            if (row->MaxAgeFrames > 0 && now > ctx.SubmitFrame && now - ctx.SubmitFrame > (uint)row->MaxAgeFrames)
                return Reject(ref r, Reason.Stale);

            uint* targets = stackalloc uint[BondIds.MaxTargets];
            BondOp* ops = stackalloc BondOp[BondIds.MaxOpsPerCommand];
            int* weights = stackalloc int[BondIds.MaxOpsPerCommand];
            int* rel = stackalloc int[BondIds.MaxOpsPerCommand];

            fixed (BondContext* c = &ctx)
            {
                ushort mask;
                long maskCount;
                Reason why;
                int n = Resolve(ref cmd, c, targets, out mask, out maskCount, out why);
                if (why != Reason.None) return Reject(ref r, why);
                long units = mask != BondIds.NoMask ? maskCount : n;
                if ((row->Flags & VerbFlags.NeedsTarget) != 0 && units == 0) return Reject(ref r, Reason.NoTarget);
                if (units > row->MaxTargets) return Reject(ref r, Reason.TooManyTargets);
                r.Targets = (int)units;
                r.Target0 = n > 0 ? targets[0] : BondIds.NoSlot;

                int amount, frames;
                why = Limits(row, (cmd.Presence & Has.Amount) != 0, cmd.Amount, (cmd.Presence & Has.Frames) != 0, cmd.Frames,
                             out amount, out frames);
                if (why != Reason.None) return Reject(ref r, why);

                bool ask = false;
                bool rateLimited = !trusted && s->Config.RateBurst > 0;
                long tokens = 0;
                if (!trusted)
                {
                    if (rateLimited && (tokens = AvailableTokens(issuer, now)) < 1024) return Reject(ref r, Reason.RateLimited);
                    int risk = (int)row->Risk & 3;
                    if (confidenceBp < s->Tables.AskAt[risk]) return Reject(ref r, Reason.LowConfidence);
                    if (row->Recipe != Recipe.Query)
                        ask = s->Mode == Mode.Suggest || row->Risk == RiskClass.High || confidenceBp < s->Tables.AcceptAt[risk];
                }

                OpBuffer buffer;
                buffer.Ops = ops; buffer.Weights = weights; buffer.Rel = rel; buffer.Count = 0;
                uint source = (row->Flags & VerbFlags.SourceIsSpeaker) != 0 ? c->Speaker : BondIds.NoSlot;
                uint firstGrant;
                int grants;
                bool more;
                uint counterBefore = s->GrantCounter[issuer];
                why = Build(row, cmd.Verb, issuer, source, amount, frames, (cmd.Presence & Has.Arg0) != 0, cmd.Arg0, cmd.Arg1,
                            targets, n, mask, maskCount, c, 0, ref buffer, out firstGrant, out grants, out more);
                if (why != Reason.None)
                {
                    s->GrantCounter[issuer] = counterBefore;
                    return Reject(ref r, why);
                }

                r.Ops = buffer.Count;
                r.FirstGrant = firstGrant;
                r.Grants = grants;
                if (buffer.Count == 0)
                {
                    // A question: nothing to journal. The glue reads state and answers.
                    if (rateLimited) SpendToken(issuer, now, tokens);
                    s->Stats.Admitted++;
                    r.Verdict = Verdict.Accepted;
                    r.Frame = now;
                    return r;
                }
                if (!HasGrantCapacity(grants))
                {
                    s->GrantCounter[issuer] = counterBefore;
                    return Reject(ref r, Reason.LedgerFull);
                }
                if (s->Mode == Mode.Shadow)
                {
                    s->GrantCounter[issuer] = counterBefore;
                    s->Stats.Shadowed++;
                    r.Verdict = Verdict.Shadowed;
                    return r;
                }

                uint seq = s->IssuerSeq[issuer];
                for (int i = 0; i < buffer.Count; i++) { ops[i].Issuer = issuer; ops[i].Seq = seq; }
                r.Seq = seq;

                if (ask)
                {
                    StorePending(issuer, ref r, ref buffer, more, now);
                    s->IssuerSeq[issuer]++;
                    if (rateLimited) SpendToken(issuer, now, tokens);
                    s->Stats.Asked++;
                    r.Verdict = Verdict.NeedsConfirm;
                    return r;
                }

                Insert(ops, weights, rel, buffer.Count, now, ref r);
                if (r.Verdict == Verdict.Accepted)
                {
                    s->IssuerSeq[issuer]++;
                    if (rateLimited) SpendToken(issuer, now, tokens);
                    if (more) r.Reason = Reason.More;
                }
                else
                    s->GrantCounter[issuer] = counterBefore;
                return r;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int One(uint slot, uint* targets)
        {
            if (slot == BondIds.NoSlot) return 0;
            targets[0] = slot;
            return 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Resolve(ref BondCommand cmd, BondContext* ctx, uint* targets, out ushort mask, out long maskCount, out Reason why)
        {
            mask = BondIds.NoMask;
            maskCount = 0;
            why = Reason.None;
            switch (cmd.Who)
            {
                case Who.None: return 0;
                case Who.Me: return One(ctx->Speaker, targets);
                case Who.MyTarget: return One(ctx->Target, targets);
                case Who.Aimed: return One(ctx->Aimed, targets);
                case Who.LastAttacker: return One(ctx->LastAttacker, targets);
                case Who.Selection:
                {
                    int count = ctx->SelectionCount;
                    if (count > BondIds.MaxTargets) { why = Reason.TooManyTargets; return 0; }
                    int n = 0;
                    for (int i = 0; i < count; i++)
                    {
                        uint slot = ctx->Selection[i];
                        if (slot == BondIds.NoSlot) continue;
                        bool seen = false;
                        for (int j = 0; j < n; j++) if (targets[j] == slot) { seen = true; break; }
                        if (!seen) targets[n++] = slot;
                    }
                    return n;
                }
                case Who.Named:
                {
                    uint slot;
                    NameHit hit = s->Names.Lookup(cmd.NameHash, out slot);
                    if (hit == NameHit.Ambiguous) { why = Reason.AmbiguousTarget; return 0; }
                    if (hit == NameHit.Missing) { why = Reason.NoTarget; return 0; }
                    targets[0] = slot;
                    return 1;
                }
                case Who.Set:
                {
                    if (!s->Masks.IsLive(ctx->SetMask)) { why = Reason.NoTarget; return 0; }
                    mask = ctx->SetMask;
                    maskCount = s->Masks.Count(mask);
                    return 0;
                }
                default:
                    why = Reason.WhoNotAllowed;
                    return 0;
            }
        }

        static bool UsesAmount(Recipe recipe)
        {
            return recipe == Recipe.Send || recipe == Recipe.StatGrant || recipe == Recipe.HostOp || recipe == Recipe.HostGrant;
        }

        static bool TakesDuration(Recipe recipe)
        {
            return recipe == Recipe.StatGrant || recipe == Recipe.FlagGrant || recipe == Recipe.HostGrant || recipe == Recipe.ArmReactor;
        }

        /// <summary>Clamp or reject. After this, amount and frames are inside the verb's limits.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Reason Limits(VerbRow* row, bool hasAmount, int saidAmount, bool hasFrames, int saidFrames, out int amount, out int frames)
        {
            amount = hasAmount ? saidAmount : row->DefaultAmount;
            frames = hasFrames ? saidFrames : row->DefaultFrames;
            if (UsesAmount(row->Recipe))
            {
                if (amount < row->Min || amount > row->Max)
                {
                    if ((row->Flags & VerbFlags.ClampAmount) == 0) return Reason.AmountOutOfRange;
                    amount = amount < row->Min ? row->Min : row->Max;
                }
            }
            else
            {
                amount = 0;
            }
            if (frames < 0) return Reason.DurationOutOfRange;
            if (frames > 0)
            {
                if (!TakesDuration(row->Recipe) || row->MaxFrames <= 0) return Reason.DurationNotAllowed;
                if (frames > row->MaxFrames) return Reason.DurationOutOfRange;
            }
            return Reason.None;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        long AvailableTokens(ushort issuer, uint now)
        {
            long tokens = s->RateTokens[issuer];
            uint last = s->RateFrame[issuer];
            if (now <= last) return tokens;
            long earned = (long)(now - last) * s->Config.RatePer1024Frames;
            return Math.Min(tokens + earned, (long)s->Config.RateBurst * 1024);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void SpendToken(ushort issuer, uint now, long tokens)
        {
            s->RateTokens[issuer] = tokens - 1024;
            if (now > s->RateFrame[issuer]) s->RateFrame[issuer] = now;
        }

        bool HasGrantCapacity(int grants)
        {
            return grants == 0 || grants <= s->Ledger.FreeCount - s->RetainedGrants - s->Config.GrantReserve;
        }

        // A grant id is issuer << 23 | a 23-bit counter, so every id is below 2^31.
        // Hosts may use bit 31 as their own tag (Sv.Bond's SvBondSource does).
        uint NewGrant(ushort issuer)
        {
            uint* counter = s->GrantCounter + issuer;
            while (true)
            {
                uint c = ++(*counter) & 0x7FFFFF;
                if (c == 0) continue;
                uint id = ((uint)issuer << 23) | c;
                if (s->Ledger.Find(id) < 0 && !RetainedGrantId(id)) return id;
            }
        }

        bool RetainedGrantId(uint id)
        {
            int slot = s->PurgedGrantHead;
            for (int i = 0; i < s->RetainedGrants; i++)
            {
                if (--slot < 0) slot = s->Config.Grants - 1;
                if (s->PurgedGrantIds[slot] == id) return true;
            }
            return false;
        }

        int CloseWeight(Grant* g)
        {
            if (g->Kind == GrantKind.Reactor) return 0;
            if (g->Mask == BondIds.NoMask) return 1;
            long n = s->Masks.Count(g->Mask);
            return n > int.MaxValue ? int.MaxValue : (int)n;
        }

        /// <summary>
        /// Lowering. Writes the ops of one command into the buffer. Used by Admit (commands) and by Observe
        /// (reactor effects), so both go through the same recipes and the same limits.
        /// Frame, Seq and the absolute expiry are filled in later, when the frame is known.
        /// </summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        Reason Build(VerbRow* row, ushort verb, ushort issuer, uint source, int amount, int frames, bool hasArg0, uint arg0, uint arg1,
                     uint* targets, int n, ushort mask, long maskCount, BondContext* ctx, byte depth,
                     ref OpBuffer buffer, out uint firstGrant, out int grants, out bool more)
        {
            firstGrant = 0;
            grants = 0;
            more = false;

            bool masked = mask != BondIds.NoMask;
            int unitWeight = masked ? (maskCount > int.MaxValue ? int.MaxValue : (int)maskCount) : 1;
            int units = masked ? 1 : n;

            BondOp proto = default;
            proto.Verb = verb;
            proto.Issuer = issuer;
            proto.Depth = depth;
            proto.Source = source;
            proto.Target = BondIds.NoSlot;
            proto.Mask = masked ? mask : BondIds.NoMask;
            proto.Flags = (masked ? OpFlags.Masked : OpFlags.None) | (depth != 0 ? OpFlags.Derived : OpFlags.None);

            switch (row->Recipe)
            {
                case Recipe.Query:
                    return Reason.None;

                case Recipe.Send:
                {
                    if (amount == 0) return Reason.ZeroAmount;
                    for (int u = 0; u < units; u++)
                    {
                        BondOp op = proto;
                        op.Kind = OpKind.Send;
                        op.A = BondOp.KindChannel(row->RecordKind, row->Channel);
                        op.Amount = amount;
                        op.B = 1;
                        if (!masked) op.Target = targets[u];
                        if (!buffer.Push(ref op, unitWeight, 0)) return Reason.TooManyTargets;
                    }
                    return Reason.None;
                }

                case Recipe.StatGrant:
                {
                    if (amount == 0) return Reason.ZeroAmount;
                    uint shape = hasArg0 ? arg0 : row->DefaultShape;
                    if (shape > 7 || ((row->ShapeMask >> (int)shape) & 1) == 0) return Reason.BadShape;
                    for (int u = 0; u < units; u++)
                    {
                        uint g = NewGrant(issuer);
                        if (grants++ == 0) firstGrant = g;
                        BondOp open = proto;
                        open.Kind = OpKind.GrantOpen;
                        open.A = (ushort)GrantKind.Stat;
                        open.Grant = g;
                        if (!masked) open.Target = targets[u];
                        BondOp add = proto;
                        add.Kind = OpKind.StatAdd;
                        add.A = row->A;
                        add.Amount = amount;
                        add.B = (int)shape | (row->Layer << 8);
                        add.Grant = g;
                        add.Target = open.Target;
                        if (!buffer.Push(ref open, 0, frames) || !buffer.Push(ref add, unitWeight, 0)) return Reason.TooManyTargets;
                    }
                    return Reason.None;
                }

                case Recipe.FlagGrant:
                {
                    for (int u = 0; u < units; u++)
                    {
                        uint g = NewGrant(issuer);
                        if (grants++ == 0) firstGrant = g;
                        BondOp open = proto;
                        open.Kind = OpKind.GrantOpen;
                        open.A = (ushort)GrantKind.Flag;
                        open.B = 1;                      // the count to give back at close
                        open.Grant = g;
                        if (!masked) open.Target = targets[u];
                        BondOp send = proto;
                        send.Kind = OpKind.Send;
                        send.A = BondOp.KindChannel(row->RecordKind, row->Channel);
                        send.Amount = 1;
                        send.B = 1;
                        send.Grant = g;
                        send.Target = open.Target;
                        if (!buffer.Push(ref open, 0, frames) || !buffer.Push(ref send, unitWeight, 0)) return Reason.TooManyTargets;
                    }
                    return Reason.None;
                }

                case Recipe.HostOp:
                case Recipe.HostGrant:
                {
                    if (row->HostKind < OpKind.HostFirst) return Reason.UnknownVerb;
                    bool grant = row->Recipe == Recipe.HostGrant;
                    bool amountAsHostId = !grant && (row->Flags & VerbFlags.AmountAsHostId) != 0;
                    if (amountAsHostId && (uint)amount > ushort.MaxValue) return Reason.AmountOutOfRange;
                    int count = units == 0 ? 1 : units;   // a host verb may have no unit at all ("go there" for the camera)
                    for (int u = 0; u < count; u++)
                    {
                        BondOp op = proto;
                        op.Kind = row->HostKind;
                        op.A = amountAsHostId ? (ushort)amount : row->A;
                        op.Amount = amount;
                        op.B = grant ? frames : (int)arg1;
                        if (!masked && units != 0) op.Target = targets[u];
                        if (!grant && (row->Flags & VerbFlags.WithPlace) != 0 && ctx != null)
                        {
                            op.Amount = ctx->PlaceX;
                            op.B = ctx->PlaceY;
                            op.Source = (uint)ctx->PlaceZ;
                        }
                        if (grant)
                        {
                            uint g = NewGrant(issuer);
                            if (grants++ == 0) firstGrant = g;
                            BondOp open = proto;
                            open.Kind = OpKind.GrantOpen;
                            open.A = (ushort)GrantKind.Host;
                            open.B = amount;
                            open.Grant = g;
                            open.Target = op.Target;
                            op.Grant = g;
                            if (!buffer.Push(ref open, 0, frames)) return Reason.TooManyTargets;
                        }
                        if (!buffer.Push(ref op, unitWeight, 0)) return Reason.TooManyTargets;
                    }
                    return Reason.None;
                }

                case Recipe.Revoke:
                {
                    if (masked) return Reason.WhoNotAllowed;
                    Ledger ledger = s->Ledger;
                    int found = 0;
                    for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
                    {
                        Grant* g = ledger.At(e);
                        if (g->Mask != BondIds.NoMask) continue;
                        if (row->RevokesVerb != BondIds.AnyVerb && g->Verb != row->RevokesVerb) continue;
                        if ((row->Flags & VerbFlags.OwnOnly) != 0 && g->Issuer != issuer) continue;
                        bool hit = false;
                        for (int u = 0; u < n; u++) if (targets[u] == g->Target) { hit = true; break; }
                        if (hit) s->Scratch[found++] = e;
                    }
                    return PushCloses(ref proto, found, ref buffer, out more) ? Reason.None : Reason.NothingToRevoke;
                }

                case Recipe.Undo:
                {
                    Ledger ledger = s->Ledger;
                    bool any = false;
                    uint last = 0;
                    for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
                    {
                        Grant* g = ledger.At(e);
                        if (g->Issuer != issuer) continue;
                        if (!any || g->Seq > last) last = g->Seq;
                        any = true;
                    }
                    int found = 0;
                    if (any)
                        for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
                            if (ledger.At(e)->Issuer == issuer && ledger.At(e)->Seq == last) s->Scratch[found++] = e;
                    return PushCloses(ref proto, found, ref buffer, out more) ? Reason.None : Reason.NothingToRevoke;
                }

                case Recipe.RevokeAll:
                {
                    if (hasArg0 && arg0 != issuer && (arg0 > ushort.MaxValue || (row->Flags & VerbFlags.OwnOnly) != 0 || (s->Tables.IssuerClass[issuer] & 0x80) == 0))
                        return Reason.BadArgument;
                    ushort whose = hasArg0 ? (ushort)arg0 : issuer;
                    Ledger ledger = s->Ledger;
                    int found = 0;
                    for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
                        if (ledger.At(e)->Issuer == whose) s->Scratch[found++] = e;
                    return PushCloses(ref proto, found, ref buffer, out more) ? Reason.None : Reason.NothingToRevoke;
                }

                case Recipe.ArmReactor:
                {
                    if (!hasArg0 || arg0 > int.MaxValue || !s->Reactors.IsDefined((int)arg0)) return Reason.BadArgument;
                    uint g = NewGrant(issuer);
                    firstGrant = g;
                    grants = 1;
                    BondOp open = proto;
                    open.Kind = OpKind.GrantOpen;
                    open.A = (ushort)GrantKind.Reactor;
                    open.B = (int)arg0;
                    open.Grant = g;
                    open.Target = BondIds.NoSlot;
                    open.Flags &= ~OpFlags.Masked;
                    open.Mask = BondIds.NoMask;
                    return buffer.Push(ref open, 0, frames) ? Reason.None : Reason.TooManyTargets;
                }

                default:
                    return Reason.UnknownVerb;
            }
        }

        /// <summary>
        /// Closes the collected grants (ledger entries in Scratch) in the order of their ids. Which grants a
        /// control verb closes, and in which order, must never depend on where they sit in memory.
        /// </summary>
        bool PushCloses(ref BondOp proto, int found, ref OpBuffer buffer, out bool more)
        {
            more = false;
            if (found == 0) return false;
            Ledger ledger = s->Ledger;
            int* entries = s->Scratch;
            SortGrantsById(entries, found);
            for (int i = 0; i < found; i++)
                if (!PushClose(ref proto, ledger.At(entries[i]), ref buffer)) { more = true; break; }
            return true;
        }

        void SortGrantsById(int* entries, int found)
        {
            Ledger ledger = s->Ledger;
            for (int gap = found / 2; gap > 0; gap /= 2)
            {
                for (int i = gap; i < found; i++)
                {
                    int e = entries[i];
                    uint id = ledger.At(e)->Id;
                    int j = i;
                    while (j >= gap && ledger.At(entries[j - gap])->Id > id) { entries[j] = entries[j - gap]; j -= gap; }
                    entries[j] = e;
                }
            }
        }

        bool PushClose(ref BondOp proto, Grant* g, ref OpBuffer buffer)
        {
            BondOp close = proto;
            close.Kind = OpKind.GrantClose;
            close.Grant = g->Id;
            close.Target = g->Target;
            close.Flags &= ~OpFlags.Masked;
            close.Mask = BondIds.NoMask;
            close.B = CloseWeight(g);
            return buffer.Push(ref close, close.B, 0);
        }

        /// <summary>Stamps the frame and stores the command. A full frame pushes it to the next one (whole).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Insert(BondOp* ops, int* weights, int* rel, int count, uint now, ref AdmitResult r)
        {
            for (int d = 0; d <= s->Config.MaxDefer; d++)
            {
                uint frame = now + (uint)s->Config.InputDelay + (uint)d;
                for (int i = 0; i < count; i++)
                {
                    ops[i].Frame = frame;
                    if (ops[i].Kind == OpKind.GrantOpen) ops[i].Amount = rel[i] == 0 ? 0 : (int)(frame + (uint)rel[i]);
                }
                JournalAdd add = s->Input.AddCommand(ops, count, weights);
                if (add == JournalAdd.Ok || add == JournalAdd.OkLate)
                {
                    for (int i = 0; i < count; i++) if (ops[i].IsMasked) s->Masks.AddRef(ops[i].Mask);
                    s->Stats.Admitted++;
                    r.Verdict = Verdict.Accepted;
                    r.Reason = Reason.None;
                    r.Frame = frame;
                    r.Late = add == JournalAdd.OkLate;
                    return;
                }
                if (add == JournalAdd.FrameFull) continue;
                Reject(ref r, add == JournalAdd.TooOld ? Reason.TooLate : add == JournalAdd.Full ? Reason.JournalFull : Reason.BadArgument);
                return;
            }
            Reject(ref r, Reason.FrameFull);
        }

        // ---------------------------------------------------------------------------------
        //  Confirm
        // ---------------------------------------------------------------------------------

        void StorePending(ushort issuer, ref AdmitResult r, ref OpBuffer buffer, bool more, uint now)
        {
            int slot = 0;
            uint soonest = uint.MaxValue;
            for (int i = 0; i < s->Config.PendingConfirms; i++)
            {
                PendingSlot* p = s->Pending + i;
                if (p->Used == 0) { slot = i; break; }
                if (p->Expires < soonest) { soonest = p->Expires; slot = i; }   // none free: the oldest one goes
            }
            PendingSlot* q = s->Pending + slot;
            if (q->Used == 0) s->PendingCount++;
            else ReleasePendingMasks(slot);
            q->Used = 1;
            q->Issuer = issuer;
            q->Verb = r.Verb;
            q->Expires = now + (uint)s->Config.ConfirmFrames;
            q->Seq = r.Seq;
            q->FirstGrant = r.FirstGrant;
            q->Target0 = r.Target0;
            q->Count = buffer.Count;
            q->Grants = r.Grants;
            q->Targets = r.Targets;
            q->More = more ? 1 : 0;
            long at = (long)slot * BondIds.MaxOpsPerCommand;
            Mem.Copy(s->PendingOps + at, buffer.Ops, (long)buffer.Count * sizeof(BondOp));
            Mem.Copy(s->PendingWeights + at, buffer.Weights, (long)buffer.Count * 4);
            Mem.Copy(s->PendingRel + at, buffer.Rel, (long)buffer.Count * 4);
            for (int i = 0; i < buffer.Count; i++) if (buffer.Ops[i].IsMasked) s->Masks.AddRef(buffer.Ops[i].Mask);
        }

        void ReleasePendingMasks(int slot)
        {
            BondOp* ops = s->PendingOps + (long)slot * BondIds.MaxOpsPerCommand;
            for (int i = 0; i < s->Pending[slot].Count; i++) if (ops[i].IsMasked) s->Masks.Release(ops[i].Mask);
        }

        int FindPending(ushort issuer)
        {
            for (int i = 0; i < s->Config.PendingConfirms; i++)
                if (s->Pending[i].Used != 0 && s->Pending[i].Issuer == issuer) return i;
            return -1;
        }

        public bool HasPending(ushort issuer, uint now)
        {
            if (s->PendingCount == 0) return false;
            int i = FindPending(issuer);
            return i >= 0 && now <= s->Pending[i].Expires;
        }

        public void CancelPending(ushort issuer)
        {
            if (s->PendingCount == 0) return;
            int i = FindPending(issuer);
            if (i >= 0) { ReleasePendingMasks(i); s->Pending[i].Used = 0; s->PendingCount--; }
        }

        /// <summary>
        /// "Confirm": applies exactly the ops that were lowered when the command was read back.
        /// Nothing is resolved or lowered again, so what was confirmed is what happens.
        /// </summary>
        public AdmitResult Confirm(ushort issuer, uint now)
        {
            AdmitResult r = default;
            r.Target0 = BondIds.NoSlot;
            if (s->Mode == Mode.Off) return Reject(ref r, Reason.Disabled);
            int i = s->PendingCount != 0 ? FindPending(issuer) : -1;
            if (i < 0) return Reject(ref r, Reason.NothingToConfirm);
            PendingSlot* p = s->Pending + i;
            r.Verb = p->Verb;
            r.Seq = p->Seq;
            r.FirstGrant = p->FirstGrant;
            r.Grants = p->Grants;
            r.Targets = p->Targets;
            r.Target0 = p->Target0;
            r.Ops = p->Count;
            if (now > p->Expires)
            {
                CancelPending(issuer);
                return Reject(ref r, Reason.NothingToConfirm);
            }
            if (!HasGrantCapacity(p->Grants)) return Reject(ref r, Reason.LedgerFull);
            long at = (long)i * BondIds.MaxOpsPerCommand;
            Insert(s->PendingOps + at, s->PendingWeights + at, s->PendingRel + at, p->Count, now, ref r);
            if (r.Verdict == Verdict.Accepted)
            {
                if (p->More != 0) r.Reason = Reason.More;
                CancelPending(issuer);
            }
            return r;
        }

        /// <summary>
        /// Closes one grant by id: a tl clip ended, a UI button, "stop that". It is a command like any other,
        /// so it is journaled, replayed and rewound. This is a host call for trusted issuers; a model reaches
        /// grants only through the revoke verbs of the table.
        /// </summary>
        public AdmitResult Close(uint grant, ushort issuer, uint now)
        {
            AdmitResult r = default;
            r.Target0 = BondIds.NoSlot;
            if (s->Mode == Mode.Off) return Reject(ref r, Reason.Disabled);
            if (issuer >= BondIds.ReactorIssuer) return Reject(ref r, Reason.UnknownIssuer);
            if ((s->Tables.IssuerClass[issuer] & 0x80) == 0) return Reject(ref r, Reason.IssuerNotAllowed);
            int entry = s->Ledger.Find(grant);
            if (entry < 0 || !s->Ledger.At(entry)->Live) return Reject(ref r, Reason.NothingToRevoke);
            Grant* g = s->Ledger.At(entry);

            BondOp op = default;
            op.Kind = OpKind.GrantClose;
            op.Grant = grant;
            op.Target = g->Target;
            op.Issuer = issuer;
            op.Seq = s->IssuerSeq[issuer];
            op.Verb = g->Verb;
            op.Mask = BondIds.NoMask;
            op.B = CloseWeight(g);
            int weight = op.B, rel = 0;
            r.Verb = g->Verb;
            r.Seq = op.Seq;
            r.Ops = 1;
            r.FirstGrant = grant;
            r.Targets = 1;
            r.Target0 = g->Target;
            Insert(&op, &weight, &rel, 1, now, ref r);
            if (r.Verdict == Verdict.Accepted) s->IssuerSeq[issuer]++;
            return r;
        }

        // ---------------------------------------------------------------------------------
        //  Ops from elsewhere: another machine, a replay file
        // ---------------------------------------------------------------------------------

        int WeightOf(ref BondOp op)
        {
            if (op.Kind == OpKind.GrantOpen) return 0;
            if (op.Kind == OpKind.GrantClose) return op.B;
            if (!op.IsMasked) return 1;
            long n = s->Masks.Count(op.Mask);
            return n > int.MaxValue ? int.MaxValue : (int)n;
        }

        /// <summary>
        /// Stores one command that was admitted somewhere else. The ops must be exactly as that machine
        /// journaled them (same Frame, Issuer, Seq). A server should run its own checks before calling this.
        /// </summary>
        public JournalAdd AddRemote(BondOp* ops, int count)
        {
            if (count < 1 || count > BondIds.MaxOpsPerCommand) return JournalAdd.Invalid;
            int* weights = stackalloc int[BondIds.MaxOpsPerCommand];
            for (int i = 0; i < count; i++)
            {
                if (ops[i].IsMasked && !s->Masks.IsLive(ops[i].Mask)) return JournalAdd.Invalid;   // register the mask first
                weights[i] = WeightOf(ref ops[i]);
            }
            // The issuer's machine already applied the frame budget. Here the weight is counted, never refused.
            JournalAdd add = s->Input.AddCommand(ops, count, weights, false);
            if (add == JournalAdd.Ok || add == JournalAdd.OkLate)
                for (int i = 0; i < count; i++) if (ops[i].IsMasked) s->Masks.AddRef(ops[i].Mask);
            return add;
        }

        /// <summary>Takes a command back out of the journal. If its frame already ran, rewind to it afterwards.</summary>
        public bool CancelCommand(uint frame, ushort issuer, uint seq)
        {
            ReleaseOpMasks release;
            release.Masks = s->Masks;
            return s->Input.RemoveCommand(frame, issuer, seq, ref release);
        }

        // ---------------------------------------------------------------------------------
        //  Apply
        // ---------------------------------------------------------------------------------

        public FrameResult Apply<TSink>(uint frame, ref TSink sink) where TSink : struct, IOpSink
        {
            NoLog log = default;
            return Apply(frame, ref sink, ref log);
        }

        /// <summary>
        /// Hands the host every op of this frame. The log sees the command ops that leave the rewind window
        /// during this call: they are final, in canonical order, and are what a replay file should hold.
        /// </summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        public FrameResult Apply<TSink, TLog>(uint frame, ref TSink sink, ref TLog log)
            where TSink : struct, IOpSink
            where TLog : struct, IOpVisitor
        {
            if (s->Started != 0 && frame != s->Next) return FrameResult.WrongFrame;
            if (s->Started == 0) { s->Started = 1; s->First = frame; }

            LogThenRelease<TLog> evict;
            evict.Masks = s->Masks;
            evict.Log = log;
            s->Input.Advance(frame, ref evict);
            log = evict.Log;

            ReleaseOpMasks release;
            release.Masks = s->Masks;
            int derivedBeforeAdvance = s->Derived.Used;
            s->Derived.Advance(frame, ref release);

            int tombsBeforePurge = s->Ledger.TombCount;
            if (tombsBeforePurge > 0)
            {
                var grantMasks = new RecordPurgedGrants { Loop = s };
                uint keep = (uint)s->Config.KeepBack;
                s->Ledger.Purge(frame > keep ? frame - keep : 0, ref grantMasks);
            }

            ref FrameReleases releases = ref s->Releases[frame & (uint)(s->Config.Window - 1)];
            if (frame >= s->FurthestApplied)
            {
                s->FurthestApplied = frame + 1;
                releases.DerivedOps = derivedBeforeAdvance - s->Derived.Used;
                releases.Grants = tombsBeforePurge - s->Ledger.TombCount;
            }
            else
            {
                s->RetainedDerivedOps -= releases.DerivedOps;
                s->RetainedGrants -= releases.Grants;
            }

            s->ReactorCounterAt[frame & (uint)(s->Config.Window - 1)] = s->GrantCounter[BondIds.ReactorIssuer];

            // 1. Grants that end by themselves at this frame, by id.
            if (s->Ledger.HasDueAt(frame))
            {
                int due = s->Ledger.Due(frame, s->Scratch, s->Config.Grants);
                for (int i = 0; i < due; i++)
                {
                    CloseGrant(s->Scratch[i], frame, OpFlags.None, ref sink);
                    s->Stats.GrantsExpired++;
                }
            }

            // 2. Commands.  3. Reactor ops scheduled by Observe(frame - 1).
            int inFirst = s->Input.First(frame);
            if (inFirst >= 0) RunFrom(s->Input, inFirst, frame, ref sink);
            int derFirst = s->Derived.First(frame);
            if (derFirst >= 0) RunFrom(s->Derived, derFirst, frame, ref sink);

            s->Next = frame + 1;
            s->Input.SetCurrent(s->Next);
            return FrameResult.Ok;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void RunFrom<TSink>(Journal journal, int node, uint frame, ref TSink sink) where TSink : struct, IOpSink
        {
            uint skip = 0;
            for (; node >= 0; node = journal.Next(node))
            {
                BondOp* op = journal.Op(node);
                switch (op->Kind)
                {
                    case OpKind.None:
                        break;
                    case OpKind.GrantOpen:
                        if (OpenGrant(op, frame)) s->Stats.GrantsOpened++;
                        else { skip = op->Grant; s->Stats.GrantsDropped++; }
                        break;
                    case OpKind.GrantClose:
                    {
                        int e = s->Ledger.Find(op->Grant);
                        if (e >= 0) CloseGrant(e, frame, op->Flags & OpFlags.Derived, ref sink);
                        break;
                    }
                    case OpKind.HeldEnd:
                        ApplyHeldEnd(op->Grant, op->TriggerSlot, frame, ref sink);
                        break;
                    default:
                        // A grant that could not be opened takes its effect ops with it.
                        if (op->Grant != 0 && op->Grant == skip) break;
                        Emit(op, ref sink);
                        break;
                }
            }
        }

        void Emit<TSink>(BondOp* op, ref TSink sink) where TSink : struct, IOpSink
        {
            BondOp copy = *op;   // the sink may not change the journal
            if (copy.IsMasked)
            {
                if (!s->Masks.IsLive(copy.Mask)) { s->Stats.BadMasks++; return; }
                sink.MaskedOp(ref copy, s->Masks.Words(copy.Mask), s->Masks.ChunkCount);
            }
            else
            {
                sink.Op(ref copy);
            }
            s->Stats.OpsOut++;
        }

        bool OpenGrant(BondOp* op, uint frame)
        {
            GrantKind kind = (GrantKind)op->A;
            if (op->A < (ushort)GrantKind.Stat || op->A > (ushort)GrantKind.Reactor) return false;
            if (op->Verb >= s->Tables.VerbCount) return false;
            uint expire = (uint)op->Amount;
            if (expire != 0 && expire <= frame) return false;                      // would never close
            if (kind == GrantKind.Reactor && !s->Reactors.IsDefined(op->B)) return false;
            bool masked = op->IsMasked;
            if (masked && !s->Masks.IsLive(op->Mask)) return false;

            Grant* onceArm = null;
            if (op->OwnerArmGrant != BondIds.NoGrant)
            {
                int owner = s->Ledger.Find(op->OwnerArmGrant);
                if (owner < 0 || kind == GrantKind.Reactor || expire != 0) return false;
                Grant* arm = s->Ledger.At(owner);
                if (!arm->Live || arm->Kind != GrantKind.Reactor) return false;
                ReactorFlags flags = s->Reactors.Def(arm->Amount)->Flags;
                if ((flags & ReactorFlags.Held) == 0) return false;
                if ((flags & ReactorFlags.Once) != 0)
                {
                    if (arm->HeldOnceAt != 0 && arm->HeldOnceAt != frame + 1) return false;
                    onceArm = arm;
                }
            }

            Grant g = default;
            g.Id = op->Grant;
            g.Born = frame;
            g.Expire = expire;
            g.Seq = op->Seq;
            g.Issuer = op->Issuer;
            g.Verb = op->Verb;
            g.Kind = kind;
            g.Depth = op->Depth;
            g.Mask = masked ? op->Mask : BondIds.NoMask;
            g.Target = op->Target;
            g.Source = op->Source;
            g.Amount = op->B;
            g.OwnerArmGrant = op->OwnerArmGrant;
            g.TriggerSlot = op->TriggerSlot;
            int entry;
            if (s->Ledger.FreeCount <= s->RetainedGrants || RetainedGrantId(g.Id) || !s->Ledger.Open(ref g, out entry)) return false;
            if (masked) s->Masks.AddRef(g.Mask);
            if (kind == GrantKind.Reactor && !s->Reactors.Arm(op->B, g.Id))
            {
                ReleaseGrantMasks release;
                release.Masks = s->Masks;
                s->Ledger.Drop(entry, ref release);
                return false;
            }
            if (onceArm != null)
            {
                onceArm->HeldOnceAt = frame + 1;
                onceArm->TriggerSlot = op->TriggerSlot;
            }
            return true;
        }

        /// <summary>Closes a grant: emits the op that takes the effect back, then leaves a tombstone.</summary>
        void CloseGrant<TSink>(int entry, uint frame, OpFlags extra, ref TSink sink) where TSink : struct, IOpSink
        {
            Grant* g = s->Ledger.At(entry);
            if (g->Id == 0 || !g->Live) return;
            if (g->Kind == GrantKind.Reactor && (s->Reactors.Def(g->Amount)->Flags & ReactorFlags.Held) != 0)
                CloseHeldGrants(g->Id, null, frame, extra, ref sink);
            CloseGrantEffect(entry, frame, extra, ref sink);
        }

        void CloseGrantEffect<TSink>(int entry, uint frame, OpFlags extra, ref TSink sink) where TSink : struct, IOpSink
        {
            Grant* g = s->Ledger.At(entry);
            VerbRow* row = s->Tables.Verbs + g->Verb;

            BondOp undo = default;
            undo.Frame = frame;
            undo.Issuer = g->Issuer;
            undo.Seq = g->Seq;
            undo.Verb = g->Verb;
            undo.Grant = g->Id;
            undo.Target = g->Target;
            undo.Source = g->Source;
            undo.Depth = g->Depth;
            undo.Mask = g->Mask;
            undo.Flags = OpFlags.Undo | extra | (g->Mask != BondIds.NoMask ? OpFlags.Masked : OpFlags.None);

            switch (g->Kind)
            {
                case GrantKind.Stat:
                    undo.Kind = OpKind.StatRemoveSource;
                    Emit(&undo, ref sink);
                    break;
                case GrantKind.Flag:
                    undo.Kind = OpKind.Send;
                    undo.A = BondOp.KindChannel(row->RecordKind, row->ChannelOff);
                    undo.Amount = g->Amount;
                    undo.B = 1;
                    Emit(&undo, ref sink);
                    break;
                case GrantKind.Host:
                    if (row->HostUndoKind >= OpKind.HostFirst)
                    {
                        undo.Kind = row->HostUndoKind;
                        undo.A = row->A;
                        undo.Amount = g->Amount;
                        Emit(&undo, ref sink);
                    }
                    break;
                case GrantKind.Reactor:
                    s->Reactors.Disarm(g->Amount, g->Id);
                    break;
            }
            s->Ledger.Close(entry, frame);
            s->Stats.GrantsClosed++;
        }

        void ApplyHeldEnd<TSink>(uint armGrant, uint triggerSlot, uint frame, ref TSink sink) where TSink : struct, IOpSink
        {
            int entry = s->Ledger.Find(armGrant);
            if (entry < 0) return;
            Grant* arm = s->Ledger.At(entry);
            if (!arm->Live || arm->Kind != GrantKind.Reactor) return;
            if (arm->HeldOnceAt != 0 && arm->TriggerSlot == triggerSlot)
                CloseGrant(entry, frame, OpFlags.Derived, ref sink);
            else
                CloseHeldGrants(armGrant, triggerSlot, frame, OpFlags.Derived, ref sink);
        }

        void CloseHeldGrants<TSink>(uint armGrant, uint? triggerSlot, uint frame, OpFlags flags, ref TSink sink)
            where TSink : struct, IOpSink
        {
            Ledger ledger = s->Ledger;
            int* entries = s->Scratch + s->Config.Grants;
            int count = 0;
            for (int entry = ledger.NextLive(0); entry >= 0; entry = ledger.NextLive(entry + 1))
            {
                Grant* grant = ledger.At(entry);
                if (grant->OwnerArmGrant == armGrant && (!triggerSlot.HasValue || grant->TriggerSlot == triggerSlot.Value))
                    entries[count++] = entry;
            }
            SortGrantsById(entries, count);
            for (int i = 0; i < count; i++)
                CloseGrantEffect(entries[i], frame, flags, ref sink);
        }

        // ---------------------------------------------------------------------------------
        //  Observe: reactors
        // ---------------------------------------------------------------------------------

        /// <summary>
        /// Looks at the edges of the frame that just ran and schedules reactor ops for the next frame.
        /// Edges must be in canonical order (Slot, Kind, Id, Other); see Edges.Sort.
        /// Cost: nothing when no reactor is armed; otherwise one hash probe per edge of a kind that has a
        /// listener, plus the work of the reactors that fire.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        FrameResult AbortObserveNotSorted(uint target, uint counterBefore, uint frame)
        {
            ReleaseOpMasks release;
            release.Masks = s->Masks;
            s->Derived.Truncate(target, ref release);
            s->GrantCounter[BondIds.ReactorIssuer] = counterBefore;
            s->Reactors.ClearFired(frame);
            return FrameResult.EdgesNotSorted;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FrameResult Observe<TReader>(uint frame, Edge* edges, int count, ref TReader reader)
            where TReader : struct, IStateReader
        {
            if (s->Started == 0 || frame + 1 != s->Next) return FrameResult.WrongFrame;
            if (s->Reactors.ArmedCount == 0 || count <= 0) return FrameResult.Ok;
            return ObserveActive(frame, edges, count, ref reader);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        FrameResult ObserveActive<TReader>(uint frame, Edge* edges, int count, ref TReader reader)
            where TReader : struct, IStateReader
        {
            Reactors reactors = s->Reactors;

            reactors.EnsureHot();
            uint target = frame + 1;
            uint counterBefore = s->GrantCounter[BondIds.ReactorIssuer];
            s->DerivedSeq = 0;
            byte kindMask = reactors.KindMask;
            ulong* edgeBits = reactors.EdgeBitsPtr;
            int* directStart = reactors.DirectStartPtr;
            ushort* directCount = reactors.DirectCountPtr;
            Reactors.HotArm* hot = reactors.HotPtr;
            ushort* overflowCount = reactors.OverflowCountPtr;

            for (int i = 0; i < count; i++)
            {
                Edge* e = edges + i;
                if (i > 0 && Edges.Compare(in *e, in e[-1]) < 0)
                    return AbortObserveNotSorted(target, counterBefore, frame);
                uint kind = (uint)e->Kind;
                if (kind - 1u >= (uint)(EdgeKind.Count - 1)) { s->Stats.BadEdges++; continue; }
                if (reactors.ListensForHeldEnd(e->Kind))
                    ScheduleHeldEnd(e, target);
                if ((kindMask & (1u << (int)kind)) == 0) continue;
                ushort id = e->Id;
                if (id < Reactors.DirectEdgeIds)
                {
                    if ((edgeBits[(kind << 2) + (id >> 6)] & (1UL << (id & 63))) == 0) continue;
                    int idx = ((int)kind << 8) + id;
                    int start = directStart[idx];
                    int end = start + directCount[idx];
                    for (int hIdx = start; hIdx < end; hIdx++)
                    {
                        Reactors.HotArm* ha = hot + hIdx;
                        if (!reactors.MatchesHot(ha, e->Slot, ref reader)) continue;
                        int depth = TaintDepth(e->Slot, frame, RuleForm.EdgeClass(ref s->Tables, e->Kind, id));
                        if (depth >= s->Config.MaxDepth) { s->Stats.Suppressed++; continue; }
                        FireMatch(reactors.Def(ha->Def), ha->Arm, e, frame, (byte)(depth + 1));
                    }
                }
                else
                {
                    if (overflowCount[kind] == 0) continue;
                    uint armKey = Reactors.KeyOf(e->Kind, id);
                    for (int arm = reactors.FirstArm(armKey); arm >= 0; arm = reactors.NextArm(arm))
                    {
                        if (reactors.ArmKey(arm) != armKey) continue;
                        ReactorDef* def = reactors.Def(reactors.ArmDef(arm));
                        if (!Reactors.Matches(def, e->Slot, ref reader)) continue;
                        int depth = TaintDepth(e->Slot, frame, RuleForm.EdgeClass(ref s->Tables, e->Kind, id));
                        if (depth >= s->Config.MaxDepth) { s->Stats.Suppressed++; continue; }
                        FireMatch(def, arm, e, frame, (byte)(depth + 1));
                    }
                }
            }
            return FrameResult.Ok;
        }

        void ScheduleHeldEnd(Edge* edge, uint targetFrame)
        {
            Reactors reactors = s->Reactors;
            uint key = Reactors.KeyOf(RuleForm.StartOf(edge->Kind), edge->Id);
            for (int arm = reactors.FirstArm(key); arm >= 0; arm = reactors.NextArm(arm))
            {
                if (reactors.ArmKey(arm) != key || (reactors.Def(reactors.ArmDef(arm))->Flags & ReactorFlags.Held) == 0)
                    continue;
                var close = new BondOp
                {
                    Frame = targetFrame,
                    Issuer = BondIds.ReactorIssuer,
                    Seq = s->DerivedSeq++,
                    Flags = OpFlags.Derived,
                    Kind = OpKind.HeldEnd,
                    Grant = reactors.ArmGrant(arm),
                    TriggerSlot = edge->Slot,
                    Target = BondIds.NoSlot,
                    Mask = BondIds.NoMask,
                };
                int weight = 0;
                if (AddDerived(&close, 1, &weight) != JournalAdd.Ok)
                    s->Stats.DerivedDropped++;
            }
        }

        void FireMatch(ReactorDef* def, int arm, Edge* edge, uint frame, byte depth)
        {
            bool once = (def->Flags & ReactorFlags.Once) != 0;
            uint armGrant = s->Reactors.ArmGrant(arm);
            bool held = (def->Flags & ReactorFlags.Held) != 0;
            if (once)
            {
                if (held && s->Ledger.At(s->Ledger.Find(armGrant))->HeldOnceAt != 0) return;
                if (!s->Reactors.MarkFired(arm, frame)) return;
            }

            uint firstSeq = s->DerivedSeq;
            uint firstCounter = s->GrantCounter[BondIds.ReactorIssuer];
            uint target = frame + 1;
            Effect* effects = &def->E0;
            for (int i = 0; i < def->EffectCount; i++)
                if (!Fire(effects + i, edge->Slot, edge->Other, depth, target, held ? armGrant : BondIds.NoGrant) && once)
                {
                    CancelOnceFire(target, firstSeq, firstCounter);
                    return;
                }

            if (once && !held)
            {
                var close = new BondOp
                {
                    Frame = target,
                    Issuer = BondIds.ReactorIssuer,
                    Seq = s->DerivedSeq++,
                    Flags = OpFlags.Derived,
                    Kind = OpKind.GrantClose,
                    Grant = armGrant,
                    Target = BondIds.NoSlot,
                    Mask = BondIds.NoMask,
                    Depth = depth,
                };
                int zero = 0;
                if (AddDerived(&close, 1, &zero) != JournalAdd.Ok)
                {
                    CancelOnceFire(target, firstSeq, firstCounter);
                    s->Stats.DerivedDropped++;
                    return;
                }
            }
            s->Stats.Fires++;
        }

        void CancelOnceFire(uint frame, uint firstSeq, uint firstCounter)
        {
            var release = new ReleaseOpMasks { Masks = s->Masks };
            for (uint seq = firstSeq; seq < s->DerivedSeq; seq++)
                s->Derived.RemoveCommand(frame, BondIds.ReactorIssuer, seq, ref release);
            s->DerivedSeq = firstSeq;
            s->GrantCounter[BondIds.ReactorIssuer] = firstCounter;
        }

        /// <summary>One reactor effect: the same lowering and the same limits as a command.</summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        bool Fire(Effect* fx, uint self, uint other, byte depth, uint targetFrame, uint ownerArmGrant)
        {
            if (!ReactorVerbOk(fx->Verb)) { s->Stats.DerivedRejected++; return true; }
            VerbRow* row = s->Tables.Verbs + fx->Verb;

            uint* targets = stackalloc uint[1];
            uint to = fx->To == EffectTo.Self ? self : other;
            int n = One(to, targets);
            if ((row->Flags & VerbFlags.NeedsTarget) != 0 && n == 0) { s->Stats.DerivedRejected++; return true; }
            if (n > row->MaxTargets) { s->Stats.DerivedRejected++; return true; }

            int amount, frames;
            if (Limits(row, fx->Amount != 0, fx->Amount, ownerArmGrant != BondIds.NoGrant || fx->Frames != 0, fx->Frames, out amount, out frames) != Reason.None)
            {
                s->Stats.DerivedRejected++;
                return true;
            }

            BondOp* ops = stackalloc BondOp[BondIds.MaxOpsPerCommand];
            int* weights = stackalloc int[BondIds.MaxOpsPerCommand];
            int* rel = stackalloc int[BondIds.MaxOpsPerCommand];
            OpBuffer buffer;
            buffer.Ops = ops; buffer.Weights = weights; buffer.Rel = rel; buffer.Count = 0;

            uint counterBefore = s->GrantCounter[BondIds.ReactorIssuer];
            uint source = (row->Flags & VerbFlags.SourceIsSpeaker) != 0 ? self : BondIds.NoSlot;
            uint firstGrant;
            int grants;
            bool more;
            bool hasArg0 = fx->Arg0 != 0 || row->Recipe == Recipe.ArmReactor;
            Reason why = Build(row, fx->Verb, BondIds.ReactorIssuer, source, amount, frames, hasArg0, fx->Arg0, 0,
                               targets, n, BondIds.NoMask, 0, null, depth, ref buffer, out firstGrant, out grants, out more);
            if (why != Reason.None || buffer.Count == 0)
            {
                s->GrantCounter[BondIds.ReactorIssuer] = counterBefore;
                if (why != Reason.None) s->Stats.DerivedRejected++;
                return true;
            }

            uint seq = s->DerivedSeq++;
            for (int i = 0; i < buffer.Count; i++)
            {
                ops[i].Seq = seq;
                ops[i].Frame = targetFrame;
                if (ops[i].Kind == OpKind.GrantOpen)
                {
                    ops[i].Amount = rel[i] == 0 ? 0 : (int)(targetFrame + (uint)rel[i]);
                    if (ownerArmGrant != BondIds.NoGrant)
                    {
                        ops[i].OwnerArmGrant = ownerArmGrant;
                        ops[i].TriggerSlot = self;
                    }
                }
            }
            if (AddDerived(ops, buffer.Count, weights) != JournalAdd.Ok)
            {
                s->GrantCounter[BondIds.ReactorIssuer] = counterBefore;
                s->Stats.DerivedDropped++;
                return false;
            }
            return true;
        }

        JournalAdd AddDerived(BondOp* ops, int count, int* weights)
        {
            Journal journal = s->Derived;
            if (s->RetainedDerivedOps > journal.Capacity - journal.Used - count) return JournalAdd.Full;
            return journal.AddCommand(ops, count, weights);
        }

        // ---------------------------------------------------------------------------------
        //  The depth cap.
        //
        //  A reactor op that lands on a slot at frame F "marks" that slot for DepthFrames frames. An edge on
        //  a marked slot inherits the mark's depth, and a reactor that fires on it writes depth + 1. At
        //  MaxDepth the fire is cut. So a chain reactor -> sv -> edge -> reactor -> ... on one slot stops
        //  after MaxDepth hops, whatever the pack does in between.
        //
        //  A mark carries the edge classes its verb can raise (VerbRow.Causes). An edge inherits a mark only
        //  if the mark's verb can raise that edge. A verb that says nothing about its causes marks every
        //  edge, which is always safe: then a unit that triggers a rule on several frames in a row is cut
        //  after MaxDepth fires even when nothing loops. With causes filled in, only real chains are cut:
        //  the depth of a fire is the length of the longest chain of (rule, verb, edge class) hops that ends
        //  in it. RuleForm.Feeds is that hop; RuleForm.ChainWith and Bond.Author's Loops.Check walk the same
        //  hops ahead of time. So when they say "the longest chain is N" and N is at most MaxDepth, the cap
        //  never cuts anything.
        //
        //  The marks are not stored state. They are read from the derived journal, which is kept for the
        //  whole rewind window, through a small per-frame cache. So the cap is exact under rewind.
        // ---------------------------------------------------------------------------------

        /// <summary>
        /// The edge classes a reactor op can raise while its mark lives. The end of a timed grant counts
        /// only when it ends inside the mark's window; a later end starts a new chain (see Loops: "slow").
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        ulong CausesOf(BondOp* op)
        {
            if (op->Verb >= s->Tables.VerbCount) return ulong.MaxValue;
            VerbRow* row = s->Tables.Verbs + op->Verb;
            if ((row->Flags & VerbFlags.CausesKnown) == 0) return ulong.MaxValue;
            ulong causes = row->Causes;
            if (op->Kind == OpKind.GrantOpen && op->Amount != 0 && (uint)op->Amount - op->Frame < s->Config.DepthFrames)
                causes |= row->CausesAtClose;
            return causes;
        }

        int TaintDepth(uint slot, uint frame, int edgeClass)
        {
            int depth = 0;
            for (uint k = 0; k < s->Config.DepthFrames && k <= frame; k++)
            {
                uint f = frame - k;
                if (s->Derived.CountAt(f) == 0) continue;
                int table = (int)(f & (uint)(s->TaintFrames - 1));
                if (s->TaintTag[table] != f + 1) BuildTaint(table, f);
                int d = s->TaintWide[table].DepthFor(edgeClass);
                TaintEntry* entries = s->Taint + (long)table * s->TaintCap;
                int mask = s->TaintCap - 1;
                for (int i = (int)(Hash64.Mix(slot) & (ulong)mask); entries[i].SlotPlus1 != 0; i = (i + 1) & mask)
                {
                    if (entries[i].SlotPlus1 != slot + 1) continue;
                    int own = entries[i].DepthFor(edgeClass);
                    if (own > d) d = own;
                    break;
                }
                if (d > depth) depth = d;
            }
            return depth;
        }

        void BuildTaint(int table, uint frame)
        {
            TaintEntry* entries = s->Taint + (long)table * s->TaintCap;
            Mem.Clear(entries, (long)s->TaintCap * sizeof(TaintEntry));
            int mask = s->TaintCap - 1;
            int used = 0;
            TaintEntry* everywhere = s->TaintWide + table;
            *everywhere = default;
            Journal derived = s->Derived;
            for (int node = derived.First(frame); node >= 0; node = derived.Next(node))
            {
                BondOp* op = derived.Op(node);
                ulong causes = CausesOf(op);
                if (causes == 0) continue;                               // this verb raises no edge: it continues no chain
                bool wide = op->IsMasked;
                if (!wide && op->Target == BondIds.NoSlot) continue;
                if (!wide)
                {
                    int i = (int)(Hash64.Mix(op->Target) & (ulong)mask);
                    while (entries[i].SlotPlus1 != 0 && entries[i].SlotPlus1 != op->Target + 1) i = (i + 1) & mask;
                    if (entries[i].SlotPlus1 == 0)
                    {
                        if (used >= s->TaintCap / 2) wide = true;       // stay sparse; fall back to the frame-wide mark
                        else { entries[i].SlotPlus1 = op->Target + 1; used++; }
                    }
                    if (!wide) entries[i].Mark(causes, op->Depth);
                }
                if (wide) everywhere->Mark(causes, op->Depth);
            }
            s->TaintTag[table] = frame + 1;
        }

        // ---------------------------------------------------------------------------------
        //  Rewind
        // ---------------------------------------------------------------------------------

        public bool CanRewind(uint frame)
        {
            if (s->Started == 0 || frame > s->Next) return false;
            if (frame == s->Next) return true;
            if (frame < s->First || frame < s->Input.BaseFrame) return false;
            uint oldestMark = frame > s->First + s->Config.DepthFrames - 1u ? frame - (s->Config.DepthFrames - 1u) : s->First;
            return oldestMark >= s->Derived.BaseFrame;
        }

        /// <summary>
        /// Puts the Bond back to the start of a frame, to match a rewind of the simulation. Commands stay
        /// in the journal and are applied again as the frames run again. Reactor ops after that frame are
        /// dropped and made again. Returns false when the frame is outside the rewind window.
        /// </summary>
        public bool Rewind(uint frame)
        {
            if (!CanRewind(frame)) return false;
            if (frame == s->Next) return true;

            ReleaseGrantMasks grantMasks;
            grantMasks.Masks = s->Masks;
            s->Ledger.Rewind(frame, ref grantMasks);

            // The armed set is a function of the live reactor grants. Rebuild it.
            if (s->Reactors.ArmedCount != 0 || s->Ledger.LiveReactors != 0)
            {
                s->Reactors.DisarmAll();
                Ledger ledger = s->Ledger;
                for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
                {
                    Grant* g = ledger.At(e);
                    if (g->Kind != GrantKind.Reactor) continue;
                    if (g->HeldOnceAt > frame)
                    {
                        g->HeldOnceAt = 0;
                        g->TriggerSlot = 0;
                    }
                    s->Reactors.Arm(g->Amount, g->Id);
                }
            }

            // Reactor ops for `frame` came from Observe(frame - 1), which is still history. Later ones are not.
            ReleaseOpMasks release;
            release.Masks = s->Masks;
            s->Derived.Truncate(frame + 1, ref release);
            for (int i = 0; i < s->TaintFrames; i++)
                if (s->TaintTag[i] != 0 && s->TaintTag[i] - 1 > frame) s->TaintTag[i] = 0;

            s->GrantCounter[BondIds.ReactorIssuer] = s->ReactorCounterAt[frame & (uint)(s->Config.Window - 1)];
            s->RetainedDerivedOps = 0;
            s->RetainedGrants = 0;
            for (uint f = frame; f < s->FurthestApplied; f++)
            {
                FrameReleases releases = s->Releases[f & (uint)(s->Config.Window - 1)];
                s->RetainedDerivedOps += releases.DerivedOps;
                s->RetainedGrants += releases.Grants;
            }
            s->Input.SetCurrent(frame);
            s->Derived.SetCurrent(frame);
            s->Next = frame;
            return true;
        }

        // ---------------------------------------------------------------------------------
        //  Reading
        // ---------------------------------------------------------------------------------

        public int CopyInputFrame(uint frame, BondOp* destination, int max) { return s->Input.CopyFrame(frame, destination, max); }

        /// <summary>
        /// A hash of the Bond's simulation-side state: live grants, armed reactors, the reactor grant counter.
        /// It does not depend on memory layout. Two machines in sync have the same value at the same frame.
        /// </summary>
        public ulong StateHash()
        {
            ulong sum = 0;
            Ledger ledger = s->Ledger;
            for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
            {
                Grant* g = ledger.At(e);
                ulong x = Hash64.Mix(g->Id);
                x = Hash64.Mix(x ^ g->Born);
                x = Hash64.Mix(x ^ g->Expire);
                x = Hash64.Mix(x ^ g->Seq);
                x = Hash64.Mix(x ^ g->Target);
                x = Hash64.Mix(x ^ g->Source);
                x = Hash64.Mix(x ^ (uint)g->Amount);
                x = Hash64.Mix(x ^ ((ulong)g->Issuer << 32 | (ulong)g->Verb << 16 | (ulong)g->Kind << 8 | g->Depth));
                if (g->OwnerArmGrant != BondIds.NoGrant)
                    x = Hash64.Mix(x ^ ((ulong)g->OwnerArmGrant << 32 | g->TriggerSlot));
                if (g->HeldOnceAt != 0)
                    x = Hash64.Mix(x ^ ((ulong)g->HeldOnceAt << 32 | g->TriggerSlot));
                sum += x;   // a sum, so the order of entries does not matter
            }
            sum = Hash64.Mix(sum ^ (ulong)ledger.LiveCount);
            sum = Hash64.Mix(sum ^ (ulong)s->Reactors.ArmedCount);
            sum = Hash64.Mix(sum ^ s->GrantCounter[BondIds.ReactorIssuer]);
            return sum;
        }
    }

    /// <summary>Helpers for edge lists.</summary>
    public static unsafe class Edges
    {
        /// <summary>
        /// Stable merge sort by Slot, Kind, Id, Other. scratch must hold count edges. Use it when the host's event
        /// list is deterministic as a set but not in a fixed order.
        /// </summary>
        public static void Sort(Edge* edges, int count, Edge* scratch)
        {
            if (count < 2) return;
            int split = SortedEnd(edges, 0, count);
            if (split == count) return;
            if (SortedEnd(edges, split, count) == count)
            {
                Merge(edges, scratch, 0, split, count);
                Mem.Copy(edges, scratch, (long)count * sizeof(Edge));
                return;
            }
            Edge* from = edges;
            Edge* to = scratch;
            for (int width = 1; width < count; width *= 2)
            {
                for (int lo = 0; lo < count; lo += 2 * width)
                {
                    int mid = lo + width < count ? lo + width : count;
                    int hi = lo + 2 * width < count ? lo + 2 * width : count;
                    Merge(from, to, lo, mid, hi);
                }
                Edge* swap = from; from = to; to = swap;
            }
            if (from != edges) Mem.Copy(edges, from, (long)count * sizeof(Edge));
        }

        static void Merge(Edge* from, Edge* to, int lo, int mid, int hi)
        {
            int a = lo, b = mid, o = lo;
            while (a < mid && b < hi) to[o++] = Compare(in from[b], in from[a]) < 0 ? from[b++] : from[a++];
            while (a < mid) to[o++] = from[a++];
            while (b < hi) to[o++] = from[b++];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Compare(in Edge left, in Edge right)
        {
            ulong leftKey = ((ulong)left.Slot << 24) | ((ulong)left.Kind << 16) | left.Id;
            ulong rightKey = ((ulong)right.Slot << 24) | ((ulong)right.Kind << 16) | right.Id;
            if (leftKey != rightKey) return leftKey < rightKey ? -1 : 1;
            return left.Other.CompareTo(right.Other);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSorted(Edge* edges, int count)
            => SortedEnd(edges, 0, count) == count;

        static int SortedEnd(Edge* edges, int start, int count)
        {
            for (int i = start + 1; i < count; i++)
                if (Compare(in edges[i], in edges[i - 1]) < 0) return i;
            return count;
        }
    }
}
