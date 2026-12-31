using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;
using Sv.Rules;

namespace Bond.Gen
{
    public sealed unsafe class LiveBondTables : IDisposable
    {
        public BondTables Tables;
        public readonly CompiledBondOutput Output;
        public readonly BondPackConfig Config;
        public readonly PackPlan Plan;

        public LiveBondTables(BondTables tables, CompiledBondOutput output, BondPackConfig config, PackPlan plan)
        {
            Tables = tables;
            Output = output;
            Config = config;
            Plan = plan;
        }

        public int VerbIndex(string name) => Output.VerbIndexByName[name];

        public void Dispose()
        {
            if (Tables.Verbs != null) { Mem.Free(Tables.Verbs); Tables.Verbs = null; }
            if (Tables.IssuerClass != null) { Mem.Free(Tables.IssuerClass); Tables.IssuerClass = null; }
            if (Tables.CausedEdges != null) { Mem.Free(Tables.CausedEdges); Tables.CausedEdges = null; }
        }
    }

    public static unsafe class LiveTables
    {
        public static LiveBondTables Build(PackPlan plan, BondPackConfig cfg)
        {
            CompiledBondOutput emitted = BondEmitter.Emit(plan, cfg);
            PackSchema schema = plan.Schema;

            int vCount = Math.Max(1, cfg.Verbs.Count);
            BondTables tables = default;
            tables.Verbs = (VerbRow*)Mem.Alloc((long)vCount * sizeof(VerbRow));
            tables.VerbCount = cfg.Verbs.Count;
            tables.IssuerClass = (byte*)Mem.Alloc(256);
            tables.PackHash = emitted.PackHash;
            tables.BondHash = emitted.BondHash;

            for (int r = 0; r < 4; r++)
            {
                tables.AcceptAt[r] = cfg.AcceptAt[r];
                tables.AskAt[r] = cfg.AskAt[r];
            }
            for (int i = 0; i < 256; i++)
                tables.IssuerClass[i] = cfg.IssuerClassMap[i];

            for (int i = 0; i < cfg.Verbs.Count; i++)
            {
                VerbSpec s = cfg.Verbs[i];
                VerbRow row = default;
                row.Recipe = s.Recipe;
                row.Risk = s.Risk;
                row.IssuerClasses = s.IssuerClasses;
                row.WhoMask = s.WhoMask;
                row.Flags = s.Flags;
                row.ShapeMask = s.ShapeMask == 0 ? (byte)(1 << (int)s.DefaultShape) : s.ShapeMask;
                row.DefaultShape = (byte)s.DefaultShape;
                row.Layer = (byte)s.Layer;
                row.HostKind = (OpKind)(s.HostKind != 0 ? s.HostKind : s.HostGrant);
                row.HostUndoKind = (OpKind)s.HostUndoKind;
                row.Min = s.Min;
                row.Max = s.Max;
                row.DefaultAmount = s.DefaultAmount;
                row.MaxFrames = s.MaxFrames;
                row.DefaultFrames = s.DefaultFrames;
                row.MaxTargets = s.MaxTargets;
                row.MaxAgeFrames = s.MaxAgeFrames;

                if (!string.IsNullOrEmpty(s.RecordKind))
                    row.RecordKind = (byte)schema.FindByName(ValueClass.Kind, s.RecordKind).Id;
                if (!string.IsNullOrEmpty(s.Channel))
                    row.Channel = (byte)schema.FindByName(ValueClass.Channel, s.Channel).Id;
                if (!string.IsNullOrEmpty(s.ChannelOff))
                    row.ChannelOff = (byte)schema.FindByName(ValueClass.Channel, s.ChannelOff).Id;
                if (!string.IsNullOrEmpty(s.Stat))
                {
                    var st = schema.FindByName(ValueClass.Stat, s.Stat) ?? schema.FindByName(ValueClass.Intrinsic, s.Stat);
                    row.A = (ushort)st.Id;
                }
                else if (s.HostArg >= 0)
                    row.A = (ushort)s.HostArg;
                if (!string.IsNullOrEmpty(s.RevokesVerb))
                    row.RevokesVerb = (ushort)emitted.VerbIndexByName[s.RevokesVerb];
                if (((byte)row.HostKind >= BondPorts.GiPlace && (byte)row.HostKind <= BondPorts.GiMove) || (byte)row.HostKind == BondPorts.GiStamp)
                    row.Flags |= VerbFlags.WithPlace;

                tables.Verbs[i] = row;
            }

            var causeList = new List<Cause>(emitted.AllCauses.Count);
            var hasExplicit = new bool[cfg.Verbs.Count];
            for (int i = 0; i < emitted.AllCauses.Count; i++)
            {
                var ec = emitted.AllCauses[i];
                causeList.Add(new Cause((ushort)ec.VerbIndex, ec.Kind, ec.EdgeId, ec.AtClose));
                hasExplicit[ec.VerbIndex] = true;
            }

            uint[] causedEdges = Loops.CausedEdges(causeList);
            if (causedEdges.Length > 0)
            {
                tables.CausedEdges = (uint*)Mem.Alloc((long)causedEdges.Length * sizeof(uint));
                tables.CausedEdgeCount = causedEdges.Length;
                for (int i = 0; i < causedEdges.Length; i++)
                    tables.CausedEdges[i] = causedEdges[i];
            }
            Loops.Fill(tables.Verbs, tables.VerbCount, causeList);

            for (int i = 0; i < tables.VerbCount; i++)
            {
                if (tables.Verbs[i].Causes != 0 || hasExplicit[i])
                    tables.Verbs[i].Flags |= VerbFlags.CausesKnown;
            }

            return new LiveBondTables(tables, emitted, cfg, plan);
        }
    }

    public struct PackRuleNames : IRuleNames
    {
        readonly PackSchema schema;
        readonly BondPackConfig cfg;
        readonly Dictionary<string, int> verbIndex;

        public PackRuleNames(PackSchema schema, BondPackConfig cfg, Dictionary<string, int> verbIndex)
        {
            this.schema = schema;
            this.cfg = cfg;
            this.verbIndex = verbIndex;
        }

        public bool TakesClip(uint verb) => verb < (uint)cfg.Verbs.Count && (cfg.Verbs[(int)verb].Flags & VerbFlags.AmountIsClip) != 0;

        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            string name = null;
            switch (kind)
            {
                case NameKind.Event:
                    if (schema.Events != null)
                        foreach (var e in schema.Events)
                            if ((uint)e.Id == id) { name = e.Name; break; }
                    break;
                case NameKind.Lane:
                    if (schema.Stats != null)
                        foreach (var s in schema.Stats)
                            if ((uint)s.Id == id) { name = s.Name; break; }
                    if (name == null && schema.Intrinsics != null)
                        foreach (var intr in schema.Intrinsics)
                            if ((uint)intr.Id == id) { name = intr.Name; break; }
                    break;
                case NameKind.Template:
                    if (schema.Templates != null)
                        foreach (var t in schema.Templates)
                            if ((uint)t.Id == id) { name = t.Name; break; }
                    break;
                case NameKind.Verb:
                    if ((int)id >= 0 && (int)id < cfg.Verbs.Count)
                        name = cfg.Verbs[(int)id].Name;
                    break;
                case NameKind.Input:
                    foreach (var inp in cfg.Inputs)
                        if (inp.Id == id) { name = inp.Name; break; }
                    break;
                case NameKind.Clip:
                    foreach (var cl in cfg.Clips)
                        if (cl.Id == id) { name = cl.Name; break; }
                    break;
                case NameKind.Area:
                    foreach (var ar in cfg.Areas)
                        if (ar.Id == id) { name = ar.Name; break; }
                    break;
                case NameKind.Touch:
                    foreach (var tc in cfg.Touches)
                        if (tc.Id == id) { name = tc.Name; break; }
                    break;
                case NameKind.Trigger:
                    foreach (var tr in cfg.Triggers)
                        if (tr.Id == id) { name = tr.Name; break; }
                    break;
            }
            if (name == null) return -1;
            if (Encoding.UTF8.GetByteCount(name) > destination.Length) return -2;
            return Encoding.UTF8.GetBytes(name, destination);
        }

        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
        {
            string s = Encoding.UTF8.GetString(name);
            if (FindPrimary(kind, s, out id)) return true;
            if (s.Length == 0) return false;

            string target = null;
            foreach (var alias in cfg.Aliases)
            {
                if (alias.Kind != kind || !string.Equals(alias.Spoken, s, StringComparison.Ordinal)) continue;
                if (target != null || string.IsNullOrEmpty(alias.Target)) return false;
                target = alias.Target;
            }

            return target != null && FindPrimary(kind, target, out id);
        }

        bool FindPrimary(NameKind kind, string s, out uint id)
        {
            id = 0u;
            switch (kind)
            {
                case NameKind.Event:
                    var ev = schema.FindByName(ValueClass.Event, s);
                    if (ev != null) { id = (uint)ev.Id; return true; }
                    return false;
                case NameKind.Lane:
                    var lane = schema.FindByName(ValueClass.Stat, s) ?? schema.FindByName(ValueClass.Intrinsic, s);
                    if (lane != null) { id = (uint)lane.Id; return true; }
                    return false;
                case NameKind.Template:
                    if (schema.Templates != null)
                        foreach (var t in schema.Templates)
                            if (t.Name == s) { id = (uint)t.Id; return true; }
                    return false;
                case NameKind.Verb:
                    if (verbIndex.TryGetValue(s, out int idx)) { id = (uint)idx; return true; }
                    return false;
                case NameKind.Input:
                    foreach (var inp in cfg.Inputs)
                        if (inp.Name == s) { id = inp.Id; return true; }
                    return false;
                case NameKind.Clip:
                    foreach (var cl in cfg.Clips)
                        if (cl.Name == s) { id = cl.Id; return true; }
                    return false;
                case NameKind.Area:
                    foreach (var ar in cfg.Areas)
                        if (ar.Name == s) { id = ar.Id; return true; }
                    return false;
                case NameKind.Touch:
                    foreach (var tc in cfg.Touches)
                        if (tc.Name == s) { id = tc.Id; return true; }
                    return false;
                case NameKind.Trigger:
                    foreach (var tr in cfg.Triggers)
                        if (tr.Name == s) { id = tr.Id; return true; }
                    return false;
            }
            return false;
        }
    }
}
