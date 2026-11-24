using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Bond;
using Bond.Gen;
using Bond.Integration.Tests.Generated;
using Needle;
using Xunit;
using Xunit.Abstractions;

namespace Bond.Integration.Tests
{
    public unsafe class SpokenTargetsWithNeedleTests
    {
        readonly ITestOutputHelper output;
        public SpokenTargetsWithNeedleTests(ITestOutputHelper output) { this.output = output; }

        static readonly (string Say, string Verb, string Target)[] DesignSet =
        {
            ("hit my target for 35 damage", "hit", "my_target"), ("hit the orc boss for 35 damage", "hit", "orc boss"),
            ("attack the goblin for 10", "hit", "goblin"), ("hit me for 5", "hit", "me"), ("heal me for 40", "heal", "me"),
            ("heal my target", "heal", "my_target"), ("heal the orc boss for 30", "heal", "orc boss"),
            ("hit the selected units for 25", "hit", "set"), ("attack my target for 15", "hit", "my_target"),
            ("hit whoever I'm aiming at for 20", "hit", "aimed"), ("hit the last one who attacked me for 30", "hit", null),
            ("strike the goblin for 50", "hit", "goblin"), ("boost my power by 15 for 200 frames", "boost_power", "me"),
            ("stun the goblin for 90 frames", "stun", "goblin"), ("stun my target", "stun", "my_target"),
            ("burn the orc boss with fire for 40", "fire_hit", "orc boss"), ("set my target on fire", "fire_hit", "my_target"),
            ("undo that", "undo", null),
        };

        static readonly (string Say, string Verb, string Target)[] HeldOutSet =
        {
            ("hit the beast for 30", "hit", "beast"), ("attack the tank", "hit", "tank"), ("heal the vampire for 20", "heal", "vampire"),
            ("stun the phoenix for 60 frames", "stun", "phoenix"), ("burn the rifleman", "fire_hit", "rifleman"),
            ("strike the dummy for 5", "hit", "dummy"), ("attack the thorny one", "hit", "thorny"), ("heal the shielded unit", "heal", "shielded"),
            ("heal me, the beast hit me", "heal", "me"), ("hit my target and the tank", "hit", "my_target"),
            ("hit the beast and the tank", "hit", null), ("hit the beastly one", "hit", "my_target"),
            ("heal my target for 15", "heal", "my_target"), ("stun my target", "stun", "my_target"), ("hit me for 3", "hit", "me"),
            ("set the vampire on fire", "fire_hit", "vampire"), ("give the tank a heal", "heal", "tank"),
        };

        static readonly string[] DesignCast = { "orc boss", "goblin" };
        static readonly string[] UnityCast = { "dummy", "rifleman", "beast", "shielded", "vampire", "thorny", "phoenix", "tank" };

        [Fact]
        public void NamesTheSentenceSaysCorrectMyTargetAndNeverFlipARightCall()
        {
            string model = Path.GetFullPath(Path.Combine(TestArenaHelper.BondRoot(), "..", "needle-cs", "ref", "hf", "needle3.cact"));
            if (!File.Exists(model)) { output.WriteLine("needle3.cact not found at " + model + "; not run"); return; }

            using var m = Model.Open(model);
            var design = Measure(m, "design set (the sentences #11 and #12 were found with)", DesignSet, DesignCast);
            var heldOut = Measure(m, "held-out set (the Unity cast, with traps)", HeldOutSet, UnityCast);

            Assert.Equal(0, design.RightToWrong);
            Assert.Equal(0, heldOut.RightToWrong);
            Assert.Equal((7, 12), (design.Before, design.After));
            Assert.Equal((6, 11), (heldOut.Before, heldOut.After));
        }

        (int Before, int After, int RightToWrong) Measure(Model model, string title, (string Say, string Verb, string Target)[] set, string[] cast)
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            using var live = LiveTables.Build(plan, cfg);
            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                var slotNames = new Dictionary<ulong, string>();
                for (int i = 0; i < cast.Length; i++)
                {
                    ulong hash = Hash64.Name(Encoding.UTF8.GetBytes(cast[i]));
                    bond.Names.Add(hash, (uint)(10 + i));
                    slotNames[hash] = cast[i];
                }

                using var session = new NeedleSession(model, Encoding.UTF8.GetString(BondGeneratedCommands.Schema), new NeedleOptions { RetrievalTopK = BondGeneratedCommands.ToolCount });
                int before = 0, after = 0, rightToWrong = 0, cases = 0;
                output.WriteLine("== " + title);
                foreach (var (say, verb, target) in set)
                {
                    session.Reset();
                    var result = session.Complete(say);
                    var call = result.FunctionCalls.Concat(result.SuppressedCalls).FirstOrDefault();
                    int bp = Fixed.ConfidenceToBasisPoints(result.Confidence ?? 0f);
                    string said = call == null ? null : TargetIn(call.ArgumentsJson);
                    string corrected = said;
                    TargetFix fix = TargetFix.Kept;
                    if (call != null && BondGeneratedCommands.TryBind(call, out var command))
                    {
                        byte[] sentence = Encoding.UTF8.GetBytes(say);
                        fixed (byte* sentenceBytes = sentence)
                        {
                            var sink = new BondSaySink
                            {
                                Bond = bond,
                                Context = new BondContext { SubmitFrame = 0, Speaker = 1, Target = 2, Aimed = 2, SetMask = BondIds.NoMask },
                                Issuer = 0,
                                ConfidenceBp = 10000,
                                Sentence = sentenceBytes,
                                SentenceLength = sentence.Length,
                            };
                            BondGeneratedCommands.Dispatch(ref sink, command);
                            fix = sink.LastFix;
                            if (fix == TargetFix.NamedInSentence) corrected = slotNames[sink.LastCommand.NameHash];
                        }
                    }
                    bool verbRight = call != null && call.Name == verb;
                    bool rightBefore = target == null || Same(said, target);
                    bool rightAfter = target == null || Same(corrected, target);
                    if (target != null)
                    {
                        cases++;
                        if (verbRight && rightBefore) before++;
                        if (verbRight && rightAfter) after++;
                        if (rightBefore && !rightAfter) rightToWrong++;
                    }
                    output.WriteLine($"{bp,5} bp {(verbRight ? "V" : "-")} {(rightBefore ? "T" : "-")}{(rightAfter ? "T" : "-")} | {say} => {call?.Name} {said}{(fix == TargetFix.NamedInSentence ? " -> " + corrected : "")}");
                }
                output.WriteLine($"{title}: verb and target right {before}/{cases} before, {after}/{cases} after the correction; right to wrong {rightToWrong}");
                return (before, after, rightToWrong);
            }
            finally { bond.Dispose(); }
        }

        static string TargetIn(string argumentsJson)
        {
            using var args = JsonDocument.Parse(argumentsJson);
            if (args.RootElement.TryGetProperty("target", out var target)) return target.GetString();
            if (args.RootElement.TryGetProperty("who", out var who)) return who.GetString();
            return null;
        }

        static bool Same(string said, string expected) =>
            said != null && said.Trim().ToLowerInvariant().Replace(' ', '_') == expected.Replace(' ', '_');
    }
}
