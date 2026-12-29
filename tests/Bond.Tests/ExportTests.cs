using System;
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

        static void AppendUsesActualRuleArrayAndNames(string row, string name, ulong hash,
            ref GeneratedRuleNames names, ref BondTables tables)
        {
            string previous = "{\"name\":\"already_here\",\"when\":{\"input\":\"HitButton\"},\"then\":[{\"verb\":\"heal\",\"amount\":5}]}";
            foreach (var (label, original, expectedAdded, expectedRows, rows) in new[]
            {
                ("trailing comma", "{\"rules\":[" + previous + ",]}", 1, 2, new[] { row }),
                ("line comment", "{\"rules\":[" + previous + " // existing final row ]\n]}", 1, 2, new[] { row }),
                ("outer suffix", "{\"rules\":[" + previous + "],\"metadata\":[\"metadata ]\"]}", 1, 2, new[] { row }),
                ("unrelated name", "{\"metadata\":[\"" + name + "\"],\"rules\":[" + previous + "]}", 1, 2, new[] { row }),
                ("escaped existing name", "{\"rules\":[" + row.Replace("\"" + name + "\"", "\"\\u0061" + name.Substring(1) + "\"") + "]}", 0, 1, new[] { row }),
                ("same existing name", "{\"rules\":[" + row + "]}", 0, 1, new[] { row }),
                ("same batch name", "{\"rules\":[]}", 1, 1, new[] { row, row }),
                ("trailing root comment", "{\"rules\":[" + previous + "]} // ignored ]", 1, 2, new[] { row }),
                ("empty with comments", "{\"rules\":[ /* empty */ ]}", 1, 1, new[] { row }),
                ("rule key after nested metadata", "{\"metadata\":{\"rules\":[0]},\"rules\":[]}", 1, 1, new[] { row }),
                ("last root rules property", "{\"rules\":[0],\"rules\":[]}", 1, 1, new[] { row }),
                ("last direct name property", "{\"rules\":[" + previous.Replace("{\"name\":\"already_here\"", "{\"name\":\"" + name + "\",\"name\":\"already_here\"") + "]}", 1, 2, new[] { row }),
                ("incoming line comment", "{\"rules\":[]}", 2, 2, new[] { row.Replace("\"" + name + "\"", "\"commented_" + name + "\"") + " // incoming final comment", row }),
                ("escaped last rules property", "{\"rules\":[" + row + "],\"r\\u0075les\":[]}", 1, 1, new[] { row }),
                ("last duplicate generated name", "{\"rules\":[" + row.Replace("{\"name\":\"" + name + "\"", "{\"name\":\"old\",\"name\":\"" + name + "\"") + "]}", 0, 1, new[] { row }),
                ("last duplicate null name", "{\"rules\":[" + previous.Replace("{\"name\":\"already_here\"", "{\"name\":\"" + name + "\",\"name\":null") + "]}", 1, 2, new[] { row }),
                ("duplicate metadata", "{\"metadata\":[1],\"rules\":[],\"metadata\":[2]}", 1, 1, new[] { row }),
                ("closing CRLF and comment", "{\r\n\t\"rules\":[\r\n\t\t" + previous + " // preserve the comment\r\n\t]\r\n}\r\n", 1, 2, new[] { row }),
            })
            {
                T.Begin("armed export " + label);
                var before = BondRuleRows.Load(original, ref names, ref tables);
                bool accepted = before.Count == expectedRows - expectedAdded;
                foreach (var loaded in before) accepted &= loaded.Ok;
                T.Check(accepted, label + " accepted stock JSON");
                try
                {
                    string grown = BondRuleExport.AppendRows(original, rows, out int added);
                    T.Check(added == expectedAdded, label + " actual added count");
                    var after = BondRuleRows.Load(grown, ref names, ref tables);
                    T.Check(after.Count == expectedRows, label + " appended to actual rule array");
                    T.Check(after.Count == expectedRows && after[after.Count - 1].Ok && after[after.Count - 1].Name == name &&
                        after[after.Count - 1].Rule.Hash == hash, label + " canonical rule preserved");
                    using var oldJson = JsonDocument.Parse(original, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    using var newJson = JsonDocument.Parse(grown, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    int propertyCount = 0, lastRules = -1;
                    foreach (var property in oldJson.RootElement.EnumerateObject())
                    {
                        if (property.Name == "rules") lastRules = propertyCount;
                        propertyCount++;
                    }
                    var otherProperties = newJson.RootElement.EnumerateObject();
                    int at = 0;
                    bool unchanged = true;
                    foreach (var property in oldJson.RootElement.EnumerateObject())
                    {
                        if (!otherProperties.MoveNext()) { unchanged = false; break; }
                        var other = otherProperties.Current;
                        unchanged &= property.Name == other.Name;
                        if (at != lastRules) unchanged &= property.Value.GetRawText() == other.Value.GetRawText();
                        at++;
                    }
                    T.Check(unchanged && !otherProperties.MoveNext() && at == propertyCount, label + " all other root values unchanged");
                    int preserved = 0;
                    foreach (char c in grown)
                        if (preserved < original.Length && original[preserved] == c) preserved++;
                    T.Check(preserved == original.Length, label + " original source characters preserved");
                    if (label == "incoming line comment")
                        T.Check(grown.Contains("// incoming final comment"), label + " incoming trivia preserved");
                    T.Check(BondRuleExport.AppendRows(grown, rows, out int repeated) == grown && repeated == 0, label + " repeat is byte identical");
                }
                catch (JsonException e) { T.Check(false, label + " corrupt export: " + e.Message); }
                catch (FormatException e) { T.Check(false, label + " rejected readable rules: " + e.Message); }
            }
            T.Begin(nameof(PlaygroundRule));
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
            AppendUsesActualRuleArrayAndNames(row, BondRuleExport.NameFor(hash), hash, ref names, ref pack.Tables);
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
