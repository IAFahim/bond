using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    public enum RuleReason : byte
    {
        None = 0,
        NoTrigger = 1,           // nothing said "when"
        TwoTriggers = 2,         // a rule has one trigger; "or" is two rules
        NoEffect = 3,
        TooManyConditions = 4,
        TooManyEffects = 5,
        BadTrigger = 6,
        BadCondition = 7,
        BadEffect = 8,           // unknown verb, or a verb a rule may not use
        BadClass = 9,
        BadAmount = 10,          // outside the verb's limits
        BadDuration = 11,
        NeverTrue = 12,          // the conditions contradict each other: the rule could never fire
        HoldNeedsAnEnd = 13,     // "while" needs a trigger that ends: an event, a clip, an area
        HoldNeedsAGrant = 14,    // "while" needs effects that can be taken back, with no duration of their own
        HoldNeedsARevoke = 15,   // "while": the verb table has no revoke verb for one of the effects
        NothingToUndo = 16,
        Malformed = 17,
    }

    /// <summary>How long, or how often.</summary>
    public enum Hold : byte
    {
        Unset = 0,       // nothing said: every time the trigger happens
        EveryTime = 1,
        Once = 2,        // the first time only
        While = 3,       // until the trigger ends (two reactors: one grants, one takes back)
        Frames = 4,      // each effect lasts this many frames
    }

    /// <summary>What the sentences so far left open. The read-back shows it; a person or a default closes it.</summary>
    [Flags]
    public enum RuleOpen : byte
    {
        None = 0,
        Trigger = 1,     // no "when" yet
        Effect = 2,      // no "then" yet
        Who = 4,         // nothing said about who: it applies to every unit
        Hold = 8,        // an effect that stays until revoked, and nothing said about how long
    }

    /// <summary>The result of RuleDraft.Build: one reactor, or two for "while".</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct RuleSet
    {
        public int Count;
        public ReactorDef On;
        public ReactorDef Off;     // Count == 2: takes the grants back when the trigger ends
        public ulong Hash;         // the same rule said in another order has the same hash
    }

    /// <summary>
    /// A rule being said, one clause at a time. Needle emits flat calls (rule_when, rule_if_value,
    /// rule_if_has, rule_then, rule_for); the generated handler turns each into one method call here.
    /// The draft is a plain value: keep one per speaker. Nothing here touches the simulation. A rule goes
    /// live only when the built definition is armed through Admit, like any other command.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public unsafe struct RuleDraft
    {
        const byte StepWhen = 1, StepIf = 2, StepThen = 3, StepFor = 4, StepHold = 5;
        const int MaxSteps = 12;

        public ReactorDef Def;
        public Hold Hold;
        public byte HasTrigger;
        public byte HasClass;
        public byte Steps;
        public int HoldFrames;
        fixed byte history[MaxSteps];

        public void Clear() { this = default; }

        void Push(byte step) { if (Steps < MaxSteps) history[Steps++] = step; }

        void MoveToTop(byte step)
        {
            int at = Steps - 1;
            while (at >= 0 && history[at] != step) at--;
            if (at < 0) { Push(step); return; }
            for (int i = at; i < Steps - 1; i++) history[i] = history[i + 1];
            history[Steps - 1] = step;
        }

        // ------------------------------------------------------------------ rule_when

        public RuleReason When(EdgeKind kind, ushort id)
        {
            if (kind == EdgeKind.None || kind >= EdgeKind.Count) return RuleReason.BadTrigger;
            if (HasTrigger != 0) return Def.Edge == kind && Def.EdgeId == id ? RuleReason.None : RuleReason.TwoTriggers;
            Def.Edge = kind; Def.EdgeId = id; HasTrigger = 1;
            Push(StepWhen);
            return RuleReason.None;
        }

        // ------------------------------------------------------------------ rule_if_*

        public RuleReason If(Cond c)
        {
            if (c.Op > Cmp.Ne) return RuleReason.BadCondition;
            if (c.Form != CondForm.ValueConst && c.Form != CondForm.ValueRatio && c.Form != CondForm.Level) return RuleReason.BadCondition;
            if (c.Form == CondForm.ValueRatio && c.Den <= 0) return RuleReason.BadCondition;
            fixed (Cond* conds = &Def.C0)
            {
                for (int i = 0; i < Def.CondCount; i++)
                    if (RuleForm.SameBytes(&conds[i], &c, sizeof(Cond))) return RuleReason.None;      // said twice
                if (Def.CondCount >= 4) return RuleReason.TooManyConditions;
                conds[Def.CondCount++] = c;
            }
            Push(StepIf);
            return RuleReason.None;
        }

        /// <summary>"Health below 20".</summary>
        public RuleReason IfValue(ushort lane, Cmp op, int value) { return If(Cond.Value(lane, op, value)); }

        /// <summary>"Health below 20 percent of MaxHealth".</summary>
        public RuleReason IfPercent(ushort lane, Cmp op, int percent, ushort ofLane) { return If(Cond.Ratio(lane, op, percent, 100, ofLane)); }

        public RuleReason IfRatio(ushort lane, Cmp op, int num, int den, ushort ofLane) { return If(Cond.Ratio(lane, op, num, den, ofLane)); }

        /// <summary>"is sliding", "is in the area": a level the simulation keeps.</summary>
        public RuleReason IfLevel(ushort eventId, bool on = true) { return If(Cond.Level(eventId, on)); }

        /// <summary>"has this weapon": a card or flag kept as a counter.</summary>
        public RuleReason IfHas(ushort lane, bool has = true) { return If(Cond.Value(lane, has ? Cmp.Gt : Cmp.Le, 0)); }

        // ------------------------------------------------------------------ rule_then

        public RuleReason Then(ushort verb, int amount = 0, int frames = 0, EffectTo to = EffectTo.Self, uint arg0 = 0)
        {
            if (to > EffectTo.Other) return RuleReason.BadEffect;
            if (frames < 0) return RuleReason.BadDuration;
            if (Def.EffectCount >= 4) return RuleReason.TooManyEffects;
            fixed (Effect* effects = &Def.E0) effects[Def.EffectCount++] = new Effect(verb, amount, frames, to, arg0);
            Push(StepThen);
            return RuleReason.None;
        }

        // ------------------------------------------------------------------ rule_for

        /// <summary>Who the rule is for: one unit, a template, or the holders of a card or flag.</summary>
        public RuleReason For(ClassKind cls, uint arg = 0)
        {
            if (cls > ClassKind.Holds) return RuleReason.BadClass;
            if (cls == ClassKind.Holds && arg > ushort.MaxValue) return RuleReason.BadClass;
            Def.Class = cls; Def.ClassArg = cls == ClassKind.Any ? 0 : arg;
            HasClass = 1;
            MoveToTop(StepFor);
            return RuleReason.None;
        }

        public RuleReason HoldAs(Hold hold, int frames = 0)
        {
            if (hold == Hold.Unset || hold > Hold.Frames) return RuleReason.BadDuration;
            if (hold == Hold.Frames && frames <= 0) return RuleReason.BadDuration;
            MoveToTop(StepHold);
            Hold = hold; HoldFrames = hold == Hold.Frames ? frames : 0;
            return RuleReason.None;
        }

        /// <summary>"No, not that": takes back the last clause.</summary>
        public RuleReason UndoLast()
        {
            if (Steps == 0) return RuleReason.NothingToUndo;
            switch (history[--Steps])
            {
                case StepWhen: HasTrigger = 0; Def.Edge = EdgeKind.None; Def.EdgeId = 0; break;
                case StepIf: fixed (Cond* conds = &Def.C0) conds[--Def.CondCount] = default; break;
                case StepThen: fixed (Effect* effects = &Def.E0) effects[--Def.EffectCount] = default; break;
                case StepFor: HasClass = 0; Def.Class = ClassKind.Any; Def.ClassArg = 0; break;
                default: Hold = Hold.Unset; HoldFrames = 0; break;
            }
            return RuleReason.None;
        }

        /// <summary>What is still open. Trigger and Effect must be closed before Build; the others have defaults.</summary>
        public RuleOpen Open(ref BondTables tables)
        {
            RuleOpen open = RuleOpen.None;
            if (HasTrigger == 0) open |= RuleOpen.Trigger;
            if (Def.EffectCount == 0) open |= RuleOpen.Effect;
            if (HasClass == 0) open |= RuleOpen.Who;
            if (Hold == Hold.Unset)
            {
                fixed (Effect* effects = &Def.E0)
                {
                    for (int i = 0; i < Def.EffectCount; i++)
                    {
                        if (effects[i].Frames != 0 || effects[i].Verb >= tables.VerbCount) continue;
                        VerbRow* row = tables.Verbs + effects[i].Verb;
                        if (RuleForm.IsGrant(row->Recipe) && row->DefaultFrames == 0) open |= RuleOpen.Hold;
                    }
                }
            }
            return open;
        }

        // ------------------------------------------------------------------ build

        /// <summary>
        /// Checks the draft against the verb table and writes it in canonical form. The draft is not changed,
        /// so on an error the speaker can fix one clause and build again.
        /// </summary>
        public RuleReason Build(ref BondTables tables, out RuleSet rules)
        {
            rules = default;
            if (HasTrigger == 0) return RuleReason.NoTrigger;
            if (Def.EffectCount == 0) return RuleReason.NoEffect;

            ReactorDef on = Def;
            ReactorDef off = default;
            bool pair = false;
            Effect* fx = &on.E0;

            if (Hold == Hold.Once) on.Flags |= ReactorFlags.Once;

            if (Hold == Hold.Frames)
            {
                int timed = 0;
                for (int i = 0; i < on.EffectCount; i++)
                {
                    if (fx[i].Verb >= tables.VerbCount) return RuleReason.BadEffect;
                    VerbRow* row = tables.Verbs + fx[i].Verb;
                    if (fx[i].Frames != 0) { timed++; continue; }
                    if (!RuleForm.IsGrant(row->Recipe) || row->MaxFrames <= 0) continue;     // an instant effect: nothing to time
                    fx[i].Frames = HoldFrames;
                    timed++;
                }
                if (timed == 0) return RuleReason.BadDuration;
            }

            if (Hold == Hold.While)
            {
                EdgeKind end = RuleForm.EndOf(on.Edge);
                if (end == EdgeKind.None) return RuleReason.HoldNeedsAnEnd;
                on.Flags |= ReactorFlags.Held;
                off.Edge = end; off.EdgeId = on.EdgeId;
                if (on.Class != ClassKind.Holds) { off.Class = on.Class; off.ClassArg = on.ClassArg; }
                Effect* offFx = &off.E0;
                for (int i = 0; i < on.EffectCount; i++)
                {
                    if (fx[i].Verb >= tables.VerbCount) return RuleReason.BadEffect;
                    Recipe recipe = tables.Verbs[fx[i].Verb].Recipe;
                    if (fx[i].Frames != 0 || (recipe != Recipe.StatGrant && recipe != Recipe.FlagGrant && recipe != Recipe.HostGrant))
                        return RuleReason.HoldNeedsAGrant;
                    int revoke = RuleForm.FindRevoke(ref tables, fx[i].Verb);
                    if (revoke < 0) return RuleReason.HoldNeedsARevoke;
                    Effect undo = new Effect((ushort)revoke, 0, 0, fx[i].To);
                    bool seen = false;
                    for (int k = 0; k < off.EffectCount; k++) if (RuleForm.SameBytes(&offFx[k], &undo, sizeof(Effect))) seen = true;
                    if (!seen) offFx[off.EffectCount++] = undo;
                }
                pair = true;
            }

            for (int i = 0; i < on.EffectCount; i++)
            {
                RuleReason why = RuleForm.FromReason(BondLoop.CheckEffect(ref tables, ref fx[i]));
                if (why != RuleReason.None) return why;
            }
            RuleReason form = RuleForm.Canonical(ref on);
            if (form != RuleReason.None) return form;
            if (pair)
            {
                Effect* offFx = &off.E0;
                for (int i = 0; i < off.EffectCount; i++)
                    if (BondLoop.CheckEffect(ref tables, ref offFx[i]) != Reason.None) return RuleReason.HoldNeedsARevoke;
                form = RuleForm.Canonical(ref off);
                if (form != RuleReason.None) return form;
            }

            rules.Count = pair ? 2 : 1;
            rules.On = on;
            rules.Off = off;
            rules.Hash = RuleForm.Hash(ref on);
            if (pair) rules.Hash = Hash64.Mix(rules.Hash ^ (RuleForm.Hash(ref off) * Hash64.Prime));
            return RuleReason.None;
        }
    }

    /// <summary>
    /// The canonical form of a rule. Two definitions that say the same thing in a different order, with an
    /// unreduced fraction, or with "at most 4" for "below 5", come out as the same bytes. That gives a rule
    /// an identity: "you already have this rule" is a hash compare, and a replica can check that it holds
    /// the same rule as the machine that sent it.
    ///
    /// Canonical never changes which states a rule fires in (tested against brute force), and it finds the
    /// contradictions that need no solver: "below 5 and above 7", "in X and not in X".
    /// </summary>
    public static unsafe class RuleForm
    {
        public static bool IsGrant(Recipe recipe)
        {
            return recipe == Recipe.StatGrant || recipe == Recipe.FlagGrant || recipe == Recipe.HostGrant || recipe == Recipe.ArmReactor;
        }

        /// <summary>The edge that ends what this edge starts, or None.</summary>
        public static EdgeKind EndOf(EdgeKind start)
        {
            switch (start)
            {
                case EdgeKind.EventEnter: return EdgeKind.EventLeave;
                case EdgeKind.ClipStart: return EdgeKind.ClipEnd;
                case EdgeKind.AreaEnter: return EdgeKind.AreaLeave;
                default: return EdgeKind.None;
            }
        }

        /// <summary>
        /// The verb a rule uses to take back the grants of another verb: a Revoke verb for exactly that verb
        /// that rules may use. One that closes only the rule issuer's own grants is preferred, so the end of
        /// a rule does not remove what a player was given by hand. Lowest id wins. -1: none.
        /// </summary>
        public static int FindRevoke(ref BondTables tables, ushort verb)
        {
            int cls = tables.IssuerClass[BondIds.ReactorIssuer] & 15;
            int best = -1;
            bool bestOwn = false;
            for (int v = 0; v < tables.VerbCount; v++)
            {
                VerbRow* row = tables.Verbs + v;
                if (row->Recipe != Recipe.Revoke || row->RevokesVerb != verb) continue;
                if (((row->IssuerClasses >> cls) & 1) == 0) continue;
                bool own = (row->Flags & VerbFlags.OwnOnly) != 0;
                if (best < 0 || (own && !bestOwn)) { best = v; bestOwn = own; }
            }
            return best;
        }

        public static RuleReason FromReason(Reason reason)
        {
            switch (reason)
            {
                case Reason.None: return RuleReason.None;
                case Reason.AmountOutOfRange:
                case Reason.ZeroAmount: return RuleReason.BadAmount;
                case Reason.DurationNotAllowed:
                case Reason.DurationOutOfRange: return RuleReason.BadDuration;
                default: return RuleReason.BadEffect;
            }
        }

        public static bool SameBytes(void* a, void* b, int count)
        {
            byte* x = (byte*)a, y = (byte*)b;
            for (int i = 0; i < count; i++) if (x[i] != y[i]) return false;
            return true;
        }

        /// <summary>Equal canonical forms. Call Canonical on both first.</summary>
        public static bool Same(ref ReactorDef a, ref ReactorDef b)
        {
            fixed (ReactorDef* x = &a) fixed (ReactorDef* y = &b) return SameBytes(x, y, sizeof(ReactorDef));
        }

        /// <summary>The identity of a canonical definition. Never 0.</summary>
        public static ulong Hash(ref ReactorDef canonical)
        {
            fixed (ReactorDef* d = &canonical)
            {
                ulong h = Hash64.Mix(Hash64.Bytes((byte*)d, sizeof(ReactorDef), Hash64.Offset));
                return h == 0 ? 1 : h;
            }
        }

        /// <summary>The id of a stored definition with exactly these bytes, or -1.</summary>
        public static int Find(Reactors reactors, ref ReactorDef canonical)
        {
            fixed (ReactorDef* d = &canonical)
            {
                for (int id = 0; id < reactors.DefCapacity; id++)
                    if (reactors.IsDefined(id) && SameBytes(reactors.Def(id), d, sizeof(ReactorDef))) return id;
            }
            return -1;
        }

        /// <summary>
        /// One of 64 classes for an edge, or -1 for an edge that no verb raises. VerbRow.Causes is a set of
        /// these. Two edges may share a class; that only makes the depth cap more careful, never less.
        /// </summary>
        public static int EdgeClass(ref BondTables tables, EdgeKind kind, ushort id)
        {
            uint key = Reactors.KeyOf(kind, id);
            if (tables.CausedEdges == null) return (int)(Hash64.Mix(key) & 63);
            int lo = 0, hi = tables.CausedEdgeCount - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                uint k = tables.CausedEdges[mid];
                if (k == key) return mid & 63;
                if (k < key) lo = mid + 1; else hi = mid - 1;
            }
            return -1;
        }

        /// <summary>The class as a bit. 0 for an edge that no verb raises.</summary>
        public static ulong EdgeBit(ref BondTables tables, EdgeKind kind, ushort id)
        {
            int cls = EdgeClass(ref tables, kind, id);
            return cls < 0 ? 0 : 1UL << cls;
        }

        /// <summary>
        /// The edge classes one effect can raise. soon: within depthFrames frames of the fire, which is as
        /// long as the fire's mark lives. Otherwise: only later, when a timed grant ends after that.
        /// A verb that does not say what it causes counts as "any edge, soon".
        /// </summary>
        public static ulong CausesOf(ref BondTables tables, ref Effect fx, int depthFrames, bool soon)
        {
            if (fx.Verb >= tables.VerbCount) return soon ? ulong.MaxValue : 0;
            VerbRow* row = tables.Verbs + fx.Verb;
            if ((row->Flags & VerbFlags.CausesKnown) == 0) return soon ? ulong.MaxValue : 0;
            int frames = fx.Frames != 0 ? fx.Frames : row->DefaultFrames;
            bool timed = frames > 0 && IsGrant(row->Recipe);
            bool endsSoon = timed && frames < depthFrames;
            if (soon) return endsSoon ? row->Causes | row->CausesAtClose : row->Causes;
            return timed && !endsSoon ? row->CausesAtClose : 0;
        }

        static bool Hop(ref ReactorDef a, ref ReactorDef b, ref BondTables tables, int depthFrames, bool soon)
        {
            ulong trigger = EdgeBit(ref tables, b.Edge, b.EdgeId);
            bool apart = (a.Class == ClassKind.Unit && b.Class == ClassKind.Unit && a.ClassArg != b.ClassArg)
                      || (a.Class == ClassKind.Template && b.Class == ClassKind.Template && a.ClassArg != b.ClassArg);
            fixed (Effect* effects = &a.E0)
            {
                for (int i = 0; i < a.EffectCount && i < 4; i++)
                {
                    // "Any" (all bits) also reaches an edge that has no class: that is how the marks work too.
                    ulong causes = CausesOf(ref tables, ref effects[i], depthFrames, soon);
                    if (causes != ulong.MaxValue && (causes & trigger) == 0) continue;
                    if (effects[i].To == EffectTo.Self && apart) continue;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Can a fire of rule a lead to a fire of rule b while a's mark still lives? True when one of a's
        /// effects is a verb that can raise b's trigger, unless the effect lands on the unit itself and the
        /// two rules are for different units or templates. This is the hop the depth cap follows at run
        /// time, so every chain the cap can count is a path of Feeds hops. depthFrames: BondConfig.DepthFrames.
        /// </summary>
        public static bool Feeds(ref ReactorDef a, ref ReactorDef b, ref BondTables tables, int depthFrames)
        {
            return Hop(ref a, ref b, ref tables, depthFrames, true);
        }

        /// <summary>
        /// Can a fire of a lead to a fire of b only later: when a timed effect of a ends, depthFrames or
        /// more frames on? The cap does not follow this hop. A loop through one is a pulse that repeats.
        /// </summary>
        public static bool FeedsLater(ref ReactorDef a, ref ReactorDef b, ref BondTables tables, int depthFrames)
        {
            return Hop(ref a, ref b, ref tables, depthFrames, false);
        }

        /// <summary>
        /// The longest chain of fires that goes through a new rule, if it were added to the stored ones:
        /// 1 when it neither feeds nor is fed. -1 when it would close a loop, or when a loop is already on
        /// its chain. A chain of at most MaxDepth fires is never cut by the depth cap. Cold path (a rule is
        /// being defined): about n * n hop tests for n stored rules, no allocation. Also -1 for a rule
        /// table of more than 2048 definitions (the work arrays live on the stack).
        /// </summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        public static int ChainWith(Reactors reactors, ref ReactorDef added, ref BondTables tables, int depthFrames)
        {
            int n = reactors.DefCapacity;
            if (n > 2048) return -1;
            fixed (ReactorDef* d = &added)
            {
                ulong dTrig = EdgeBit(ref tables, d->Edge, d->EdgeId);
                byte dCls = (byte)d->Class;
                uint dArg = d->ClassArg;
                ulong dSa = 0, dSs = 0;
                byte dWild = 0;
                Effect* dfx = &d->E0;
                for (int e = 0; e < d->EffectCount; e++)
                {
                    ulong c = CausesOf(ref tables, ref dfx[e], depthFrames, true);
                    if (dfx[e].To == EffectTo.Self)
                    {
                        dSs |= c;
                        if (c == ulong.MaxValue) dWild |= 2;
                    }
                    else
                    {
                        dSa |= c;
                        if (c == ulong.MaxValue) dWild |= 1;
                    }
                }
                if ((dWild & 3) != 0 || ((dSa | dSs) & dTrig) != 0) return -1;

                int* active = stackalloc int[n];
                ulong* trig = stackalloc ulong[n];
                ulong* soonAny = stackalloc ulong[n];
                ulong* soonSame = stackalloc ulong[n];
                byte* wild = stackalloc byte[n];
                byte* cls = stackalloc byte[n];
                uint* arg = stackalloc uint[n];
                int m = 0;
                for (int i = 0; i < n; i++)
                {
                    if (!reactors.IsDefined(i)) continue;
                    ReactorDef* r = reactors.Def(i);
                    active[m] = i;
                    trig[m] = EdgeBit(ref tables, r->Edge, r->EdgeId);
                    cls[m] = (byte)r->Class;
                    arg[m] = r->ClassArg;
                    ulong sa = 0, ss = 0;
                    byte w = 0;
                    Effect* rfx = &r->E0;
                    for (int e = 0; e < r->EffectCount; e++)
                    {
                        ulong c = CausesOf(ref tables, ref rfx[e], depthFrames, true);
                        if (rfx[e].To == EffectTo.Self)
                        {
                            ss |= c;
                            if (c == ulong.MaxValue) w |= 2;
                        }
                        else
                        {
                            sa |= c;
                            if (c == ulong.MaxValue) w |= 1;
                        }
                    }
                    soonAny[m] = sa;
                    soonSame[m] = ss;
                    wild[m] = w;
                    m++;
                }
                if (m == 0) return 1;

                int* up = stackalloc int[m];
                int* down = stackalloc int[m];
                byte* open = stackalloc byte[m];
                for (int i = 0; i < m; i++) { up[i] = 0; down[i] = 0; open[i] = 0; }

                ulong dAll = dSa | dSs;
                int before = 0, after = 0;
                for (int i = 0; i < m; i++)
                {
                    byte wi = wild[i];
                    ulong iAll = soonAny[i] | soonSame[i];
                    if (wi == 0 && (iAll & dTrig) == 0) continue;
                    bool feedsD = (wi & 1) != 0 || (soonAny[i] & dTrig) != 0
                               || (((wi & 2) != 0 || (soonSame[i] & dTrig) != 0) && !Apart(cls[i], arg[i], dCls, dArg));
                    if (!feedsD) continue;
                    int len = LongestFast(m, i, up, open, true, trig, soonAny, soonSame, wild, cls, arg);
                    if (len < 0) return -1;
                    if (len > before) before = len;
                }
                for (int i = 0; i < m; i++) open[i] = 0;
                for (int i = 0; i < m; i++)
                {
                    ulong ti = trig[i];
                    if (dWild == 0 && (dAll & ti) == 0) continue;
                    bool dFeeds = (dWild & 1) != 0 || (dSa & ti) != 0
                               || (((dWild & 2) != 0 || (dSs & ti) != 0) && !Apart(dCls, dArg, cls[i], arg[i]));
                    if (!dFeeds) continue;
                    int len = LongestFast(m, i, down, open, false, trig, soonAny, soonSame, wild, cls, arg);
                    if (len < 0) return -1;
                    if (len > after) after = len;
                }
                // A loop through the new rule: something it feeds (directly or not) feeds it back.
                for (int i = 0; i < m; i++)
                {
                    if (down[i] == 0) continue;
                    byte wi = wild[i];
                    ulong iAll = soonAny[i] | soonSame[i];
                    if (wi == 0 && (iAll & dTrig) == 0) continue;
                    bool feedsD = (wi & 1) != 0 || (soonAny[i] & dTrig) != 0
                               || (((wi & 2) != 0 || (soonSame[i] & dTrig) != 0) && !Apart(cls[i], arg[i], dCls, dArg));
                    if (feedsD) return -1;
                }
                return before + 1 + after;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool Apart(byte ca, uint aa, byte cb, uint ab)
        {
            return (ca == (byte)ClassKind.Unit && cb == (byte)ClassKind.Unit && aa != ab)
                || (ca == (byte)ClassKind.Template && cb == (byte)ClassKind.Template && aa != ab);
        }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [SkipLocalsInit]
#endif
        static int LongestFast(int m, int start, int* memo, byte* open, bool backward,
            ulong* trig, ulong* soonAny, ulong* soonSame, byte* wild, byte* cls, uint* arg)
        {
            if (memo[start] != 0) return memo[start];
            int* stack = stackalloc int[m];
            int* next = stackalloc int[m];
            int* best = stackalloc int[m];
            int top = 0;
            stack[0] = start; next[start] = 0; open[start] = 1; best[start] = 0;
            while (top >= 0)
            {
                int node = stack[top];
                bool pushed = false;
                int jStart = next[node];
                ulong nTrig = trig[node];
                ulong nSa = soonAny[node], nSs = soonSame[node], nAll = nSa | nSs;
                byte nWild = wild[node];
                byte nCls = cls[node];
                uint nArg = arg[node];
                for (int j = jStart; j < m; j++)
                {
                    bool hop;
                    if (backward)
                    {
                        byte wj = wild[j];
                        ulong jAll = soonAny[j] | soonSame[j];
                        if (wj == 0 && (jAll & nTrig) == 0) continue;
                        hop = (wj & 1) != 0 || (soonAny[j] & nTrig) != 0
                           || (((wj & 2) != 0 || (soonSame[j] & nTrig) != 0) && !Apart(cls[j], arg[j], nCls, nArg));
                    }
                    else
                    {
                        ulong tj = trig[j];
                        if (nWild == 0 && (nAll & tj) == 0) continue;
                        hop = (nWild & 1) != 0 || (nSa & tj) != 0
                           || (((nWild & 2) != 0 || (nSs & tj) != 0) && !Apart(nCls, nArg, cls[j], arg[j]));
                    }
                    if (!hop) continue;
                    if (open[j] != 0) return -1;
                    if (memo[j] != 0) { if (memo[j] > best[node]) best[node] = memo[j]; continue; }
                    next[node] = j;
                    stack[++top] = j; next[j] = 0; open[j] = 1; best[j] = 0;
                    pushed = true;
                    break;
                }
                if (pushed) continue;
                memo[node] = best[node] + 1;
                open[node] = 0;
                top--;
            }
            return memo[start];
        }

        static long Gcd(long a, long b)
        {
            if (a < 0) a = -a;
            while (b != 0) { long t = a % b; a = b; b = t; }
            return a;
        }

        static Cmp Mirror(Cmp op)
        {
            switch (op)
            {
                case Cmp.Lt: return Cmp.Gt;
                case Cmp.Le: return Cmp.Ge;
                case Cmp.Gt: return Cmp.Lt;
                case Cmp.Ge: return Cmp.Le;
                default: return op;
            }
        }

        /// <summary>One condition alone. Returns 1: keep, 0: always true (drop it), -1: never true.</summary>
        static int Simplify(ref Cond c)
        {
            c.Reserved = 0;
            if (c.Form == CondForm.Level)
            {
                c.Op = Cmp.Eq; c.B = 0; c.Den = 1; c.Num = c.Num != 0 ? 1 : 0;
                return 1;
            }
            if (c.Form == CondForm.ValueRatio)
            {
                long g = Gcd(c.Num, c.Den);                      // Den > 0, so g > 0
                long num = c.Num / g, den = c.Den / g;
                if (c.A == c.B)
                {
                    // x * den  op  num * x   is   x * (den - num)  op  0
                    long k = den - num;
                    if (k == 0) return c.Op == Cmp.Le || c.Op == Cmp.Ge || c.Op == Cmp.Eq ? 0 : -1;
                    c = Cond.Value(c.A, k > 0 ? c.Op : Mirror(c.Op), 0);
                    return 1;
                }
                if (num == 0) { c = Cond.Value(c.A, c.Op, 0); return 1; }     // x * den op 0   is   x op 0
                c.Num = (int)num; c.Den = (int)den;
                return 1;
            }
            c.B = 0; c.Den = 1;
            return 1;
        }

        static int Order(Cond* a, Cond* b)
        {
            if (a->Form != b->Form) return a->Form < b->Form ? -1 : 1;
            if (a->A != b->A) return a->A < b->A ? -1 : 1;
            if (a->B != b->B) return a->B < b->B ? -1 : 1;
            if (a->Op != b->Op) return a->Op < b->Op ? -1 : 1;
            if (a->Num != b->Num) return a->Num < b->Num ? -1 : 1;
            if (a->Den != b->Den) return a->Den < b->Den ? -1 : 1;
            return 0;
        }

        /// <summary>
        /// Rewrites a definition into its canonical form. Returns NeverTrue when its conditions contradict
        /// each other, Malformed when its shape is wrong. Idempotent.
        /// </summary>
        public static RuleReason Canonical(ref ReactorDef d)
        {
            if (!Reactors.IsWellFormed(ref d)) return RuleReason.Malformed;
            d.Flags &= ReactorFlags.Once | ReactorFlags.Held;
            if (d.Class == ClassKind.Any) d.ClassArg = 0;

            Cond* input = stackalloc Cond[4];
            bool* done = stackalloc bool[4];
            Cond* output = stackalloc Cond[4];
            long* holes = stackalloc long[4];
            int n = 0, m = 0;
            fixed (Cond* conds = &d.C0)
            {
                for (int i = 0; i < d.CondCount; i++)
                {
                    Cond c = conds[i];
                    int keep = Simplify(ref c);
                    if (keep < 0) return RuleReason.NeverTrue;
                    if (keep > 0) { done[n] = false; input[n++] = c; }
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (done[i]) continue;
                done[i] = true;
                if (input[i].Form == CondForm.ValueConst)
                {
                    // Every plain comparison of one value becomes one interval with holes.
                    long lo = int.MinValue, hi = int.MaxValue;
                    int holeCount = 0;
                    for (int j = i; j < n; j++)
                    {
                        if (j != i && (done[j] || input[j].Form != CondForm.ValueConst || input[j].A != input[i].A)) continue;
                        done[j] = true;
                        long v = input[j].Num;
                        switch (input[j].Op)
                        {
                            case Cmp.Lt: if (v - 1 < hi) hi = v - 1; break;
                            case Cmp.Le: if (v < hi) hi = v; break;
                            case Cmp.Gt: if (v + 1 > lo) lo = v + 1; break;
                            case Cmp.Ge: if (v > lo) lo = v; break;
                            case Cmp.Eq: if (v > lo) lo = v; if (v < hi) hi = v; break;
                            default:
                            {
                                bool known = false;
                                for (int h = 0; h < holeCount; h++) known |= holes[h] == v;
                                if (!known) holes[holeCount++] = v;
                                break;
                            }
                        }
                    }
                    for (bool moved = true; moved;)
                    {
                        moved = false;
                        for (int k = 0; k < holeCount; k++)
                        {
                            long v = holes[k];
                            bool drop = v < lo || v > hi;
                            if (!drop && v == lo) { lo++; drop = true; moved = true; }
                            else if (!drop && v == hi) { hi--; drop = true; moved = true; }
                            if (drop) holes[k--] = holes[--holeCount];
                        }
                    }
                    if (lo > hi) return RuleReason.NeverTrue;
                    ushort lane = input[i].A;
                    if (lo == hi) output[m++] = Cond.Value(lane, Cmp.Eq, (int)lo);
                    else
                    {
                        if (lo > int.MinValue) output[m++] = Cond.Value(lane, Cmp.Gt, (int)(lo - 1));
                        if (hi < int.MaxValue) output[m++] = Cond.Value(lane, Cmp.Lt, (int)(hi + 1));
                        for (int k = 0; k < holeCount; k++) output[m++] = Cond.Value(lane, Cmp.Ne, (int)holes[k]);
                    }
                }
                else if (input[i].Form == CondForm.Level)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        if (done[j] || input[j].Form != CondForm.Level || input[j].A != input[i].A) continue;
                        if (input[j].Num != input[i].Num) return RuleReason.NeverTrue;      // in X and not in X
                        done[j] = true;
                    }
                    output[m++] = input[i];
                }
                else
                {
                    for (int j = i + 1; j < n; j++)
                        if (!done[j] && SameBytes(&input[j], &input[i], sizeof(Cond))) done[j] = true;
                    output[m++] = input[i];
                }
            }

            for (int i = 1; i < m; i++)
            {
                Cond c = output[i];
                int j = i;
                while (j > 0 && Order(&output[j - 1], &c) > 0) { output[j] = output[j - 1]; j--; }
                output[j] = c;
            }

            d.CondCount = (byte)m;
            fixed (Cond* conds = &d.C0)
                for (int i = 0; i < 4; i++) conds[i] = i < m ? output[i] : default;
            fixed (Effect* effects = &d.E0)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (i >= d.EffectCount) effects[i] = default;
                    else effects[i].Reserved = 0;
                }
            }
            return RuleReason.None;
        }
    }
}
