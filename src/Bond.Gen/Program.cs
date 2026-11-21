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

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--pack" && i + 1 < args.Length) packDir = args[++i];
                else if (a == "--speak" && i + 1 < args.Length) speakPath = args[++i];
                else if (a == "--words" && i + 1 < args.Length) wordsPath = args[++i];
                else if (a == "--out" && i + 1 < args.Length) outDir = args[++i];
                else if (a == "--namespace" && i + 1 < args.Length) nsOverride = args[++i];
            }

            if (string.IsNullOrEmpty(packDir) || string.IsNullOrEmpty(speakPath) || string.IsNullOrEmpty(outDir))
            {
                Console.Error.WriteLine("Usage: Bond.Gen --pack <sv-pack-dir> --speak <speak.bond.json> [--words <words.bond.json>] --out <out-dir> [--namespace <ns>]");
                return 2;
            }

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

            File.WriteAllText(Path.Combine(outDir, "SayCommands.g.cs"), emitted.SayCommandsCode, Encoding.UTF8);
            File.WriteAllText(Path.Combine(outDir, "GeneratedBondTables.g.cs"), emitted.GeneratedBondTablesCode, Encoding.UTF8);
            File.WriteAllText(Path.Combine(outDir, "GeneratedRuleNames.g.cs"), emitted.GeneratedRuleNamesCode, Encoding.UTF8);

            Console.WriteLine(
                "Bond.Gen: emitted 3 files to " + outDir +
                " (PackHash=0x" + emitted.PackHash.ToString("X16") +
                ", BondHash=0x" + emitted.BondHash.ToString("X16") +
                ", Causes=" + emitted.AllCauses.Count + ")");
            return 0;
        }
    }
}
