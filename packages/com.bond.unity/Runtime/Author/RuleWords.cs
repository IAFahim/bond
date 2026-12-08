using System;
using System.Collections.Generic;
using System.Text;

namespace Bond.Author
{
    /// <summary>
    /// A friendlier wording of the exact rule text, both ways. It is a display layer on top of
    /// <see cref="RuleText"/>: the words are turned into the exact text and parsed there, so the two can never
    /// mean different things. The confirm step still shows the exact text; this is what a player reads next to it.
    ///
    ///   exact:  WHEN input Hit ON holders of FireSword IF Health &lt; 20% of MaxHealth AND not in Raging THEN Xyz for 30 frames ONCE
    ///   words:  When Hit is pressed, for holders of FireSword, if Health is below 20% of MaxHealth and it is not in Raging, then Xyz for 30 frames, only once.
    ///
    ///   words   :=  When trigger [, for class] [, if cond {and cond}] , then effect {and effect} [, only once] [, until the trigger ends] .
    ///   trigger :=  NAME is pressed  |  the NAME event (starts|ends)  |  the NAME clip (starts|ends)  |  a unit (enters|leaves) NAME
    ///   class   :=  unit NUMBER  |  every NAME  |  holders of NAME
    ///   cond    :=  NAME is (below|at most|above|at least|exactly|not) VALUE [of NAME]  |  it is [not] in NAME
    ///   effect  :=  NAME [NUMBER] [for NUMBER frames] [to the other unit] [with NUMBER]
    ///
    /// Keywords are matched without case and the commas are optional when reading. A name that is a keyword of
    /// either form, or that is not a plain word, is written in double quotes. The tested law, next to the exact
    /// text's:  Parse(Write(d)) == Canonical(d)  for every well-formed d.
    /// Cold path, managed: it allocates strings. Use it when a rule is shown or typed, never per frame.
    /// </summary>
    public static class RuleWords
    {
        const int MaxKeywordLength = 7;

        static bool IsKeyword(string word)
        {
            if (word.Length > MaxKeywordLength) return false;
            switch (word.ToUpperInvariant())
            {
                case "WHEN": case "IS": case "PRESSED": case "THE": case "EVENT": case "CLIP": case "STARTS": case "ENDS":
                case "A": case "UNIT": case "ENTERS": case "LEAVES": case "FOR": case "EVERY": case "HOLDERS": case "OF":
                case "IF": case "AND": case "IT": case "IN": case "NOT": case "BELOW": case "ABOVE": case "AT":
                case "MOST": case "LEAST": case "EXACTLY": case "THEN": case "FRAMES": case "TO": case "OTHER": case "WITH":
                case "ONLY": case "ONCE":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The definition in words. The definition is written as it is, like <see cref="RuleText.Write"/>.</summary>
        public static TextResult Write<TNames>(ref ReactorDef d, ref TNames names, out string words)
            where TNames : struct, IRuleNames
        {
            words = null;
            Span<byte> buffer = stackalloc byte[4096];
            TextResult w = RuleText.Write(ref d, buffer, ref names);
            if (!w.Ok) return w;
            words = FromExact(Encoding.UTF8.GetString(buffer.Slice(0, w.Position)));
            if (words == null) { w.Error = TextError.Malformed; w.Position = 0; }
            return w;
        }

        /// <summary>Words into a definition in canonical form, through the exact text. Position is a char index into the words.</summary>
        public static TextResult Parse<TNames>(string words, ref TNames names, out ReactorDef d)
            where TNames : struct, IRuleNames
        {
            d = default;
            TextResult r = ToExact(words, out string exact, out List<int> map);
            if (!r.Ok) return r;
            byte[] bytes = Encoding.UTF8.GetBytes(exact);
            r = RuleText.Parse(bytes, ref names, out d);
            if (!r.Ok)
            {
                // Point at the word that the exact text stopped on.
                int at = 0;
                for (int i = 0; i + 1 < map.Count; i += 2) if (map[i] <= r.Position) at = map[i + 1];
                r.Position = at;
            }
            return r;
        }

        /// <summary>The exact text in words. Null when the text is not in the exact grammar.</summary>
        public static string FromExact(string exact)
        {
            List<Token> t = Split(exact, punctuation: false);
            if (t == null) return null;
            var sb = new StringBuilder(exact.Length + 32);
            int i = 0;
            if (!Is(t, i++, "WHEN", exactCase: true)) return null;
            sb.Append("When ");
            if (i >= t.Count) return null;
            switch (t[i++].Text)
            {
                case "event":
                case "clip":
                {
                    string kind = t[i - 1].Text;
                    if (i + 1 >= t.Count) return null;
                    Token name = t[i++];
                    string edge = t[i++].Text;
                    if (edge != "starts" && edge != "ends") return null;
                    AppendName(sb.Append("the "), name).Append(' ').Append(kind).Append(' ').Append(edge);
                    break;
                }
                case "input":
                    if (i >= t.Count) return null;
                    AppendName(sb, t[i++]).Append(" is pressed");
                    break;
                case "area":
                {
                    if (i + 1 >= t.Count) return null;
                    Token name = t[i++];
                    string edge = t[i++].Text;
                    if (edge == "entered") AppendName(sb.Append("a unit enters "), name);
                    else if (edge == "left") AppendName(sb.Append("a unit leaves "), name);
                    else return null;
                    break;
                }
                default: return null;
            }

            if (Is(t, i, "ON", exactCase: true))
            {
                i++;
                if (i + 1 >= t.Count) return null;
                sb.Append(", for ");
                string cls = t[i++].Text;
                if (cls == "unit") sb.Append("unit ").Append(t[i++].Text);
                else if (cls == "template") AppendName(sb.Append("every "), t[i++]);
                else if (cls == "holders" && Is(t, i, "of", exactCase: true) && i + 1 < t.Count) { i++; AppendName(sb.Append("holders of "), t[i++]); }
                else return null;
            }

            if (Is(t, i, "IF", exactCase: true))
            {
                i++;
                sb.Append(", if ");
                while (true)
                {
                    if (i >= t.Count) return null;
                    if (Is(t, i, "not", exactCase: true) && Is(t, i + 1, "in", exactCase: true) && i + 2 < t.Count)
                    {
                        AppendName(sb.Append("it is not in "), t[i + 2]);
                        i += 3;
                    }
                    else if (Is(t, i, "in", exactCase: true) && i + 1 < t.Count)
                    {
                        AppendName(sb.Append("it is in "), t[i + 1]);
                        i += 2;
                    }
                    else
                    {
                        if (i + 2 >= t.Count) return null;
                        Token lane = t[i++];
                        string cmp = CmpWords(t[i++].Text);
                        if (cmp == null) return null;
                        AppendName(sb, lane).Append(" is ").Append(cmp).Append(' ').Append(t[i++].Text);
                        if (Is(t, i, "of", exactCase: true))
                        {
                            if (i + 1 >= t.Count) return null;
                            AppendName(sb.Append(" of "), t[i + 1]);
                            i += 2;
                        }
                    }
                    if (!Is(t, i, "AND", exactCase: true)) break;
                    i++;
                    sb.Append(" and ");
                }
            }

            if (!Is(t, i++, "THEN", exactCase: true)) return null;
            sb.Append(", then ");
            while (true)
            {
                if (i >= t.Count) return null;
                AppendName(sb, t[i++]);
                if (i < t.Count && IsNumber(t[i])) sb.Append(' ').Append(t[i++].Text);
                if (Is(t, i, "for", exactCase: true))
                {
                    if (!Is(t, i + 2, "frames", exactCase: true)) return null;
                    sb.Append(" for ").Append(t[i + 1].Text).Append(" frames");
                    i += 3;
                }
                if (Is(t, i, "to", exactCase: true))
                {
                    if (!Is(t, i + 1, "other", exactCase: true)) return null;
                    sb.Append(" to the other unit");
                    i += 2;
                }
                if (Is(t, i, "with", exactCase: true))
                {
                    if (i + 1 >= t.Count) return null;
                    sb.Append(" with ").Append(t[i + 1].Text);
                    i += 2;
                }
                if (!Is(t, i, "AND", exactCase: true)) break;
                i++;
                sb.Append(" and ");
            }
            if (Is(t, i, "ONCE", exactCase: true)) { i++; sb.Append(", only once"); }
            if (Is(t, i, "HELD", exactCase: true)) { i++; sb.Append(", until the trigger ends"); }
            if (i != t.Count) return null;
            return sb.Append('.').ToString();
        }

        /// <summary>Words into the exact text. Every name comes out in double quotes, which the exact parser accepts.</summary>
        public static TextResult ToExact(string words, out string exact)
        {
            return ToExact(words, out exact, out _);
        }

        // map: pairs of (byte offset in the exact text, char offset in the words), one pair per token written.
        static TextResult ToExact(string words, out string exact, out List<int> map)
        {
            exact = null;
            map = new List<int>();
            words = words ?? string.Empty;
            TextResult r = default;
            List<Token> t = Split(words, punctuation: true);
            if (t == null) { r.Error = TextError.BadName; r.Position = words.LastIndexOf('"'); return r; }   // an open quote
            var w = new ExactWriter { Map = map };
            int i = 0;

            bool Fail(TextError error, int at)
            {
                r.Error = error;
                r.Position = at < t.Count ? t[at].Start : words.Length;
                return false;
            }

            bool Word(string keyword) { if (Is(t, i, keyword, exactCase: false)) { i++; return true; } return false; }
            void Comma() { if (i < t.Count && t[i].Text == ",") i++; }
            bool TakeName(out Token name)
            {
                name = default;
                if (i >= t.Count || t[i].Text == "," || t[i].Text == ".") return false;
                if (!t[i].Quoted && (IsNumber(t[i]) || IsKeyword(t[i].Text))) return false;
                name = t[i++];
                return true;
            }
            bool TakeNumber(out Token number)
            {
                number = default;
                if (i >= t.Count || t[i].Quoted || !IsNumber(t[i])) return false;
                number = t[i++];
                return true;
            }

            if (!Word("when")) { Fail(TextError.Expected, i); return r; }
            w.Key("WHEN", t[0].Start);

            // trigger
            Token n, num;
            if (Word("the"))
            {
                if (!TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                string kind = Is(t, i, "event", false) ? "event" : Is(t, i, "clip", false) ? "clip" : null;
                if (kind == null) { Fail(TextError.Expected, i); return r; }
                i++;
                string edge = Is(t, i, "starts", false) ? "starts" : Is(t, i, "ends", false) ? "ends" : null;
                if (edge == null) { Fail(TextError.Expected, i); return r; }
                i++;
                w.Key(kind, n.Start).Name(n).Key(edge, t[i - 1].Start);
            }
            else if (Word("a"))
            {
                if (!Word("unit")) { Fail(TextError.Expected, i); return r; }
                string edge = Is(t, i, "enters", false) ? "entered" : Is(t, i, "leaves", false) ? "left" : null;
                if (edge == null) { Fail(TextError.Expected, i); return r; }
                i++;
                if (!TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                w.Key("area", n.Start).Name(n).Key(edge, n.Start);
            }
            else
            {
                if (!TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                if (!Word("is") || !Word("pressed")) { Fail(TextError.Expected, i); return r; }
                w.Key("input", n.Start).Name(n);
            }

            Comma();
            if (Word("for"))
            {
                int at = t[i - 1].Start;
                w.Key("ON", at);
                if (Word("unit"))
                {
                    if (!TakeNumber(out num)) { Fail(TextError.Expected, i); return r; }
                    w.Key("unit", num.Start).Raw(num);
                }
                else if (Word("every"))
                {
                    if (!TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                    w.Key("template", n.Start).Name(n);
                }
                else if (Word("holders"))
                {
                    if (!Word("of") || !TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                    w.Key("holders", n.Start).Key("of", n.Start).Name(n);
                }
                else { Fail(TextError.Expected, i); return r; }
                Comma();
            }

            if (Word("if"))
            {
                w.Key("IF", t[i - 1].Start);
                while (true)
                {
                    if (Is(t, i, "it", false) && !t[i].Quoted)
                    {
                        i++;
                        if (!Word("is")) { Fail(TextError.Expected, i); return r; }
                        bool not = Word("not");
                        if (!Word("in") || !TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                        if (not) w.Key("not", n.Start);
                        w.Key("in", n.Start).Name(n);
                    }
                    else
                    {
                        if (!TakeName(out n) || !Word("is")) { Fail(TextError.Expected, i); return r; }
                        string cmp;
                        if (Word("below")) cmp = "<";
                        else if (Word("above")) cmp = ">";
                        else if (Word("exactly")) cmp = "=";
                        else if (Word("not")) cmp = "!=";
                        else if (Word("at")) { cmp = Word("most") ? "<=" : Word("least") ? ">=" : null; }
                        else cmp = null;
                        if (cmp == null || !TakeNumber(out num)) { Fail(TextError.Expected, i); return r; }
                        w.Name(n).Key(cmp, num.Start).Raw(num);
                        if (Word("of"))
                        {
                            if (!TakeName(out Token of)) { Fail(TextError.Expected, i); return r; }
                            w.Key("of", of.Start).Name(of);
                        }
                    }
                    if (!Word("and")) break;
                    w.Key("AND", t[i - 1].Start);
                }
                Comma();
            }

            if (!Word("then")) { Fail(TextError.Expected, i); return r; }
            w.Key("THEN", t[i - 1].Start);
            while (true)
            {
                if (!TakeName(out n)) { Fail(TextError.Expected, i); return r; }
                w.Name(n);
                if (TakeNumber(out num)) w.Raw(num);
                if (Word("for"))
                {
                    if (!TakeNumber(out num) || !Word("frames")) { Fail(TextError.Expected, i); return r; }
                    w.Key("for", num.Start).Raw(num).Key("frames", num.Start);
                }
                if (Word("to"))
                {
                    int at = t[i - 1].Start;
                    if (!Word("the") || !Word("other") || !Word("unit")) { Fail(TextError.Expected, i); return r; }
                    w.Key("to", at).Key("other", at);
                }
                if (Word("with"))
                {
                    if (!TakeNumber(out num)) { Fail(TextError.Expected, i); return r; }
                    w.Key("with", num.Start).Raw(num);
                }
                if (!Word("and")) break;
                w.Key("AND", t[i - 1].Start);
            }
            Comma();
            if (Word("only"))
            {
                if (!Word("once")) { Fail(TextError.Expected, i); return r; }
                w.Key("ONCE", t[i - 1].Start);
                if (i < t.Count && t[i].Text == "," && Is(t, i + 1, "until", exactCase: false)) i++;
            }
            if (Word("until"))
            {
                int at = t[i - 1].Start;
                if (!Word("the") || !Word("trigger") || !Word("ends")) { Fail(TextError.Expected, i); return r; }
                w.Key("HELD", at);
            }
            if (i < t.Count && t[i].Text == ".") i++;
            if (i != t.Count) { Fail(TextError.Trailing, i); return r; }
            exact = w.Sb.ToString();
            return r;
        }

        // ------------------------------------------------------------------ pieces

        struct Token
        {
            public string Text;      // without the quotes
            public bool Quoted;
            public int Start;        // char index in the source
        }

        sealed class ExactWriter
        {
            public readonly StringBuilder Sb = new StringBuilder(128);
            public List<int> Map;
            int bytes;

            void Start(int from)
            {
                if (Sb.Length > 0) { Sb.Append(' '); bytes++; }
                Map.Add(bytes);
                Map.Add(from);
            }

            public ExactWriter Key(string keyword, int from) { Start(from); Sb.Append(keyword); bytes += keyword.Length; return this; }

            public ExactWriter Raw(Token t) { Start(t.Start); Sb.Append(t.Text); bytes += Encoding.UTF8.GetByteCount(t.Text); return this; }

            public ExactWriter Name(Token t)
            {
                Start(t.Start);
                Sb.Append('"').Append(t.Text).Append('"');
                bytes += 2 + Encoding.UTF8.GetByteCount(t.Text);
                return this;
            }
        }

        /// <summary>Splits at spaces, keeps quoted names whole, and (for words) makes ',' and '.' their own tokens. Null on an open quote.</summary>
        static List<Token> Split(string s, bool punctuation)
        {
            var list = new List<Token>();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') { i++; continue; }
                if (c == '"')
                {
                    int end = s.IndexOf('"', i + 1);
                    if (end < 0) return null;
                    list.Add(new Token { Text = s.Substring(i + 1, end - i - 1), Quoted = true, Start = i });
                    i = end + 1;
                    continue;
                }
                if (punctuation && (c == ',' || c == '.'))
                {
                    list.Add(new Token { Text = c.ToString(), Start = i });
                    i++;
                    continue;
                }
                int from = i;
                while (i < s.Length)
                {
                    char k = s[i];
                    if (k == ' ' || k == '\t' || k == '\n' || k == '\r' || k == '"') break;
                    if (punctuation && (k == ',' || k == '.')) break;
                    i++;
                }
                list.Add(new Token { Text = s.Substring(from, i - from), Start = from });
            }
            return list;
        }

        static bool Is(List<Token> t, int i, string keyword, bool exactCase)
        {
            if (i >= t.Count || t[i].Quoted) return false;
            return string.Equals(t[i].Text, keyword, exactCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        static bool IsNumber(Token t)
        {
            if (t.Quoted || t.Text.Length == 0) return false;
            char c = t.Text[0];
            return (c >= '0' && c <= '9') || c == '-';
        }

        /// <summary>A name from the exact text, quoted again when the words would read it as a keyword.</summary>
        static StringBuilder AppendName(StringBuilder target, Token t)
        {
            if (t.Quoted || IsKeyword(t.Text)) return target.Append('"').Append(t.Text).Append('"');
            return target.Append(t.Text);
        }

        static string CmpWords(string cmp)
        {
            switch (cmp)
            {
                case "<": return "below";
                case "<=": return "at most";
                case ">": return "above";
                case ">=": return "at least";
                case "=": return "exactly";
                case "!=": return "not";
                default: return null;
            }
        }
    }
}
