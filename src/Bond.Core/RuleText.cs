using System;

namespace Bond
{
    public enum NameKind : byte { Event = 0, Input = 1, Clip = 2, Area = 3, Lane = 4, Verb = 5, Template = 6 }

    /// <summary>The names of the pack and the verb table. Generated; the Bond itself never needs names.</summary>
    public interface IRuleNames
    {
        /// <summary>Writes the UTF-8 name of an id. Returns its length, or -1 (no such id, or no room).</summary>
        int NameOf(NameKind kind, uint id, Span<byte> destination);

        bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id);
    }

    public enum TextError : byte
    {
        None = 0,
        NoRoom = 1,          // the destination is too small
        UnknownName = 2,     // an id without a name, or a name the pack does not have
        BadName = 3,         // a name that cannot be written: empty, too long, or with a quote or a control byte
        Expected = 4,        // a word of the grammar is missing; Position says where
        BadNumber = 5,
        TooMany = 6,         // more than 4 conditions or 4 effects
        Malformed = 7,
        NeverTrue = 8,       // it parsed, but its conditions contradict each other
        Trailing = 9,        // text after the end of the rule
    }

    public struct TextResult
    {
        public TextError Error;
        public int Position;     // Parse: the byte where it stopped. Write: the bytes written.

        public bool Ok { get { return Error == TextError.None; } }
    }

    /// <summary>
    /// A rule as exact text, both ways.
    ///
    ///   Write: the read-back. Code writes it from the definition; the model never does. Two different
    ///          definitions never give the same text, so a person who confirms the text confirms the rule.
    ///   Parse: the same text back into a definition, in canonical form. So the read-back is also a small
    ///          rule language: a designer can type or edit a rule with no model involved.
    ///
    /// The tested law:  Parse(Write(d)) == Canonical(d)  for every well-formed d.
    ///
    ///   rule    :=  WHEN trigger [ON class] [IF cond {AND cond}] THEN effect {AND effect} [ONCE]
    ///   trigger :=  event NAME (starts|ends)  |  input NAME  |  clip NAME (starts|ends)  |  area NAME (entered|left)
    ///   class   :=  unit NUMBER  |  template NAME  |  holders of NAME
    ///   cond    :=  NAME cmp NUMBER  |  NAME cmp RATIO of NAME  |  [not] in NAME
    ///   cmp     :=  &lt;  |  &lt;=  |  &gt;  |  &gt;=  |  =  |  !=
    ///   RATIO   :=  NUMBER%  |  NUMBER/NUMBER
    ///   effect  :=  NAME [NUMBER] [for NUMBER frames] [to other] [with NUMBER]
    ///
    ///   WHEN input Hit ON holders of FireSword IF Health &lt; 20% of MaxHealth THEN Xyz for 30 frames
    ///
    /// A name that is not a plain word, or that is a word of the grammar, is written in double quotes.
    /// Cold path: this runs when a rule is said or shown, never per frame. It allocates nothing.
    /// </summary>
    public static unsafe class RuleText
    {
        const int MaxName = 255;

        static readonly string[] Keywords =
        {
            "WHEN", "ON", "IF", "AND", "THEN", "ONCE", "event", "input", "clip", "area", "starts", "ends", "entered", "left",
            "unit", "template", "holders", "of", "in", "not", "for", "frames", "to", "other", "with",
        };

        static readonly string[] CmpText = { "<", "<=", ">", ">=", "=", "!=" };

        // =================================================================================
        //  Write
        // =================================================================================

        ref struct Writer
        {
            public Span<byte> To;
            public int At;
            public TextError Error;

            public void Byte(byte b)
            {
                if (Error != TextError.None) return;
                if (At >= To.Length) { Error = TextError.NoRoom; return; }
                To[At++] = b;
            }

            /// <summary>A word of the grammar, with a space in front unless it starts the text.</summary>
            public void Word(string ascii)
            {
                if (At > 0) Byte((byte)' ');
                for (int i = 0; i < ascii.Length; i++) Byte((byte)ascii[i]);
            }

            public void Digits(long value)
            {
                if (value < 0) { Byte((byte)'-'); }
                ulong v = value < 0 ? (ulong)(-(value + 1)) + 1 : (ulong)value;
                Span<byte> digits = stackalloc byte[20];
                int n = 0;
                do { digits[n++] = (byte)('0' + (int)(v % 10)); v /= 10; } while (v != 0);
                while (n > 0) Byte(digits[--n]);
            }

            public void Number(long value)
            {
                if (At > 0) Byte((byte)' ');
                Digits(value);
            }

            public void Name<TNames>(NameKind kind, uint id, ref TNames names) where TNames : struct, IRuleNames
            {
                if (Error != TextError.None) return;
                Span<byte> name = stackalloc byte[MaxName];
                int n = names.NameOf(kind, id, name);
                if (n < 0) { Error = TextError.UnknownName; return; }
                if (n == 0 || n > MaxName) { Error = TextError.BadName; return; }
                name = name.Slice(0, n);
                bool plain = !IsDigitOrMinus(name[0]);
                for (int i = 0; i < n; i++)
                {
                    if (name[i] < 0x20 || name[i] == (byte)'"') { Error = TextError.BadName; return; }
                    if (!IsPlain(name[i])) plain = false;
                }
                if (plain && IsKeyword(name)) plain = false;
                if (At > 0) Byte((byte)' ');
                if (!plain) Byte((byte)'"');
                for (int i = 0; i < n; i++) Byte(name[i]);
                if (!plain) Byte((byte)'"');
            }
        }

        static bool IsDigitOrMinus(byte b) { return (b >= (byte)'0' && b <= (byte)'9') || b == (byte)'-'; }

        static bool IsPlain(byte b)
        {
            return (b >= (byte)'a' && b <= (byte)'z') || (b >= (byte)'A' && b <= (byte)'Z') || (b >= (byte)'0' && b <= (byte)'9')
                || b == (byte)'_' || b == (byte)'.' || b == (byte)'-' || b >= 0x80;
        }

        static bool Is(ReadOnlySpan<byte> token, string ascii)
        {
            if (token.Length != ascii.Length) return false;
            for (int i = 0; i < ascii.Length; i++) if (token[i] != (byte)ascii[i]) return false;
            return true;
        }

        static bool IsKeyword(ReadOnlySpan<byte> token)
        {
            for (int i = 0; i < Keywords.Length; i++) if (Is(token, Keywords[i])) return true;
            return false;
        }

        static NameKind TriggerNames(EdgeKind kind)
        {
            switch (kind)
            {
                case EdgeKind.EventEnter:
                case EdgeKind.EventLeave: return NameKind.Event;
                case EdgeKind.Input: return NameKind.Input;
                case EdgeKind.ClipStart:
                case EdgeKind.ClipEnd: return NameKind.Clip;
                default: return NameKind.Area;
            }
        }

        /// <summary>Writes the definition as it is (it does not rewrite it into canonical form first).</summary>
        public static TextResult Write<TNames>(ref ReactorDef d, Span<byte> destination, ref TNames names)
            where TNames : struct, IRuleNames
        {
            TextResult result = default;
            if (!Reactors.IsWellFormed(ref d)) { result.Error = TextError.Malformed; return result; }
            Writer w = default;
            w.To = destination;

            w.Word("WHEN");
            switch (d.Edge)
            {
                case EdgeKind.EventEnter: w.Word("event"); w.Name(NameKind.Event, d.EdgeId, ref names); w.Word("starts"); break;
                case EdgeKind.EventLeave: w.Word("event"); w.Name(NameKind.Event, d.EdgeId, ref names); w.Word("ends"); break;
                case EdgeKind.Input: w.Word("input"); w.Name(NameKind.Input, d.EdgeId, ref names); break;
                case EdgeKind.ClipStart: w.Word("clip"); w.Name(NameKind.Clip, d.EdgeId, ref names); w.Word("starts"); break;
                case EdgeKind.ClipEnd: w.Word("clip"); w.Name(NameKind.Clip, d.EdgeId, ref names); w.Word("ends"); break;
                case EdgeKind.AreaEnter: w.Word("area"); w.Name(NameKind.Area, d.EdgeId, ref names); w.Word("entered"); break;
                default: w.Word("area"); w.Name(NameKind.Area, d.EdgeId, ref names); w.Word("left"); break;
            }

            switch (d.Class)
            {
                case ClassKind.Unit: w.Word("ON"); w.Word("unit"); w.Number(d.ClassArg); break;
                case ClassKind.Template: w.Word("ON"); w.Word("template"); w.Name(NameKind.Template, d.ClassArg, ref names); break;
                case ClassKind.Holds: w.Word("ON"); w.Word("holders"); w.Word("of"); w.Name(NameKind.Lane, d.ClassArg, ref names); break;
            }

            fixed (Cond* conds = &d.C0)
            {
                for (int i = 0; i < d.CondCount; i++)
                {
                    Cond* c = conds + i;
                    w.Word(i == 0 ? "IF" : "AND");
                    if (c->Form == CondForm.Level)
                    {
                        if (c->Num == 0) w.Word("not");
                        w.Word("in");
                        w.Name(NameKind.Event, c->A, ref names);
                        continue;
                    }
                    w.Name(NameKind.Lane, c->A, ref names);
                    w.Word(CmpText[(int)c->Op]);
                    if (c->Form == CondForm.ValueConst) { w.Number(c->Num); continue; }
                    long percent = 100 % c->Den == 0 ? (long)c->Num * (100 / c->Den) : long.MaxValue;
                    if (percent >= int.MinValue && percent <= int.MaxValue) { w.Number(percent); w.Byte((byte)'%'); }
                    else { w.Number(c->Num); w.Byte((byte)'/'); w.Digits(c->Den); }
                    w.Word("of");
                    w.Name(NameKind.Lane, c->B, ref names);
                }
            }

            fixed (Effect* effects = &d.E0)
            {
                for (int i = 0; i < d.EffectCount; i++)
                {
                    Effect* e = effects + i;
                    w.Word(i == 0 ? "THEN" : "AND");
                    w.Name(NameKind.Verb, e->Verb, ref names);
                    if (e->Amount != 0) w.Number(e->Amount);
                    if (e->Frames != 0) { w.Word("for"); w.Number(e->Frames); w.Word("frames"); }
                    if (e->To == EffectTo.Other) { w.Word("to"); w.Word("other"); }
                    if (e->Arg0 != 0) { w.Word("with"); w.Number(e->Arg0); }
                }
            }

            if ((d.Flags & ReactorFlags.Once) != 0) w.Word("ONCE");
            result.Error = w.Error;
            result.Position = w.At;
            return result;
        }

        // =================================================================================
        //  Parse
        // =================================================================================

        ref struct Reader
        {
            public ReadOnlySpan<byte> Text;
            public int At;            // start of the token that was read last, for error positions
            int next;

            /// <summary>The next token without taking it. False at the end of the text.</summary>
            public bool Peek(out ReadOnlySpan<byte> token, out bool quoted, out int after)
            {
                int i = next;
                while (i < Text.Length && Text[i] <= 0x20) i++;
                At = i;
                token = default; quoted = false; after = i;
                if (i >= Text.Length) return false;
                if (Text[i] == (byte)'"')
                {
                    int close = i + 1;
                    while (close < Text.Length && Text[close] != (byte)'"') close++;
                    if (close >= Text.Length) { token = Text.Slice(i); after = Text.Length; return true; }   // no closing quote: never a name
                    token = Text.Slice(i + 1, close - i - 1);
                    quoted = true;
                    after = close + 1;
                    return true;
                }
                int end = i;
                while (end < Text.Length && Text[end] > 0x20) end++;
                token = Text.Slice(i, end - i);
                after = end;
                return true;
            }

            public void Take(int after) { next = after; }

            public bool Word(string keyword)
            {
                ReadOnlySpan<byte> token; bool quoted; int after;
                if (!Peek(out token, out quoted, out after) || quoted || !Is(token, keyword)) return false;
                next = after;
                return true;
            }

            public bool AtEnd()
            {
                ReadOnlySpan<byte> token; bool quoted; int after;
                return !Peek(out token, out quoted, out after);
            }
        }

        static bool ParseLong(ReadOnlySpan<byte> token, out long value)
        {
            value = 0;
            int i = 0;
            bool negative = token.Length > 0 && token[0] == (byte)'-';
            if (negative) i = 1;
            if (i >= token.Length || token.Length - i > 18) return false;
            for (; i < token.Length; i++)
            {
                if (token[i] < (byte)'0' || token[i] > (byte)'9') return false;
                value = value * 10 + (token[i] - (byte)'0');
            }
            if (negative) value = -value;
            return true;
        }

        static TextError Name<TNames>(ref Reader r, NameKind kind, ref TNames names, out uint id) where TNames : struct, IRuleNames
        {
            id = 0;
            ReadOnlySpan<byte> token; bool quoted; int after;
            if (!r.Peek(out token, out quoted, out after)) return TextError.Expected;
            if (!quoted && (token.Length == 0 || token[0] == (byte)'"' || IsDigitOrMinus(token[0]) || IsKeyword(token))) return TextError.Expected;
            if (token.Length == 0 || token.Length > MaxName) return TextError.BadName;
            if (!names.Find(kind, token, out id)) return TextError.UnknownName;
            r.Take(after);
            return TextError.None;
        }

        static TextError Number(ref Reader r, long min, long max, out long value)
        {
            value = 0;
            ReadOnlySpan<byte> token; bool quoted; int after;
            if (!r.Peek(out token, out quoted, out after) || quoted) return TextError.Expected;
            if (!ParseLong(token, out value) || value < min || value > max) return TextError.BadNumber;
            r.Take(after);
            return TextError.None;
        }

        static bool NextIsNumber(ref Reader r)
        {
            ReadOnlySpan<byte> token; bool quoted; int after;
            return r.Peek(out token, out quoted, out after) && !quoted && token.Length > 0 && IsDigitOrMinus(token[0]);
        }

        static TextError ParseCond<TNames>(ref Reader r, ref TNames names, out Cond c) where TNames : struct, IRuleNames
        {
            c = default;
            uint id;
            TextError e;
            bool not = r.Word("not");
            if (r.Word("in"))
            {
                if ((e = Name(ref r, NameKind.Event, ref names, out id)) != TextError.None) return e;
                if (id > ushort.MaxValue) return TextError.Malformed;
                c = Cond.Level((ushort)id, !not);
                return TextError.None;
            }
            if (not) return TextError.Expected;

            if ((e = Name(ref r, NameKind.Lane, ref names, out id)) != TextError.None) return e;
            if (id > ushort.MaxValue) return TextError.Malformed;
            ushort lane = (ushort)id;

            int op = -1;
            for (int i = 0; i < CmpText.Length; i++) if (r.Word(CmpText[i])) { op = i; break; }
            if (op < 0) return TextError.Expected;

            // NUMBER, NUMBER% or NUMBER/NUMBER, as one token.
            ReadOnlySpan<byte> token; bool quoted; int after;
            if (!r.Peek(out token, out quoted, out after) || quoted || token.Length == 0) return TextError.Expected;
            long num, den = 0;
            bool ratio = false;
            int slash = token.IndexOf((byte)'/');
            if (token[token.Length - 1] == (byte)'%')
            {
                if (!ParseLong(token.Slice(0, token.Length - 1), out num)) return TextError.BadNumber;
                den = 100; ratio = true;
            }
            else if (slash >= 0)
            {
                if (!ParseLong(token.Slice(0, slash), out num) || !ParseLong(token.Slice(slash + 1), out den)) return TextError.BadNumber;
                if (den <= 0 || den > int.MaxValue) return TextError.BadNumber;
                ratio = true;
            }
            else if (!ParseLong(token, out num)) return TextError.BadNumber;
            if (num < int.MinValue || num > int.MaxValue) return TextError.BadNumber;
            r.Take(after);

            if (!ratio && r.Word("of")) { den = 1; ratio = true; }
            else if (ratio && !r.Word("of")) return TextError.Expected;
            if (!ratio) { c = Cond.Value(lane, (Cmp)op, (int)num); return TextError.None; }

            if ((e = Name(ref r, NameKind.Lane, ref names, out id)) != TextError.None) return e;
            if (id > ushort.MaxValue) return TextError.Malformed;
            c = Cond.Ratio(lane, (Cmp)op, (int)num, (int)den, (ushort)id);
            return TextError.None;
        }

        static TextError ParseEffect<TNames>(ref Reader r, ref TNames names, out Effect fx) where TNames : struct, IRuleNames
        {
            fx = default;
            uint id;
            long v;
            TextError e;
            if ((e = Name(ref r, NameKind.Verb, ref names, out id)) != TextError.None) return e;
            if (id > ushort.MaxValue) return TextError.Malformed;
            fx.Verb = (ushort)id;
            if (NextIsNumber(ref r))
            {
                if ((e = Number(ref r, int.MinValue, int.MaxValue, out v)) != TextError.None) return e;
                fx.Amount = (int)v;
            }
            if (r.Word("for"))
            {
                if ((e = Number(ref r, int.MinValue, int.MaxValue, out v)) != TextError.None) return e;
                fx.Frames = (int)v;
                if (!r.Word("frames")) return TextError.Expected;
            }
            if (r.Word("to"))
            {
                if (!r.Word("other")) return TextError.Expected;
                fx.To = EffectTo.Other;
            }
            if (r.Word("with"))
            {
                if ((e = Number(ref r, 0, uint.MaxValue, out v)) != TextError.None) return e;
                fx.Arg0 = (uint)v;
            }
            return TextError.None;
        }

        static TextError ParseRule<TNames>(ref Reader r, ref TNames names, ref ReactorDef d) where TNames : struct, IRuleNames
        {
            uint id;
            long v;
            TextError e;
            if (!r.Word("WHEN")) return TextError.Expected;

            if (r.Word("event"))
            {
                if ((e = Name(ref r, NameKind.Event, ref names, out id)) != TextError.None) return e;
                if (r.Word("starts")) d.Edge = EdgeKind.EventEnter; else if (r.Word("ends")) d.Edge = EdgeKind.EventLeave; else return TextError.Expected;
            }
            else if (r.Word("input"))
            {
                if ((e = Name(ref r, NameKind.Input, ref names, out id)) != TextError.None) return e;
                d.Edge = EdgeKind.Input;
            }
            else if (r.Word("clip"))
            {
                if ((e = Name(ref r, NameKind.Clip, ref names, out id)) != TextError.None) return e;
                if (r.Word("starts")) d.Edge = EdgeKind.ClipStart; else if (r.Word("ends")) d.Edge = EdgeKind.ClipEnd; else return TextError.Expected;
            }
            else if (r.Word("area"))
            {
                if ((e = Name(ref r, NameKind.Area, ref names, out id)) != TextError.None) return e;
                if (r.Word("entered")) d.Edge = EdgeKind.AreaEnter; else if (r.Word("left")) d.Edge = EdgeKind.AreaLeave; else return TextError.Expected;
            }
            else return TextError.Expected;
            if (id > ushort.MaxValue) return TextError.Malformed;
            d.EdgeId = (ushort)id;

            if (r.Word("ON"))
            {
                if (r.Word("unit"))
                {
                    if ((e = Number(ref r, 0, uint.MaxValue, out v)) != TextError.None) return e;
                    d.Class = ClassKind.Unit; d.ClassArg = (uint)v;
                }
                else if (r.Word("template"))
                {
                    if ((e = Name(ref r, NameKind.Template, ref names, out id)) != TextError.None) return e;
                    d.Class = ClassKind.Template; d.ClassArg = id;
                }
                else if (r.Word("holders"))
                {
                    if (!r.Word("of")) return TextError.Expected;
                    if ((e = Name(ref r, NameKind.Lane, ref names, out id)) != TextError.None) return e;
                    if (id > ushort.MaxValue) return TextError.Malformed;
                    d.Class = ClassKind.Holds; d.ClassArg = id;
                }
                else return TextError.Expected;
            }

            if (r.Word("IF"))
            {
                fixed (Cond* conds = &d.C0)
                {
                    do
                    {
                        if (d.CondCount >= 4) return TextError.TooMany;
                        Cond c;
                        if ((e = ParseCond(ref r, ref names, out c)) != TextError.None) return e;
                        conds[d.CondCount++] = c;
                    }
                    while (r.Word("AND"));
                }
            }

            if (!r.Word("THEN")) return TextError.Expected;
            fixed (Effect* effects = &d.E0)
            {
                do
                {
                    if (d.EffectCount >= 4) return TextError.TooMany;
                    Effect fx;
                    if ((e = ParseEffect(ref r, ref names, out fx)) != TextError.None) return e;
                    effects[d.EffectCount++] = fx;
                }
                while (r.Word("AND"));
            }

            if (r.Word("ONCE")) d.Flags |= ReactorFlags.Once;
            return r.AtEnd() ? TextError.None : TextError.Trailing;
        }

        /// <summary>Text into a definition in canonical form. On an error the definition is left empty.</summary>
        public static TextResult Parse<TNames>(ReadOnlySpan<byte> text, ref TNames names, out ReactorDef d)
            where TNames : struct, IRuleNames
        {
            d = default;
            Reader r = default;
            r.Text = text;
            TextResult result = default;
            result.Error = ParseRule(ref r, ref names, ref d);
            if (result.Error == TextError.None)
            {
                RuleReason form = RuleForm.Canonical(ref d);
                if (form == RuleReason.NeverTrue) result.Error = TextError.NeverTrue;
                else if (form != RuleReason.None) result.Error = TextError.Malformed;
            }
            result.Position = r.At;
            if (result.Error != TextError.None) d = default;
            return result;
        }
    }
}
