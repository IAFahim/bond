using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;
using Bond.Gen;
using Sv.Host;
using Sv.Rules;
using Sv.Rules.Emit;
using Tl;

namespace Bond.Integration.Tests
{
    internal static unsafe class TestArenaHelper
    {
        /// <summary>The sv lego pack. Set BOND_SV_ROOT to an sv checkout, otherwise sv is expected next to this repo
        /// (the folder that holds BOND-CORE.md, found by walking up from the test binary).</summary>
        public static readonly string LegoPackFolder = System.IO.Path.Combine(SvRoot(), "packs", "lego");

        private static string SvRoot()
        {
            string env = Environment.GetEnvironmentVariable("BOND_SV_ROOT");
            if (!string.IsNullOrEmpty(env)) return env;
            return System.IO.Path.Combine(System.IO.Directory.GetParent(BondRoot())!.FullName, "sv");
        }

        /// <summary>The bond repo root: the folder that holds BOND-CORE.md, found by walking up from the test binary.</summary>
        public static string BondRoot()
        {
            for (var d = new System.IO.DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "BOND-CORE.md")))
                    return d.FullName;
            throw new InvalidOperationException("bond repo root not found; set BOND_SV_ROOT to an sv checkout");
        }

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
                }
                if (name == null) return -1;
                if (Encoding.UTF8.GetByteCount(name) > destination.Length) return -2;
                return Encoding.UTF8.GetBytes(name, destination);
            }

            public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
            {
                string s = Encoding.UTF8.GetString(name);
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
                }
                return false;
            }
        }

        public static (PackPlan Plan, HostPack Pack) LoadLegoPack()
        {
            PackSource src = PackEmitter.ReadFolder(LegoPackFolder);
            Sv.Rules.Passes.CompileUnit compiled = PackEmitter.Compile(src);
            if (compiled.Diagnostics.Errors > 0 || compiled.Plan == null)
                throw new InvalidOperationException("Failed to compile Lego sv pack.");
            return (compiled.Plan, HostPack.From(compiled.Plan));
        }

        public static string BuildLegoSpeakJson(bool autoExtractSvCauses = true, bool includeHitCauses = true)
        {
            string auto = autoExtractSvCauses ? "true" : "false";
            string hitCauses = includeHitCauses
                ? "\"causes\": [ { \"kind\": \"EventEnter\", \"target\": \"LowHealth\" }, { \"kind\": \"EventEnter\", \"target\": \"Dead\" } ],"
                : "";
            return $$"""
            {
              "namespace": "Bond.Integration.Tests.Generated",
              "commandInterface": "IBondGeneratedCommands",
              "includeRuleVerbs": true,
              "autoExtractSvCauses": {{auto}},
              "acceptAt": [ 0, 7500, 9000, 9500 ],
              "askAt": [ 0, 3000, 7000, 8000 ],
              "inputs": [ { "name": "HitButton", "id": 0 }, { "name": "JumpButton", "id": 1 } ],
              "clips": [ { "name": "IntroClip", "id": 1 }, { "name": "LoopClip", "id": 2 } ],
              "areas": [ { "name": "FireZone", "id": 0 } ],
              "verbs": [
                {
                  "name": "hit",
                  "description": "Deal physical damage",
                  "recipe": "Send",
                  "risk": "Low",
                  "recordKind": "None",
                  "channel": "Physical",
                  "min": 1,
                  "max": 500,
                  "defaultAmount": 20,
                  {{hitCauses}}
                  "flags": [ "NeedsTarget", "SourceIsSpeaker" ],
                  "who": [ "Me", "MyTarget", "Aimed", "Named", "Set" ]
                },
                {
                  "name": "heal",
                  "description": "Restore health",
                  "recipe": "Send",
                  "risk": "Low",
                  "recordKind": "None",
                  "channel": "Healing",
                  "min": 1,
                  "max": 500,
                  "defaultAmount": 25,
                  "flags": [ "NeedsTarget" ],
                  "who": [ "Me", "MyTarget", "Named", "Set" ]
                },
                {
                  "name": "fire_hit",
                  "description": "Deal fire damage",
                  "recipe": "Send",
                  "risk": "Low",
                  "recordKind": "None",
                  "channel": "Fire",
                  "min": 1,
                  "max": 500,
                  "defaultAmount": 30,
                  "flags": [ "NeedsTarget" ],
                  "who": [ "Me", "MyTarget", "Named" ]
                },
                {
                  "name": "boost_power",
                  "description": "Grant temporary power stat",
                  "recipe": "StatGrant",
                  "risk": "Low",
                  "stat": "Power",
                  "defaultShape": "Added",
                  "shapeMask": [ "Added", "Additive", "Multi" ],
                  "layer": "Core",
                  "min": -50,
                  "max": 200,
                  "defaultAmount": 10,
                  "maxFrames": 600,
                  "defaultFrames": 120,
                  "flags": [ "NeedsTarget" ],
                  "who": [ "Me", "MyTarget", "Set" ]
                },
                {
                  "name": "stun",
                  "description": "Apply stun ticks",
                  "recipe": "FlagGrant",
                  "risk": "Medium",
                  "recordKind": "None",
                  "channel": "StunTime",
                  "min": 1,
                  "max": 100,
                  "defaultAmount": 5,
                  "maxFrames": 300,
                  "defaultFrames": 60,
                  "flags": [ "NeedsTarget" ],
                  "who": [ "MyTarget", "Named" ]
                },
                {
                  "name": "play_tl",
                  "description": "Start a tl timeline",
                  "recipe": "HostGrant",
                  "risk": "Low",
                  "hostKind": "TlStart",
                  "hostUndoKind": "TlStop",
                  "min": 1,
                  "max": 8,
                  "defaultAmount": 1,
                  "maxFrames": 600,
                  "defaultFrames": 60,
                  "who": [ "Me", "MyTarget" ]
                },
                {
                  "name": "place_aura",
                  "description": "Place a Gi influence stamp",
                  "recipe": "HostOp",
                  "risk": "Low",
                  "hostKind": "GiPlace",
                  "flags": [ "WithPlace" ],
                  "who": [ "Me", "MyTarget" ]
                },
                {
                  "name": "play_motion",
                  "description": "Play an SA.Animation clip",
                  "recipe": "HostOp",
                  "risk": "Low",
                  "hostKind": "SaPlayClip",
                  "min": 0,
                  "max": 8,
                  "defaultAmount": 0,
                  "who": [ "Me", "MyTarget" ]
                },
                {
                  "name": "revoke_power",
                  "description": "Revoke power buffs",
                  "recipe": "Revoke",
                  "risk": "Low",
                  "revokesVerb": "boost_power",
                  "flags": [ "NeedsTarget" ],
                  "who": [ "MyTarget", "Me" ]
                },
                {
                  "name": "undo",
                  "description": "Undo last command",
                  "recipe": "Undo",
                  "risk": "Low",
                  "who": [ "None" ]
                },
                {
                  "name": "revoke_all",
                  "description": "Revoke all grants",
                  "recipe": "RevokeAll",
                  "risk": "High",
                  "who": [ "None" ]
                },
                {
                  "name": "arm_reactor",
                  "description": "Arm a reactor rule",
                  "recipe": "ArmReactor",
                  "risk": "Medium",
                  "allowedIssuers": [ "Designer", "Dev", "Player" ],
                  "who": [ "None" ]
                }
              ]
            }
            """;
        }

        /// <summary>
        /// The Lego pack's rules.bond.json: the playground preset rules (RuleScenarioRunnerTests.Rules, same order)
        /// as rows (issue #10). Each row must build the same rule as its text.
        /// </summary>
        public static string BuildLegoRulesJson()
        {
            return """
            {
              "rules": [
                { "name": "reactive_thorns",
                  "when": { "input": "HitButton" },
                  "then": [ { "verb": "boost_power", "amount": 35, "frames": 180 } ] },
                { "name": "low_hp_shield",
                  "when": { "event": "LowHealth", "edge": "starts" },
                  "if": [ { "lane": "Shield", "cmp": "=", "value": 0 } ],
                  "then": [ { "verb": "boost_power", "amount": 80, "frames": 45 } ] },
                { "name": "loop_trap_first",
                  "when": { "event": "LowHealth" },
                  "then": [ { "verb": "boost_power", "amount": 80, "frames": 30 } ] },
                { "name": "loop_trap_second",
                  "when": { "event": "Stunned", "edge": "starts" },
                  "then": [ { "verb": "boost_power", "amount": 25 } ] },
                { "name": "readme_example",
                  "when": { "input": "HitButton" },
                  "if": [ { "lane": "Health", "cmp": "<", "percent": 50, "of": "MaxHealth" } ],
                  "then": [ { "verb": "boost_power", "amount": 80, "frames": 60 } ] },
                { "name": "low_hp_not_stunned",
                  "when": { "input": "HitButton" },
                  "if": [ { "lane": "Health", "cmp": "<", "ratio": [1, 5], "of": "MaxHealth" },
                          { "lane": "Shield", "cmp": ">", "value": 5 },
                          { "not_in": "Stunned" } ],
                  "then": [ { "verb": "boost_power", "amount": 12, "frames": 8 } ] }
              ]
            }
            """;
        }

        public static string BuildLegoWordsJson()
        {
            return """
            {
              "aliases": [
                { "kind": "Lane", "spoken": "hp", "target": "Health" },
                { "kind": "Verb", "spoken": "strike", "target": "hit" }
              ]
            }
            """;
        }

        public static LiveBondTables BuildLiveTables(PackPlan plan, BondPackConfig cfg)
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
                if (!string.IsNullOrEmpty(s.RevokesVerb))
                    row.RevokesVerb = (ushort)emitted.VerbIndexByName[s.RevokesVerb];
                if ((byte)row.HostKind >= BondPorts.GiPlace && (byte)row.HostKind <= BondPorts.GiMove)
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

        public static byte[] BuildMinimalTlb(uint duration = 120, bool loop = true)
        {
            byte[] tlb = new byte[96];
            Span<byte> s = tlb;
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(0), 0x31424C54u);  // Magic
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4), 6u);           // Version
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(8), loop ? 1u : 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(12), duration);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(16), 0u);          // TrackCount
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(20), 1u);          // StageCount
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(24), 0u);          // PairCount
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(28), 80u);         // PairOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(32), 80u);         // StageOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(36), 96u);         // PoolOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(40), 96u);         // FrameOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(44), 96u);         // HotLength
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(48), 96u);         // Bytes
            // Stage 0 at offset 80
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(80), 0u);          // Start
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(84), duration);    // End
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(88), 96u);         // ProgramOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(92), 0u);          // ProgramCount
            return tlb;
        }

        public static byte[] BuildMinimalLibrary(int count = 4, uint duration = 120)
        {
            byte[] tlb = BuildMinimalTlb(duration, loop: true);
            var parts = new LibraryPart[count];
            for (int i = 0; i < count; i++)
                parts[i] = new LibraryPart { Name = "Clip" + i.ToString("D2"), Tlb = tlb };
            return LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);
        }
    }
}
