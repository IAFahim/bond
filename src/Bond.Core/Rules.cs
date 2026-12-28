using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    public enum RuleReason : byte
    {
        None = 0,
        NoTrigger = 1,
        TwoTriggers = 2,
        NoEffect = 3,
        TooManyConditions = 4,
        TooManyEffects = 5,
        BadTrigger = 6,
        BadCondition = 7,
        BadEffect = 8,
        BadClass = 9,
        BadAmount = 10,
        BadDuration = 11,
        NeverTrue = 12,
        HoldNeedsAnEnd = 13,
        HoldNeedsAGrant = 14,
        NothingToUndo = 16,
        Malformed = 17,
    }

    public enum Hold : byte
    {
        Unset = 0,
        EveryTime = 1,
        Once = 2,
        While = 3,
        Frames = 4,
    }

    [Flags]
    public enum RuleOpen : byte
    {
        None = 0,
        Trigger = 1,
        Effect = 2,
        Who = 4,
        Hold = 8,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct RuleSet
    {
        public int Count;
        public ReactorDef On;
        public ulong Hash;
    }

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

        public RuleReason When(EdgeKind kind, ushort id)
        {
            if (kind == EdgeKind.None || kind >= EdgeKind.Count) return RuleReason.BadTrigger;
            if (HasTrigger != 0) return Def.Edge == kind && Def.EdgeId == id ? RuleReason.None : RuleReason.TwoTriggers;
            Def.Edge = kind; Def.EdgeId = id; HasTrigger = 1;
            Push(StepWhen);
            return RuleReason.None;
        }

        public RuleReason If(Cond c)
        {
            if (c.Op > Cmp.Ne) return RuleReason.BadCondition;
            if (c.Form != CondForm.ValueConst && c.Form != CondForm.ValueRatio && c.Form != CondForm.Level) return RuleReason.BadCondition;
            if (c.Form == CondForm.ValueRatio && c.Den <= 0) return RuleReason.BadCondition;
            fixed (Cond* conds = &Def.C0)
            {
                for (int i = 0; i < Def.CondCount; i++)
                    if (RuleForm.SameBytes(&conds[i], &c, sizeof(Cond))) return RuleReason.None;
                if (Def.CondCount >= 4) return RuleReason.TooManyConditions;
                conds[Def.CondCount++] = c;
            }
            Push(StepIf);
            return RuleReason.None;
        }

        public RuleReason IfValue(ushort lane, Cmp op, int value) { return If(Cond.Value(lane, op, value)); }

        public RuleReason IfPercent(ushort lane, Cmp op, int percent, ushort ofLane) { return If(Cond.Ratio(lane, op, percent, 100, ofLane)); }

        public RuleReason IfRatio(ushort lane, Cmp op, int num, int den, ushort ofLane) { return If(Cond.Ratio(lane, op, num, den, ofLane)); }

        public RuleReason IfLevel(ushort eventId, bool on = true) { return If(Cond.Level(eventId, on)); }

        public RuleReason IfHas(ushort lane, bool has = true) { return If(Cond.Value(lane, has ? Cmp.Gt : Cmp.Le, 0)); }

        public RuleReason Then(ushort verb, int amount = 0, int frames = 0, EffectTo to = EffectTo.Self, uint arg0 = 0)
        {
            if (to > EffectTo.Other) return RuleReason.BadEffect;
            if (frames < 0) return RuleReason.BadDuration;
            if (Def.EffectCount >= 4) return RuleReason.TooManyEffects;
            fixed (Effect* effects = &Def.E0) effects[Def.EffectCount++] = new Effect(verb, amount, frames, to, arg0);
            Push(StepThen);
            return RuleReason.None;
        }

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
                        if (RuleForm.IsGrant(row->Recipe) && row->DefaultFrames == 0 && (row->Flags & VerbFlags.EndsItself) == 0) open |= RuleOpen.Hold;
                    }
                }
            }
            return open;
        }

        public RuleReason Build(ref BondTables tables, out RuleSet rules)
        {
            rules = default;
            if (HasTrigger == 0) return RuleReason.NoTrigger;
            if (Def.EffectCount == 0) return RuleReason.NoEffect;

            ReactorDef on = Def;
            Effect* fx = &on.E0;

            if (Hold == Hold.Once) on.Flags |= ReactorFlags.Once;
            if (Hold == Hold.While) on.Flags |= ReactorFlags.Held;

            if (Hold == Hold.Frames)
            {
                int timed = 0;
                for (int i = 0; i < on.EffectCount; i++)
                {
                    if (fx[i].Verb >= tables.VerbCount) return RuleReason.BadEffect;
                    VerbRow* row = tables.Verbs + fx[i].Verb;
                    if (fx[i].Frames != 0) { timed++; continue; }
                    if (!RuleForm.IsGrant(row->Recipe) || row->MaxFrames <= 0) continue;
                    fx[i].Frames = HoldFrames;
                    timed++;
                }
                if (timed == 0) return RuleReason.BadDuration;
            }

            RuleReason problem = RuleForm.CheckRule(ref on, ref tables, out _, out _);
            if (problem != RuleReason.None) return problem;
            RuleReason form = RuleForm.Canonical(ref on);
            if (form != RuleReason.None) return form;
            rules.Count = 1;
            rules.On = on;
            rules.Hash = RuleForm.Hash(ref on);
            return RuleReason.None;
        }
    }

    public static unsafe class RuleForm
    {
        public static bool IsGrant(Recipe recipe)
        {
            return recipe == Recipe.StatGrant || recipe == Recipe.FlagGrant || recipe == Recipe.HostGrant || recipe == Recipe.ArmReactor;
        }

        public static EdgeKind EndOf(EdgeKind start)
        {
            switch (start)
            {
                case EdgeKind.EventEnter: return EdgeKind.EventLeave;
                case EdgeKind.ClipStart: return EdgeKind.ClipEnd;
                case EdgeKind.AreaEnter: return EdgeKind.AreaLeave;
                case EdgeKind.ContactEnter: return EdgeKind.ContactLeave;
                case EdgeKind.TriggerEnter: return EdgeKind.TriggerLeave;
                default: return EdgeKind.None;
            }
        }

        internal static EdgeKind StartOf(EdgeKind end)
        {
            switch (end)
            {
                case EdgeKind.EventLeave: return EdgeKind.EventEnter;
                case EdgeKind.ClipEnd: return EdgeKind.ClipStart;
                case EdgeKind.AreaLeave: return EdgeKind.AreaEnter;
                case EdgeKind.ContactLeave: return EdgeKind.ContactEnter;
                case EdgeKind.TriggerLeave: return EdgeKind.TriggerEnter;
                default: return EdgeKind.None;
            }
        }

        public static RuleReason CheckRule(ref ReactorDef def, ref BondTables tables, out int effectIndex, out Reason effectReason)
        {
            effectIndex = -1;
            effectReason = Reason.None;
            if (def.EffectCount > 4) return RuleReason.Malformed;
            RuleReason held = CheckHeld(ref def, ref tables);
            if (held != RuleReason.None) return held;
            if (!Reactors.IsWellFormed(ref def)) return RuleReason.Malformed;
            fixed (Effect* effects = &def.E0)
                for (int i = 0; i < def.EffectCount; i++)
                {
                    effectReason = BondLoop.CheckEffect(ref tables, ref effects[i]);
                    if (effectReason == Reason.None) continue;
                    effectIndex = i;
                    return FromReason(effectReason);
                }
            return RuleReason.None;
        }

        internal static RuleReason CheckHeld(ref ReactorDef def, ref BondTables tables)
        {
            if ((def.Flags & ReactorFlags.Held) == 0) return RuleReason.None;
            if (EndOf(def.Edge) == EdgeKind.None) return RuleReason.HoldNeedsAnEnd;
            fixed (Effect* effects = &def.E0)
                for (int i = 0; i < def.EffectCount; i++)
                {
                    Effect* effect = effects + i;
                    if (effect->Verb >= tables.VerbCount) return RuleReason.BadEffect;
                    Recipe recipe = tables.Verbs[effect->Verb].Recipe;
                    if (effect->Frames != 0 || (recipe != Recipe.StatGrant && recipe != Recipe.FlagGrant && recipe != Recipe.HostGrant))
                        return RuleReason.HoldNeedsAGrant;
                }
            return RuleReason.None;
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

        public static bool Same(ref ReactorDef a, ref ReactorDef b)
        {
            fixed (ReactorDef* x = &a) fixed (ReactorDef* y = &b) return SameBytes(x, y, sizeof(ReactorDef));
        }

        public static ulong Hash(ref ReactorDef canonical)
        {
            fixed (ReactorDef* d = &canonical)
            {
                ulong h = Hash64.Mix(Hash64.Bytes((byte*)d, sizeof(ReactorDef), Hash64.Offset));
                return h == 0 ? 1 : h;
            }
        }

        public static int Find(Reactors reactors, ref ReactorDef canonical)
        {
            fixed (ReactorDef* d = &canonical)
            {
                for (int id = 0; id < reactors.DefCapacity; id++)
                    if (reactors.IsDefined(id) && SameBytes(reactors.Def(id), d, sizeof(ReactorDef))) return id;
            }
            return -1;
        }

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

        public static ulong EdgeBit(ref BondTables tables, EdgeKind kind, ushort id)
        {
            int cls = EdgeClass(ref tables, kind, id);
            return cls < 0 ? 0 : 1UL << cls;
        }

        public static ulong CausesOf(ref BondTables tables, ref Effect fx, int depthFrames, bool soon, bool held = false)
        {
            if (fx.Verb >= tables.VerbCount) return soon ? ulong.MaxValue : 0;
            VerbRow* row = tables.Verbs + fx.Verb;
            if ((row->Flags & VerbFlags.CausesKnown) == 0) return soon ? ulong.MaxValue : 0;
            if (held) return soon ? row->Causes : row->CausesAtClose;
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
                    ulong causes = CausesOf(ref tables, ref effects[i], depthFrames, soon, (a.Flags & ReactorFlags.Held) != 0);
                    if (causes != ulong.MaxValue && (causes & trigger) == 0) continue;
                    if (effects[i].To == EffectTo.Self && apart) continue;
                    return true;
                }
            }
            return false;
        }

        public static bool Feeds(ref ReactorDef a, ref ReactorDef b, ref BondTables tables, int depthFrames)
        {
            return Hop(ref a, ref b, ref tables, depthFrames, true);
        }

        public static bool FeedsLater(ref ReactorDef a, ref ReactorDef b, ref BondTables tables, int depthFrames)
        {
            return Hop(ref a, ref b, ref tables, depthFrames, false);
        }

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
                    ulong c = CausesOf(ref tables, ref dfx[e], depthFrames, true, (d->Flags & ReactorFlags.Held) != 0);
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
                        ulong c = CausesOf(ref tables, ref rfx[e], depthFrames, true, (r->Flags & ReactorFlags.Held) != 0);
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
                long g = Gcd(c.Num, c.Den);
                long num = c.Num / g, den = c.Den / g;
                if (c.A == c.B)
                {
                    long k = den - num;
                    if (k == 0) return c.Op == Cmp.Le || c.Op == Cmp.Ge || c.Op == Cmp.Eq ? 0 : -1;
                    c = Cond.Value(c.A, k > 0 ? c.Op : Mirror(c.Op), 0);
                    return 1;
                }
                if (num == 0) { c = Cond.Value(c.A, c.Op, 0); return 1; }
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
                        if (input[j].Num != input[i].Num) return RuleReason.NeverTrue;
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
