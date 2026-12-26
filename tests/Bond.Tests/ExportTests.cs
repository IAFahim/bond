using System.Text;
using System.Text.Json;
using Bond.Author;
using Bond.Gen;
using Bond.Lego;
using Bond.Unity.SvLego;

namespace Bond.Tests
{
    static class ExportTests
    {
        public static void ScenePhysicsRules()
        {
            T.Begin(nameof(ScenePhysicsRules));
            var names = new GeneratedRuleNames();
            using var pack = new BondGeneratedTables();
            var listeners = Reactors.Create(8, 8);
            try
            {
                foreach (var (phrase, kind) in new[]
                {
                    ("trigger Pad entered", EdgeKind.TriggerEnter),
                    ("touch Ground starts", EdgeKind.ContactEnter),
                    ("trigger Pad left", EdgeKind.TriggerLeave),
                    ("touch Ground ends", EdgeKind.ContactLeave)
                })
                {
                    string sentence = "WHEN " + phrase + " THEN boost_power 30 for 120 frames";
                    T.Check(RuleText.Parse(Encoding.UTF8.GetBytes(sentence), ref names, out ReactorDef rule).Ok, sentence);
                    T.Equal(kind, rule.Edge, phrase);
                    T.Equal(0u, rule.EdgeId, phrase);
                    T.Equal(Reason.None, BondLoop.CheckEffect(ref pack.Tables, ref rule.E0), phrase);
                    T.Check(!listeners.Listens(kind, 0), "the other transition with the same id cannot arm this one");
                    int index = listeners.Define(ref rule);
                    T.Check(index >= 0 && listeners.Arm(index, (uint)(index + 1)), "arm " + phrase);
                    T.Check(listeners.Listens(kind, 0) && !listeners.Listens(kind, 1), "only the named surface");
                }
            }
            finally
            {
                listeners.Dispose();
            }
        }

        public static void PlaygroundRule()
        {
            T.Begin(nameof(PlaygroundRule));
            using var input = typeof(ExportTests).Assembly.GetManifestResourceStream("lego-world.json");
            using var json = JsonDocument.Parse(input);
            var world = json.RootElement;
            T.Check(world.GetProperty("version").GetInt32() == 1 && world.GetProperty("pack").GetString() == "lego", "binding");
            var cast = world.GetProperty("cast");
            var names = new GeneratedRuleNames();
            T.Check(names.Find(NameKind.Template, Encoding.UTF8.GetBytes(cast[0].GetProperty("template").GetString()), out uint template) &&
                template == 3 && cast[0].GetProperty("name").GetString() == "Scout", "ordered cast resolves against Lego");
            T.Check(cast[1].GetProperty("template").GetString() == "dummy", "second unit");
            string text = world.GetProperty("starterRule").GetString();
            var parsed = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out ReactorDef def);
            T.Check(parsed.Ok, "starter rule parses");
            using var pack = new BondGeneratedTables();
            var effect = def.E0;
            T.Check(BondLoop.CheckEffect(ref pack.Tables, ref effect) == Reason.None, "legal effect");
            T.Check(effect.Amount == 35 && effect.Frames == 180, "amount and duration");
            var hash = RuleForm.Hash(ref def);
            T.Check(hash == BondGeneratedRules.Hashes[0], "same rule as the pack");
            T.Check(BondRuleExport.TryWriteRow(BondRuleExport.NameFor(hash), ref def, ref names, out string row, out string error), error);
            string file = BondRuleExport.AppendRows("{\"rules\":[]}", new[] { row }, out int added);
            var read = BondRuleRows.Load(file, ref names, ref pack.Tables);
            T.Check(added == 1 && read.Count == 1 && read[0].Ok && read[0].Rule.Hash == hash, "production row round trip");
            var unknown = BondRuleRows.Load(file.Replace("boost_power", "missing_action"), ref names, ref pack.Tables);
            T.Check(!unknown[0].Ok, "unknown action refused");
            effect.Amount = int.MaxValue;
            T.Check(BondLoop.CheckEffect(ref pack.Tables, ref effect) != Reason.None, "invalid effect refused");

            var bond = BondLoop.Create(BondConfig.Default, pack.Tables);
            try
            {
                foreach (string action in new[] { "heal 20", "boost_power 20 for 30 frames", "boost_power 20" })
                {
                    string held = "WHEN event LowHealth starts THEN " + action + " HELD";
                    T.Check(RuleText.Parse(Encoding.UTF8.GetBytes(held), ref names, out def).Ok, held);
                    T.Equal(Reason.None, BondLoop.CheckEffect(ref pack.Tables, ref def.E0), action);
                    bool grant = action == "boost_power 20";
                    T.Equal(grant ? RuleReason.None : RuleReason.HoldNeedsAGrant, RuleForm.CheckRule(ref def, ref pack.Tables, out _, out _), held);
                    T.Equal(grant, bond.DefineReactor(ref def) >= 0, held);
                }
                foreach (int frame in new[] { 65535, 65536, 70000 })
                {
                    string seek = "WHEN value Health drops THEN seek_tl IntroClip with " + frame;
                    T.Check(RuleText.Parse(Encoding.UTF8.GetBytes(seek), ref names, out def).Ok, seek);
                    bool valid = frame <= ushort.MaxValue;
                    T.Equal(valid ? Reason.None : Reason.BadArgument, BondLoop.CheckEffect(ref pack.Tables, ref def.E0), seek);
                    T.Equal(valid, bond.DefineReactor(ref def) >= 0, seek);
                    T.Equal(valid, bond.DefineReactorAt(7 + frame - 65535, ref def), seek);
                }
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
