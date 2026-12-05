using System;
using System.IO;
using System.Text;
using Sv.Rules;
using Sv.Rules.Emit;

namespace Bond.Gen
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            string packDir = null;
            string speakPath = null;
            string wordsPath = null;
            string outDir = null;
            string nsOverride = null;
            string rulesPath = null;
            string unitySvDir = null;
            string svNamespace = null;
            string bakeDir = null;
            var bakeRules = new System.Collections.Generic.List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (!a.StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("Bond.Gen: '" + a + "' is not a flag with a value");
                    return 2;
                }
                if (a == "--pack") packDir = args[++i];
                else if (a == "--speak") speakPath = args[++i];
                else if (a == "--words") wordsPath = args[++i];
                else if (a == "--out") outDir = args[++i];
                else if (a == "--namespace") nsOverride = args[++i];
                else if (a == "--rules") { rulesPath = args[++i]; bakeRules.Add(rulesPath); }
                else if (a == "--unity-sv") unitySvDir = args[++i];
                else if (a == "--sv-namespace") svNamespace = args[++i];
                else if (a == "--bake") bakeDir = args[++i];
                else
                {
                    Console.Error.WriteLine("Bond.Gen: unknown flag " + a);
                    return 2;
                }
            }

            if (bakeDir != null && outDir == null)
                return Bake(packDir, speakPath, wordsPath, bakeRules, bakeDir);

            if (string.IsNullOrEmpty(packDir) || string.IsNullOrEmpty(speakPath) || string.IsNullOrEmpty(outDir))
            {
                Console.Error.WriteLine("Usage: Bond.Gen --pack <sv-pack-dir> --speak <speak.bond.json> [--words <words.bond.json>] [--rules <rules.bond.json>] --out <out-dir> [--namespace <ns>] [--unity-sv <dir> --sv-namespace <ns>]");
                Console.Error.WriteLine("       Bond.Gen --pack <sv-pack-dir> --speak <speak.bond.json> [--words <words.bond.json>] --rules <rules.bond.json> [--rules <more.bond.json>] --bake <baked-pack-dir>");
                return 2;
            }
            if (!Directory.Exists(packDir)) return Missing("--pack", packDir);
            if (!File.Exists(speakPath)) return Missing("--speak", speakPath);
            if (wordsPath != null && !File.Exists(wordsPath)) return Missing("--words", wordsPath);
            if (rulesPath != null && !File.Exists(rulesPath)) return Missing("--rules", rulesPath);

            PackSource src = PackEmitter.ReadFolder(packDir);
            Sv.Rules.Passes.CompileUnit compiled = PackEmitter.Compile(src);
            if (compiled.Diagnostics.Errors > 0 || compiled.Plan == null)
            {
                Console.Error.WriteLine("Pack compilation failed:");
                for (int i = 0; i < compiled.Diagnostics.Count; i++)
                    Console.Error.WriteLine("  " + compiled.Diagnostics[i]);
                return 1;
            }

            BondPackConfig cfg = BondPackConfig.Load(speakPath, wordsPath);
            if (!string.IsNullOrEmpty(nsOverride))
                cfg.Namespace = nsOverride;

            CompiledBondOutput emitted = BondEmitter.Emit(compiled.Plan, cfg);
            Directory.CreateDirectory(outDir);

            Write(Path.Combine(outDir, "SayCommands.g.cs"), emitted.SayCommandsCode);
            Write(Path.Combine(outDir, "GeneratedBondTables.g.cs"), emitted.GeneratedBondTablesCode);
            Write(Path.Combine(outDir, "GeneratedRuleNames.g.cs"), emitted.GeneratedRuleNamesCode);
            var written = new System.Collections.Generic.List<string> { "SayCommands.g.cs", "GeneratedBondTables.g.cs", "GeneratedRuleNames.g.cs" };

            int files = 3;
            if (!string.IsNullOrEmpty(rulesPath))
            {
                // Every row is built against the live tables now, so a bad row stops the build, not the game.
                using (LiveBondTables live = LiveTables.Build(compiled.Plan, cfg))
                {
                    var names = new PackRuleNames(compiled.Plan.Schema, cfg, live.Output.VerbIndexByName);
                    BondTables tables = live.Tables;
                    var rows = BondRuleRows.LoadFile(rulesPath, ref names, ref tables);
                    string code = BondRulesEmitter.Emit(cfg.Namespace, rows, ref names, out var errors);
                    if (code == null)
                    {
                        foreach (string e in errors) Console.Error.WriteLine(e);
                        return 1;
                    }
                    Write(Path.Combine(outDir, "GeneratedRules.g.cs"), code);
                    written.Add("GeneratedRules.g.cs");
                    files++;
                }
            }
            if (!string.IsNullOrEmpty(unitySvDir))
            {
                // sv's own Unity emitter: kernels, Burst phase jobs and PackWorld.Create for this pack.
                Directory.CreateDirectory(unitySvDir);
                var svWritten = new System.Collections.Generic.List<string>();
                foreach (var file in HostEmitter.Unity(compiled.Plan, string.IsNullOrEmpty(svNamespace) ? cfg.Namespace + ".Sv" : svNamespace))
                {
                    Write(Path.Combine(unitySvDir, file.Key), file.Value);
                    svWritten.Add(file.Key);
                }
                RemoveStale(unitySvDir, "*.cs", svWritten);
                Console.WriteLine("Bond.Gen: sv kernels for Unity written to " + unitySvDir);
            }

            RemoveStale(outDir, "*.g.cs", written);
            Console.WriteLine(
                "Bond.Gen: emitted " + files + " files to " + outDir +
                " (PackHash=0x" + emitted.PackHash.ToString("X16") +
                ", BondHash=0x" + emitted.BondHash.ToString("X16") +
                ", Causes=" + emitted.AllCauses.Count + ")");
            return 0;
        }

        static void Write(string path, string text)
        {
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text.Replace("\r\n", "\n")));
        }

        static int Bake(string packDir, string speakPath, string wordsPath, System.Collections.Generic.List<string> rulesPaths, string bakeDir)
        {
            if (string.IsNullOrEmpty(packDir) || string.IsNullOrEmpty(speakPath) || rulesPaths.Count == 0)
            {
                Console.Error.WriteLine("Usage: Bond.Gen --pack <sv-pack-dir> --speak <speak.bond.json> [--words <words.bond.json>] --rules <rules.bond.json> [--rules <more.bond.json>] --bake <baked-pack-dir>");
                return 2;
            }
            if (!Directory.Exists(packDir)) return Missing("--pack", packDir);
            if (!File.Exists(speakPath)) return Missing("--speak", speakPath);
            if (wordsPath != null && !File.Exists(wordsPath)) return Missing("--words", wordsPath);
            foreach (string rulesPath in rulesPaths)
                if (!File.Exists(rulesPath)) return Missing("--rules", rulesPath);
            if (Path.GetFullPath(packDir).TrimEnd(Path.DirectorySeparatorChar) == Path.GetFullPath(bakeDir).TrimEnd(Path.DirectorySeparatorChar))
            {
                Console.Error.WriteLine("Bond.Gen: --bake must be another folder; the Bond never edits the sv pack itself");
                return 2;
            }
            try
            {
                BondBake.Result result = BondBake.BakeFolder(packDir, speakPath, wordsPath, rulesPaths, bakeDir);
                Console.Write(BondBake.Report(result));
                Console.WriteLine("bake: wrote " + bakeDir);
                return 0;
            }
            catch (InvalidOperationException e)
            {
                Console.Error.WriteLine("bake: " + e.Message);
                return 1;
            }
        }

        static int Missing(string flag, string path)
        {
            Console.Error.WriteLine("Bond.Gen: " + flag + " " + path + " does not exist");
            return 2;
        }

        static void RemoveStale(string dir, string pattern, System.Collections.Generic.List<string> written)
        {
            foreach (string file in Directory.GetFiles(dir, pattern))
            {
                if (written.Contains(Path.GetFileName(file))) continue;
                File.Delete(file);
                if (File.Exists(file + ".meta")) File.Delete(file + ".meta");
                Console.WriteLine("Bond.Gen: removed " + file + ", which this run no longer writes");
            }
        }
    }
}
