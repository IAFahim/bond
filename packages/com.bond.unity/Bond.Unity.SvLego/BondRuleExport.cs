using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Bond;

namespace Bond.Unity.SvLego
{
    public static unsafe class BondRuleExport
    {
        public static bool TryWriteRow<TNames>(string name, ref ReactorDef rule, ref TNames names, out string row, out string problem)
            where TNames : struct, IRuleNames
        {
            row = null;
            problem = null;
            var json = new StringBuilder(160);
            json.Append('{');
            if (name != null) Property(json, "name").Append(Quoted(name)).Append(',');
            Property(json, "when").Append('{');
            if (!When(json, ref rule, ref names, ref problem)) return false;
            json.Append('}');

            if (rule.Class != ClassKind.Any)
            {
                json.Append(',');
                Property(json, "for").Append('{');
                bool template = rule.Class == ClassKind.Template;
                if (rule.Class == ClassKind.Unit) Property(json, "unit").Append(Num(rule.ClassArg));
                else if (!Named(json, template ? "template" : "holders", ref names, template ? NameKind.Template : NameKind.Lane, rule.ClassArg, ref problem)) return false;
                json.Append('}');
            }

            if (rule.CondCount > 0)
            {
                json.Append(',');
                Property(json, "if").Append('[');
                for (int i = 0; i < rule.CondCount; i++)
                {
                    if (i > 0) json.Append(',');
                    if (!Condition(json, CondAt(ref rule, i), ref names, ref problem)) return false;
                }
                json.Append(']');
            }

            json.Append(',');
            Property(json, "then").Append('[');
            for (int i = 0; i < rule.EffectCount; i++)
            {
                if (i > 0) json.Append(',');
                Effect e = EffectAt(ref rule, i);
                json.Append('{');
                if (!Named(json, "verb", ref names, NameKind.Verb, e.Verb, ref problem)) return false;
                if (e.Amount > 0 && names.TakesClip(e.Verb) && TryNameOf(ref names, NameKind.Clip, (uint)e.Amount, out string clip))
                    json.Append(',').Append(Quoted("clip")).Append(':').Append(Quoted(clip));
                else if (e.Amount != 0) json.Append(',').Append(Quoted("amount")).Append(':').Append(Num(e.Amount));
                if (e.Frames != 0) json.Append(',').Append(Quoted("frames")).Append(':').Append(Num(e.Frames));
                if (e.To == EffectTo.Other) json.Append(',').Append(Quoted("to")).Append(':').Append(Quoted("other"));
                if (e.Arg0 != 0) json.Append(',').Append(Quoted("with")).Append(':').Append(Num(e.Arg0));
                json.Append('}');
            }
            json.Append(']');

            if ((rule.Flags & ReactorFlags.Held) != 0)
            {
                json.Append(',').Append(Quoted("hold")).Append(':').Append(Quoted("while"));
                if ((rule.Flags & ReactorFlags.Once) != 0) json.Append(',').Append(Quoted("once")).Append(":true");
            }
            else if ((rule.Flags & ReactorFlags.Once) != 0) json.Append(',').Append(Quoted("hold")).Append(':').Append(Quoted("once"));
            json.Append('}');
            row = json.ToString();
            return true;
        }

        public static string NameFor(ulong ruleHash) => "armed_" + ruleHash.ToString("x16", CultureInfo.InvariantCulture);

        public static string AppendRows(string rulesFile, IReadOnlyList<string> rows, out int added)
        {
            added = 0;
            if (rows.Count == 0) return rulesFile;
            var existing = new HashSet<string>(StringComparer.Ordinal);
            var original = new RuleFileCursor(rulesFile);
            original.ReadRules(existing, out int afterValue, out int close, out bool empty, out bool trailingComma);
            var fresh = new List<(string Row, int End)>(rows.Count);
            foreach (string row in rows)
            {
                var incoming = new RuleFileCursor(row);
                string name = incoming.ReadRow();
                int rowEnd = incoming.Position;
                incoming.Finish();
                if (name == null || existing.Add(name)) fresh.Add((row, rowEnd));
            }
            added = fresh.Count;
            if (added == 0) return rulesFile;

            int end = close;
            while (end > afterValue && char.IsWhiteSpace(rulesFile[end - 1])) end--;
            var text = new StringBuilder(rulesFile.Length + fresh.Count * 200);
            text.Append(rulesFile, 0, afterValue);
            if (!empty && !trailingComma) text.Append(',');
            text.Append(rulesFile, afterValue, end - afterValue);
            for (int i = 0; i < fresh.Count; i++)
            {
                var row = fresh[i];
                text.Append("\n    ").Append(row.Row, 0, row.End);
                if (i + 1 < fresh.Count) text.Append(',');
                text.Append(row.Row, row.End, row.Row.Length - row.End);
            }
            if (rulesFile.IndexOf('\n', end, close - end) < 0 && rulesFile.IndexOf('\r', end, close - end) < 0)
                text.Append("\n  ");
            text.Append(rulesFile, end, rulesFile.Length - end);
            return text.ToString();
        }

        sealed class RuleFileCursor
        {
            readonly string text;
            int at;

            public RuleFileCursor(string text) => this.text = text;

            public int Position => at;

            static FormatException BadRules() => new FormatException("rules.bond.json has no readable rules array");

            void Trivia()
            {
                for (;;)
                {
                    while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
                    if (at + 1 >= text.Length || text[at] != '/') return;
                    if (text[at + 1] == '/')
                    {
                        at += 2;
                        while (at < text.Length && text[at] != '\n' && text[at] != '\r') at++;
                    }
                    else if (text[at + 1] == '*')
                    {
                        int end = text.IndexOf("*/", at + 2, StringComparison.Ordinal);
                        if (end < 0) throw BadRules();
                        at = end + 2;
                    }
                    else return;
                }
            }

            char Peek()
            {
                Trivia();
                return at < text.Length ? text[at] : '\0';
            }

            bool Take(char value)
            {
                if (Peek() != value) return false;
                at++;
                return true;
            }

            void Need(char value)
            {
                if (!Take(value)) throw BadRules();
            }

            bool More(char close)
            {
                if (Take(close)) return false;
                Need(',');
                return !Take(close);
            }

            string ReadString(bool decode = true)
            {
                Need('"');
                var value = decode ? new StringBuilder() : null;
                while (at < text.Length)
                {
                    char c = text[at++];
                    if (c == '"') return value?.ToString();
                    if (c < ' ') throw BadRules();
                    if (c == '\\')
                    {
                        if (at >= text.Length) throw BadRules();
                        c = text[at++];
                        switch (c)
                        {
                            case '"': case '\\': case '/': break;
                            case 'b': c = '\b'; break;
                            case 'f': c = '\f'; break;
                            case 'n': c = '\n'; break;
                            case 'r': c = '\r'; break;
                            case 't': c = '\t'; break;
                            case 'u':
                                if (text.Length - at < 4 || !ushort.TryParse(text.Substring(at, 4),
                                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort hex)) throw BadRules();
                                c = (char)hex;
                                at += 4;
                                break;
                            default: throw BadRules();
                        }
                    }
                    value?.Append(c);
                }
                throw BadRules();
            }

            static bool ScalarEnd(char c) => char.IsWhiteSpace(c) || c == ',' || c == ']' || c == '}' || c == '/';

            void SkipValue(int depth)
            {
                if (depth >= 128) throw BadRules();
                if (Take('{'))
                {
                    if (Take('}')) return;
                    do { ReadString(false); Need(':'); SkipValue(depth + 1); } while (More('}'));
                }
                else if (Take('['))
                {
                    if (Take(']')) return;
                    do { SkipValue(depth + 1); } while (More(']'));
                }
                else if (Peek() == '"') ReadString(false);
                else
                {
                    int start = at;
                    while (at < text.Length && !ScalarEnd(text[at])) at++;
                    if (at == start) throw BadRules();
                }
            }

            public string ReadRow()
            {
                Need('{');
                string name = null;
                if (Take('}')) return name;
                do
                {
                    string property = ReadString();
                    Need(':');
                    if (property == "name" && Peek() == '"') name = ReadString();
                    else
                    {
                        if (property == "name") name = null;
                        SkipValue(0);
                    }
                } while (More('}'));
                return name;
            }

            public void Finish()
            {
                Trivia();
                if (at != text.Length) throw BadRules();
            }

            public void ReadRules(HashSet<string> names, out int afterValue, out int close, out bool empty, out bool trailingComma)
            {
                int selected = -1;
                Need('{');
                if (!Take('}'))
                    do
                    {
                        string property = ReadString();
                        Need(':');
                        if (property == "rules")
                        {
                            Trivia();
                            selected = at;
                        }
                        SkipValue(0);
                    } while (More('}'));
                Finish();
                if (selected < 0) throw BadRules();

                at = selected;
                Need('[');
                afterValue = at;
                empty = true;
                trailingComma = false;
                if (!Take(']'))
                {
                    for (;;)
                    {
                        string name = ReadRow();
                        if (name != null) names.Add(name);
                        afterValue = at;
                        empty = false;
                        trailingComma = Take(',');
                        if (Take(']')) break;
                        if (!trailingComma) throw BadRules();
                    }
                }
                close = at - 1;
            }
        }

        static bool When<TNames>(StringBuilder json, ref ReactorDef rule, ref TNames names, ref string problem)
            where TNames : struct, IRuleNames
        {
            switch (rule.Edge)
            {
                case EdgeKind.Input:
                    return Named(json, "input", ref names, NameKind.Input, rule.EdgeId, ref problem);
                case EdgeKind.EventEnter:
                case EdgeKind.EventLeave:
                    return Named(json, "event", ref names, NameKind.Event, rule.EdgeId, ref problem) && Edge(json, rule.Edge == EdgeKind.EventEnter ? "starts" : "ends");
                case EdgeKind.ClipStart:
                case EdgeKind.ClipEnd:
                    return Named(json, "clip", ref names, NameKind.Clip, rule.EdgeId, ref problem) && Edge(json, rule.Edge == EdgeKind.ClipStart ? "starts" : "ends");
                case EdgeKind.ContactEnter:
                case EdgeKind.ContactLeave:
                    return Named(json, "touch", ref names, NameKind.Touch, rule.EdgeId, ref problem) && Edge(json, rule.Edge == EdgeKind.ContactEnter ? "starts" : "ends");
                case EdgeKind.TriggerEnter:
                case EdgeKind.TriggerLeave:
                    return Named(json, "trigger", ref names, NameKind.Trigger, rule.EdgeId, ref problem) && Edge(json, rule.Edge == EdgeKind.TriggerEnter ? "entered" : "left");
                case EdgeKind.ValueDrop:
                case EdgeKind.ValueRise:
                    return Named(json, "value", ref names, NameKind.Lane, rule.EdgeId, ref problem) && Edge(json, rule.Edge == EdgeKind.ValueDrop ? "drops" : "rises");
                default:
                    return Named(json, "area", ref names, NameKind.Area, rule.EdgeId, ref problem) && Edge(json, rule.Edge == EdgeKind.AreaEnter ? "entered" : "left");
            }
        }

        static bool Edge(StringBuilder json, string edge)
        {
            json.Append(',').Append(Quoted("edge")).Append(':').Append(Quoted(edge));
            return true;
        }

        static bool Condition<TNames>(StringBuilder json, Cond c, ref TNames names, ref string problem)
            where TNames : struct, IRuleNames
        {
            json.Append('{');
            if (c.Form == CondForm.Level)
            {
                if (!Named(json, c.Num != 0 ? "in" : "not_in", ref names, NameKind.Event, c.A, ref problem)) return false;
            }
            else
            {
                if (!Named(json, "lane", ref names, NameKind.Lane, c.A, ref problem)) return false;
                json.Append(',').Append(Quoted("cmp")).Append(':').Append(Quoted(CmpText(c.Op)));
                if (c.Form == CondForm.ValueConst) json.Append(',').Append(Quoted("value")).Append(':').Append(Num(c.Num));
                else
                {
                    if (c.Den > 0 && 100 % c.Den == 0 && Math.Abs((long)c.Num * (100 / c.Den)) <= int.MaxValue)
                        json.Append(',').Append(Quoted("percent")).Append(':').Append(Num((long)c.Num * (100 / c.Den)));
                    else
                        json.Append(',').Append(Quoted("ratio")).Append(":[").Append(Num(c.Num)).Append(',').Append(Num(c.Den)).Append(']');
                    json.Append(',');
                    if (!Named(json, "of", ref names, NameKind.Lane, c.B, ref problem)) return false;
                }
            }
            json.Append('}');
            return true;
        }

        static bool Named<TNames>(StringBuilder json, string property, ref TNames names, NameKind kind, uint id, ref string problem)
            where TNames : struct, IRuleNames
        {
            if (!TryNameOf(ref names, kind, id, out string name))
            {
                problem = "the pack has no name for " + kind + " " + id;
                return false;
            }
            Property(json, property).Append(Quoted(name));
            return true;
        }

        static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);

        static StringBuilder Property(StringBuilder json, string name) => json.Append(Quoted(name)).Append(':');

        static string Quoted(string text)
        {
            var q = new StringBuilder(text.Length + 2);
            q.Append('"');
            foreach (char ch in text)
            {
                if (ch == '"' || ch == '\\') q.Append('\\').Append(ch);
                else if (ch < ' ') q.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                else q.Append(ch);
            }
            return q.Append('"').ToString();
        }

        static bool TryNameOf<TNames>(ref TNames names, NameKind kind, uint id, out string name)
            where TNames : struct, IRuleNames
        {
            Span<byte> buffer = stackalloc byte[256];
            int n = names.NameOf(kind, id, buffer);
            name = n < 0 ? null : Encoding.UTF8.GetString(buffer.Slice(0, n));
            return n >= 0;
        }

        static Cond CondAt(ref ReactorDef d, int i) { fixed (Cond* c = &d.C0) return c[i]; }

        static Effect EffectAt(ref ReactorDef d, int i) { fixed (Effect* e = &d.E0) return e[i]; }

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
