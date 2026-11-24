using System;
using System.Collections.Generic;
using System.Text;
using Bond.Lego;

namespace Bond.Unity.SvLego
{
    public static unsafe class BondSvLegoSpeech
    {
        public static AdmitResult Speak(BondSvLegoSession session, string sentence, ReadOnlySpan<BondGeneratedCommand> calls, float confidence,
            ushort issuer, int targetUnit, int speakerUnit, List<string> readBack)
        {
            byte[] sentenceBytes = Encoding.UTF8.GetBytes(sentence ?? "");
            fixed (byte* sentencePointer = sentenceBytes)
                return Speak(session, sentencePointer, sentenceBytes.Length, calls, confidence, issuer, targetUnit, speakerUnit, readBack);
        }

        static AdmitResult Speak(BondSvLegoSession session, byte* sentence, int sentenceLength, ReadOnlySpan<BondGeneratedCommand> calls, float confidence,
            ushort issuer, int targetUnit, int speakerUnit, List<string> readBack)
        {
            int confidenceBp = Fixed.ConfidenceToBasisPoints(confidence);
            var context = BondContext.Empty(session.Frame);
            if (session.Units.Count > 0)
            {
                context.Speaker = (uint)session.Units[ClampUnit(session, speakerUnit)].Slot;
                context.Target = (uint)session.Units[ClampUnit(session, targetUnit)].Slot;
                context.Aimed = context.Target;
            }
            var sink = new BondSaySink
            {
                Bond = session.Bond,
                Context = context,
                Issuer = issuer,
                ConfidenceBp = (ushort)Math.Max(0, Math.Min(10000, confidenceBp)),
                Now = session.Frame,
                Sentence = sentence,
                SentenceLength = sentenceLength,
            };

            AdmitResult last = default;
            if (calls.Length == 0)
            {
                last.Verdict = Verdict.Rejected;
                last.Reason = Reason.UnknownVerb;
                Tell(session, readBack, "Needle heard no command it knows");
                return last;
            }
            for (int i = 0; i < calls.Length; i++)
            {
                sink.LastCommand = default;
                sink.LastResult = default;
                sink.LastFix = TargetFix.Kept;
                BondGeneratedCommands.Dispatch(ref sink, calls[i]);
                last = sink.LastResult;
                Tell(session, readBack, ReadBack(session, calls[i].Kind, sink.LastCommand, last, issuer, confidenceBp, sink.LastFix));
            }
            return last;
        }

        public static string ReadBack(BondSvLegoSession session, BondGeneratedCommandKind kind, BondCommand command, AdmitResult result, ushort issuer, int confidenceBp, TargetFix fix)
        {
            var line = new StringBuilder(128);
            line.Append(BondSvLegoSession.IssuerNames[Math.Min((int)issuer, BondSvLegoSession.IssuerNames.Length - 1)])
                .Append(" said (Needle: ").Append(kind).Append(", ").Append(confidenceBp).Append(" bp): ");
            line.Append(command.Verb < session.Verbs.Count ? session.Verbs[command.Verb] : kind.ToString());
            if ((command.Presence & Has.Amount) != 0) line.Append(' ').Append(command.Amount);
            if ((command.Presence & Has.Frames) != 0 && command.Frames != 0) line.Append(" for ").Append(command.Frames).Append(" frames");
            if (result.Targets > 0) line.Append(" on ").Append(session.UnitNameOfSlot(result.Target0));
            else if (command.Who == Who.Named) line.Append(" on a name no unit has");
            else if (command.Who != Who.None) line.Append(" on ").Append(command.Who);
            if (fix == TargetFix.NamedInSentence) line.Append(" (Needle said my_target; the sentence names the unit)");
            line.Append(" -> ").Append(result.Verdict);
            if (result.Verdict != Verdict.Accepted && result.Reason != Reason.None) line.Append(" (").Append(result.Reason).Append(')');
            return line.ToString();
        }

        static void Tell(BondSvLegoSession session, List<string> readBack, string line)
        {
            session.Driver.Note(line);
            readBack?.Add(line);
        }

        static int ClampUnit(BondSvLegoSession session, int unit) => unit < 0 ? 0 : unit >= session.Units.Count ? session.Units.Count - 1 : unit;
    }
}
