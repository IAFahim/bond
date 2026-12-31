using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Bond.Gen
{
    public static class BondRuleRows
    {
        public const string FileName = "rules.bond.json";

        public sealed class Loaded
        {
            public string Name;
            public int Index;
            public RuleReason Reason;
            public string Error;
            public RuleSet Rule;
            public bool Ok { get { return Reason == RuleReason.None && Error == null; } }
        }

        public static List<Loaded> LoadFile<TNames>(string path, ref TNames names, ref BondTables tables)
            where TNames : struct, IRuleNames
        {
            return Load(File.ReadAllText(path, Encoding.UTF8), ref names, ref tables);
        }

        public static List<Loaded> Load<TNames>(string json, ref TNames names, ref BondTables tables)
            where TNames : struct, IRuleNames
        {
            var list = new List<Loaded>();
            using (JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
            {
                if (!doc.RootElement.TryGetProperty("rules", out JsonElement rules) || rules.ValueKind != JsonValueKind.Array)
                    throw new FormatException(FileName + ": expected { \"rules\": [ ... ] }");
                int index = 0;
                foreach (JsonElement row in rules.EnumerateArray())
                {
                    var loaded = new Loaded { Index = index++ };
                    try
                    {
                        if (row.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String) loaded.Name = n.GetString();
                        loaded.Reason = Build(row, ref names, ref tables, out loaded.Rule, out loaded.Error);
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is FormatException || e is ArgumentException || e is KeyNotFoundException)
                    {
                        loaded.Rule = default;
                        loaded.Error = "row " + loaded.Index + " is not well formed: " + e.Message;
                    }
                    list.Add(loaded);
                }
            }
            return list;
        }

        public static RuleReason Build<TNames>(JsonElement row, ref TNames names, ref BondTables tables, out RuleSet rule, out string error)
            where TNames : struct, IRuleNames
        {
            rule = default;
            error = null;
            RuleDraft draft = default;
            RuleReason why;

            if (!row.TryGetProperty("when", out JsonElement when) || when.ValueKind != JsonValueKind.Object) { error = "\"when\" is missing"; return RuleReason.NoTrigger; }
            EdgeKind kind;
            NameKind nameKind;
            string edge = Str(when, "edge");
            string triggerName;
            if ((triggerName = Str(when, "input")) != null) { kind = EdgeKind.Input; nameKind = NameKind.Input; if (edge != null) { error = "an input has no edge"; return RuleReason.BadTrigger; } }
            else if ((triggerName = Str(when, "event")) != null) { nameKind = NameKind.Event; kind = edge == null || edge == "starts" ? EdgeKind.EventEnter : edge == "ends" ? EdgeKind.EventLeave : EdgeKind.None; }
            else if ((triggerName = Str(when, "clip")) != null) { nameKind = NameKind.Clip; kind = edge == null || edge == "starts" ? EdgeKind.ClipStart : edge == "ends" ? EdgeKind.ClipEnd : EdgeKind.None; }
            else if ((triggerName = Str(when, "area")) != null) { nameKind = NameKind.Area; kind = edge == null || edge == "entered" ? EdgeKind.AreaEnter : edge == "left" ? EdgeKind.AreaLeave : EdgeKind.None; }
            else if ((triggerName = Str(when, "touch")) != null) { nameKind = NameKind.Touch; kind = edge == null || edge == "starts" ? EdgeKind.ContactEnter : edge == "ends" ? EdgeKind.ContactLeave : EdgeKind.None; }
            else if ((triggerName = Str(when, "trigger")) != null) { nameKind = NameKind.Trigger; kind = edge == null || edge == "entered" ? EdgeKind.TriggerEnter : edge == "left" ? EdgeKind.TriggerLeave : EdgeKind.None; }
            else if ((triggerName = Str(when, "value")) != null) { nameKind = NameKind.Lane; kind = edge == "drops" ? EdgeKind.ValueDrop : edge == "rises" ? EdgeKind.ValueRise : EdgeKind.None; }
            else { error = "\"when\" needs input, event, clip, area, touch, trigger or value"; return RuleReason.BadTrigger; }
            if (kind == EdgeKind.None) { error = "\"edge\": \"" + edge + "\" does not fit this trigger"; return RuleReason.BadTrigger; }
            if (!Find(ref names, nameKind, triggerName, out ushort triggerId, out error)) return RuleReason.BadTrigger;
            if ((why = draft.When(kind, triggerId)) != RuleReason.None) return why;

            if (row.TryGetProperty("for", out JsonElement who))
            {
                if (who.TryGetProperty("unit", out JsonElement unit))
                {
                    if (!unit.TryGetUInt32(out uint slot)) { error = "\"for\".\"unit\" is not a unit number"; return RuleReason.BadClass; }
                    why = draft.For(ClassKind.Unit, slot);
                }
                else if (Str(who, "template") is string template)
                {
                    if (!FindId(ref names, NameKind.Template, template, uint.MaxValue, out uint t, out error)) return RuleReason.BadClass;
                    why = draft.For(ClassKind.Template, t);
                }
                else if (Str(who, "holders") is string holds)
                {
                    if (!Find(ref names, NameKind.Lane, holds, out ushort lane, out error)) return RuleReason.BadClass;
                    why = draft.For(ClassKind.Holds, lane);
                }
                else { error = "\"for\" needs unit, template or holders"; return RuleReason.BadClass; }
                if (why != RuleReason.None) return why;
            }

            if (row.TryGetProperty("if", out JsonElement conds))
            {
                if (conds.ValueKind != JsonValueKind.Array) { error = "\"if\" is not a list"; return RuleReason.BadCondition; }
                foreach (JsonElement c in conds.EnumerateArray())
                {
                    string levelIn = Str(c, "in"), levelNotIn = Str(c, "not_in");
                    if (levelIn != null || levelNotIn != null)
                    {
                        if (!Find(ref names, NameKind.Event, levelIn ?? levelNotIn, out ushort ev, out error)) return RuleReason.BadCondition;
                        why = draft.IfLevel(ev, levelIn != null);
                    }
                    else
                    {
                        if (!Find(ref names, NameKind.Lane, Str(c, "lane"), out ushort lane, out error)) return RuleReason.BadCondition;
                        if (!ParseCmp(Str(c, "cmp"), out Cmp op)) { error = "\"cmp\" must be <, <=, >, >=, = or !="; return RuleReason.BadCondition; }
                        if (c.TryGetProperty("value", out JsonElement v))
                        {
                            if (!v.TryGetInt32(out int value)) { error = "\"value\" is not a whole number"; return RuleReason.BadCondition; }
                            why = draft.IfValue(lane, op, value);
                        }
                        else
                        {
                            int num, den;
                            if (c.TryGetProperty("percent", out JsonElement pct))
                            {
                                if (!pct.TryGetInt32(out num)) { error = "\"percent\" is not a whole number"; return RuleReason.BadCondition; }
                                den = 100;
                            }
                            else if (c.TryGetProperty("ratio", out JsonElement ratio) && ratio.ValueKind == JsonValueKind.Array && ratio.GetArrayLength() == 2
                                     && ratio[0].TryGetInt32(out num) && ratio[1].TryGetInt32(out den)) { }
                            else { error = "a condition needs value, percent or ratio [num, den]"; return RuleReason.BadCondition; }
                            if (!Find(ref names, NameKind.Lane, Str(c, "of"), out ushort of, out error)) return RuleReason.BadCondition;
                            why = draft.IfRatio(lane, op, num, den, of);
                        }
                    }
                    if (why != RuleReason.None) return why;
                }
            }

            if (!row.TryGetProperty("then", out JsonElement effects) || effects.ValueKind != JsonValueKind.Array) { error = "\"then\" is missing"; return RuleReason.NoEffect; }
            foreach (JsonElement e in effects.EnumerateArray())
            {
                if (!Find(ref names, NameKind.Verb, Str(e, "verb"), out ushort verb, out error)) return RuleReason.BadEffect;
                int amount = 0, frames = 0;
                uint with = 0;
                if (e.TryGetProperty("amount", out JsonElement a) && !a.TryGetInt32(out amount)) { error = "\"amount\" is not a whole number"; return RuleReason.BadEffect; }
                if (IsNotText(e, "clip")) { error = "\"clip\" is not a name"; return RuleReason.BadEffect; }
                if (Str(e, "clip") is string clip)
                {
                    if (amount != 0 || !names.TakesClip(verb)) { error = "\"clip\" does not fit this verb"; return RuleReason.BadEffect; }
                    if (!Find(ref names, NameKind.Clip, clip, out ushort clipId, out error)) return RuleReason.BadEffect;
                    amount = clipId;
                }
                if (e.TryGetProperty("frames", out JsonElement f) && !f.TryGetInt32(out frames)) { error = "\"frames\" is not a whole number"; return RuleReason.BadDuration; }
                if (e.TryGetProperty("with", out JsonElement w) && !w.TryGetUInt32(out with)) { error = "\"with\" is not a whole number"; return RuleReason.BadEffect; }
                string to = Str(e, "to");
                if (IsNotText(e, "to") || (to != null && to != "self" && to != "other")) { error = "\"to\" must be self or other"; return RuleReason.BadEffect; }
                if ((why = draft.Then(verb, amount, frames, to == "other" ? EffectTo.Other : EffectTo.Self, with)) != RuleReason.None) return why;
            }

            if (row.TryGetProperty("hold", out JsonElement hold))
            {
                if (hold.ValueKind == JsonValueKind.Number && hold.TryGetInt32(out int holdFrames)) why = draft.HoldAs(Hold.Frames, holdFrames);
                else if (hold.ValueKind == JsonValueKind.String && hold.GetString() == "once") why = draft.HoldAs(Hold.Once);
                else if (hold.ValueKind == JsonValueKind.String && hold.GetString() == "while") why = draft.HoldAs(Hold.While);
                else { error = "\"hold\" must be \"once\", \"while\" or a number of frames"; return RuleReason.BadDuration; }
                if (why != RuleReason.None) return why;
            }

            if (row.TryGetProperty("once", out JsonElement once))
            {
                if (once.ValueKind == JsonValueKind.True) draft.Def.Flags |= ReactorFlags.Once;
                else if (once.ValueKind != JsonValueKind.False) { error = "'once' must be a boolean"; return RuleReason.BadDuration; }
            }

            return draft.Build(ref tables, out rule);
        }

        public static string Write<TNames>(string name, ref ReactorDef d, ref TNames names)
            where TNames : struct, IRuleNames
        {
            if (!Reactors.IsWellFormed(ref d)) throw new ArgumentException("the definition is not well formed", nameof(d));
            using (var stream = new MemoryStream())
            {
                using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                {
                    json.WriteStartObject();
                    if (name != null) json.WriteString("name", name);

                    json.WritePropertyName("when");
                    json.WriteStartObject();
                    switch (d.Edge)
                    {
                        case EdgeKind.Input: json.WriteString("input", NameOf(ref names, NameKind.Input, d.EdgeId)); break;
                        case EdgeKind.EventEnter:
                        case EdgeKind.EventLeave:
                            json.WriteString("event", NameOf(ref names, NameKind.Event, d.EdgeId));
                            json.WriteString("edge", d.Edge == EdgeKind.EventEnter ? "starts" : "ends");
                            break;
                        case EdgeKind.ClipStart:
                        case EdgeKind.ClipEnd:
                            json.WriteString("clip", NameOf(ref names, NameKind.Clip, d.EdgeId));
                            json.WriteString("edge", d.Edge == EdgeKind.ClipStart ? "starts" : "ends");
                            break;
                        case EdgeKind.ContactEnter:
                        case EdgeKind.ContactLeave:
                            json.WriteString("touch", NameOf(ref names, NameKind.Touch, d.EdgeId));
                            json.WriteString("edge", d.Edge == EdgeKind.ContactEnter ? "starts" : "ends");
                            break;
                        case EdgeKind.TriggerEnter:
                        case EdgeKind.TriggerLeave:
                            json.WriteString("trigger", NameOf(ref names, NameKind.Trigger, d.EdgeId));
                            json.WriteString("edge", d.Edge == EdgeKind.TriggerEnter ? "entered" : "left");
                            break;
                        case EdgeKind.ValueDrop:
                        case EdgeKind.ValueRise:
                            json.WriteString("value", NameOf(ref names, NameKind.Lane, d.EdgeId));
                            json.WriteString("edge", d.Edge == EdgeKind.ValueDrop ? "drops" : "rises");
                            break;
                        default:
                            json.WriteString("area", NameOf(ref names, NameKind.Area, d.EdgeId));
                            json.WriteString("edge", d.Edge == EdgeKind.AreaEnter ? "entered" : "left");
                            break;
                    }
                    json.WriteEndObject();

                    if (d.Class != ClassKind.Any)
                    {
                        json.WritePropertyName("for");
                        json.WriteStartObject();
                        if (d.Class == ClassKind.Unit) json.WriteNumber("unit", d.ClassArg);
                        else if (d.Class == ClassKind.Template) json.WriteString("template", NameOf(ref names, NameKind.Template, d.ClassArg));
                        else json.WriteString("holders", NameOf(ref names, NameKind.Lane, d.ClassArg));
                        json.WriteEndObject();
                    }

                    if (d.CondCount > 0)
                    {
                        json.WritePropertyName("if");
                        json.WriteStartArray();
                        for (int i = 0; i < d.CondCount; i++)
                        {
                            Cond c = CondAt(ref d, i);
                            json.WriteStartObject();
                            if (c.Form == CondForm.Level)
                            {
                                json.WriteString(c.Num != 0 ? "in" : "not_in", NameOf(ref names, NameKind.Event, c.A));
                            }
                            else
                            {
                                json.WriteString("lane", NameOf(ref names, NameKind.Lane, c.A));
                                json.WriteString("cmp", CmpText(c.Op));
                                if (c.Form == CondForm.ValueConst) json.WriteNumber("value", c.Num);
                                else
                                {
                                    if (c.Den > 0 && 100 % c.Den == 0 && Math.Abs((long)c.Num * (100 / c.Den)) <= int.MaxValue) json.WriteNumber("percent", c.Num * (100 / c.Den));
                                    else
                                    {
                                        json.WritePropertyName("ratio");
                                        json.WriteStartArray();
                                        json.WriteNumberValue(c.Num);
                                        json.WriteNumberValue(c.Den);
                                        json.WriteEndArray();
                                    }
                                    json.WriteString("of", NameOf(ref names, NameKind.Lane, c.B));
                                }
                            }
                            json.WriteEndObject();
                        }
                        json.WriteEndArray();
                    }

                    json.WritePropertyName("then");
                    json.WriteStartArray();
                    for (int i = 0; i < d.EffectCount; i++)
                    {
                        Effect e = EffectAt(ref d, i);
                        json.WriteStartObject();
                        json.WriteString("verb", NameOf(ref names, NameKind.Verb, e.Verb));
                        if (e.Amount > 0 && names.TakesClip(e.Verb) && TryNameOf(ref names, NameKind.Clip, (uint)e.Amount, out string clip)) json.WriteString("clip", clip);
                        else if (e.Amount != 0) json.WriteNumber("amount", e.Amount);
                        if (e.Frames != 0) json.WriteNumber("frames", e.Frames);
                        if (e.To == EffectTo.Other) json.WriteString("to", "other");
                        if (e.Arg0 != 0) json.WriteNumber("with", e.Arg0);
                        json.WriteEndObject();
                    }
                    json.WriteEndArray();

                    if ((d.Flags & ReactorFlags.Held) != 0)
                    {
                        json.WriteString("hold", "while");
                        if ((d.Flags & ReactorFlags.Once) != 0) json.WriteBoolean("once", true);
                    }
                    else if ((d.Flags & ReactorFlags.Once) != 0) json.WriteString("hold", "once");
                    json.WriteEndObject();
                }
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        static bool IsNotText(JsonElement e, string property) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out JsonElement v) && v.ValueKind != JsonValueKind.String;

        static string Str(JsonElement e, string property)
        {
            return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }

        static bool Find<TNames>(ref TNames names, NameKind kind, string name, out ushort id, out string error)
            where TNames : struct, IRuleNames
        {
            id = 0;
            if (!FindId(ref names, kind, name, ushort.MaxValue, out uint found, out error)) return false;
            id = (ushort)found;
            return true;
        }

        static bool FindId<TNames>(ref TNames names, NameKind kind, string name, uint max, out uint id, out string error)
            where TNames : struct, IRuleNames
        {
            id = 0;
            error = null;
            if (string.IsNullOrEmpty(name)) { error = "a " + kind.ToString().ToLowerInvariant() + " name is missing"; return false; }
            if (!names.Find(kind, Encoding.UTF8.GetBytes(name), out uint found) || found > max)
            {
                error = "the pack has no " + kind.ToString().ToLowerInvariant() + " named \"" + name + "\"";
                return false;
            }
            id = found;
            return true;
        }

        static string NameOf<TNames>(ref TNames names, NameKind kind, uint id)
            where TNames : struct, IRuleNames
        {
            if (!TryNameOf(ref names, kind, id, out string name)) throw new ArgumentException("the pack has no name for " + kind + " " + id);
            return name;
        }

        static bool TryNameOf<TNames>(ref TNames names, NameKind kind, uint id, out string name)
            where TNames : struct, IRuleNames
        {
            Span<byte> buffer = stackalloc byte[256];
            int n = names.NameOf(kind, id, buffer);
            name = n < 0 ? null : Encoding.UTF8.GetString(buffer.Slice(0, n));
            return n >= 0;
        }

        static unsafe Cond CondAt(ref ReactorDef d, int i) { fixed (Cond* c = &d.C0) return c[i]; }

        static unsafe Effect EffectAt(ref ReactorDef d, int i) { fixed (Effect* e = &d.E0) return e[i]; }

        static bool ParseCmp(string s, out Cmp op)
        {
            switch (s)
            {
                case "<": op = Cmp.Lt; return true;
                case "<=": op = Cmp.Le; return true;
                case ">": op = Cmp.Gt; return true;
                case ">=": op = Cmp.Ge; return true;
                case "=": op = Cmp.Eq; return true;
                case "!=": op = Cmp.Ne; return true;
                default: op = Cmp.Lt; return false;
            }
        }

        static string CmpText(Cmp op)
        {
            switch (op)
            {
                case Cmp.Lt: return "<";
                case Cmp.Le: return "<=";
                case Cmp.Gt: return ">";
                case Cmp.Ge: return ">=";
                case Cmp.Eq: return "=";
                default: return "!=";
            }
        }
    }
}
