using System;
using System.Runtime.CompilerServices;

namespace Bond
{
    public enum NameKind : byte { Event = 0, Input = 1, Clip = 2, Area = 3, Lane = 4, Verb = 5, Template = 6, Touch = 7, Trigger = 8 }

    public interface IRuleNames
    {
        int NameOf(NameKind kind, uint id, Span<byte> destination);

        bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id);

        bool TakesClip(uint verb);
    }

    public enum TextError : byte
    {
        None = 0,
        NoRoom = 1,
        UnknownName = 2,
        BadName = 3,
        Expected = 4,
        BadNumber = 5,
        TooMany = 6,
        Malformed = 7,
        NeverTrue = 8,
        Trailing = 9,
    }

    public struct TextResult
    {
        public TextError Error;
        public int Position;

        public bool Ok { get { return Error == TextError.None; } }
    }

    public static unsafe class RuleText
    {
        const int MaxName = 255;

        static ReadOnlySpan<byte> CharFlags => new byte[256]
        {
            4,4,4,4,4,4,4,4, 4,4,4,4,4,4,4,4, 4,4,4,4,4,4,4,4, 4,4,4,4,4,4,4,4,
            0,0,4,0,0,0,0,0, 0,0,0,0,0,3,0,0, 3,3,3,3,3,3,3,3, 3,3,0,0,0,0,0,0,
            0,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,0,0,0,0,1,
            0,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,0,0,0,0,0,
            1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1,
            1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1,
            1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1,
            1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1, 1,1,1,1,1,1,1,1,
        };

        static ReadOnlySpan<byte> KwWhen => new byte[] { (byte)'W', (byte)'H', (byte)'E', (byte)'N' };
        static ReadOnlySpan<byte> KwOn => new byte[] { (byte)'O', (byte)'N' };
        static ReadOnlySpan<byte> KwIf => new byte[] { (byte)'I', (byte)'F' };
        static ReadOnlySpan<byte> KwAnd => new byte[] { (byte)'A', (byte)'N', (byte)'D' };
        static ReadOnlySpan<byte> KwThen => new byte[] { (byte)'T', (byte)'H', (byte)'E', (byte)'N' };
        static ReadOnlySpan<byte> KwHeld => new byte[] { (byte)'H', (byte)'E', (byte)'L', (byte)'D' };
        static ReadOnlySpan<byte> KwOnce => new byte[] { (byte)'O', (byte)'N', (byte)'C', (byte)'E' };
        static ReadOnlySpan<byte> KwEvent => new byte[] { (byte)'e', (byte)'v', (byte)'e', (byte)'n', (byte)'t' };
        static ReadOnlySpan<byte> KwInput => new byte[] { (byte)'i', (byte)'n', (byte)'p', (byte)'u', (byte)'t' };
        static ReadOnlySpan<byte> KwClip => new byte[] { (byte)'c', (byte)'l', (byte)'i', (byte)'p' };
        static ReadOnlySpan<byte> KwArea => new byte[] { (byte)'a', (byte)'r', (byte)'e', (byte)'a' };
        static ReadOnlySpan<byte> KwTouch => new byte[] { (byte)'t', (byte)'o', (byte)'u', (byte)'c', (byte)'h' };
        static ReadOnlySpan<byte> KwValue => new byte[] { (byte)'v', (byte)'a', (byte)'l', (byte)'u', (byte)'e' };
        static ReadOnlySpan<byte> KwDrops => new byte[] { (byte)'d', (byte)'r', (byte)'o', (byte)'p', (byte)'s' };
        static ReadOnlySpan<byte> KwRises => new byte[] { (byte)'r', (byte)'i', (byte)'s', (byte)'e', (byte)'s' };
        static ReadOnlySpan<byte> KwTrigger => new byte[] { (byte)'t', (byte)'r', (byte)'i', (byte)'g', (byte)'g', (byte)'e', (byte)'r' };
        static ReadOnlySpan<byte> KwStarts => new byte[] { (byte)'s', (byte)'t', (byte)'a', (byte)'r', (byte)'t', (byte)'s' };
        static ReadOnlySpan<byte> KwEnds => new byte[] { (byte)'e', (byte)'n', (byte)'d', (byte)'s' };
        static ReadOnlySpan<byte> KwEntered => new byte[] { (byte)'e', (byte)'n', (byte)'t', (byte)'e', (byte)'r', (byte)'e', (byte)'d' };
        static ReadOnlySpan<byte> KwLeft => new byte[] { (byte)'l', (byte)'e', (byte)'f', (byte)'t' };
        static ReadOnlySpan<byte> KwUnit => new byte[] { (byte)'u', (byte)'n', (byte)'i', (byte)'t' };
        static ReadOnlySpan<byte> KwTemplate => new byte[] { (byte)'t', (byte)'e', (byte)'m', (byte)'p', (byte)'l', (byte)'a', (byte)'t', (byte)'e' };
        static ReadOnlySpan<byte> KwHolders => new byte[] { (byte)'h', (byte)'o', (byte)'l', (byte)'d', (byte)'e', (byte)'r', (byte)'s' };
        static ReadOnlySpan<byte> KwOf => new byte[] { (byte)'o', (byte)'f' };
        static ReadOnlySpan<byte> KwIn => new byte[] { (byte)'i', (byte)'n' };
        static ReadOnlySpan<byte> KwNot => new byte[] { (byte)'n', (byte)'o', (byte)'t' };
        static ReadOnlySpan<byte> KwFor => new byte[] { (byte)'f', (byte)'o', (byte)'r' };
        static ReadOnlySpan<byte> KwFrames => new byte[] { (byte)'f', (byte)'r', (byte)'a', (byte)'m', (byte)'e', (byte)'s' };
        static ReadOnlySpan<byte> KwTo => new byte[] { (byte)'t', (byte)'o' };
        static ReadOnlySpan<byte> KwOther => new byte[] { (byte)'o', (byte)'t', (byte)'h', (byte)'e', (byte)'r' };
        static ReadOnlySpan<byte> KwWith => new byte[] { (byte)'w', (byte)'i', (byte)'t', (byte)'h' };

        static ReadOnlySpan<byte> CmpLt => new byte[] { (byte)'<' };
        static ReadOnlySpan<byte> CmpLe => new byte[] { (byte)'<', (byte)'=' };
        static ReadOnlySpan<byte> CmpGt => new byte[] { (byte)'>' };
        static ReadOnlySpan<byte> CmpGe => new byte[] { (byte)'>', (byte)'=' };
        static ReadOnlySpan<byte> CmpEq => new byte[] { (byte)'=' };
        static ReadOnlySpan<byte> CmpNe => new byte[] { (byte)'!', (byte)'=' };

        ref struct Writer
        {
            public Span<byte> To;
            public int At;
            public TextError Error;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Byte(byte b)
            {
                if (Error != TextError.None) return;
                if (At >= To.Length) { Error = TextError.NoRoom; return; }
                To[At++] = b;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Word(ReadOnlySpan<byte> utf8)
            {
                if (Error != TextError.None) return;
                if (At > 0)
                {
                    if (At >= To.Length) { Error = TextError.NoRoom; return; }
                    To[At++] = (byte)' ';
                }
                int rem = To.Length - At;
                if (utf8.Length <= rem)
                {
                    utf8.CopyTo(To.Slice(At));
                    At += utf8.Length;
                }
                else
                {
                    utf8.Slice(0, rem).CopyTo(To.Slice(At));
                    At += rem;
                    Error = TextError.NoRoom;
                }
            }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
            [SkipLocalsInit]
#endif
            public void Digits(long value)
            {
                if (Error != TextError.None) return;
                if (value < 0) Byte((byte)'-');
                ulong v = value < 0 ? (ulong)(-(value + 1)) + 1 : (ulong)value;
                Span<byte> digits = stackalloc byte[20];
                int n = 0;
                do { digits[n++] = (byte)('0' + (int)(v % 10)); v /= 10; } while (v > 0);
                while (n > 0) Byte(digits[--n]);
            }

            public void Number(long value) { if (At > 0) Byte((byte)' '); Digits(value); }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
            [SkipLocalsInit]
#endif
            public void ClipOrNumber<TNames>(int id, ref TNames names) where TNames : struct, IRuleNames
            {
                Span<byte> name = stackalloc byte[MaxName];
                if (names.NameOf(NameKind.Clip, (uint)id, name) > 0) Name(NameKind.Clip, (uint)id, ref names);
                else Number(id);
            }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
            [SkipLocalsInit]
#endif
            public void Name<TNames>(NameKind kind, uint id, ref TNames names) where TNames : struct, IRuleNames
            {
                if (Error != TextError.None) return;
                Span<byte> name = stackalloc byte[MaxName];
                int n = names.NameOf(kind, id, name);
                if (n < 0) { Error = TextError.UnknownName; return; }
                if (n == 0 || n > MaxName) { Error = TextError.BadName; return; }
                name = name.Slice(0, n);
                byte flags = CharFlags[name[0]];
                bool plain = (flags & 2) == 0 && (flags & 1) != 0;
                if ((flags & 4) != 0) { Error = TextError.BadName; return; }
                for (int i = 1; i < n; i++)
                {
                    byte cf = CharFlags[name[i]];
                    if ((cf & 4) != 0) { Error = TextError.BadName; return; }
                    if ((cf & 1) == 0) plain = false;
                }
                if (plain && IsKeyword(name)) plain = false;
                if (At > 0) Byte((byte)' ');
                if (plain)
                {
                    int rem = To.Length - At;
                    if (n <= rem)
                    {
                        name.CopyTo(To.Slice(At));
                        At += n;
                    }
                    else
                    {
                        name.Slice(0, rem).CopyTo(To.Slice(At));
                        At += rem;
                        Error = TextError.NoRoom;
                    }
                }
                else
                {
                    Byte((byte)'"');
                    int rem = To.Length - At;
                    if (n <= rem)
                    {
                        name.CopyTo(To.Slice(At));
                        At += n;
                    }
                    else
                    {
                        name.Slice(0, rem).CopyTo(To.Slice(At));
                        At += rem;
                        Error = TextError.NoRoom;
                        return;
                    }
                    Byte((byte)'"');
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool IsDigitOrMinus(byte b) { return (CharFlags[b] & 2) != 0; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool IsKeyword(ReadOnlySpan<byte> token)
        {
            switch (token.Length)
            {
                case 2:
                    switch (token[0])
                    {
                        case (byte)'O': return token[1] == (byte)'N';
                        case (byte)'I': return token[1] == (byte)'F';
                        case (byte)'o': return token[1] == (byte)'f';
                        case (byte)'i': return token[1] == (byte)'n';
                        case (byte)'t': return token[1] == (byte)'o';
                        default: return false;
                    }
                case 3:
                    switch (token[0])
                    {
                        case (byte)'A': return token.SequenceEqual(KwAnd);
                        case (byte)'n': return token.SequenceEqual(KwNot);
                        case (byte)'f': return token.SequenceEqual(KwFor);
                        default: return false;
                    }
                case 4:
                    switch (token[0])
                    {
                        case (byte)'W': return token.SequenceEqual(KwWhen);
                        case (byte)'T': return token.SequenceEqual(KwThen);
                        case (byte)'O': return token.SequenceEqual(KwOnce);
                        case (byte)'H': return token.SequenceEqual(KwHeld);
                        case (byte)'c': return token.SequenceEqual(KwClip);
                        case (byte)'a': return token.SequenceEqual(KwArea);
                        case (byte)'e': return token.SequenceEqual(KwEnds);
                        case (byte)'l': return token.SequenceEqual(KwLeft);
                        case (byte)'u': return token.SequenceEqual(KwUnit);
                        case (byte)'w': return token.SequenceEqual(KwWith);
                        default: return false;
                    }
                case 5:
                    switch (token[0])
                    {
                        case (byte)'e': return token.SequenceEqual(KwEvent);
                        case (byte)'i': return token.SequenceEqual(KwInput);
                        case (byte)'o': return token.SequenceEqual(KwOther);
                        case (byte)'t': return token.SequenceEqual(KwTouch);
                        case (byte)'v': return token.SequenceEqual(KwValue);
                        case (byte)'d': return token.SequenceEqual(KwDrops);
                        case (byte)'r': return token.SequenceEqual(KwRises);
                        default: return false;
                    }
                case 6:
                    switch (token[0])
                    {
                        case (byte)'s': return token.SequenceEqual(KwStarts);
                        case (byte)'f': return token.SequenceEqual(KwFrames);
                        default: return false;
                    }
                case 7:
                    switch (token[0])
                    {
                        case (byte)'h': return token.SequenceEqual(KwHolders);
                        case (byte)'e': return token.SequenceEqual(KwEntered);
                        case (byte)'t': return token.SequenceEqual(KwTrigger);
                        default: return false;
                    }
                case 8:
                    return token[0] == (byte)'t' && token.SequenceEqual(KwTemplate);
                default:
                    return false;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void WriteCmp(ref Writer w, Cmp op)
        {
            switch (op)
            {
                case Cmp.Lt: w.Word(CmpLt); break;
                case Cmp.Le: w.Word(CmpLe); break;
                case Cmp.Gt: w.Word(CmpGt); break;
                case Cmp.Ge: w.Word(CmpGe); break;
                case Cmp.Eq: w.Word(CmpEq); break;
                default: w.Word(CmpNe); break;
            }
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
                case EdgeKind.ContactEnter:
                case EdgeKind.ContactLeave: return NameKind.Touch;
                case EdgeKind.TriggerEnter:
                case EdgeKind.TriggerLeave: return NameKind.Trigger;
                case EdgeKind.ValueDrop:
                case EdgeKind.ValueRise: return NameKind.Lane;
                default: return NameKind.Area;
            }
        }

        public static TextResult Write<TNames>(ref ReactorDef d, Span<byte> destination, ref TNames names)
            where TNames : struct, IRuleNames
        {
            TextResult result = default;
            if (!Reactors.IsWellFormed(ref d)) { result.Error = TextError.Malformed; return result; }
            Writer w = default;
            w.To = destination;
            w.Word(KwWhen);
            switch (d.Edge)
            {
                case EdgeKind.EventEnter: w.Word(KwEvent); w.Name(NameKind.Event, d.EdgeId, ref names); w.Word(KwStarts); break;
                case EdgeKind.EventLeave: w.Word(KwEvent); w.Name(NameKind.Event, d.EdgeId, ref names); w.Word(KwEnds); break;
                case EdgeKind.Input: w.Word(KwInput); w.Name(NameKind.Input, d.EdgeId, ref names); break;
                case EdgeKind.ClipStart: w.Word(KwClip); w.Name(NameKind.Clip, d.EdgeId, ref names); w.Word(KwStarts); break;
                case EdgeKind.ClipEnd: w.Word(KwClip); w.Name(NameKind.Clip, d.EdgeId, ref names); w.Word(KwEnds); break;
                case EdgeKind.AreaEnter: w.Word(KwArea); w.Name(NameKind.Area, d.EdgeId, ref names); w.Word(KwEntered); break;
                case EdgeKind.AreaLeave: w.Word(KwArea); w.Name(NameKind.Area, d.EdgeId, ref names); w.Word(KwLeft); break;
                case EdgeKind.ContactEnter: w.Word(KwTouch); w.Name(NameKind.Touch, d.EdgeId, ref names); w.Word(KwStarts); break;
                case EdgeKind.ContactLeave: w.Word(KwTouch); w.Name(NameKind.Touch, d.EdgeId, ref names); w.Word(KwEnds); break;
                case EdgeKind.TriggerEnter: w.Word(KwTrigger); w.Name(NameKind.Trigger, d.EdgeId, ref names); w.Word(KwEntered); break;
                case EdgeKind.TriggerLeave: w.Word(KwTrigger); w.Name(NameKind.Trigger, d.EdgeId, ref names); w.Word(KwLeft); break;
                case EdgeKind.ValueDrop: w.Word(KwValue); w.Name(NameKind.Lane, d.EdgeId, ref names); w.Word(KwDrops); break;
                default: w.Word(KwValue); w.Name(NameKind.Lane, d.EdgeId, ref names); w.Word(KwRises); break;
            }
            switch (d.Class)
            {
                case ClassKind.Unit: w.Word(KwOn); w.Word(KwUnit); w.Number(d.ClassArg); break;
                case ClassKind.Template: w.Word(KwOn); w.Word(KwTemplate); w.Name(NameKind.Template, d.ClassArg, ref names); break;
                case ClassKind.Holds: w.Word(KwOn); w.Word(KwHolders); w.Word(KwOf); w.Name(NameKind.Lane, d.ClassArg, ref names); break;
            }
            fixed (Cond* conds = &d.C0)
                for (int i = 0; i < d.CondCount; i++)
                {
                    Cond* c = conds + i;
                    w.Word(i == 0 ? KwIf : KwAnd);
                    if (c->Form == CondForm.Level)
                    {
                        if (c->Num == 0) w.Word(KwNot);
                        w.Word(KwIn);
                        w.Name(NameKind.Event, c->A, ref names);
                        continue;
                    }
                    w.Name(NameKind.Lane, c->A, ref names);
                    WriteCmp(ref w, c->Op);
                    if (c->Form == CondForm.ValueConst) { w.Number(c->Num); continue; }
                    long percent = 100 % c->Den == 0 ? (long)c->Num * (100 / c->Den) : long.MaxValue;
                    if (percent >= int.MinValue && percent <= int.MaxValue) { w.Number(percent); w.Byte((byte)'%'); }
                    else { w.Number(c->Num); w.Byte((byte)'/'); w.Digits(c->Den); }
                    w.Word(KwOf);
                    w.Name(NameKind.Lane, c->B, ref names);
                }
            fixed (Effect* effects = &d.E0)
                for (int i = 0; i < d.EffectCount; i++)
                {
                    Effect* e = effects + i;
                    w.Word(i == 0 ? KwThen : KwAnd);
                    w.Name(NameKind.Verb, e->Verb, ref names);
                    if (e->Amount > 0 && names.TakesClip(e->Verb)) w.ClipOrNumber(e->Amount, ref names);
                    else if (e->Amount != 0) w.Number(e->Amount);
                    if (e->Frames != 0) { w.Word(KwFor); w.Number(e->Frames); w.Word(KwFrames); }
                    if (e->To == EffectTo.Other) { w.Word(KwTo); w.Word(KwOther); }
                    if (e->Arg0 != 0) { w.Word(KwWith); w.Number(e->Arg0); }
                }
            if ((d.Flags & ReactorFlags.Once) != 0) w.Word(KwOnce);
            if ((d.Flags & ReactorFlags.Held) != 0) w.Word(KwHeld);
            result.Error = w.Error;
            result.Position = w.At;
            return result;
        }

        ref struct Reader
        {
            public ReadOnlySpan<byte> Text;
            public int At;
            int next;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool Peek(out ReadOnlySpan<byte> token, out bool quoted, out int after)
            {
                int i = next;
                ReadOnlySpan<byte> txt = Text;
                int len = txt.Length;
                while (i < len && txt[i] <= 0x20) i++;
                At = i;
                token = default; quoted = false; after = i;
                if (i >= len) return false;
                if (txt[i] == (byte)'"')
                {
                    int close = i + 1;
                    while (close < len && txt[close] != (byte)'"') close++;
                    if (close >= len) { token = txt.Slice(i); after = len; return true; }
                    token = txt.Slice(i + 1, close - i - 1);
                    quoted = true;
                    after = close + 1;
                    return true;
                }
                int end = i;
                while (end < len && txt[end] > 0x20) end++;
                token = txt.Slice(i, end - i);
                after = end;
                return true;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Take(int after) { next = after; }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool Word(ReadOnlySpan<byte> keyword)
            {
                if (!Peek(out ReadOnlySpan<byte> token, out bool quoted, out int after) || quoted || !token.SequenceEqual(keyword)) return false;
                next = after;
                return true;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool AtEnd()
            {
                return !Peek(out _, out _, out _);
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
                uint d = (uint)(token[i] - (byte)'0');
                if (d > 9u) return false;
                value = value * 10 + d;
            }
            if (negative) value = -value;
            return true;
        }

        static TextError Name<TNames>(ref Reader r, NameKind kind, ref TNames names, out uint id) where TNames : struct, IRuleNames
        {
            id = 0;
            if (!r.Peek(out ReadOnlySpan<byte> token, out bool quoted, out int after)) return TextError.Expected;
            if (!quoted && (token.Length == 0 || token[0] == (byte)'"' || IsDigitOrMinus(token[0]) || IsKeyword(token))) return TextError.Expected;
            if (token.Length == 0 || token.Length > MaxName) return TextError.BadName;
            if (!names.Find(kind, token, out id)) return TextError.UnknownName;
            r.Take(after);
            return TextError.None;
        }

        static TextError Number(ref Reader r, long min, long max, out long value)
        {
            value = 0;
            if (!r.Peek(out ReadOnlySpan<byte> token, out bool quoted, out int after) || quoted) return TextError.Expected;
            if (!ParseLong(token, out value) || value < min || value > max) return TextError.BadNumber;
            r.Take(after);
            return TextError.None;
        }

        static bool NextIsNumber(ref Reader r)
        {
            return r.Peek(out ReadOnlySpan<byte> token, out bool quoted, out _) && !quoted && token.Length > 0 && IsDigitOrMinus(token[0]);
        }

        static bool NextIsName(ref Reader r)
        {
            return r.Peek(out ReadOnlySpan<byte> token, out bool quoted, out _) && (quoted || !IsKeyword(token));
        }

        static int ParseCmpOp(ReadOnlySpan<byte> token)
        {
            if (token.Length == 1)
            {
                if (token[0] == (byte)'<') return (int)Cmp.Lt;
                if (token[0] == (byte)'>') return (int)Cmp.Gt;
                if (token[0] == (byte)'=') return (int)Cmp.Eq;
                return -1;
            }
            if (token.Length == 2 && token[1] == (byte)'=')
            {
                if (token[0] == (byte)'<') return (int)Cmp.Le;
                if (token[0] == (byte)'>') return (int)Cmp.Ge;
                if (token[0] == (byte)'!') return (int)Cmp.Ne;
            }
            return -1;
        }

        static TextError ParseCond<TNames>(ref Reader r, ref TNames names, out Cond c) where TNames : struct, IRuleNames
        {
            c = default;
            uint id;
            TextError e;
            bool not = r.Word(KwNot);
            if (r.Word(KwIn))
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

            if (!r.Peek(out ReadOnlySpan<byte> cmpTok, out bool cmpQuoted, out int cmpAfter) || cmpQuoted) return TextError.Expected;
            int op = ParseCmpOp(cmpTok);
            if (op < 0) return TextError.Expected;
            r.Take(cmpAfter);

            if (!r.Peek(out ReadOnlySpan<byte> token, out bool quoted, out int after) || quoted || token.Length == 0) return TextError.Expected;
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

            if (!ratio && r.Word(KwOf)) { den = 1; ratio = true; }
            else if (ratio && !r.Word(KwOf)) return TextError.Expected;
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
            else if (names.TakesClip(fx.Verb) && NextIsName(ref r))
            {
                if ((e = Name(ref r, NameKind.Clip, ref names, out id)) != TextError.None) return e;
                if (id == 0 || id > int.MaxValue) return TextError.Malformed;
                fx.Amount = (int)id;
            }
            if (r.Word(KwFor))
            {
                if ((e = Number(ref r, int.MinValue, int.MaxValue, out v)) != TextError.None) return e;
                fx.Frames = (int)v;
                if (!r.Word(KwFrames)) return TextError.Expected;
            }
            if (r.Word(KwTo))
            {
                if (!r.Word(KwOther)) return TextError.Expected;
                fx.To = EffectTo.Other;
            }
            if (r.Word(KwWith))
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
            if (!r.Word(KwWhen)) return TextError.Expected;

            if (!r.Peek(out ReadOnlySpan<byte> trigTok, out bool trigQuoted, out int trigAfter) || trigQuoted)
                return TextError.Expected;
            if (trigTok.SequenceEqual(KwEvent))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Event, ref names, out id)) != TextError.None) return e;
                if (!r.Peek(out ReadOnlySpan<byte> dirTok, out bool dirQuoted, out int dirAfter) || dirQuoted) return TextError.Expected;
                if (dirTok.SequenceEqual(KwStarts)) { r.Take(dirAfter); d.Edge = EdgeKind.EventEnter; }
                else if (dirTok.SequenceEqual(KwEnds)) { r.Take(dirAfter); d.Edge = EdgeKind.EventLeave; }
                else return TextError.Expected;
            }
            else if (trigTok.SequenceEqual(KwInput))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Input, ref names, out id)) != TextError.None) return e;
                d.Edge = EdgeKind.Input;
            }
            else if (trigTok.SequenceEqual(KwClip))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Clip, ref names, out id)) != TextError.None) return e;
                if (!r.Peek(out ReadOnlySpan<byte> dirTok, out bool dirQuoted, out int dirAfter) || dirQuoted) return TextError.Expected;
                if (dirTok.SequenceEqual(KwStarts)) { r.Take(dirAfter); d.Edge = EdgeKind.ClipStart; }
                else if (dirTok.SequenceEqual(KwEnds)) { r.Take(dirAfter); d.Edge = EdgeKind.ClipEnd; }
                else return TextError.Expected;
            }
            else if (trigTok.SequenceEqual(KwArea))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Area, ref names, out id)) != TextError.None) return e;
                if (!r.Peek(out ReadOnlySpan<byte> dirTok, out bool dirQuoted, out int dirAfter) || dirQuoted) return TextError.Expected;
                if (dirTok.SequenceEqual(KwEntered)) { r.Take(dirAfter); d.Edge = EdgeKind.AreaEnter; }
                else if (dirTok.SequenceEqual(KwLeft)) { r.Take(dirAfter); d.Edge = EdgeKind.AreaLeave; }
                else return TextError.Expected;
            }
            else if (trigTok.SequenceEqual(KwTouch))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Touch, ref names, out id)) != TextError.None) return e;
                if (!r.Peek(out ReadOnlySpan<byte> dirTok, out bool dirQuoted, out int dirAfter) || dirQuoted) return TextError.Expected;
                if (dirTok.SequenceEqual(KwStarts)) { r.Take(dirAfter); d.Edge = EdgeKind.ContactEnter; }
                else if (dirTok.SequenceEqual(KwEnds)) { r.Take(dirAfter); d.Edge = EdgeKind.ContactLeave; }
                else return TextError.Expected;
            }
            else if (trigTok.SequenceEqual(KwTrigger))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Trigger, ref names, out id)) != TextError.None) return e;
                if (!r.Peek(out ReadOnlySpan<byte> dirTok, out bool dirQuoted, out int dirAfter) || dirQuoted) return TextError.Expected;
                if (dirTok.SequenceEqual(KwEntered)) { r.Take(dirAfter); d.Edge = EdgeKind.TriggerEnter; }
                else if (dirTok.SequenceEqual(KwLeft)) { r.Take(dirAfter); d.Edge = EdgeKind.TriggerLeave; }
                else return TextError.Expected;
            }
            else if (trigTok.SequenceEqual(KwValue))
            {
                r.Take(trigAfter);
                if ((e = Name(ref r, NameKind.Lane, ref names, out id)) != TextError.None) return e;
                if (!r.Peek(out ReadOnlySpan<byte> dirTok, out bool dirQuoted, out int dirAfter) || dirQuoted) return TextError.Expected;
                if (dirTok.SequenceEqual(KwDrops)) { r.Take(dirAfter); d.Edge = EdgeKind.ValueDrop; }
                else if (dirTok.SequenceEqual(KwRises)) { r.Take(dirAfter); d.Edge = EdgeKind.ValueRise; }
                else return TextError.Expected;
            }
            else return TextError.Expected;
            if (id > ushort.MaxValue) return TextError.Malformed;
            d.EdgeId = (ushort)id;

            if (r.Word(KwOn))
            {
                if (!r.Peek(out ReadOnlySpan<byte> clsTok, out bool clsQuoted, out int clsAfter) || clsQuoted) return TextError.Expected;
                if (clsTok.SequenceEqual(KwUnit))
                {
                    r.Take(clsAfter);
                    if ((e = Number(ref r, 0, uint.MaxValue, out v)) != TextError.None) return e;
                    d.Class = ClassKind.Unit; d.ClassArg = (uint)v;
                }
                else if (clsTok.SequenceEqual(KwTemplate))
                {
                    r.Take(clsAfter);
                    if ((e = Name(ref r, NameKind.Template, ref names, out id)) != TextError.None) return e;
                    d.Class = ClassKind.Template; d.ClassArg = id;
                }
                else if (clsTok.SequenceEqual(KwHolders))
                {
                    r.Take(clsAfter);
                    if (!r.Word(KwOf)) return TextError.Expected;
                    if ((e = Name(ref r, NameKind.Lane, ref names, out id)) != TextError.None) return e;
                    if (id > ushort.MaxValue) return TextError.Malformed;
                    d.Class = ClassKind.Holds; d.ClassArg = id;
                }
                else return TextError.Expected;
            }

            if (r.Word(KwIf))
            {
                fixed (Cond* conds = &d.C0)
                    do
                    {
                        if (d.CondCount >= 4) return TextError.TooMany;
                        Cond c;
                        if ((e = ParseCond(ref r, ref names, out c)) != TextError.None) return e;
                        conds[d.CondCount++] = c;
                    }
                    while (r.Word(KwAnd));
            }

            if (!r.Word(KwThen)) return TextError.Expected;
            fixed (Effect* effects = &d.E0)
                do
                {
                    if (d.EffectCount >= 4) return TextError.TooMany;
                    Effect fx;
                    if ((e = ParseEffect(ref r, ref names, out fx)) != TextError.None) return e;
                    effects[d.EffectCount++] = fx;
                }
                while (r.Word(KwAnd));

            if (r.Word(KwOnce)) d.Flags |= ReactorFlags.Once;
            if (r.Word(KwHeld)) d.Flags |= ReactorFlags.Held;
            return r.AtEnd() ? TextError.None : TextError.Trailing;
        }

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
