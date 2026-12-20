using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Bond;
using Bond.Author;
using Sv.Rules;
using Sv.Rules.Emit;

namespace Bond.Gen
{
    public readonly struct EmittedCause
    {
        public readonly int VerbIndex;
        public readonly EdgeKind Kind;
        public readonly ushort EdgeId;
        public readonly bool AtClose;

        public EmittedCause(int verbIndex, EdgeKind kind, ushort edgeId, bool atClose)
        {
            VerbIndex = verbIndex;
            Kind = kind;
            EdgeId = edgeId;
            AtClose = atClose;
        }
    }

    public sealed class CompiledBondOutput
    {
        public string SayCommandsCode;
        public string GeneratedBondTablesCode;
        public string GeneratedRuleNamesCode;
        public ulong PackHash;
        public ulong BondHash;
        public readonly List<EmittedCause> AllCauses = new List<EmittedCause>();
        public readonly Dictionary<string, int> VerbIndexByName = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    public static class BondEmitter
    {
        public static CompiledBondOutput Emit(PackPlan plan, BondPackConfig cfg)
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try { return EmitInvariant(plan, cfg); }
            finally { CultureInfo.CurrentCulture = culture; }
        }

        static CompiledBondOutput EmitInvariant(PackPlan plan, BondPackConfig cfg)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));

            var output = new CompiledBondOutput();
            PackSchema schema = plan.Schema;

            var verbs = new ResolvedVerb[cfg.Verbs.Count];
            for (int i = 0; i < cfg.Verbs.Count; i++)
            {
                VerbSpec spec = cfg.Verbs[i];
                if (output.VerbIndexByName.ContainsKey(spec.Name))
                    throw new InvalidOperationException("Duplicate verb name: " + spec.Name);
                output.VerbIndexByName[spec.Name] = i;
                verbs[i] = ResolveVerb(i, spec, schema);
            }
            for (int i = 0; i < verbs.Length; i++)
            {
                if (!string.IsNullOrEmpty(cfg.Verbs[i].RevokesVerb))
                {
                    if (!output.VerbIndexByName.TryGetValue(cfg.Verbs[i].RevokesVerb, out int revIdx))
                        throw new InvalidOperationException("Unknown revokesVerb '" + cfg.Verbs[i].RevokesVerb + "' on verb '" + cfg.Verbs[i].Name + "'.");
                    verbs[i].RevokesVerb = (ushort)revIdx;
                }
            }

            var causeList = new List<Cause>();
            var seenCauses = new HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)>();

            void AddCause(int verbIdx, EdgeKind kind, ushort id, bool atClose)
            {
                if (kind == EdgeKind.None || verbIdx < 0 || verbIdx >= verbs.Length)
                    return;
                if (seenCauses.Add((verbIdx, kind, id, atClose)))
                {
                    causeList.Add(new Cause((ushort)verbIdx, kind, id, atClose));
                    output.AllCauses.Add(new EmittedCause(verbIdx, kind, id, atClose));
                }
            }

            for (int i = 0; i < cfg.Verbs.Count; i++)
            {
                foreach (CauseSpec cs in cfg.Verbs[i].Causes)
                    AddCause(i, cs.Kind, ResolveEdgeTarget(cs.Kind, cs.Target, schema, cfg), cs.AtClose);
            }

            foreach (BondPackConfig.CauseSpecWithVerb extra in cfg.ExtraCauses)
            {
                if (!output.VerbIndexByName.TryGetValue(extra.Verb, out int vIdx))
                    throw new InvalidOperationException("Extra cause references unknown verb: " + extra.Verb);
                AddCause(vIdx, extra.Cause.Kind, ResolveEdgeTarget(extra.Cause.Kind, extra.Cause.Target, schema, cfg), extra.Cause.AtClose);
            }

            if (cfg.AutoExtractSvCauses)
                ExtractSvCauses(plan, verbs, AddCause);

            uint[] causedEdges = Loops.CausedEdges(causeList);
            int causedCount = causedEdges.Length;

            VerbRow[] tempRows = new VerbRow[Math.Max(1, verbs.Length)];
            for (int i = 0; i < verbs.Length; i++)
                tempRows[i] = verbs[i].ToRow();
            unsafe
            {
                fixed (VerbRow* pRows = tempRows)
                fixed (uint* pEdges = causedEdges)
                {
                    var tmpTables = new BondTables
                    {
                        Verbs = pRows,
                        VerbCount = verbs.Length,
                        CausedEdges = pEdges,
                        CausedEdgeCount = causedCount,
                    };
                    Loops.Fill(pRows, verbs.Length, causeList);
                }
            }
            for (int i = 0; i < verbs.Length; i++)
            {
                verbs[i].Causes = tempRows[i].Causes;
                verbs[i].CausesAtClose = tempRows[i].CausesAtClose;
                if (verbs[i].Causes != 0 || VerbsHasAnyExplicitCause(output.AllCauses, i))
                    verbs[i].Flags |= VerbFlags.CausesKnown;
            }

            ulong bondHash = Hash64.Mix(plan.Hash ^ Hash64.Mix(cfg.ConfigHash));
            for (int i = 0; i < verbs.Length; i++)
            {
                VerbRow r = verbs[i].ToRow();
                unsafe
                {
                    bondHash = Hash64.Mix(Hash64.Bytes((byte*)&r, sizeof(VerbRow), bondHash));
                }
            }
            output.PackHash = plan.Hash;
            output.BondHash = bondHash;

            var nameEntries = BuildNameEntries(schema, cfg, verbs);

            output.SayCommandsCode = EmitSayCommands(schema, cfg, verbs);
            output.GeneratedBondTablesCode = EmitBondTables(plan, cfg, verbs, causedEdges, bondHash);
            output.GeneratedRuleNamesCode = EmitRuleNames(cfg, nameEntries);
            return output;
        }

        static bool VerbsHasAnyExplicitCause(List<EmittedCause> causes, int verbIdx)
        {
            for (int i = 0; i < causes.Count; i++)
                if (causes[i].VerbIndex == verbIdx)
                    return true;
            return false;
        }

        struct ResolvedVerb
        {
            public int Index;
            public VerbSpec Spec;
            public byte RecordKind;
            public byte Channel;
            public byte ChannelOff;
            public ushort StatId;
            public byte Layer;
            public ushort RevokesVerb;
            public VerbFlags Flags;
            public ulong Causes;
            public ulong CausesAtClose;

            public VerbRow ToRow()
            {
                VerbRow r = default;
                r.Recipe = Spec.Recipe;
                r.Risk = Spec.Risk;
                r.IssuerClasses = Spec.IssuerClasses;
                r.WhoMask = Spec.WhoMask;
                r.Flags = Flags;
                r.RecordKind = RecordKind;
                r.Channel = Channel;
                r.ChannelOff = ChannelOff;
                r.ShapeMask = Spec.ShapeMask == 0 ? (byte)(1 << (int)Spec.DefaultShape) : Spec.ShapeMask;
                r.DefaultShape = (byte)Spec.DefaultShape;
                r.Layer = Layer;
                r.HostKind = (OpKind)(Spec.HostKind != 0 ? Spec.HostKind : Spec.HostGrant);
                r.HostUndoKind = (OpKind)Spec.HostUndoKind;
                r.A = StatId;
                r.RevokesVerb = RevokesVerb;
                r.Min = Spec.Min;
                r.Max = Spec.Max;
                r.DefaultAmount = Spec.DefaultAmount;
                r.MaxFrames = Spec.MaxFrames;
                r.DefaultFrames = Spec.DefaultFrames;
                r.MaxTargets = Spec.MaxTargets;
                r.MaxAgeFrames = Spec.MaxAgeFrames;
                r.Causes = Causes;
                r.CausesAtClose = CausesAtClose;
                return r;
            }
        }

        static ResolvedVerb ResolveVerb(int index, VerbSpec s, PackSchema schema)
        {
            var rv = new ResolvedVerb
            {
                Index = index,
                Spec = s,
                Flags = s.Flags,
                Layer = (byte)s.Layer,
            };

            if (!string.IsNullOrEmpty(s.RecordKind))
            {
                ValueDef kd = schema.FindByName(ValueClass.Kind, s.RecordKind);
                if (kd == null) throw new InvalidOperationException("Verb '" + s.Name + "': unknown sv kind '" + s.RecordKind + "'.");
                rv.RecordKind = (byte)kd.Id;
            }
            if (!string.IsNullOrEmpty(s.Channel))
            {
                ValueDef ch = schema.FindByName(ValueClass.Channel, s.Channel);
                if (ch == null) throw new InvalidOperationException("Verb '" + s.Name + "': unknown sv channel '" + s.Channel + "'.");
                rv.Channel = (byte)ch.Id;
            }
            if (!string.IsNullOrEmpty(s.ChannelOff))
            {
                ValueDef cho = schema.FindByName(ValueClass.Channel, s.ChannelOff);
                if (cho == null) throw new InvalidOperationException("Verb '" + s.Name + "': unknown sv channelOff '" + s.ChannelOff + "'.");
                rv.ChannelOff = (byte)cho.Id;
            }
            if (!string.IsNullOrEmpty(s.Stat))
            {
                ValueDef st = schema.FindByName(ValueClass.Stat, s.Stat);
                if (st != null)
                {
                    rv.StatId = (ushort)st.Id;
                }
                else
                {
                    ValueDef intr = schema.FindByName(ValueClass.Intrinsic, s.Stat);
                    if (intr == null)
                        throw new InvalidOperationException("Verb '" + s.Name + "': unknown stat or intrinsic '" + s.Stat + "'.");
                    rv.StatId = (ushort)intr.Id;
                }
            }
            if (s.HostArg >= 0)
            {
                if (s.Recipe != Recipe.HostOp && s.Recipe != Recipe.HostGrant)
                    throw new InvalidOperationException("Verb '" + s.Name + "': hostArg needs recipe HostOp or HostGrant.");
                if (!string.IsNullOrEmpty(s.Stat) || s.HostArg > ushort.MaxValue)
                    throw new InvalidOperationException("Verb '" + s.Name + "': hostArg is a port argument from 0 to 65535 and takes the place of a stat.");
                rv.StatId = (ushort)s.HostArg;
            }
            if ((s.Flags & VerbFlags.AmountIsClip) != 0 && s.Recipe != Recipe.HostOp && s.Recipe != Recipe.HostGrant)
                throw new InvalidOperationException("Verb '" + s.Name + "': AmountIsClip needs recipe HostOp or HostGrant.");
            if ((s.Flags & VerbFlags.WithIsOpAmount) != 0 && (s.Recipe != Recipe.HostOp || (s.Flags & VerbFlags.AmountAsHostId) == 0 || (s.Flags & VerbFlags.WithPlace) != 0))
                throw new InvalidOperationException("Verb '" + s.Name + "': WithIsOpAmount needs recipe HostOp with AmountAsHostId, so the amount names the host thing and the second number rides in the op's amount.");
            if (!string.IsNullOrEmpty(s.WithName) && (s.Flags & VerbFlags.WithIsOpAmount) == 0)
                throw new InvalidOperationException("Verb '" + s.Name + "': withName names the second number, so it needs WithIsOpAmount.");
            if ((s.Flags & VerbFlags.EndsItself) != 0 && (s.Recipe != Recipe.HostGrant || s.DefaultFrames != 0))
                throw new InvalidOperationException("Verb '" + s.Name + "': EndsItself needs recipe HostGrant and no defaultFrames.");
            byte hostKind = s.HostKind != 0 ? s.HostKind : s.HostGrant;
            if ((s.Recipe == Recipe.HostOp || s.Recipe == Recipe.HostGrant) && !BondPackConfig.BondHandlesPort(hostKind))
                throw new InvalidOperationException("Verb '" + s.Name + "': host port " + hostKind + " has no handler in bond's host bridges, so the verb would do nothing. Use a port a bridge handles (tl 64-71, gi 72-76, sa 80-83, py 104-110) or one from " + BondPorts.CustomFirst + " up for a host of your own.");
            if (s.HostUndoKind != 0 && !BondPackConfig.BondHandlesPort(s.HostUndoKind))
                throw new InvalidOperationException("Verb '" + s.Name + "': undo host port " + s.HostUndoKind + " has no handler in bond's host bridges, so ending the grant would do nothing.");
            if ((hostKind >= BondPorts.GiPlace && hostKind <= BondPorts.GiMove) || hostKind == BondPorts.GiStamp)
                rv.Flags |= VerbFlags.WithPlace;

            return rv;
        }

        static ushort ResolveEdgeTarget(EdgeKind kind, string target, PackSchema schema, BondPackConfig cfg)
        {
            if (ushort.TryParse(target, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort raw))
                return raw;

            switch (kind)
            {
                case EdgeKind.EventEnter:
                case EdgeKind.EventLeave:
                {
                    ValueDef ev = schema.FindByName(ValueClass.Event, target);
                    if (ev == null) throw new InvalidOperationException("Unknown event edge target: " + target);
                    return (ushort)ev.Id;
                }
                case EdgeKind.Input:
                    return (ushort)FindNamedId(cfg.Inputs, target, "input");
                case EdgeKind.ClipStart:
                case EdgeKind.ClipEnd:
                    return (ushort)FindNamedId(cfg.Clips, target, "clip");
                case EdgeKind.AreaEnter:
                case EdgeKind.AreaLeave:
                    return (ushort)FindNamedId(cfg.Areas, target, "area");
                case EdgeKind.ContactEnter:
                case EdgeKind.ContactLeave:
                    return (ushort)FindNamedId(cfg.Touches, target, "touch");
                case EdgeKind.TriggerEnter:
                case EdgeKind.TriggerLeave:
                    return (ushort)FindNamedId(cfg.Triggers, target, "trigger");
                case EdgeKind.ValueDrop:
                case EdgeKind.ValueRise:
                {
                    ValueDef lane = schema.FindByName(ValueClass.Stat, target) ?? schema.FindByName(ValueClass.Intrinsic, target);
                    if (lane == null) throw new InvalidOperationException("Unknown value edge target: " + target);
                    return (ushort)lane.Id;
                }
                default:
                    throw new InvalidOperationException("Unsupported EdgeKind in cause: " + kind);
            }
        }

        static uint FindNamedId(List<NamedIdSpec> list, string name, string label)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Name, name, StringComparison.Ordinal))
                    return list[i].Id;
            throw new InvalidOperationException("Unknown " + label + " name '" + name + "' (declare it in speak.bond.json '" + label + "s').");
        }

        static void ExtractSvCauses(
            PackPlan plan,
            ResolvedVerb[] verbs,
            Action<int, EdgeKind, ushort, bool> addCause)
        {
            PackSchema schema = plan.Schema;
            ContentPack pack = plan.Pack;

            var laneToEvents = new Dictionary<int, HashSet<ushort>>();
            var channelToEvents = new Dictionary<int, HashSet<ushort>>();
            var eventToEvents = new Dictionary<int, HashSet<ushort>>();
            var channelToIntrinsics = new Dictionary<int, HashSet<int>>();
            var statDependants = new Dictionary<int, HashSet<int>>();

            if (schema.Stats != null)
            {
                foreach (ValueDef st in schema.Stats)
                {
                    if (st.Derive == null) continue;
                    foreach (StatDerive d in st.Derive)
                    {
                        if (!statDependants.TryGetValue(d.From, out HashSet<int> set))
                            statDependants[d.From] = set = new HashSet<int>();
                        set.Add(st.Id);
                    }
                }
            }

            if (schema.Channels != null)
            {
                foreach (ValueDef ch in schema.Channels)
                {
                    if (ch.Into >= 0)
                    {
                        if (!channelToIntrinsics.TryGetValue(ch.Id, out HashSet<int> set))
                            channelToIntrinsics[ch.Id] = set = new HashSet<int>();
                        set.Add(ch.Into);
                    }
                }
            }

            if (pack.Flows != null)
            {
                foreach (FlowRule fl in pack.Flows)
                {
                    if (fl.Terms == null) continue;
                    for (int t = 0; t < fl.Terms.Length; t++)
                    {
                        FlowTerm term = fl.Terms[t];
                        if (!channelToIntrinsics.TryGetValue(term.Channel, out HashSet<int> set))
                            channelToIntrinsics[term.Channel] = set = new HashSet<int>();
                        set.Add(term.Intrinsic);
                    }
                }
            }
            if (pack.Folds != null)
            {
                foreach (FoldRule fd in pack.Folds)
                {
                    if (fd.Floor.Kind == BoundKind.Stat)
                    {
                        if (!statDependants.TryGetValue(fd.Floor.Stat, out HashSet<int> set))
                            statDependants[fd.Floor.Stat] = set = new HashSet<int>();
                        set.Add(fd.Intrinsic);
                    }
                    if (fd.Ceiling.Kind == BoundKind.Stat)
                    {
                        if (!statDependants.TryGetValue(fd.Ceiling.Stat, out HashSet<int> set))
                            statDependants[fd.Ceiling.Stat] = set = new HashSet<int>();
                        set.Add(fd.Intrinsic);
                    }
                }
            }

            void RecordExprDeps(Expression e, HashSet<int> lanes, HashSet<int> channels, HashSet<int> events)
            {
                if (e == null) return;
                switch (e.Op)
                {
                    case Op.Cell:
                        if (e.Class == ValueClass.Stat || e.Class == ValueClass.Intrinsic)
                            lanes.Add(e.Id);
                        else if (e.Class == ValueClass.Event)
                            events.Add(e.Id);
                        else if (e.Class == ValueClass.Channel)
                            channels.Add(e.Id);
                        break;
                    case Op.ChannelConst:
                    case Op.ChannelTotal:
                        if (e.Id >= 0) channels.Add(e.Id);
                        break;
                    case Op.Aggregate:
                        if (e.Set != null)
                            for (int i = 0; i < e.Set.Length; i++)
                                if (e.Set[i] >= 0) channels.Add((int)e.Set[i]);
                        break;
                }
                if (e.Args != null)
                    for (int i = 0; i < e.Args.Length; i++)
                        RecordExprDeps(e.Args[i], lanes, channels, events);
            }

            void AddMapEvent(Dictionary<int, HashSet<ushort>> map, int id, ushort eventId)
            {
                if (!map.TryGetValue(id, out HashSet<ushort> set))
                    map[id] = set = new HashSet<ushort>();
                set.Add(eventId);
            }

            if (pack.Emits != null)
            {
                foreach (EmitRule emit in pack.Emits)
                {
                    if (emit.Actions == null) continue;
                    var depLanes = new HashSet<int>();
                    var depChannels = new HashSet<int>();
                    var depEvents = new HashSet<int>();
                    RecordExprDeps(emit.When, depLanes, depChannels, depEvents);
                    foreach (EmitAction act in emit.Actions)
                    {
                        if (act.Channel < 0) continue;
                        if (channelToIntrinsics.TryGetValue(act.Channel, out HashSet<int> intrs))
                        {
                            foreach (int ch in depChannels)
                            {
                                if (!channelToIntrinsics.TryGetValue(ch, out HashSet<int> chIntrs))
                                    channelToIntrinsics[ch] = chIntrs = new HashSet<int>();
                                foreach (int intr in intrs) chIntrs.Add(intr);
                            }
                            foreach (int ln in depLanes)
                            {
                                if (!statDependants.TryGetValue(ln, out HashSet<int> deps))
                                    statDependants[ln] = deps = new HashSet<int>();
                                foreach (int intr in intrs) deps.Add(intr);
                            }
                        }
                    }
                }
            }

            if (pack.Events != null)
            {
                foreach (EventRule er in pack.Events)
                {
                    var depLanes = new HashSet<int>();
                    var depChannels = new HashSet<int>();
                    var depEvents = new HashSet<int>();
                    RecordExprDeps(er.Enter, depLanes, depChannels, depEvents);
                    RecordExprDeps(er.Stay, depLanes, depChannels, depEvents);
                    foreach (int dep in depLanes)
                        AddMapEvent(laneToEvents, dep, (ushort)er.Event);
                    foreach (int ch in depChannels)
                        AddMapEvent(channelToEvents, ch, (ushort)er.Event);
                    foreach (int evId in depEvents)
                        AddMapEvent(eventToEvents, evId, (ushort)er.Event);
                }
            }
            if (schema.Events != null)
            {
                foreach (ValueDef ev in schema.Events)
                {
                    if (ev.Timeline)
                        AddMapEvent(channelToEvents, ev.Id, (ushort)ev.Id);
                    if (ev.Into >= 0)
                        AddMapEvent(laneToEvents, ev.Into, (ushort)ev.Id);
                }
            }
            if (pack.Edges != null)
            {
                foreach (EdgeRule edgeRule in pack.Edges)
                {
                    if (edgeRule.Actions == null) continue;
                    foreach (EmitAction act in edgeRule.Actions)
                    {
                        if (channelToIntrinsics.TryGetValue(act.Channel, out HashSet<int> intrs))
                        {
                            foreach (int intr in intrs)
                            {
                                if (laneToEvents.TryGetValue(intr, out HashSet<ushort> evs))
                                {
                                    foreach (ushort targetEv in evs)
                                        AddMapEvent(eventToEvents, edgeRule.Event, targetEv);
                                }
                            }
                        }
                    }
                }
            }

            void EmitEventAndCascade(int vIdx, ushort ev, bool atClose, HashSet<ushort> visitedEvents)
            {
                if (!visitedEvents.Add(ev)) return;
                addCause(vIdx, EdgeKind.EventEnter, ev, atClose);
                addCause(vIdx, EdgeKind.EventLeave, ev, atClose);
                if (eventToEvents.TryGetValue(ev, out HashSet<ushort> cascade))
                    foreach (ushort nextEv in cascade)
                        EmitEventAndCascade(vIdx, nextEv, atClose, visitedEvents);
            }

            void PropagateLane(int vIdx, int laneId, bool atClose, HashSet<int> visitedLanes, HashSet<ushort> visitedEvents)
            {
                if (!visitedLanes.Add(laneId)) return;
                if ((uint)laneId <= ushort.MaxValue)
                {
                    addCause(vIdx, EdgeKind.ValueDrop, (ushort)laneId, atClose);
                    addCause(vIdx, EdgeKind.ValueRise, (ushort)laneId, atClose);
                }
                if (laneToEvents.TryGetValue(laneId, out HashSet<ushort> evs))
                {
                    foreach (ushort ev in evs)
                        EmitEventAndCascade(vIdx, ev, atClose, visitedEvents);
                }
                if (statDependants.TryGetValue(laneId, out HashSet<int> deps))
                    foreach (int dep in deps)
                        PropagateLane(vIdx, dep, atClose, visitedLanes, visitedEvents);
            }

            void PropagateChannel(int vIdx, int chId, bool atClose, HashSet<int> visitedChannels, HashSet<int> visitedLanes, HashSet<ushort> visitedEvents)
            {
                if (!visitedChannels.Add(chId)) return;
                if (channelToEvents.TryGetValue(chId, out HashSet<ushort> evs))
                {
                    foreach (ushort ev in evs)
                        EmitEventAndCascade(vIdx, ev, atClose, visitedEvents);
                }
                if (channelToIntrinsics.TryGetValue(chId, out HashSet<int> intrs))
                    foreach (int intr in intrs)
                        PropagateLane(vIdx, intr, atClose, visitedLanes, visitedEvents);
            }

            for (int vIdx = 0; vIdx < verbs.Length; vIdx++)
            {
                ResolvedVerb rv = verbs[vIdx];
                if (rv.Spec.Recipe == Recipe.StatGrant)
                {
                    PropagateLane(vIdx, rv.StatId, false, new HashSet<int>(), new HashSet<ushort>());
                    PropagateLane(vIdx, rv.StatId, true, new HashSet<int>(), new HashSet<ushort>());
                }
                else if (rv.Spec.Recipe == Recipe.Send)
                {
                    PropagateChannel(vIdx, rv.Channel, false, new HashSet<int>(), new HashSet<int>(), new HashSet<ushort>());
                }
                else if (rv.Spec.Recipe == Recipe.FlagGrant)
                {
                    PropagateChannel(vIdx, rv.Channel, false, new HashSet<int>(), new HashSet<int>(), new HashSet<ushort>());
                    if (rv.ChannelOff != 0 || !string.IsNullOrEmpty(rv.Spec.ChannelOff))
                        PropagateChannel(vIdx, rv.ChannelOff, true, new HashSet<int>(), new HashSet<int>(), new HashSet<ushort>());
                }
            }
        }

        readonly struct NameEntry
        {
            public readonly NameKind Kind;
            public readonly uint Id;
            public readonly string PrimaryName;
            public readonly ulong Hash;

            public NameEntry(NameKind kind, uint id, string primaryName, ulong hash)
            {
                Kind = kind;
                Id = id;
                PrimaryName = primaryName;
                Hash = hash;
            }
        }

        static List<NameEntry> BuildNameEntries(PackSchema schema, BondPackConfig cfg, ResolvedVerb[] verbs)
        {
            var list = new List<NameEntry>();
            var seenKey = new HashSet<(NameKind, ulong)>();

            unsafe void Add(NameKind kind, uint id, string name, bool isPrimary)
            {
                if (string.IsNullOrEmpty(name)) return;
                byte[] bytes = Encoding.UTF8.GetBytes(name);
                ulong h;
                fixed (byte* p = bytes) h = Hash64.Bytes(p, bytes.Length, Hash64.Offset);
                if (seenKey.Add((kind, h)))
                    list.Add(new NameEntry(kind, id, isPrimary ? name : null, h));
            }

            if (schema.Events != null)
                foreach (ValueDef e in schema.Events)
                    Add(NameKind.Event, (uint)e.Id, e.Name, true);
            if (schema.Stats != null)
                foreach (ValueDef s in schema.Stats)
                    Add(NameKind.Lane, (uint)s.Id, s.Name, true);
            if (schema.Intrinsics != null)
                foreach (ValueDef i in schema.Intrinsics)
                    Add(NameKind.Lane, (uint)i.Id, i.Name, true);
            if (schema.Templates != null)
                foreach (TemplateDef t in schema.Templates)
                    Add(NameKind.Template, (uint)t.Id, t.Name, true);
            for (int i = 0; i < verbs.Length; i++)
                Add(NameKind.Verb, (uint)i, verbs[i].Spec.Name, true);
            foreach (NamedIdSpec n in cfg.Inputs)
                Add(NameKind.Input, n.Id, n.Name, true);
            foreach (NamedIdSpec n in cfg.Clips)
                Add(NameKind.Clip, n.Id, n.Name, true);
            foreach (NamedIdSpec n in cfg.Areas)
                Add(NameKind.Area, n.Id, n.Name, true);
            foreach (NamedIdSpec n in cfg.Touches)
                Add(NameKind.Touch, n.Id, n.Name, true);
            foreach (NamedIdSpec n in cfg.Triggers)
                Add(NameKind.Trigger, n.Id, n.Name, true);

            foreach (AliasSpec a in cfg.Aliases)
            {
                uint id = ResolveAliasTarget(a.Kind, a.Target, schema, cfg, verbs);
                Add(a.Kind, id, a.Spoken, false);
            }

            return list;
        }

        static uint ResolveAliasTarget(NameKind kind, string target, PackSchema schema, BondPackConfig cfg, ResolvedVerb[] verbs)
        {
            switch (kind)
            {
                case NameKind.Event:
                    return (uint)(schema.FindByName(ValueClass.Event, target) ?? throw new InvalidOperationException("Alias target event not found: " + target)).Id;
                case NameKind.Lane:
                    ValueDef st = schema.FindByName(ValueClass.Stat, target) ?? schema.FindByName(ValueClass.Intrinsic, target);
                    return (uint)(st ?? throw new InvalidOperationException("Alias target lane not found: " + target)).Id;
                case NameKind.Template:
                    if (schema.Templates != null)
                        foreach (TemplateDef t in schema.Templates)
                            if (string.Equals(t.Name, target, StringComparison.Ordinal))
                                return (uint)t.Id;
                    throw new InvalidOperationException("Alias target template not found: " + target);
                case NameKind.Verb:
                    for (int i = 0; i < verbs.Length; i++)
                        if (string.Equals(verbs[i].Spec.Name, target, StringComparison.Ordinal))
                            return (uint)i;
                    throw new InvalidOperationException("Alias target verb not found: " + target);
                case NameKind.Input:
                    return FindNamedId(cfg.Inputs, target, "input");
                case NameKind.Clip:
                    return FindNamedId(cfg.Clips, target, "clip");
                case NameKind.Area:
                    return FindNamedId(cfg.Areas, target, "area");
                case NameKind.Touch:
                    return FindNamedId(cfg.Touches, target, "touch");
                case NameKind.Trigger:
                    return FindNamedId(cfg.Triggers, target, "trigger");
                default:
                    throw new InvalidOperationException("Unknown alias NameKind: " + kind);
            }
        }

        static string EmitBondTables(
            PackPlan plan,
            BondPackConfig cfg,
            ResolvedVerb[] verbs,
            uint[] causedEdges,
            ulong bondHash)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("using System;");
            sb.AppendLine("using Bond;");
            sb.AppendLine();
            sb.Append("namespace ").AppendLine(cfg.Namespace);
            sb.AppendLine("{");
            sb.AppendLine("    public unsafe sealed class BondGeneratedTables : IDisposable");
            sb.AppendLine("    {");
            sb.Append("        public const ulong GeneratedPackHash = 0x").Append(plan.Hash.ToString("X16", CultureInfo.InvariantCulture)).AppendLine("UL;");
            sb.Append("        public const ulong GeneratedBondHash = 0x").Append(bondHash.ToString("X16", CultureInfo.InvariantCulture)).AppendLine("UL;");
            sb.Append("        public const int GeneratedVerbCount = ").Append(verbs.Length).AppendLine(";");
            sb.Append("        public const int GeneratedCausedEdgeCount = ").Append(causedEdges.Length).AppendLine(";");
            sb.AppendLine();
            sb.AppendLine("        public BondTables Tables;");
            sb.AppendLine();
            sb.AppendLine("        public BondGeneratedTables()");
            sb.AppendLine("        {");
            sb.Append("            int vCount = ").Append(Math.Max(1, verbs.Length)).AppendLine(";");
            sb.AppendLine("            Tables.Verbs = (VerbRow*)Mem.Alloc((long)vCount * sizeof(VerbRow));");
            sb.Append("            Tables.VerbCount = ").Append(verbs.Length).AppendLine(";");
            sb.AppendLine("            Tables.IssuerClass = (byte*)Mem.Alloc(256);");
            sb.Append("            Tables.PackHash = 0x").Append(plan.Hash.ToString("X16", CultureInfo.InvariantCulture)).AppendLine("UL;");
            sb.Append("            Tables.BondHash = 0x").Append(bondHash.ToString("X16", CultureInfo.InvariantCulture)).AppendLine("UL;");
            if (causedEdges.Length > 0)
            {
                sb.Append("            Tables.CausedEdges = (uint*)Mem.Alloc(").Append(causedEdges.Length).AppendLine("L * sizeof(uint));");
                sb.Append("            Tables.CausedEdgeCount = ").Append(causedEdges.Length).AppendLine(";");
            }
            sb.AppendLine();
            for (int r = 0; r < 4; r++)
            {
                sb.Append("            Tables.AcceptAt[").Append(r).Append("] = ").Append(cfg.AcceptAt[r]).Append("; ")
                  .Append("Tables.AskAt[").Append(r).Append("] = ").Append(cfg.AskAt[r]).AppendLine(";");
            }
            sb.AppendLine();
            for (int i = 0; i < 256; i++)
            {
                if (cfg.IssuerClassMap[i] != 0)
                    sb.Append("            Tables.IssuerClass[").Append(i).Append("] = 0x").Append(cfg.IssuerClassMap[i].ToString("X2", CultureInfo.InvariantCulture)).AppendLine(";");
            }
            for (int i = 0; i < causedEdges.Length; i++)
            {
                sb.Append("            Tables.CausedEdges[").Append(i).Append("] = 0x").Append(causedEdges[i].ToString("X8", CultureInfo.InvariantCulture)).AppendLine("u;");
            }
            sb.AppendLine();
            for (int i = 0; i < verbs.Length; i++)
            {
                VerbRow row = verbs[i].ToRow();
                sb.Append("            Tables.Verbs[").Append(i).AppendLine("] = new VerbRow");
                sb.AppendLine("            {");
                sb.Append("                Recipe = Recipe.").Append(row.Recipe).AppendLine(",");
                sb.Append("                Risk = RiskClass.").Append(row.Risk).AppendLine(",");
                sb.Append("                IssuerClasses = 0x").Append(row.IssuerClasses.ToString("X4", CultureInfo.InvariantCulture)).AppendLine(",");
                sb.Append("                WhoMask = 0x").Append(row.WhoMask.ToString("X4", CultureInfo.InvariantCulture)).AppendLine(",");
                sb.Append("                Flags = (VerbFlags)").Append((ushort)row.Flags).AppendLine(",");
                sb.Append("                RecordKind = ").Append(row.RecordKind).AppendLine(",");
                sb.Append("                Channel = ").Append(row.Channel).AppendLine(",");
                sb.Append("                ChannelOff = ").Append(row.ChannelOff).AppendLine(",");
                sb.Append("                ShapeMask = ").Append(row.ShapeMask).AppendLine(",");
                sb.Append("                DefaultShape = ").Append(row.DefaultShape).AppendLine(",");
                sb.Append("                Layer = ").Append(row.Layer).AppendLine(",");
                sb.Append("                HostKind = (OpKind)").Append((byte)row.HostKind).AppendLine(",");
                sb.Append("                HostUndoKind = (OpKind)").Append((byte)row.HostUndoKind).AppendLine(",");
                sb.Append("                A = ").Append(row.A).AppendLine(",");
                sb.Append("                RevokesVerb = ").Append(row.RevokesVerb).AppendLine(",");
                sb.Append("                Min = ").Append(row.Min).AppendLine(",");
                sb.Append("                Max = ").Append(row.Max).AppendLine(",");
                sb.Append("                DefaultAmount = ").Append(row.DefaultAmount).AppendLine(",");
                sb.Append("                MaxFrames = ").Append(row.MaxFrames).AppendLine(",");
                sb.Append("                DefaultFrames = ").Append(row.DefaultFrames).AppendLine(",");
                sb.Append("                MaxTargets = ").Append(row.MaxTargets).AppendLine(",");
                sb.Append("                MaxAgeFrames = ").Append(row.MaxAgeFrames).AppendLine(",");
                sb.Append("                Causes = 0x").Append(row.Causes.ToString("X16", CultureInfo.InvariantCulture)).AppendLine("UL,");
                sb.Append("                CausesAtClose = 0x").Append(row.CausesAtClose.ToString("X16", CultureInfo.InvariantCulture)).AppendLine("UL,");
                sb.AppendLine("            };");
            }
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public void Dispose()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Tables.Verbs != null) { Mem.Free(Tables.Verbs); Tables.Verbs = null; }");
            sb.AppendLine("            if (Tables.IssuerClass != null) { Mem.Free(Tables.IssuerClass); Tables.IssuerClass = null; }");
            sb.AppendLine("            if (Tables.CausedEdges != null) { Mem.Free(Tables.CausedEdges); Tables.CausedEdges = null; }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static bool HasNames(List<NameEntry> entries, NameKind kind, bool primaryOnly)
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Kind == kind && (!primaryOnly || entries[i].PrimaryName != null))
                    return true;
            return false;
        }

        static string EmitRuleNames(BondPackConfig cfg, List<NameEntry> entries)
        {
            var sb = new StringBuilder(4096);
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Text;");
            sb.AppendLine("using Bond;");
            sb.AppendLine();
            sb.Append("namespace ").AppendLine(cfg.Namespace);
            sb.AppendLine("{");
            sb.AppendLine("    public unsafe struct GeneratedRuleNames : IRuleNames");
            sb.AppendLine("    {");
            sb.AppendLine("        public int NameOf(NameKind kind, uint id, Span<byte> destination)");
            sb.AppendLine("        {");
            sb.AppendLine("            string name = null;");
            sb.AppendLine("            switch (kind)");
            sb.AppendLine("            {");
            for (int k = 0; k <= (int)NameKind.Trigger; k++)
            {
                NameKind nk = (NameKind)k;
                if (!HasNames(entries, nk, true)) continue;
                sb.Append("                case NameKind.").Append(nk).AppendLine(":");
                sb.AppendLine("                    switch (id)");
                sb.AppendLine("                    {");
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Kind == nk && entries[i].PrimaryName != null)
                        sb.Append("                        case ").Append(entries[i].Id).Append(": name = \"").Append(Escape(entries[i].PrimaryName)).AppendLine("\"; break;");
                }
                sb.AppendLine("                    }");
                sb.AppendLine("                    break;");
            }
            sb.AppendLine("            }");
            sb.AppendLine("            if (name == null) return -1;");
            sb.AppendLine("            if (Encoding.UTF8.GetByteCount(name) > destination.Length) return -2;");
            sb.AppendLine("            return Encoding.UTF8.GetBytes(name, destination);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (name.IsEmpty) { id = 0u; return false; }");
            sb.AppendLine("            ulong h;");
            sb.AppendLine("            fixed (byte* p = name) h = Hash64.Bytes(p, name.Length, Hash64.Offset);");
            sb.AppendLine("            switch (kind)");
            sb.AppendLine("            {");
            for (int k = 0; k <= (int)NameKind.Trigger; k++)
            {
                NameKind nk = (NameKind)k;
                if (!HasNames(entries, nk, false)) continue;
                sb.Append("                case NameKind.").Append(nk).AppendLine(":");
                sb.AppendLine("                    switch (h)");
                sb.AppendLine("                    {");
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Kind == nk)
                        sb.Append("                        case 0x").Append(entries[i].Hash.ToString("X16", CultureInfo.InvariantCulture)).Append("UL: id = ").Append(entries[i].Id).AppendLine("u; return true;");
                }
                sb.AppendLine("                    }");
                sb.AppendLine("                    break;");
            }
            sb.AppendLine("            }");
            sb.AppendLine("            id = 0u;");
            sb.AppendLine("            return false;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public bool TakesClip(uint verb)");
            sb.AppendLine("        {");
            sb.AppendLine("            switch (verb)");
            sb.AppendLine("            {");
            bool any = false;
            for (int i = 0; i < cfg.Verbs.Count; i++)
                if ((cfg.Verbs[i].Flags & VerbFlags.AmountIsClip) != 0) { sb.Append("                case ").Append(i).AppendLine(":"); any = true; }
            if (any) sb.AppendLine("                    return true;");
            sb.AppendLine("                default:");
            sb.AppendLine("                    return false;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static string EmitSayCommands(
            PackSchema schema,
            BondPackConfig cfg,
            ResolvedVerb[] verbs)
        {
            var sb = new StringBuilder(16384);
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Runtime.CompilerServices;");
            sb.AppendLine("using System.Text;");
            sb.AppendLine("using Bond;");
            sb.AppendLine("using Needle.Tools;");
            sb.AppendLine();
            sb.Append("namespace ").AppendLine(cfg.Namespace);
            sb.AppendLine("{");

            sb.AppendLine("    public enum SayWho");
            sb.AppendLine("    {");
            sb.AppendLine("        Me = 1,");
            sb.AppendLine("        MyTarget = 2,");
            sb.AppendLine("        Aimed = 3,");
            sb.AppendLine("        LastAttacker = 4,");
            sb.AppendLine("        Selection = 5,");
            sb.AppendLine("        Named = 6,");
            sb.AppendLine("        Set = 7,");
            sb.AppendLine("    }");
            sb.AppendLine();

            sb.AppendLine("    public enum SayCmp { Lt = 0, Le = 1, Gt = 2, Ge = 3, Eq = 4, Ne = 5 }");
            sb.AppendLine("    public enum SayUnit { Points = 0, Percent = 1 }");
            sb.AppendLine("    public enum SayHold { Unset = 0, EveryTime = 1, Once = 2, While = 3, Frames = 4 }");
            sb.AppendLine("    public enum SayShape { Added = 0, Additive = 1, Multi = 2, Cap = 3 }");
            sb.AppendLine("    public enum SayClass { Any = 0, Unit = 1, Template = 2, Holds = 3 }");
            sb.AppendLine();

            var verbEnumNames = new string[verbs.Length];
            var usedVerbIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            sb.AppendLine("    public enum SayVerb");
            sb.AppendLine("    {");
            if (verbs.Length == 0)
            {
                sb.AppendLine("        None = 0,");
            }
            else
            {
                for (int i = 0; i < verbs.Length; i++)
                {
                    string ident = MakeUniqueIdent(verbs[i].Spec.Name, usedVerbIds);
                    verbEnumNames[i] = ident;
                    sb.Append("        ").Append(ident).Append(" = ").Append(i).AppendLine(",");
                }
            }
            sb.AppendLine("    }");
            sb.AppendLine();

            var statMembers = new List<(string ident, ushort lane)>();
            var usedStatIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (schema.Stats != null)
                foreach (ValueDef st in schema.Stats)
                    statMembers.Add((MakeUniqueIdent(st.Name, usedStatIds), (ushort)st.Id));
            if (schema.Intrinsics != null)
                foreach (ValueDef intr in schema.Intrinsics)
                    statMembers.Add((MakeUniqueIdent(intr.Name, usedStatIds), (ushort)intr.Id));
            if (statMembers.Count == 0)
                statMembers.Add(("None", 0));

            sb.AppendLine("    public enum SayLane");
            sb.AppendLine("    {");
            foreach (var m in statMembers)
                sb.Append("        ").Append(m.ident).Append(" = ").Append(m.lane).AppendLine(",");
            sb.AppendLine("    }");
            sb.AppendLine();

            var eventMembers = new List<(string ident, ushort id)>();
            var usedEventIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (schema.Events != null)
                foreach (ValueDef ev in schema.Events)
                    eventMembers.Add((MakeUniqueIdent(ev.Name, usedEventIds), (ushort)ev.Id));
            if (eventMembers.Count == 0)
                eventMembers.Add(("None", 0));

            sb.AppendLine("    public enum SayEvent");
            sb.AppendLine("    {");
            foreach (var m in eventMembers)
                sb.Append("        ").Append(m.ident).Append(" = ").Append(m.id).AppendLine(",");
            sb.AppendLine("    }");
            sb.AppendLine();

            var triggerMembers = new List<(string ident, EdgeKind kind, ushort id)>();
            var usedTriggerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (schema.Events != null)
                foreach (ValueDef ev in schema.Events)
                    triggerMembers.Add((MakeUniqueIdent("Event_" + ev.Name, usedTriggerIds), EdgeKind.EventEnter, (ushort)ev.Id));
            foreach (NamedIdSpec inp in cfg.Inputs)
                triggerMembers.Add((MakeUniqueIdent("Input_" + inp.Name, usedTriggerIds), EdgeKind.Input, (ushort)inp.Id));
            foreach (NamedIdSpec cl in cfg.Clips)
                triggerMembers.Add((MakeUniqueIdent("Clip_" + cl.Name, usedTriggerIds), EdgeKind.ClipStart, (ushort)cl.Id));
            foreach (NamedIdSpec ar in cfg.Areas)
                triggerMembers.Add((MakeUniqueIdent("Area_" + ar.Name, usedTriggerIds), EdgeKind.AreaEnter, (ushort)ar.Id));
            foreach (NamedIdSpec tc in cfg.Touches)
                triggerMembers.Add((MakeUniqueIdent("Touch_" + tc.Name, usedTriggerIds), EdgeKind.ContactEnter, (ushort)tc.Id));
            foreach (NamedIdSpec tr in cfg.Triggers)
                triggerMembers.Add((MakeUniqueIdent("Trigger_" + tr.Name, usedTriggerIds), EdgeKind.TriggerEnter, (ushort)tr.Id));
            if (triggerMembers.Count == 0)
                triggerMembers.Add(("None", EdgeKind.Input, 0));

            sb.AppendLine("    public enum SayTrigger");
            sb.AppendLine("    {");
            for (int i = 0; i < triggerMembers.Count; i++)
                sb.Append("        ").Append(triggerMembers[i].ident).Append(" = ").Append(i).AppendLine(",");
            sb.AppendLine("    }");
            sb.AppendLine();

            sb.AppendLine("    [NeedleTools]");
            sb.Append("    public partial interface ").AppendLine(cfg.CommandInterface);
            sb.AppendLine("    {");

            var usedMethodNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (cfg.IncludeRuleVerbs)
            {
                usedMethodNames.Add("RuleWhen");
                usedMethodNames.Add("RuleIfValue");
                usedMethodNames.Add("RuleIfHas");
                usedMethodNames.Add("RuleThen");
                usedMethodNames.Add("RuleFor");
                usedMethodNames.Add("RuleHold");
                usedMethodNames.Add("RuleUndo");
                usedMethodNames.Add("RuleDone");
                usedMethodNames.Add("RuleConfirm");
                usedMethodNames.Add("RuleCancel");
            }
            var methodMeta = new List<(int verbIndex, string methodName, bool hasTarget, bool namedOnly, uint textWhoMask, string defaultWho, bool hasAmount, bool hasFrames, bool hasPlace, bool isQuery, bool isUndo, bool isRevokeAll)>();

            for (int i = 0; i < verbs.Length; i++)
            {
                VerbSpec v = verbs[i].Spec;
                if ((v.IssuerClasses & ~(1 << 7)) == 0 && v.Recipe == Recipe.ArmReactor)
                    continue;
                if (v.Recipe == Recipe.ArmReactor)
                    continue;

                string mName = MakeUniqueIdent(string.IsNullOrEmpty(v.ToolName) ? v.Name : v.ToolName, usedMethodNames);
                string desc = Escape(string.IsNullOrEmpty(v.Description) ? ("Execute " + v.Name) : v.Description);
                bool isRevokeAll = v.Recipe == Recipe.RevokeAll;
                bool isUndo = v.Recipe == Recipe.Undo;
                bool isQuery = v.Recipe == Recipe.Query;
                bool hasTarget = (verbs[i].Flags & VerbFlags.NeedsTarget) != 0 || (v.WhoMask & ~(1 << (int)Who.Me) & ~(1 << (int)Who.None)) != 0;
                bool hasPlace = (verbs[i].Flags & VerbFlags.WithPlace) != 0;
                bool hasAmount = v.Recipe == Recipe.Send || v.Recipe == Recipe.StatGrant || v.Recipe == Recipe.HostOp || v.Recipe == Recipe.HostGrant;
                bool hasFrames = v.MaxFrames > 0 && (v.Recipe == Recipe.FlagGrant || v.Recipe == Recipe.StatGrant || v.Recipe == Recipe.HostGrant);
                bool hasWith = (verbs[i].Flags & VerbFlags.WithIsOpAmount) != 0;
                bool allowsNamed = !isRevokeAll && !isUndo && hasTarget && (v.WhoMask & (1u << (int)Who.Named)) != 0;
                bool onlyNamed = allowsNamed && (v.WhoMask & ~((1u << (int)Who.None) | (1u << (int)Who.Named))) == 0;

                string defaultWho = "MyTarget";
                if ((v.WhoMask & (1u << (int)Who.MyTarget)) != 0) defaultWho = "MyTarget";
                else if ((v.WhoMask & (1u << (int)Who.Me)) != 0) defaultWho = "Me";
                else if ((v.WhoMask & (1u << (int)Who.Aimed)) != 0) defaultWho = "Aimed";
                else if ((v.WhoMask & (1u << (int)Who.LastAttacker)) != 0) defaultWho = "LastAttacker";
                else if ((v.WhoMask & (1u << (int)Who.Selection)) != 0) defaultWho = "Selection";
                else if ((v.WhoMask & (1u << (int)Who.Set)) != 0) defaultWho = "Set";
                else if ((v.WhoMask & (1u << (int)Who.Named)) != 0) defaultWho = "Named";

                uint textWhoMask = allowsNamed && !onlyNamed ? v.WhoMask & ~((1u << (int)Who.None) | (1u << (int)Who.Named)) : 0u;

                void EmitToolDeclaration(string toolMethodName, string toolDesc, bool emitNamedParam)
                {
                    sb.Append("        [Tool(\"").Append(toolDesc).AppendLine("\")]");
                    sb.Append("        void ").Append(toolMethodName).Append('(');
                    bool firstParam = true;
                    void AppendSep() { if (!firstParam) sb.Append(", "); firstParam = false; }

                    if (emitNamedParam)
                    {
                        AppendSep();
                        sb.Append("[Param(\"Unit name\")] Utf8Text32 named");
                    }
                    else if (textWhoMask != 0)
                    {
                        AppendSep();
                        sb.Append("[global::Needle.Arg(Inferred = true), Param(\"").Append(TargetKeywordsDoc(textWhoMask)).Append("\")] Utf8Text32 target");
                    }
                    else if (!isRevokeAll && !isUndo && hasTarget)
                    {
                        AppendSep();
                        sb.Append("[global::Needle.Arg(Inferred = true), Param(\"Who this targets\")] SayWho who = SayWho.").Append(defaultWho);
                    }
                    if (hasAmount)
                    {
                        AppendSep();
                        string pName = string.IsNullOrEmpty(v.ParamName) ? "amount" : MakeIdentifierLower(v.ParamName);
                        sb.Append("[Param(\"Magnitude\")] int ").Append(pName).Append(" = ").Append(v.DefaultAmount);
                    }
                    if (hasWith)
                    {
                        AppendSep();
                        sb.Append("[Param(\"").Append(Escape(WithDoc(v))).Append("\")] int ").Append(WithParam(v)).Append(" = 0");
                    }
                    if (hasFrames)
                    {
                        AppendSep();
                        sb.Append("[Param(\"Duration in frames (0 for permanent)\")] int frames = ").Append(v.DefaultFrames);
                    }
                    if (hasPlace)
                    {
                        AppendSep();
                        sb.Append("[Param(\"Grid/world X coordinate\")] int x = 0, [Param(\"Grid/world Y coordinate\")] int y = 0");
                    }
                    if (v.Recipe == Recipe.StatGrant && verbs[i].Spec.ShapeMask != 0 && (verbs[i].Spec.ShapeMask & (verbs[i].Spec.ShapeMask - 1)) != 0)
                    {
                        AppendSep();
                        sb.Append("[Param(\"Modifier stacking shape\")] SayShape shape = SayShape.").Append(v.DefaultShape);
                    }

                    sb.AppendLine(");");
                    methodMeta.Add((i, toolMethodName, !isRevokeAll && !isUndo && hasTarget, emitNamedParam, emitNamedParam ? 0u : textWhoMask, defaultWho, hasAmount, hasFrames, hasPlace, isQuery, isUndo, isRevokeAll));
                }

                EmitToolDeclaration(mName, desc, onlyNamed);
            }

            sb.AppendLine("    }");
            sb.AppendLine();

            string ruleInterface = RuleInterfaceName(cfg.CommandInterface);
            if (cfg.IncludeRuleVerbs)
            {
                sb.AppendLine("    [NeedleTools]");
                sb.Append("    public partial interface ").AppendLine(ruleInterface);
                sb.AppendLine("    {");
                sb.AppendLine("        [Tool(\"Start a rule with the event, input, clip, or area trigger.\")]");
                sb.AppendLine("        void RuleWhen([Param(\"Trigger source\")] SayTrigger trigger, [Param(\"Fire when ending instead of starting\")] bool ends = false);");
                sb.AppendLine("        [Tool(\"Add a numeric stat or intrinsic condition to the rule.\")]");
                sb.AppendLine("        void RuleIfValue([Param(\"Stat or intrinsic\")] SayLane stat, [Param(\"Comparison operator\")] SayCmp op, [Param(\"Value or percentage\")] int value, [Param(\"Points or percent\")] SayUnit unit = SayUnit.Points, [Param(\"Denominator stat when percent\")] SayLane ofStat = (SayLane)0);");
                sb.AppendLine("        [Tool(\"Add an event or flag presence condition to the rule.\")]");
                sb.AppendLine("        void RuleIfHas([Param(\"Event or flag\")] SayEvent ev, [Param(\"True if active, false if absent\")] bool active = true);");
                sb.AppendLine("        [Tool(\"Set the effect verb the rule fires.\")]");
                sb.AppendLine("        void RuleThen([Param(\"Verb to fire\")] SayVerb verb, [Param(\"Amount\")] int amount = 0, [Param(\"Duration in frames\")] int frames = 0, [Param(\"Target self instead of trigger subject\")] bool onSelf = true);");
                sb.AppendLine("        [Tool(\"Specify who the rule applies to.\")]");
                sb.AppendLine("        void RuleFor([Param(\"Scope class\")] SayClass cls = SayClass.Any, [Param(\"Optional template or lane id\")] int arg = 0);");
                sb.AppendLine("        [Tool(\"Specify how long the rule effect holds.\")]");
                sb.AppendLine("        void RuleHold([Param(\"Hold mode\")] SayHold hold = SayHold.Unset, [Param(\"Frames when Hold is Frames\")] int frames = 0);");
                sb.AppendLine("        [Tool(\"Undo the last clause of the current rule draft.\")]");
                sb.AppendLine("        void RuleUndo();");
                sb.AppendLine("        [Tool(\"Build and check the completed rule draft.\")]");
                sb.AppendLine("        void RuleDone();");
                sb.AppendLine("        [Tool(\"Confirm a pending rule or high-risk command.\")]");
                sb.AppendLine("        void RuleConfirm();");
                sb.AppendLine("        [Tool(\"Cancel the pending rule or command.\")]");
                sb.AppendLine("        void RuleCancel();");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            string sinkName = "BondSaySink";
            sb.Append("    public unsafe struct ").Append(sinkName).Append(" : ").Append(cfg.CommandInterface);
            if (cfg.IncludeRuleVerbs) sb.Append(", ").Append(ruleInterface);
            sb.AppendLine();
            sb.AppendLine("    {");
            sb.AppendLine("        public BondLoop Bond;");
            sb.AppendLine("        public BondTables* Tables;");
            sb.AppendLine("        public BondContext Context;");
            sb.AppendLine("        public ushort Issuer;");
            sb.AppendLine("        public ushort ConfidenceBp;");
            sb.AppendLine("        public uint Now;");
            sb.AppendLine("        public RuleDraft Draft;");
            sb.AppendLine("        public RuleReason LastRuleReason;");
            sb.AppendLine("        public RuleSet BuiltRule;");
            sb.AppendLine("        public int LastChain;");
            sb.AppendLine("        public AdmitResult LastResult;");
            sb.AppendLine("        public BondCommand LastCommand;");
            sb.AppendLine("        public byte* Sentence;");
            sb.AppendLine("        public int SentenceLength;");
            sb.AppendLine("        public TargetFix LastFix;");
            sb.AppendLine();
            sb.AppendLine("        public AdmitResult Admit(BondCommand cmd)");
            sb.AppendLine("        {");
            sb.AppendLine("            LastCommand = cmd;");
            sb.AppendLine("            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);");
            sb.AppendLine("            return LastResult;");
            sb.AppendLine("        }");
            sb.AppendLine();

            foreach (var mm in methodMeta)
            {
                VerbSpec v = verbs[mm.verbIndex].Spec;
                sb.Append("        public void ").Append(mm.methodName).Append('(');
                bool firstParam = true;
                void AppendSep() { if (!firstParam) sb.Append(", "); firstParam = false; }
                if (mm.namedOnly)
                {
                    AppendSep();
                    sb.Append("Utf8Text32 named");
                }
                else if (mm.textWhoMask != 0)
                {
                    AppendSep();
                    sb.Append("Utf8Text32 target");
                }
                else if (mm.hasTarget)
                {
                    AppendSep();
                    sb.Append("SayWho who = SayWho.").Append(mm.defaultWho);
                }
                if (mm.hasAmount)
                {
                    AppendSep();
                    string pName = string.IsNullOrEmpty(v.ParamName) ? "amount" : MakeIdentifierLower(v.ParamName);
                    sb.Append("int ").Append(pName).Append(" = ").Append(v.DefaultAmount);
                }
                bool sayWith = (v.Flags & VerbFlags.WithIsOpAmount) != 0;
                if (sayWith)
                {
                    AppendSep();
                    sb.Append("int ").Append(WithParam(v)).Append(" = 0");
                }
                if (mm.hasFrames)
                {
                    AppendSep();
                    sb.Append("int frames = ").Append(v.DefaultFrames);
                }
                if (mm.hasPlace)
                {
                    AppendSep();
                    sb.Append("int x = 0, int y = 0");
                }
                if (v.Recipe == Recipe.StatGrant && v.ShapeMask != 0 && (v.ShapeMask & (v.ShapeMask - 1)) != 0)
                {
                    AppendSep();
                    sb.Append("SayShape shape = SayShape.").Append(v.DefaultShape);
                }
                sb.AppendLine(")");
                sb.AppendLine("        {");
                sb.AppendLine("            BondCommand cmd = default;");
                sb.Append("            cmd.Verb = ").Append(mm.verbIndex).AppendLine(";");
                if (mm.namedOnly)
                {
                    sb.AppendLine("            cmd.Who = named.Length > 0 ? Who.Named : Who.None;");
                    sb.AppendLine("            if (named.Length > 0)");
                    sb.AppendLine("                cmd.NameHash = Hash64.Name(named.Span);");
                }
                else if (mm.textWhoMask != 0)
                {
                    sb.Append("            cmd.Who = WhoOf(target.Span, 0x").Append(mm.textWhoMask.ToString("X")).AppendLine("u);");
                    sb.AppendLine("            if (cmd.Who == Who.Named && target.Length > 0)");
                    sb.AppendLine("                cmd.NameHash = Hash64.Name(target.Span);");
                    sb.AppendLine("            else if (cmd.Who == Who.Named)");
                    sb.AppendLine("                cmd.Who = Who.None;");
                    EmitSpokenTargetFix(sb, v.WhoMask);
                }
                else if (mm.hasTarget)
                {
                    sb.AppendLine("            cmd.Who = (Who)who;");
                    EmitSpokenTargetFix(sb, v.WhoMask);
                }
                else
                {
                    sb.AppendLine("            cmd.Who = Who.None;");
                }
                if (mm.hasAmount)
                {
                    string pName = string.IsNullOrEmpty(v.ParamName) ? "amount" : MakeIdentifierLower(v.ParamName);
                    sb.Append("            cmd.Amount = ").Append(pName).AppendLine(";");
                    sb.AppendLine("            cmd.Presence |= Has.Amount;");
                }
                if (sayWith)
                {
                    sb.Append("            cmd.Arg0 = unchecked((uint)").Append(WithParam(v)).AppendLine(");");
                    sb.AppendLine("            cmd.Presence |= Has.Arg0;");
                }
                if (mm.hasFrames)
                {
                    sb.AppendLine("            cmd.Frames = frames;");
                    sb.AppendLine("            cmd.Presence |= Has.Frames;");
                }
                if (mm.hasPlace)
                {
                    sb.AppendLine("            Context.NoPlace = x == 0 && y == 0 ? (byte)1 : (byte)0;");
                    sb.AppendLine("            Context.PlaceX = x;");
                    sb.AppendLine("            Context.PlaceY = y;");
                    sb.AppendLine("            cmd.Arg0 = unchecked((uint)x);");
                    sb.AppendLine("            cmd.Arg1 = unchecked((uint)y);");
                    sb.AppendLine("            cmd.Presence |= Has.Arg0 | Has.Arg1;");
                }
                if (v.Recipe == Recipe.StatGrant && v.ShapeMask != 0 && (v.ShapeMask & (v.ShapeMask - 1)) != 0)
                {
                    sb.AppendLine("            cmd.Arg0 = (uint)shape;");
                    sb.AppendLine("            cmd.Presence |= Has.Arg0;");
                }
                sb.AppendLine("            Admit(cmd);");
                sb.AppendLine("        }");
                sb.AppendLine();
            }

            if (cfg.IncludeRuleVerbs)
            {
                sb.AppendLine("        public void RuleWhen(SayTrigger trigger, bool ends = false)");
                sb.AppendLine("        {");
                sb.AppendLine("            EdgeKind kind;");
                sb.AppendLine("            ushort id;");
                sb.AppendLine("            switch ((int)trigger)");
                sb.AppendLine("            {");
                for (int i = 0; i < triggerMembers.Count; i++)
                {
                    EdgeKind startKind = triggerMembers[i].kind;
                    EdgeKind endKind = startKind == EdgeKind.EventEnter ? EdgeKind.EventLeave
                        : startKind == EdgeKind.ClipStart ? EdgeKind.ClipEnd
                        : startKind == EdgeKind.AreaEnter ? EdgeKind.AreaLeave
                        : startKind == EdgeKind.ContactEnter ? EdgeKind.ContactLeave
                        : startKind == EdgeKind.TriggerEnter ? EdgeKind.TriggerLeave
                        : startKind;
                    sb.Append("                case ").Append(i).Append(": kind = ends ? EdgeKind.").Append(endKind)
                      .Append(" : EdgeKind.").Append(startKind).Append("; id = ").Append(triggerMembers[i].id).AppendLine("; break;");
                }
                sb.AppendLine("                default: LastRuleReason = RuleReason.BadTrigger; return;");
                sb.AppendLine("            }");
                sb.AppendLine("            LastRuleReason = Draft.When(kind, id);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleIfValue(SayLane stat, SayCmp op, int value, SayUnit unit = SayUnit.Points, SayLane ofStat = (SayLane)0)");
                sb.AppendLine("        {");
                sb.AppendLine("            if (unit == SayUnit.Percent)");
                sb.AppendLine("                LastRuleReason = Draft.IfPercent((ushort)stat, (Cmp)op, value, (ushort)ofStat);");
                sb.AppendLine("            else");
                sb.AppendLine("                LastRuleReason = Draft.IfValue((ushort)stat, (Cmp)op, value);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleIfHas(SayEvent ev, bool active = true)");
                sb.AppendLine("        {");
                sb.AppendLine("            LastRuleReason = Draft.IfLevel((ushort)ev, active);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleThen(SayVerb verb, int amount = 0, int frames = 0, bool onSelf = true)");
                sb.AppendLine("        {");
                sb.AppendLine("            LastRuleReason = Draft.Then((ushort)verb, amount, frames, onSelf ? EffectTo.Self : EffectTo.Other, 0u);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleFor(SayClass cls = SayClass.Any, int arg = 0)");
                sb.AppendLine("        {");
                sb.AppendLine("            LastRuleReason = Draft.For((ClassKind)cls, (uint)arg);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleHold(SayHold hold = SayHold.Unset, int frames = 0)");
                sb.AppendLine("        {");
                sb.AppendLine("            LastRuleReason = Draft.HoldAs((Hold)hold, frames);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleUndo()");
                sb.AppendLine("        {");
                sb.AppendLine("            LastRuleReason = Draft.UndoLast();");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleDone()");
                sb.AppendLine("        {");
                sb.AppendLine("            if (Tables == null) { LastRuleReason = RuleReason.BadEffect; LastChain = -1; return; }");
                sb.AppendLine("            LastRuleReason = Draft.Build(ref *Tables, out BuiltRule);");
                sb.AppendLine("            if (LastRuleReason != RuleReason.None) { LastChain = -1; return; }");
                sb.AppendLine("            LastChain = Bond.ChainWith(ref BuiltRule.On);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleConfirm()");
                sb.AppendLine("        {");
                sb.AppendLine("            if (BuiltRule.Count > 0)");
                sb.AppendLine("            {");
                sb.AppendLine("                LastResult = ArmReactorDef(ref BuiltRule.On);");
                sb.AppendLine("                Draft.Clear();");
                sb.AppendLine("                BuiltRule = default;");
                sb.AppendLine("                return;");
                sb.AppendLine("            }");
                sb.AppendLine("            LastResult = Bond.Confirm(Issuer, Now);");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        public void RuleCancel()");
                sb.AppendLine("        {");
                sb.AppendLine("            Bond.CancelPending(Issuer);");
                sb.AppendLine("            Draft.Clear();");
                sb.AppendLine("            BuiltRule = default;");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        AdmitResult ArmReactorDef(ref ReactorDef def)");
                sb.AppendLine("        {");
                sb.AppendLine("            ushort armVerb = FindArmReactorVerb();");
                sb.AppendLine("            if (armVerb == ushort.MaxValue)");
                sb.AppendLine("                return new AdmitResult { Verdict = Verdict.Rejected, Reason = Reason.BadArgument };");
                sb.AppendLine("            int id = Bond.FindReactor(ref def);");
                sb.AppendLine("            bool fresh = id < 0;");
                sb.AppendLine("            if (fresh) id = Bond.DefineReactor(ref def);");
                sb.AppendLine("            if (id < 0)");
                sb.AppendLine("                return new AdmitResult { Verdict = Verdict.Rejected, Reason = Reason.BadArgument };");
                sb.AppendLine("            BondCommand cmd = default;");
                sb.AppendLine("            cmd.Verb = armVerb;");
                sb.AppendLine("            cmd.Who = Who.None;");
                sb.AppendLine("            cmd.Presence = Has.Arg0;");
                sb.AppendLine("            cmd.Arg0 = (uint)id;");
                sb.AppendLine("            AdmitResult admit = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);");
                sb.AppendLine("            if (fresh && admit.Verdict == Verdict.Rejected) Bond.UndefineReactor(id);");
                sb.AppendLine("            return admit;");
                sb.AppendLine("        }");
                sb.AppendLine();

                sb.AppendLine("        ushort FindArmReactorVerb()");
                sb.AppendLine("        {");
                sb.AppendLine("            if (Tables == null) return ushort.MaxValue;");
                sb.AppendLine("            for (int i = 0; i < Tables->VerbCount; i++)");
                sb.AppendLine("                if (Tables->Verbs[i].Recipe == Recipe.ArmReactor) return (ushort)i;");
                sb.AppendLine("            return ushort.MaxValue;");
                sb.AppendLine("        }");
            }

            bool anyTextTarget = false;
            foreach (var mm in methodMeta) anyTextTarget |= mm.textWhoMask != 0;
            if (anyTextTarget) EmitWhoOf(sb);

            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static readonly (Who who, string word)[] TargetKeywords =
        {
            (Who.Me, "me"), (Who.MyTarget, "my_target"), (Who.Aimed, "aimed"),
            (Who.LastAttacker, "last_attacker"), (Who.Selection, "selection"), (Who.Set, "set"),
        };

        static void EmitSpokenTargetFix(StringBuilder sb, uint verbWhoMask)
        {
            if ((verbWhoMask & (1u << (int)Who.Named)) == 0) return;
            sb.Append("            LastFix = Sentence == null ? TargetFix.Kept : SpokenTargets.Fix(new ReadOnlySpan<byte>(Sentence, SentenceLength), ref cmd, Bond.Names, 0x")
              .Append(verbWhoMask.ToString("X")).AppendLine("u);");
        }

        static string TargetKeywordsDoc(uint whoMask)
        {
            var doc = new StringBuilder();
            foreach (var (who, word) in TargetKeywords)
                if ((whoMask & (1u << (int)who)) != 0) doc.Append(word).Append(", ");
            return doc.Append("or a unit's name").ToString();
        }

        static void EmitWhoOf(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("        public static Who WhoOf(ReadOnlySpan<byte> text, uint allowed)");
            sb.AppendLine("        {");
            foreach (var (who, word) in TargetKeywords)
                sb.Append("            if ((allowed & (1u << (int)Who.").Append(who).Append(")) != 0 && Keyword(text, Kw").Append(who)
                  .Append(")) return Who.").Append(who).AppendLine(";");
            sb.AppendLine("            return Who.Named;");
            sb.AppendLine("        }");
            sb.AppendLine();
            foreach (var (who, word) in TargetKeywords)
            {
                sb.Append("        static ReadOnlySpan<byte> Kw").Append(who).Append(" => new byte[] { ");
                for (int i = 0; i < word.Length; i++)
                    sb.Append(i == 0 ? "" : ", ").Append("(byte)'").Append(word[i]).Append('\'');
                sb.AppendLine(" };");
            }
            sb.AppendLine();
            sb.AppendLine("        static bool Keyword(ReadOnlySpan<byte> text, ReadOnlySpan<byte> word)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (text.Length != word.Length) return false;");
            sb.AppendLine("            for (int i = 0; i < text.Length; i++)");
            sb.AppendLine("            {");
            sb.AppendLine("                byte c = text[i];");
            sb.AppendLine("                if (c == (byte)' ') c = (byte)'_';");
            sb.AppendLine("                else if (c >= (byte)'A' && c <= (byte)'Z') c = (byte)(c + 32);");
            sb.AppendLine("                if (c != word[i]) return false;");
            sb.AppendLine("            }");
            sb.AppendLine("            return true;");
            sb.AppendLine("        }");
        }

        public static string RuleInterfaceName(string commandInterface)
        {
            const string suffix = "Commands";
            if (commandInterface.EndsWith(suffix, StringComparison.Ordinal) && commandInterface.Length > suffix.Length)
                return commandInterface.Substring(0, commandInterface.Length - suffix.Length) + "Rule" + suffix;
            return commandInterface + "Rules";
        }

        static string MakeUniqueIdent(string raw, HashSet<string> used)
        {
            var sb = new StringBuilder(raw.Length + 4);
            bool cap = true;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsLetterOrDigit(c))
                {
                    if (sb.Length == 0 && char.IsDigit(c))
                        sb.Append('_');
                    sb.Append(cap ? char.ToUpperInvariant(c) : c);
                    cap = false;
                }
                else
                {
                    cap = true;
                }
            }
            if (sb.Length == 0)
                sb.Append("Item");
            string baseIdent = sb.ToString();
            string ident = baseIdent;
            int n = 2;
            while (!used.Add(ident))
                ident = baseIdent + "_" + n++;
            return ident;
        }

        static string WithParam(VerbSpec v) => string.IsNullOrEmpty(v.WithName) ? "withValue" : MakeIdentifierLower(v.WithName);

        static string WithDoc(VerbSpec v) => string.IsNullOrEmpty(v.WithName) ? "Second number" : char.ToUpperInvariant(v.WithName[0]) + v.WithName.Substring(1);

        static string MakeIdentifierLower(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsLetterOrDigit(c) || c == '_')
                {
                    if (sb.Length == 0 && char.IsDigit(c)) sb.Append('_');
                    sb.Append(sb.Length == 0 ? char.ToLowerInvariant(c) : c);
                }
            }
            if (sb.Length == 0) return "value";
            string s = sb.ToString();
            if (Taken.Contains(s))
                return s + "Arg";
            return s;
        }

        static readonly HashSet<string> Taken = new HashSet<string>(StringComparer.Ordinal)
        {
            "who", "frames", "shape", "x", "y", "z",
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
            "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
            "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
            "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
            "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
            "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
        };

        static string Escape(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\r' || c == '\n') sb.Append(' ');
                else if (c < 0x20 || c == '\u0085' || c == '\u2028' || c == '\u2029') sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
