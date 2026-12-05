using System;

namespace Bond
{
    public enum TargetFix : byte
    {
        Kept = 0,
        NamedInSentence = 1,
    }

    public static class SpokenTargets
    {
        public const int MaxNameWords = 4;
        public const int MaxSentenceWords = 64;
        public const int MaxNameBytes = 128;
        const int MaxMatches = 8;

        public static TargetFix Fix(ReadOnlySpan<byte> sentence, ref BondCommand command, NameTable names, uint allowedWho)
        {
            if (command.Who != Who.MyTarget) return TargetFix.Kept;
            if ((allowedWho & (1u << (int)Who.Named)) == 0) return TargetFix.Kept;
            if (!names.IsCreated || names.Count == 0) return TargetFix.Kept;

            Span<int> wordStart = stackalloc int[MaxSentenceWords];
            Span<int> wordEnd = stackalloc int[MaxSentenceWords];
            int wordCount = SplitWords(sentence, wordStart, wordEnd);
            if (wordCount == MaxSentenceWords && MoreAfter(sentence, wordEnd[wordCount - 1])) return TargetFix.Kept;
            for (int w = 0; w < wordCount; w++)
                if (IsTargetWord(sentence.Slice(wordStart[w], wordEnd[w] - wordStart[w]))) return TargetFix.Kept;

            Span<int> matchFirst = stackalloc int[MaxMatches];
            Span<int> matchLast = stackalloc int[MaxMatches];
            Span<ulong> matchHash = stackalloc ulong[MaxMatches];
            Span<byte> joinedWords = stackalloc byte[MaxNameBytes];
            int matchCount = 0;
            for (int length = Math.Min(MaxNameWords, wordCount); length >= 1; length--)
            {
                for (int first = 0; first + length <= wordCount; first++)
                {
                    int last = first + length - 1;
                    if (InsideAnEarlierMatch(first, last, matchFirst, matchLast, matchCount)) continue;
                    int joinedLength = JoinWords(sentence, wordStart, wordEnd, first, last, joinedWords);
                    if (joinedLength <= 0) continue;
                    ulong nameHash = Hash64.Name(joinedWords.Slice(0, joinedLength));
                    if (names.Lookup(nameHash, out _) == NameHit.Missing) continue;
                    if (matchCount == MaxMatches) return TargetFix.Kept;
                    matchFirst[matchCount] = first;
                    matchLast[matchCount] = last;
                    matchHash[matchCount] = nameHash;
                    matchCount++;
                }
            }
            if (matchCount == 0) return TargetFix.Kept;
            for (int m = 1; m < matchCount; m++)
                if (matchHash[m] != matchHash[0]) return TargetFix.Kept;

            command.Who = Who.Named;
            command.NameHash = matchHash[0];
            return TargetFix.NamedInSentence;
        }

        static bool MoreAfter(ReadOnlySpan<byte> sentence, int from)
        {
            for (int i = from; i < sentence.Length; i++)
                if (sentence[i] > 0x20 && !IsEdgePunctuation(sentence[i])) return true;
            return false;
        }

        public static int SplitWords(ReadOnlySpan<byte> sentence, Span<int> wordStart, Span<int> wordEnd)
        {
            int count = 0, i = 0;
            while (i < sentence.Length && count < wordStart.Length)
            {
                while (i < sentence.Length && sentence[i] <= 0x20) i++;
                int start = i;
                while (i < sentence.Length && sentence[i] > 0x20) i++;
                int end = i;
                while (start < end && IsEdgePunctuation(sentence[start])) start++;
                while (end > start && IsEdgePunctuation(sentence[end - 1])) end--;
                if (end > start)
                {
                    wordStart[count] = start;
                    wordEnd[count] = end;
                    count++;
                }
            }
            return count;
        }

        public static bool IsEdgePunctuation(byte c) =>
            c < 0x80 && !(c >= (byte)'a' && c <= (byte)'z') && !(c >= (byte)'A' && c <= (byte)'Z') && !(c >= (byte)'0' && c <= (byte)'9') && c != (byte)'_' && c != (byte)'-';

        static bool IsTargetWord(ReadOnlySpan<byte> word) =>
            EqualsIgnoringAsciiCase(word, "target") || EqualsIgnoringAsciiCase(word, "targets") || EqualsIgnoringAsciiCase(word, "my_target");

        static bool EqualsIgnoringAsciiCase(ReadOnlySpan<byte> word, string lowerAscii)
        {
            if (word.Length != lowerAscii.Length) return false;
            for (int i = 0; i < word.Length; i++)
            {
                byte c = word[i];
                if (c >= (byte)'A' && c <= (byte)'Z') c = (byte)(c + 32);
                if (c != (byte)lowerAscii[i]) return false;
            }
            return true;
        }

        static bool InsideAnEarlierMatch(int first, int last, Span<int> matchFirst, Span<int> matchLast, int matchCount)
        {
            for (int m = 0; m < matchCount; m++)
                if (first >= matchFirst[m] && last <= matchLast[m]) return true;
            return false;
        }

        static int JoinWords(ReadOnlySpan<byte> sentence, Span<int> wordStart, Span<int> wordEnd, int first, int last, Span<byte> joined)
        {
            int length = 0;
            for (int w = first; w <= last; w++)
            {
                int wordLength = wordEnd[w] - wordStart[w];
                int needed = wordLength + (w > first ? 1 : 0);
                if (length + needed > joined.Length) return -1;
                if (w > first) joined[length++] = 0x20;
                sentence.Slice(wordStart[w], wordLength).CopyTo(joined.Slice(length));
                length += wordLength;
            }
            return length;
        }
    }
}
