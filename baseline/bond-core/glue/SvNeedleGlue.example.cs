
using System;
using System.Runtime.InteropServices;
using Bond;
using Hello.Sv;
using Needle;
using Needle.Tools;
using Sv;
using Sv.Host;
using NeedleHostOptions = Needle.HostOptions;
using SvHostOptions = Sv.Host.HostOptions;

namespace Game.BondGlue
{

    public enum SayWho { Me, MyTarget, Aimed, LastAttacker, Selection }
    public enum SayStat { MoveSpeed, MaxHealth }
    public enum SayHow { PercentMore, PercentLess, FlatMore, FlatLess }
    public enum SayState { Invisible, Vulnerable }

    [NeedleTools]
    public partial interface ISayCommands
    {
        [Tool("Change a stat of a unit, optionally for some seconds.")]
        void ChangeStat([Param("Who is changed")] SayWho who, [Param("Which stat")] SayStat stat, [Param("How it changes")] SayHow how,
                        [Param("Amount: percent, or raw units")] float amount, [Param("Seconds. 0 means until removed")] float seconds = 0);

        [Tool("Give a unit a state such as invisible or vulnerable, optionally for some seconds.")]
        void Grant([Param("Who gets it")] SayWho who, [Param("Which state")] SayState what, [Param("Seconds. 0 means until removed")] float seconds = 0);

        [Tool("Take a state away from a unit.")]
        void Revoke([Param("Who loses it")] SayWho who, [Param("Which state")] SayState what);

        [Tool("Undo the last command.")]
        void Undo();
    }

    public static class Verbs
    {
        public const ushort SpeedChange = 0, MaxHealthChange = 1, Invisible = 2, Vulnerable = 3, RevokeInvisible = 4, RevokeVulnerable = 5, Undo = 6,
                            UnlockXyz = 7, StartDash = 8, ArmRule = 9;
    }

    public static class Lanes { public const ushort Health = 0, MaxHealth = 1, MoveSpeed = 2, HoldsFireSword = 3; }
    public static class Events { public const ushort LowHealth = 0, Sliding = 1; }
    public static class InputSymbols { public const ushort Hit = 0, Jump = 1; }
    public static class Areas { public const ushort Arena = 0; }

    public struct SayHandler : ISayCommands
    {
        public BondLoop Bond;
        public BondContext Context;
        public ushort Issuer;
        public int ConfidenceBp;
        public uint Now;
        public int FramesPerSecond;
        public AdmitResult Last;

        static Who Map(SayWho who)
        {
            switch (who)
            {
                case SayWho.Me: return Who.Me;
                case SayWho.MyTarget: return Who.MyTarget;
                case SayWho.Aimed: return Who.Aimed;
                case SayWho.LastAttacker: return Who.LastAttacker;
                default: return Who.Selection;
            }
        }

        bool Duration(ref BondCommand command, float seconds)
        {
            if (seconds == 0) return true;
            int frames;
            if (!Fixed.SecondsToFrames(seconds, FramesPerSecond, out frames)) return false;
            command.Frames = frames;
            command.Presence |= Has.Frames;
            return true;
        }

        void Refuse() { Last = default; Last.Verdict = Verdict.Rejected; Last.Reason = Reason.BadArgument; }

        public void ChangeStat(SayWho who, SayStat stat, SayHow how, float amount, float seconds)
        {
            BondCommand command = default;
            command.Verb = stat == SayStat.MoveSpeed ? Verbs.SpeedChange : Verbs.MaxHealthChange;
            command.Who = Map(who);
            bool percent = how == SayHow.PercentMore || how == SayHow.PercentLess;
            int units;
            if (!(percent ? Fixed.PercentToBasisPoints(amount, out units) : Fixed.TryRound(amount, out units))) { Refuse(); return; }
            if (how == SayHow.PercentLess || how == SayHow.FlatLess) units = -units;
            command.Amount = units;
            command.Presence |= Has.Amount | Has.Arg0;
            command.Arg0 = (uint)(percent ? ShapeKind.Additive : ShapeKind.Added);
            if (!Duration(ref command, seconds)) { Refuse(); return; }
            Last = Bond.Admit(ref command, ref Context, Issuer, ConfidenceBp, Now);
        }

        public void Grant(SayWho who, SayState what, float seconds)
        {
            BondCommand command = default;
            command.Verb = what == SayState.Invisible ? Verbs.Invisible : Verbs.Vulnerable;
            command.Who = Map(who);
            if (!Duration(ref command, seconds)) { Refuse(); return; }
            Last = Bond.Admit(ref command, ref Context, Issuer, ConfidenceBp, Now);
        }

        public void Revoke(SayWho who, SayState what)
        {
            BondCommand command = default;
            command.Verb = what == SayState.Invisible ? Verbs.RevokeInvisible : Verbs.RevokeVulnerable;
            command.Who = Map(who);
            Last = Bond.Admit(ref command, ref Context, Issuer, ConfidenceBp, Now);
        }

        public void Undo()
        {
            BondCommand command = default;
            command.Verb = Verbs.Undo;
            command.Who = Who.None;
            Last = Bond.Admit(ref command, ref Context, Issuer, ConfidenceBp, Now);
        }
    }

    public enum SayTrigger { IsHit, JumpPressed, HealthGetsLow, EntersArena }
    public enum SayValue { Health, MaxHealth, MoveSpeed }
    public enum SayCompare { Below, AtMost, Above, AtLeast, Exactly }
    public enum SayUnit { Units, PercentOf }
    public enum SayThing { FireSword, Sliding }
    public enum SayPower { Xyz, Invisible, Dash }
    public enum SayHold { EveryTime, Once, WhileItLasts, ForSeconds }

    [NeedleTools]
    public partial interface ISayRules
    {
        [Tool("Start a rule: the moment that triggers it.")]
        void RuleWhen([Param("The moment")] SayTrigger trigger);

        [Tool("Add a condition on a value, as a number or as a percent of another value.")]
        void RuleIfValue([Param("Which value")] SayValue value, [Param("How it compares")] SayCompare compare, [Param("The number")] float amount,
                         [Param("Plain units, or percent of another value")] SayUnit unit = SayUnit.Units, [Param("Percent of what")] SayValue of = SayValue.MaxHealth);

        [Tool("Add a condition: the unit has this thing, or is in this state.")]
        void RuleIfHas([Param("The thing or state")] SayThing thing);

        [Tool("What the rule does when it fires.")]
        void RuleThen([Param("What it unlocks or activates")] SayPower what);

        [Tool("How long the effect lasts, or how often the rule fires.")]
        void RuleFor([Param("How long or how often")] SayHold hold, [Param("Seconds, for ForSeconds")] float seconds = 0);

        [Tool("Take back the last part of the rule.")]
        void RuleUndo();

        [Tool("The rule is complete.")]
        void RuleDone();
    }

    public struct RuleHandler : ISayRules
    {
        public BondLoop Bond;
        public BondTables Tables;
        public BondContext Context;
        public ushort Issuer;
        public int ConfidenceBp;
        public uint Now;
        public int FramesPerSecond;
        public RuleDraft Draft;
        public RuleReason Last;
        public RuleSet Built;
        public int Chain;

        static void Map(SayTrigger trigger, out EdgeKind kind, out ushort id)
        {
            switch (trigger)
            {
                case SayTrigger.IsHit: kind = EdgeKind.Input; id = InputSymbols.Hit; break;
                case SayTrigger.JumpPressed: kind = EdgeKind.Input; id = InputSymbols.Jump; break;
                case SayTrigger.HealthGetsLow: kind = EdgeKind.EventEnter; id = Events.LowHealth; break;
                default: kind = EdgeKind.AreaEnter; id = Areas.Arena; break;
            }
        }

        static ushort Lane(SayValue value)
        {
            return value == SayValue.Health ? Lanes.Health : value == SayValue.MaxHealth ? Lanes.MaxHealth : Lanes.MoveSpeed;
        }

        static Cmp Map(SayCompare compare)
        {
            switch (compare)
            {
                case SayCompare.Below: return Cmp.Lt;
                case SayCompare.AtMost: return Cmp.Le;
                case SayCompare.Above: return Cmp.Gt;
                case SayCompare.AtLeast: return Cmp.Ge;
                default: return Cmp.Eq;
            }
        }

        public void RuleWhen(SayTrigger trigger)
        {
            EdgeKind kind; ushort id;
            Map(trigger, out kind, out id);
            Last = Draft.When(kind, id);
        }

        public void RuleIfValue(SayValue value, SayCompare compare, float amount, SayUnit unit, SayValue of)
        {
            int number;
            if (!Fixed.TryRound(amount, out number)) { Last = RuleReason.BadCondition; return; }
            Last = unit == SayUnit.PercentOf ? Draft.IfPercent(Lane(value), Map(compare), number, Lane(of))
                                             : Draft.IfValue(Lane(value), Map(compare), number);
        }

        public void RuleIfHas(SayThing thing)
        {
            Last = thing == SayThing.FireSword ? Draft.IfHas(Lanes.HoldsFireSword) : Draft.IfLevel(Events.Sliding);
        }

        public void RuleThen(SayPower what)
        {
            Last = Draft.Then(what == SayPower.Xyz ? Verbs.UnlockXyz : what == SayPower.Invisible ? Verbs.Invisible : Verbs.StartDash);
        }

        public void RuleFor(SayHold hold, float seconds)
        {
            int frames = 0;
            if (hold == SayHold.ForSeconds && !Fixed.SecondsToFrames(seconds, FramesPerSecond, out frames)) { Last = RuleReason.BadDuration; return; }
            Last = Draft.HoldAs(hold == SayHold.Once ? Hold.Once : hold == SayHold.WhileItLasts ? Hold.While : hold == SayHold.ForSeconds ? Hold.Frames : Hold.EveryTime, frames);
        }

        public void RuleUndo() { Last = Draft.UndoLast(); }

        public void RuleDone()
        {
            Last = Draft.Build(ref Tables, out Built);
            if (Last != RuleReason.None) return;
            Chain = Bond.ChainWith(ref Built.On);
        }

        public AdmitResult Confirm()
        {
            AdmitResult result = Arm(ref Built.On);
            if (result.Verdict == Verdict.Accepted && Built.Count == 2) result = Arm(ref Built.Off);
            if (result.Verdict == Verdict.Accepted) Draft.Clear();
            return result;
        }

        AdmitResult Arm(ref ReactorDef def)
        {
            int id = RuleForm.Find(Bond.Reactors, ref def);
            if (id < 0) id = Bond.DefineReactor(ref def);
            AdmitResult refused = default;
            refused.Verdict = Verdict.Rejected; refused.Reason = Reason.BadArgument;
            if (id < 0) return refused;
            BondCommand command = default;
            command.Verb = Verbs.ArmRule;
            command.Who = Who.None;
            command.Arg0 = (uint)id; command.Presence |= Has.Arg0;
            return Bond.Admit(ref command, ref Context, Issuer, ConfidenceBp, Now);
        }
    }

    public unsafe struct SvOpSink : IOpSink
    {
        public FrameLoop<HostKernels> Host;
        public int Refused;

        static int SourceId(uint grant) { return unchecked((int)(grant | 0x80000000u)); }

        public void Op(ref BondOp op) { Apply(ref op, op.Target); }

        public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
        {
            for (int chunk = 0; chunk < chunkCount; chunk++)
            {
                ulong word = words[chunk];
                while (word != 0)
                {
                    Apply(ref op, ((uint)chunk << 6) + (uint)Bits.Tzcnt(word));
                    word &= word - 1;
                }
            }
        }

        void Apply(ref BondOp op, uint target)
        {
            switch (op.Kind)
            {
                case OpKind.Send:
                {
                    int source = op.Source == BondIds.NoSlot ? EffectKey.NoSource : (int)op.Source;
                    if (!Host.Send((int)target, source, op.RecordKind, op.RecordChannel, op.Amount, op.B)) Refused++;
                    break;
                }
                case OpKind.StatAdd:
                    Host.Modify(StatOp.Add((int)target, op.A, (ShapeKind)op.Shape, op.Amount, source: SourceId(op.Grant)));
                    break;
                case OpKind.StatRemoveSource:
                    Host.Modify(StatOp.RemoveSource((int)target, SourceId(op.Grant)));
                    break;
                default:
                    break;
            }
        }
    }

    public struct SvStateReader : IStateReader
    {
        public FrameLoop<HostKernels> Host;
        public int Read(uint slot, ushort lane) { return Host.Read((int)slot, lane); }
        public bool Level(uint slot, ushort eventId) { return Host.Level((int)slot, eventId); }

        public int TemplateOf(uint slot) { return -1; }
    }

    public sealed unsafe class BondFrame : IDisposable
    {
        const int MaxEdges = 1 << 16;
        const int Tickets = 64;

        readonly FrameLoop<HostKernels> host;
        readonly NeedleChannel channel;
        readonly BondLoop bond;
        readonly Edge* edges, scratch;
        readonly BondContext* contexts;
        readonly ulong* tickets;
        readonly ushort issuer;

        public BondFrame(FrameLoop<HostKernels> host, NeedleChannel channel, BondLoop bond, ushort issuer)
        {
            this.host = host; this.channel = channel; this.bond = bond; this.issuer = issuer;
            edges = (Edge*)Mem.Alloc((long)MaxEdges * sizeof(Edge));
            scratch = (Edge*)Mem.Alloc((long)MaxEdges * sizeof(Edge));
            contexts = (BondContext*)Mem.Alloc((long)Tickets * sizeof(BondContext));
            tickets = (ulong*)Mem.Alloc(Tickets * 8);
        }

        public void Dispose() { Mem.Free(edges); Mem.Free(scratch); Mem.Free(contexts); Mem.Free(tickets); }

        public bool Say(ReadOnlySpan<byte> utf8, ref BondContext context)
        {
            ulong ticket;
            if (!channel.TrySubmitQuery(utf8, out ticket)) return false;
            int at = (int)(ticket % Tickets);
            tickets[at] = ticket;
            contexts[at] = context;
            contexts[at].SubmitFrame = (uint)host.Frame;
            return true;
        }

        public void Tick(int framesPerSecond)
        {
            uint frame = (uint)host.Frame;

            ChannelReply reply;
            while (channel.TryReceive(out reply))
            {
                int at = (int)(reply.Ticket % Tickets);
                if (tickets[at] != reply.Ticket) continue;
                if (!reply.Reply.HasCalls) continue;
                Span<byte> bytes = Utf8.AsSpan(ref reply.Calls, reply.Reply.Utf8Length);
                Span<SayCommand> commands = MemoryMarshal.Cast<byte, SayCommand>(bytes);
                SayHandler handler = default;
                handler.Bond = bond;
                handler.Context = contexts[at];
                handler.Issuer = issuer;
                handler.ConfidenceBp = Fixed.ConfidenceToBasisPoints(reply.Reply.Confidence);
                handler.Now = frame;
                handler.FramesPerSecond = framesPerSecond;
                for (int i = 0; i < commands.Length; i++)
                {
                    SayCommands.Dispatch(ref handler, commands[i]);
                }
            }

            SvOpSink sink = default;
            sink.Host = host;
            bond.Apply(frame, ref sink);

            host.Step();

            int count = 0;
            for (int i = 0; i < host.EventCount && count < MaxEdges; i++)
            {
                HostEvent change = host.Events[i];
                edges[count++] = new Edge(change.Entered ? EdgeKind.EventEnter : EdgeKind.EventLeave, (ushort)change.Event, (uint)change.Slot);
            }
            Edges.Sort(edges, count, scratch);
            SvStateReader reader = default;
            reader.Host = host;
            bond.Observe(frame, edges, count, ref reader);
        }

        public bool Rewind(long epoch)
        {
            if (!host.Rewind(epoch)) return false;
            return bond.Rewind((uint)host.Frame);
        }
    }

    public static class Boot
    {
        public static void Example()
        {
        }
    }
}
