using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Bond.Author;
using Sv.Rules;
using Sv.Rules.Emit;

namespace Bond.Gen
{
    public static unsafe class BondBake
    {
        public const string SvRulesFile = "rules.sv.json";
        public const int FirstRowId = 9001;
        public const string RowPrefix = "bond_";

        public sealed class Baked
        {
            public string Name;
            public int Id;
            public string Row;
            public string Refused;
            public readonly List<string> Warnings = new List<string>();
            public bool Ok { get { return Refused == null; } }
        }

        public sealed class Result
        {
            public readonly List<Baked> Rules = new List<Baked>();
            public string RulesJson;
            public int BakedCount
            {
                get
                {
                    int n = 0;
                    foreach (Baked b in Rules) if (b.Ok) n++;
                    return n;
                }
            }
        }

        public static Result Bake(List<BondRuleRows.Loaded> rules, string svRulesJson, PackSchema schema, BondPackConfig cfg, ref BondTables tables, int maxDepth = 3, int depthFrames = 4)
        {
            var result = new Result();
            var taken = RowIds(svRulesJson);
            var defs = new List<ReactorDef>();
            var owners = new List<Baked>();
            foreach (BondRuleRows.Loaded rule in rules)
            {
                var baked = new Baked { Name = rule.Name, Id = FirstRowId + rule.Index };
                result.Rules.Add(baked);
                if (taken.Contains(baked.Id))
                {
                    baked.Refused = "the sv pack already has a row with id " + baked.Id;
                    continue;
                }
                if (!rule.Ok)
                {
                    baked.Refused = "the rule does not build: " + (rule.Error ?? rule.Reason.ToString());
                    continue;
                }
                if (rule.Rule.Count != 1)
                {
                    baked.Refused = "a \"while\" rule takes its grants back when the trigger ends; an sv row has no grants";
                    continue;
                }
                ReactorDef def = rule.Rule.On;
                baked.Refused = Row(RowPrefix + rule.Name, baked.Id, ref def, schema, cfg, ref tables, out baked.Row);
                if (!baked.Ok) continue;
                Warn(baked, ref def, svRulesJson, cfg, ref tables);
                WarnLaterLevels(baked, ref def, svRulesJson, schema);
                defs.Add(def);
                owners.Add(baked);
            }

            if (defs.Count > 0)
            {
                LoopReport loops = Loops.Check(defs.ToArray(), ref tables, depthFrames);
                if (!loops.CapNeverCuts(maxDepth))
                {
                    var inLoop = new HashSet<int>();
                    foreach (Loop loop in loops.Loops) foreach (int at in loop.Path) inLoop.Add(at);
                    for (int i = 0; i < owners.Count; i++)
                    {
                        if (inLoop.Count > 0 && !inLoop.Contains(i)) continue;
                        owners[i].Warnings.Add("Bond's loop check cannot prove its depth cap of " + maxDepth + " never cuts this rule (the check does not read conditions); a cut chain stops the reactor, never the row");
                    }
                }
            }

            var rows = new List<string>();
            foreach (Baked b in result.Rules) if (b.Ok) rows.Add(b.Row);
            result.RulesJson = Merge(svRulesJson, rows);
            return result;
        }

        public static Result BakeFolder(string svPackFolder, string speakPath, string wordsPath, IReadOnlyList<string> rulesPaths, string outFolder)
        {
            PackSource source = PackEmitter.ReadFolder(svPackFolder);
            Sv.Rules.Passes.CompileUnit compiled = PackEmitter.Compile(source);
            if (compiled.Diagnostics.Errors > 0 || compiled.Plan == null)
                throw new InvalidOperationException("the sv pack in " + svPackFolder + " does not compile");
            BondPackConfig cfg = BondPackConfig.Load(speakPath, wordsPath);
            using (LiveBondTables live = LiveTables.Build(compiled.Plan, cfg))
            {
                var names = new PackRuleNames(compiled.Plan.Schema, cfg, live.Output.VerbIndexByName);
                BondTables tables = live.Tables;
                var rules = new List<BondRuleRows.Loaded>();
                foreach (string rulesPath in rulesPaths)
                {
                    int offset = rules.Count;
                    foreach (BondRuleRows.Loaded rule in BondRuleRows.LoadFile(rulesPath, ref names, ref tables))
                    {
                        rule.Index += offset;
                        rules.Add(rule);
                    }
                }
                string svRules = File.ReadAllText(Path.Combine(svPackFolder, SvRulesFile), Encoding.UTF8);
                Result result = Bake(rules, svRules, compiled.Plan.Schema, cfg, ref tables);

                Directory.CreateDirectory(outFolder);
                foreach (string file in Directory.GetFiles(svPackFolder, "*.sv.json"))
                {
                    string name = Path.GetFileName(file);
                    string text = name == SvRulesFile ? result.RulesJson : File.ReadAllText(file, Encoding.UTF8);
                    File.WriteAllText(Path.Combine(outFolder, name), text, new UTF8Encoding(false));
                }

                Sv.Rules.Passes.CompileUnit baked = PackEmitter.Compile(PackEmitter.ReadFolder(outFolder));
                if (baked.Diagnostics.Errors > 0 || baked.Plan == null)
                {
                    var why = new StringBuilder("sv does not compile the baked pack in " + outFolder + ":");
                    for (int i = 0; i < baked.Diagnostics.Count; i++) why.Append("\n  ").Append(baked.Diagnostics[i]);
                    throw new InvalidOperationException(why.ToString());
                }
                return result;
            }
        }

        public static string Report(Result result)
        {
            var text = new StringBuilder();
            text.Append("bake: ").Append(result.BakedCount).Append(" of ").Append(result.Rules.Count).Append(" rules became sv rows\n");
            foreach (Baked b in result.Rules)
            {
                if (b.Ok)
                {
                    text.Append("  baked    ").Append(b.Name).Append(" -> row ").Append(b.Id).Append('\n');
                    foreach (string w in b.Warnings) text.Append("           note: ").Append(w).Append('\n');
                }
                else
                {
                    text.Append("  refused  ").Append(b.Name).Append(": ").Append(b.Refused).Append('\n');
                }
            }
            return text.ToString();
        }

        static string Row(string name, int id, ref ReactorDef def, PackSchema schema, BondPackConfig cfg, ref BondTables tables, out string row)
        {
            row = null;
            string edge;
            switch (def.Edge)
            {
                case EdgeKind.EventEnter: edge = "enter"; break;
                case EdgeKind.EventLeave: edge = "leave"; break;
                case EdgeKind.Input: return "it starts on an input; sv rows have no edge for an input, so it stays a reactor";
                case EdgeKind.ClipStart:
                case EdgeKind.ClipEnd: return "it starts on a tl clip; sv rows have no edge for a clip, so it stays a reactor";
                case EdgeKind.AreaEnter:
                case EdgeKind.AreaLeave: return "it starts on a Gi area; sv rows have no edge for an area, so it stays a reactor";
                default: return "it has no trigger";
            }
            if ((def.Flags & ReactorFlags.Once) != 0) return "\"once\" needs a memory of the first fire; an sv row has none";
            if ((def.Flags & ReactorFlags.Held) != 0) return "\"while\" takes its grants back when the trigger ends; an sv row has no grants";
            string eventName = NameOf(schema.Events, def.EdgeId);
            if (eventName == null) return "the sv pack has no event " + def.EdgeId;

            var conditions = new List<Action<Utf8JsonWriter>>();
            switch (def.Class)
            {
                case ClassKind.Any: break;
                case ClassKind.Holds:
                {
                    string lane = LaneName(schema, def.ClassArg);
                    if (lane == null) return "the sv pack has no lane " + def.ClassArg + " for \"for holders\"";
                    conditions.Add(w => Compare(w, "gt", lane, 0));
                    break;
                }
                case ClassKind.Unit: return "it is for one unit; a unit is a slot at run time, and an sv row is written for the pack";
                case ClassKind.Template: return "it is for one template; sv conditions cannot read a unit's template";
                default: return "it has an unknown class";
            }

            fixed (Cond* c = &def.C0)
            {
                for (int i = 0; i < def.CondCount; i++)
                {
                    Cond cond = c[i];
                    string why = Condition(cond, schema, conditions);
                    if (why != null) return why;
                }
            }

            var emits = new List<Action<Utf8JsonWriter>>();
            fixed (Effect* e = &def.E0)
            {
                for (int i = 0; i < def.EffectCount; i++)
                {
                    Effect fx = e[i];
                    string why = Emit(fx, cfg, ref tables, emits);
                    if (why != null) return why;
                }
            }
            if (emits.Count == 0) return "it has no effect";

            var buffer = new MemoryStream();
            using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                w.WriteStartObject();
                w.WriteNumber("id", id);
                w.WriteString("name", name);
                w.WriteString("layer", "edge");
                w.WriteString("event", eventName);
                w.WriteString("edge", edge);
                if (conditions.Count == 1)
                {
                    w.WritePropertyName("when");
                    conditions[0](w);
                }
                else if (conditions.Count > 1)
                {
                    w.WritePropertyName("when");
                    w.WriteStartObject();
                    w.WriteStartArray("and");
                    foreach (var write in conditions) write(w);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteStartArray("then");
                foreach (var write in emits) write(w);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            row = Encoding.UTF8.GetString(buffer.ToArray());
            return null;
        }

        static string Condition(Cond cond, PackSchema schema, List<Action<Utf8JsonWriter>> conditions)
        {
            switch (cond.Form)
            {
                case CondForm.ValueConst:
                {
                    string lane = LaneName(schema, cond.A);
                    if (lane == null) return "the sv pack has no lane " + cond.A;
                    string op = OpName(cond.Op);
                    if (op == null) return "a condition has an unknown comparison";
                    int value = cond.Num;
                    conditions.Add(w => Compare(w, op, lane, value));
                    return null;
                }
                case CondForm.ValueRatio:
                {
                    string lane = LaneName(schema, cond.A);
                    string of = LaneName(schema, cond.B);
                    if (lane == null || of == null) return "the sv pack has no lane " + (lane == null ? cond.A : cond.B);
                    if (cond.Den <= 0) return "a ratio needs a positive denominator";
                    string op = OpName(cond.Op);
                    if (op == null) return "a condition has an unknown comparison";
                    int num = cond.Num, den = cond.Den;
                    if (cond.Op == Cmp.Lt)
                    {
                        conditions.Add(w =>
                        {
                            w.WriteStartObject();
                            w.WriteStartArray("below");
                            w.WriteStringValue("self." + lane);
                            w.WriteStringValue("self." + of);
                            w.WriteNumberValue(num);
                            w.WriteNumberValue(den);
                            w.WriteEndArray();
                            w.WriteEndObject();
                        });
                    }
                    else
                    {
                        conditions.Add(w =>
                        {
                            w.WriteStartObject();
                            w.WriteStartArray(op);
                            w.WriteStartObject();
                            w.WriteStartArray("mul");
                            w.WriteStringValue("self." + lane);
                            w.WriteNumberValue(den);
                            w.WriteEndArray();
                            w.WriteEndObject();
                            w.WriteStartObject();
                            w.WriteStartArray("mul");
                            w.WriteNumberValue(num);
                            w.WriteStringValue("self." + of);
                            w.WriteEndArray();
                            w.WriteEndObject();
                            w.WriteEndArray();
                            w.WriteEndObject();
                        });
                    }
                    return null;
                }
                case CondForm.Level:
                {
                    string raised = NameOf(schema.Events, cond.A);
                    if (raised == null) return "the sv pack has no event " + cond.A;
                    if (cond.Num != 0)
                    {
                        conditions.Add(w => w.WriteStringValue("self." + raised));
                    }
                    else
                    {
                        conditions.Add(w =>
                        {
                            w.WriteStartObject();
                            w.WriteString("not", "self." + raised);
                            w.WriteEndObject();
                        });
                    }
                    return null;
                }
                default:
                    return "a condition has an unknown form";
            }
        }

        static string Emit(Effect fx, BondPackConfig cfg, ref BondTables tables, List<Action<Utf8JsonWriter>> emits)
        {
            if (fx.Verb >= tables.VerbCount || fx.Verb >= cfg.Verbs.Count) return "it uses an unknown verb " + fx.Verb;
            VerbRow* row = tables.Verbs + fx.Verb;
            string verb = cfg.Verbs[fx.Verb].Name;
            if (row->Recipe != Recipe.Send)
                return verb + " is a " + row->Recipe + " verb; an sv row can only send a record, so it needs a pack change (a card or a channel)";
            if (fx.To != EffectTo.Self) return verb + " goes to the other unit; an sv event has no other unit";
            if (fx.Frames != 0) return verb + " takes no duration";
            int amount = fx.Amount != 0 ? fx.Amount : row->DefaultAmount;
            if (amount < row->Min || amount > row->Max)
            {
                if ((row->Flags & VerbFlags.ClampAmount) == 0) return verb + " " + amount + " is outside the verb's limits, so the reactor never sends it";
                amount = amount < row->Min ? row->Min : row->Max;
            }
            if (amount == 0) return verb + " 0 sends nothing";
            string channel = cfg.Verbs[fx.Verb].Channel;
            if (string.IsNullOrEmpty(channel)) return verb + " has no channel";
            emits.Add(w =>
            {
                w.WriteStartObject();
                w.WriteStartObject("emit");
                w.WriteString("to", "Self");
                w.WriteString("channel", channel);
                w.WriteNumber("amount", amount);
                w.WriteEndObject();
                w.WriteEndObject();
            });
            return null;
        }

        static void Warn(Baked baked, ref ReactorDef def, string svRulesJson, BondPackConfig cfg, ref BondTables tables)
        {
            var channels = new List<string>();
            bool sourceDiffers = false;
            fixed (Effect* e = &def.E0)
            {
                for (int i = 0; i < def.EffectCount; i++)
                {
                    VerbRow* row = tables.Verbs + e[i].Verb;
                    channels.Add(cfg.Verbs[e[i].Verb].Channel);
                    if ((row->Flags & VerbFlags.SourceIsSpeaker) == 0) sourceDiffers = true;
                }
            }
            var readers = new List<string>();
            using (JsonDocument doc = JsonDocument.Parse(svRulesJson))
            {
                foreach (JsonElement rule in doc.RootElement.GetProperty("rows").EnumerateArray())
                {
                    if (!rule.TryGetProperty("when", out JsonElement when)) continue;
                    var strings = new List<string>();
                    Strings(when, strings);
                    var fields = new List<string>();
                    if (sourceDiffers && strings.Contains("record.source")) fields.Add("source");
                    if (strings.Contains("record.kind")) fields.Add("kind");
                    if (strings.Contains("record.origin")) fields.Add("origin");
                    if (fields.Count == 0) continue;
                    if (strings.Contains("record.channel"))
                    {
                        bool sees = false;
                        foreach (string channel in channels) if (strings.Contains(channel)) sees = true;
                        if (!sees) continue;
                    }
                    string name = rule.TryGetProperty("name", out JsonElement n) ? n.GetString() : "row " + rule.GetProperty("id").GetInt32();
                    readers.Add(name + " (record." + string.Join(", record.", fields) + ")");
                }
            }
            if (readers.Count > 0)
                baked.Warnings.Add("the row's record comes from the unit (Triggered), the reactor's from Bond (Direct"
                    + (sourceDiffers ? ", no source" : "") + "); sv rules that can tell them apart: " + string.Join(", ", readers));
        }

        static void WarnLaterLevels(Baked baked, ref ReactorDef def, string svRulesJson, PackSchema schema)
        {
            var order = new List<string>();
            using (JsonDocument doc = JsonDocument.Parse(svRulesJson))
                foreach (JsonElement rule in doc.RootElement.GetProperty("rows").EnumerateArray())
                    if (rule.TryGetProperty("layer", out JsonElement layer) && layer.GetString() == "event" && rule.TryGetProperty("event", out JsonElement raised))
                        order.Add(raised.GetString());
            int trigger = order.IndexOf(NameOf(schema.Events, def.EdgeId));
            fixed (Cond* c = &def.C0)
            {
                for (int i = 0; i < def.CondCount; i++)
                {
                    if (c[i].Form != CondForm.Level) continue;
                    string read = NameOf(schema.Events, c[i].A);
                    if (order.IndexOf(read) > trigger)
                        baked.Warnings.Add("it reads " + read + ", which sv updates after the trigger; on a frame where both change, sv's reference interpreter still sees the old level (IAFahim/sv#143), while compiled kernels and the reactor see the new one");
                }
            }
        }

        static void Strings(JsonElement e, List<string> into)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String: into.Add(e.GetString()); break;
                case JsonValueKind.Array: foreach (JsonElement item in e.EnumerateArray()) Strings(item, into); break;
                case JsonValueKind.Object: foreach (JsonProperty p in e.EnumerateObject()) Strings(p.Value, into); break;
            }
        }

        static void Compare(Utf8JsonWriter w, string op, string lane, int value)
        {
            w.WriteStartObject();
            w.WriteStartArray(op);
            w.WriteStringValue("self." + lane);
            w.WriteNumberValue(value);
            w.WriteEndArray();
            w.WriteEndObject();
        }

        static string OpName(Cmp op)
        {
            switch (op)
            {
                case Cmp.Lt: return "lt";
                case Cmp.Le: return "le";
                case Cmp.Gt: return "gt";
                case Cmp.Ge: return "ge";
                case Cmp.Eq: return "eq";
                case Cmp.Ne: return "ne";
                default: return null;
            }
        }

        static string LaneName(PackSchema schema, uint lane)
        {
            return NameOf(schema.Stats, lane) ?? NameOf(schema.Intrinsics, lane);
        }

        static string NameOf(ValueDef[] defs, uint id)
        {
            if (defs == null) return null;
            foreach (ValueDef d in defs) if ((uint)d.Id == id) return d.Name;
            return null;
        }

        static HashSet<int> RowIds(string svRulesJson)
        {
            var ids = new HashSet<int>();
            using (JsonDocument doc = JsonDocument.Parse(svRulesJson))
                foreach (JsonElement rule in doc.RootElement.GetProperty("rows").EnumerateArray())
                    if (rule.TryGetProperty("id", out JsonElement id)) ids.Add(id.GetInt32());
            return ids;
        }

        static string Merge(string svRulesJson, List<string> rows)
        {
            if (rows.Count == 0) return svRulesJson;
            int end = svRulesJson.LastIndexOf(']');
            if (end < 0) throw new FormatException(SvRulesFile + ": no rows array");
            string head = svRulesJson.Substring(0, end).TrimEnd();
            string merged = head + (head.EndsWith("[", StringComparison.Ordinal) ? "\n" : ",\n") + string.Join(",\n", rows) + "\n" + svRulesJson.Substring(end);
            using (JsonDocument.Parse(merged)) { }
            return merged;
        }
    }
}
