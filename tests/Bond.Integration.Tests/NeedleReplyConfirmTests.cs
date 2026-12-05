using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Text.Json;
using Bond;
using Needle;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using Xunit.Abstractions;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    /// <summary>
    /// A Needle reply, as the host publishes it on a NeedleChannel, carried through Bond:
    /// confidence -> admit (accept / ask / refuse) -> Confirm -> journal -> sv frame.
    /// </summary>
    public unsafe class NeedleReplyConfirmTests
    {
        readonly ITestOutputHelper output;
        public NeedleReplyConfirmTests(ITestOutputHelper output) { this.output = output; }

        /// <summary>A ChannelReply filled exactly the way NeedleHost.PublishDrain fills it (calls as the RenderCalls JSON array).</summary>
        static ChannelReply Recorded(float confidence, string callsJson)
        {
            var bytes = Encoding.UTF8.GetBytes(callsJson);
            ChannelReply reply = default;
            reply.Ticket = 1;
            reply.Reply = new Reply(ReplyStatus.Called, FailureReason.None, ReplyFlags.None,
                confidence, confidence, confidence, 1, bytes.Length, 0, 0, 0, 0, 0, 0, 0);
            bytes.CopyTo(Utf8.AsSpan(ref reply.Calls, bytes.Length));
            return reply;
        }

        /// <summary>The calls in a ChannelReply, decoded from the wire bytes: [{"name":..,"arguments":{..}}, ...].</summary>
        static List<FunctionCall> CallsOf(ref ChannelReply reply)
        {
            var calls = new List<FunctionCall>();
            using var doc = JsonDocument.Parse(Utf8.AsSpan(ref reply.Calls, reply.Reply.Utf8Length).ToArray());
            foreach (var c in doc.RootElement.EnumerateArray())
                calls.Add(new FunctionCall(c.GetProperty("name").GetString()!, c.GetProperty("arguments").GetRawText()));
            return calls;
        }

        sealed class Arena : IDisposable
        {
            public readonly global::Bond.Gen.LiveBondTables Live;
            public readonly FrameLoop<HostKernels> Loop;
            public BondLoop Bond;
            public ArenaCommandHandler Handler;
            public readonly int Hero, Boss;
            /// <summary>Thresholds (basis points) for "hit", a Low-risk verb, as the pack config sets them.</summary>
            public readonly int AskAtLow, AcceptAtLow;
            /// <summary>The model speaks for the player: issuer 2, class Player, not trusted, so the confidence gate applies.</summary>
            public const ushort Player = 2;

            public Arena()
            {
                var (plan, pack) = TestArenaHelper.LoadLegoPack();
                var cfg = global::Bond.Gen.BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
                Live = global::Bond.Gen.LiveTables.Build(plan, cfg);
                AskAtLow = cfg.AskAt[(int)RiskClass.Low];
                AcceptAtLow = cfg.AcceptAt[(int)RiskClass.Low];
                BondConfig bondCfg = BondConfig.Default;
                bondCfg.Window = 256;
                bondCfg.KeepBack = 64;
                bondCfg.InputDelay = 0;
                Bond = BondLoop.Create(bondCfg, Live.Tables);
                Loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                Hero = Loop.Spawn(0);
                Boss = Loop.Spawn(0);
                Bond.Names.Add(Hash64.Name("Orc Boss"u8), (uint)Boss);
                Handler = new ArenaCommandHandler
                {
                    Bond = Bond,
                    Context = new BondContext { SubmitFrame = 0, Speaker = (uint)Hero, Target = (uint)Boss, SetMask = BondIds.NoMask },
                    Issuer = Player,
                    Now = 0,
                    HitVerb = (ushort)Live.VerbIndex("hit"),
                    HealVerb = (ushort)Live.VerbIndex("heal"),
                    BoostVerb = (ushort)Live.VerbIndex("boost_power"),
                };
            }

            /// <summary>Dispatch every call of a reply at the reply's confidence; returns the last admit result.</summary>
            public AdmitResult Speak(ref ChannelReply reply)
            {
                Handler.ConfidenceBp = (ushort)Fixed.ConfidenceToBasisPoints(reply.Reply.Confidence);
                foreach (var call in CallsOf(ref reply))
                {
                    Assert.True(BondArenaCommands.TryBind(call, out var cmd), "bind " + call.Name);
                    BondArenaCommands.Dispatch(ref Handler, cmd);
                }
                return Handler.LastResult;
            }

            public FrameResult ApplyAndStep(uint frame)
            {
                var sink = new Sv.Bond.SvBondSink<HostKernels, NoHostOpHandler>(Loop, default);
                var r = Bond.Apply(frame, ref sink);
                Loop.Step();
                return r;
            }

            public void Dispose() { Bond.Dispose(); Loop.Dispose(); Live.Dispose(); }
        }

        [Fact]
        public void RecordedNeedleReplyGoesThroughConfidenceAndConfirmIntoTheJournal()
        {
            using var a = new Arena();
            int start = a.Loop.Read(a.Boss, (int)Intrinsic.Health);

            // 1. Low confidence (0.005, under AskAt 100 for the Low-risk "hit"): refused, nothing journaled.
            var low = Recorded(0.005f, "[{\"name\":\"hit\",\"arguments\":{\"target\":\"my_target\",\"damage\":35}}]");
            var r = a.Speak(ref low);
            Assert.Equal(Verdict.Rejected, r.Verdict);
            Assert.Equal(Reason.LowConfidence, r.Reason);
            Assert.Equal(0, a.Bond.Input.CountAt(0));

            // 2. Medium confidence (0.62, between AskAt 100 and AcceptAt 7500): read back, waits for Confirm.
            var mid = Recorded(0.62f, "[{\"name\":\"hit\",\"arguments\":{\"target\":\"my_target\",\"damage\":35}}]");
            r = a.Speak(ref mid);
            Assert.Equal(Verdict.NeedsConfirm, r.Verdict);
            Assert.True(a.Bond.HasPending(Arena.Player, 0));
            Assert.Equal(0, a.Bond.Input.CountAt(0));

            // The person says yes: exactly the read-back ops are journaled and land on the boss.
            r = a.Bond.Confirm(Arena.Player, 0);
            Assert.Equal(Verdict.Accepted, r.Verdict);
            Assert.Equal((uint)a.Boss, r.Target0);
            Assert.False(a.Bond.HasPending(Arena.Player, 0));
            Assert.True(a.Bond.Input.CountAt(0) > 0, "confirmed ops are in the input journal");
            Assert.Equal(FrameResult.Ok, a.ApplyAndStep(0));
            int afterConfirm = a.Loop.Read(a.Boss, (int)Intrinsic.Health);
            Assert.Equal(start - 35, afterConfirm);

            // 3. A second ask that the person declines: cancelled, nothing applied.
            a.Handler.Now = 1; a.Handler.Context.SubmitFrame = 1;
            var declined = Recorded(0.62f, "[{\"name\":\"hit\",\"arguments\":{\"target\":\"orc boss\",\"damage\":15}}]");
            Assert.Equal(Verdict.NeedsConfirm, a.Speak(ref declined).Verdict);
            a.Bond.CancelPending(Arena.Player);
            Assert.Equal(Reason.NothingToConfirm, a.Bond.Confirm(Arena.Player, 1).Reason);
            Assert.Equal(0, a.Bond.Input.CountAt(1));
            Assert.Equal(FrameResult.Ok, a.ApplyAndStep(1));
            Assert.Equal(afterConfirm, a.Loop.Read(a.Boss, (int)Intrinsic.Health));

            // 4. High confidence (0.93 >= AcceptAt 7500): accepted without asking.
            a.Handler.Now = 2; a.Handler.Context.SubmitFrame = 2;
            var high = Recorded(0.93f, "[{\"name\":\"hit\",\"arguments\":{\"target\":\"orc   boss\",\"damage\":15}}]");
            r = a.Speak(ref high);
            Assert.Equal(Verdict.Accepted, r.Verdict);
            Assert.Equal((uint)a.Boss, r.Target0);
            Assert.True(a.Bond.Input.CountAt(2) > 0);
            Assert.Equal(FrameResult.Ok, a.ApplyAndStep(2));
            Assert.Equal(afterConfirm - 15, a.Loop.Read(a.Boss, (int)Intrinsic.Health));
        }

        /// <summary>
        /// The real model in the loop when the needle-cs checkout has it (ref/hf/needle3.cact, not in git).
        /// Without the file this prints why and passes: the recorded-reply test above is the gate.
        /// </summary>
        [Fact]
        public void RealNeedleModelReplyFlowsThroughBondWhenTheModelIsPresent()
        {
            string model = Path.GetFullPath(Path.Combine(TestArenaHelper.BondRoot(), "..", "needle-cs", "ref", "hf", "needle3.cact"));
            if (!File.Exists(model)) { output.WriteLine("needle3.cact not found at " + model + "; real-model check not run"); return; }

            using var m = Model.Open(model);
            using var session = new NeedleSession(m, Encoding.UTF8.GetString(BondArenaCommands.Schema));
            // "my target" is a keyword, not a unit name (issue #7): one hit call whose target maps to MyTarget.
            var mine = session.Complete("hit my target for 35 damage");
            output.WriteLine("needle3 (my target): " + string.Join("; ", mine.FunctionCalls.Select(c => c.Name + " " + c.ArgumentsJson)));
            var mineCall = Assert.Single(mine.FunctionCalls);
            Assert.Equal("hit", mineCall.Name);
            using (var args = JsonDocument.Parse(mineCall.ArgumentsJson))
                Assert.Equal(Who.MyTarget, ArenaCommandHandler.WhoOf(Encoding.UTF8.GetBytes(args.RootElement.GetProperty("target").GetString() ?? "")));
            session.Reset(); // each sentence on its own: a kept "my target" turn pulled the next answer to my_target
            var result = session.Complete("hit the orc boss for 35 damage");
            float conf = result.Confidence ?? 0f;
            output.WriteLine($"needle3: confidence {conf:0.000}, calls {result.FunctionCalls.Count}: " +
                string.Join("; ", result.FunctionCalls.Select(c => c.Name + " " + c.ArgumentsJson)));
            Assert.NotEmpty(result.FunctionCalls);

            var hit = result.FunctionCalls.First(c => c.Name == "hit");
            int damage;
            using (var args = JsonDocument.Parse(hit.ArgumentsJson)) damage = args.RootElement.GetProperty("damage").GetInt32();

            using var a = new Arena();
            int start = a.Loop.Read(a.Boss, (int)Intrinsic.Health);
            int bp = Fixed.ConfidenceToBasisPoints(conf);
            a.Handler.ConfidenceBp = (ushort)bp;
            foreach (var call in result.FunctionCalls)
            {
                Assert.True(BondArenaCommands.TryBind(call, out var cmd), "bind " + call.Name);
                BondArenaCommands.Dispatch(ref a.Handler, cmd);
            }
            var r = a.Handler.LastResult;
            output.WriteLine($"bond: {bp} bp (ask at {a.AskAtLow}, accept at {a.AcceptAtLow}) -> verdict {r.Verdict}, reason {r.Reason}");

            // Whatever the model's confidence, Bond must give the verdict its thresholds say, and the arena must match it.
            if (bp < a.AskAtLow)
            {
                Assert.Equal(Verdict.Rejected, r.Verdict);
                Assert.Equal(Reason.LowConfidence, r.Reason);
                Assert.Equal(0, a.Bond.Input.CountAt(0));
                Assert.Equal(FrameResult.Ok, a.ApplyAndStep(0));
                Assert.Equal(start, a.Loop.Read(a.Boss, (int)Intrinsic.Health));
                return;
            }
            if (bp < a.AcceptAtLow)
            {
                Assert.Equal(Verdict.NeedsConfirm, r.Verdict);
                r = a.Bond.Confirm(Arena.Player, 0);
            }
            Assert.Equal(Verdict.Accepted, r.Verdict);
            Assert.Equal(FrameResult.Ok, a.ApplyAndStep(0));
            Assert.Equal(start - damage, a.Loop.Read(a.Boss, (int)Intrinsic.Health));
        }

        /// <summary>
        /// <summary>
        /// Needle 3 calibration set for the Low-risk ask threshold (issues #8, #12), each sentence in a fresh session.
        /// Asked = confidence at or over AskAt[Low] (read back to the player), else refused. #12 measured right and wrong
        /// calls overlapping from under 100 to over 5000 bp on two sentence sets, so no threshold separates them: the
        /// pack asks for everything from 100 bp up and lets the read-back and Confirm catch a wrong verb or target. Every
        /// call of this set is therefore asked, the three wrong ones included; neither out-of-domain sentence of this set
        /// makes a call (others can: #19's "speed of sound" clip made one at 188 bp, so it is read back too), and no
        /// Needle 3 call reaches AcceptAt 7500. If the model, the schema or the thresholds change, this fails and the set
        /// is measured again.
        /// </summary>
        [Fact]
        public void Needle3CalibrationSetLandsOnTheMeasuredSideOfTheAskThreshold()
        {
            string model = Path.GetFullPath(Path.Combine(TestArenaHelper.BondRoot(), "..", "needle-cs", "ref", "hf", "needle3.cact"));
            if (!File.Exists(model)) { output.WriteLine("needle3.cact not found at " + model + "; calibration not run"); return; }

            (string Say, string Call, bool Asked)[] set =
            {
                ("hit my target for 35 damage", "hit {\"target\":\"my_target\",\"damage\":35}", true),
                ("hit the orc boss for 35 damage", "hit {\"target\":\"orc boss\",\"damage\":35}", true),
                ("attack the goblin for 10", "hit {\"target\":\"goblin\",\"damage\":10}", true),
                ("hit me for 5", "hit {\"target\":\"me\",\"damage\":5}", true),
                ("heal me for 40", "heal {\"who\":\"me\",\"amount\":40}", true),
                ("hit the selected units for 25", "hit {\"target\":\"selection\",\"damage\":25}", true),
                ("attack my target for 15", "hit {\"target\":\"my_target\",\"damage\":15}", true),                // right
                ("hit whoever I'm aiming at for 20", "hit {\"target\":\"20\"}", true),                                // wrong, read back
                ("hit the last one who attacked me for 30", "hit {\"target\":\"my_target\",\"damage\":30}", true),  // wrong, read back
                ("strike the goblin for 50", "hit {\"target\":\"my_target\",\"damage\":50}", true),                 // wrong, read back
                ("boost my power by 15 for 200 frames", "boost_power {\"who\":\"my_target\",\"amount\":15,\"frames\":200}", true), // wrong, read back
                ("what time is it", "", false),
                ("tell me a joke", "", false),
            };

            using var a = new Arena();
            using var m = Model.Open(model);
            using var session = new NeedleSession(m, Encoding.UTF8.GetString(BondArenaCommands.Schema));
            foreach (var (say, expected, asked) in set)
            {
                session.Reset();
                var result = session.Complete(say);
                int bp = Fixed.ConfidenceToBasisPoints(result.Confidence ?? 0f);
                string call = string.Join("; ", result.FunctionCalls.Select(c => c.Name + " " + c.ArgumentsJson));
                output.WriteLine($"{bp,5} bp | {say} => {call}");
                Assert.Equal(expected, call);
                if (call.Length == 0) continue;
                Assert.Equal(asked, bp >= a.AskAtLow);
                Assert.True(bp < a.AcceptAtLow, say + ": no Needle 3 call is accepted without the read-back");
            }
        }

        /// <summary>
        /// The Lego pack's generated player schema (issue #11): 11 tools, and no rule_* tools, which live on their own
        /// schema. A host opens the player session with RetrievalTopK = BondGeneratedCommands.ToolCount: with Needle's
        /// default of 5 the shortlist dropped the right verb on 10 of these 18 sentences. At the tool count Needle 3 picks
        /// the right verb on 14 of 18 with needle-cs 7fb1928 ("hit the orc boss" and "hit me" become heal, "attack the goblin"
        /// place_aura, "attack my target" play_tl). needle-cs 8e3f83c picked 17: since fba36ad its attention sums a long row
        /// in one fixed order at every thread count, which moved three picks (needle-cs#88). Targets are weaker: a named unit
        /// ("the orc boss", "the goblin") usually becomes my_target, and head confidence does not tell those calls from
        /// the right ones (#11 has the numbers), so the pack keeps askAt[Low] at 3000 and the read-back catches them.
        /// Nothing out of domain reaches askAt. If the model or the schema changes, this fails and the set is measured again.
        /// </summary>
        [Fact]
        public void LegoPlayerSchemaAtFullRetrievalPicksTheRightVerb()
        {
            string model = Path.GetFullPath(Path.Combine(TestArenaHelper.BondRoot(), "..", "needle-cs", "ref", "hf", "needle3.cact"));
            if (!File.Exists(model)) { output.WriteLine("needle3.cact not found at " + model + "; not run"); return; }

            (string Say, string Verb)[] set =
            {
                ("hit my target for 35 damage", "hit"), ("hit the orc boss for 35 damage", "hit"), ("attack the goblin for 10", "hit"),
                ("hit me for 5", "hit"), ("heal me for 40", "heal"), ("heal my target", "heal"), ("heal the orc boss for 30", "heal"),
                ("hit the selected units for 25", "hit"), ("attack my target for 15", "hit"), ("hit whoever I'm aiming at for 20", "hit"),
                ("hit the last one who attacked me for 30", "hit"), ("strike the goblin for 50", "hit"),
                ("boost my power by 15 for 200 frames", "boost_power"), ("stun the goblin for 90 frames", "stun"), ("stun my target", "stun"),
                ("burn the orc boss with fire for 40", "fire_hit"), ("set my target on fire", "fire_hit"), ("undo that", "undo"),
            };
            string[] outOfDomain = { "what time is it", "tell me a joke", "open the inventory" };

            string schema = Encoding.UTF8.GetString(Generated.BondGeneratedCommands.Schema);
            Assert.DoesNotContain("rule_", schema);
            using var a = new Arena();
            using var m = Model.Open(model);
            using var session = new NeedleSession(m, schema, new NeedleOptions { RetrievalTopK = Generated.BondGeneratedCommands.ToolCount });
            int right = 0;
            foreach (var (say, verb) in set)
            {
                session.Reset();
                var result = session.Complete(say);
                var call = result.FunctionCalls.Concat(result.SuppressedCalls).FirstOrDefault();
                int bp = Fixed.ConfidenceToBasisPoints(result.Confidence ?? 0f);
                output.WriteLine($"{bp,5} bp | {say} => {call?.Name} {call?.ArgumentsJson}");
                if (call != null && call.Name == verb) right++;
            }
            Assert.True(right >= 14, right + " of 18 right verbs");
            foreach (string say in outOfDomain)
            {
                session.Reset();
                var result = session.Complete(say);
                int bp = Fixed.ConfidenceToBasisPoints(result.Confidence ?? 0f);
                output.WriteLine($"{bp,5} bp | {say} => {string.Join("; ", result.FunctionCalls.Select(c => c.Name))}");
                Assert.True(result.FunctionCalls.Count == 0 || bp < a.AskAtLow, say + ": an out-of-domain call reached askAt");
            }
        }
    }
}
