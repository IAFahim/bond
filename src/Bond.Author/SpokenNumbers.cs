using System;
using System.Collections.Generic;
using System.Text;

namespace Bond.Author
{
    public static class SpokenNumbers
    {
        static readonly string[] Small =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
            "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
        };

        static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        readonly struct Token
        {
            public readonly int Start;
            public readonly int End;
            public readonly string Word;

            public Token(int start, int end, string word)
            {
                Start = start;
                End = end;
                Word = word;
            }
        }

        public static string Digits(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            var tokens = new List<Token>();
            for (int i = 0; i < text.Length;)
            {
                if (!char.IsLetter(text[i])) { i++; continue; }
                int start = i;
                while (i < text.Length && char.IsLetter(text[i])) i++;
                tokens.Add(new Token(start, i, text.Substring(start, i - start).ToLowerInvariant()));
            }
            var output = new StringBuilder(text.Length);
            int copied = 0;
            for (int t = 0; t < tokens.Count;)
            {
                int used = Parse(text, tokens, t, out int value);
                bool loneOne = used == 1 && tokens[t].Word == "one";
                if (used == 0 || loneOne) { t++; continue; }
                output.Append(text, copied, tokens[t].Start - copied).Append(value);
                copied = tokens[t + used - 1].End;
                t += used;
            }
            return copied == 0 ? text : output.Append(text, copied, text.Length - copied).ToString();
        }

        static int Parse(string text, List<Token> tokens, int first, out int value)
        {
            value = 0;
            int t = first;
            int hundreds = -1;
            if (Joined(text, tokens, first, t + 1) && tokens[t + 1].Word == "hundred")
            {
                int head = tokens[t].Word == "a" ? 1 : IndexOf(Small, tokens[t].Word);
                if (head >= 1 && head <= 9)
                {
                    hundreds = head * 100;
                    t += 2;
                    if (Joined(text, tokens, first, t) && tokens[t].Word == "and" && Joined(text, tokens, first, t + 1) && Below100(tokens[t + 1].Word)) t++;
                }
            }
            int rest = 0, restUsed = 0;
            if (Joined(text, tokens, first, t))
            {
                int ten = IndexOf(Tens, tokens[t].Word);
                int small = IndexOf(Small, tokens[t].Word);
                if (ten >= 2)
                {
                    rest = ten * 10;
                    restUsed = 1;
                    if (Joined(text, tokens, first, t + 1))
                    {
                        int unit = IndexOf(Small, tokens[t + 1].Word);
                        if (unit >= 1 && unit <= 9) { rest += unit; restUsed = 2; }
                    }
                }
                else if (small >= 0 && !(hundreds >= 0 && small == 0))
                {
                    rest = small;
                    restUsed = 1;
                }
            }
            if (hundreds < 0 && restUsed == 0) return 0;
            value = Math.Max(hundreds, 0) + rest;
            return t + restUsed - first;
        }

        static bool Below100(string word) => IndexOf(Tens, word) >= 2 || IndexOf(Small, word) >= 1;

        static bool Joined(string text, List<Token> tokens, int first, int t)
        {
            if (t >= tokens.Count) return false;
            if (t == first) return true;
            int gap = tokens[t].Start - tokens[t - 1].End;
            if (gap < 1) return false;
            for (int i = tokens[t - 1].End; i < tokens[t].Start; i++)
                if (text[i] != ' ' && !(text[i] == '-' && gap == 1)) return false;
            return true;
        }

        static int IndexOf(string[] words, string word)
        {
            for (int i = 0; i < words.Length; i++)
                if (words[i].Length > 0 && words[i] == word) return i;
            return -1;
        }
    }
}
