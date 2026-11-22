using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Bond;
using Bond.Author;
using Bond.Gen;
using Sv.Host;
using Sv.Rules;
using Sv.Rules.Emit;
using Tl;

namespace Bond.Integration.Tests
{
    internal static unsafe class TestArenaHelper
    {
        /// <summary>The sv lego pack. Set BOND_SV_ROOT to an sv checkout, otherwise sv is expected next to this repo
        /// (the folder that holds BOND-CORE.md, found by walking up from the test binary).</summary>
        public static readonly string LegoPackFolder = System.IO.Path.Combine(SvRoot(), "packs", "lego");

        private static string SvRoot()
        {
            string env = Environment.GetEnvironmentVariable("BOND_SV_ROOT");
            if (!string.IsNullOrEmpty(env)) return env;
            return System.IO.Path.Combine(System.IO.Directory.GetParent(BondRoot())!.FullName, "sv");
        }

        /// <summary>The bond repo root: the folder that holds BOND-CORE.md, found by walking up from the test binary.</summary>
        public static string BondRoot()
        {
            for (var d = new System.IO.DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "BOND-CORE.md")))
                    return d.FullName;
            throw new InvalidOperationException("bond repo root not found; set BOND_SV_ROOT to an sv checkout");
        }



        public static (PackPlan Plan, HostPack Pack) LoadLegoPack()
        {
            PackSource src = PackEmitter.ReadFolder(LegoPackFolder);
            Sv.Rules.Passes.CompileUnit compiled = PackEmitter.Compile(src);
            if (compiled.Diagnostics.Errors > 0 || compiled.Plan == null)
                throw new InvalidOperationException("Failed to compile Lego sv pack.");
            return (compiled.Plan, HostPack.From(compiled.Plan));
        }

        /// <summary>The Lego pack's speak.bond.json (packs/lego). The flags drop pieces for the cause-verifier tests.</summary>
        public static string BuildLegoSpeakJson(bool autoExtractSvCauses = true, bool includeHitCauses = true)
        {
            string json = File.ReadAllText(Path.Combine(BondRoot(), "packs", "lego", "speak.bond.json"));
            const string causes = "\"causes\": [ { \"kind\": \"EventEnter\", \"target\": \"LowHealth\" }, { \"kind\": \"EventEnter\", \"target\": \"Dead\" } ],";
            if (!json.Contains("\"autoExtractSvCauses\": true") || !json.Contains(causes))
                throw new InvalidOperationException("packs/lego/speak.bond.json no longer has the pieces the cause-verifier tests switch off");
            if (!autoExtractSvCauses) json = json.Replace("\"autoExtractSvCauses\": true", "\"autoExtractSvCauses\": false");
            if (!includeHitCauses) json = json.Replace(causes, "");
            return json;
        }

        /// <summary>
        /// The Lego pack's rules.bond.json: the playground preset rules (RuleScenarioRunnerTests.Rules, same order)
        /// as rows (issue #10). Each row must build the same rule as its text.
        /// </summary>
        public static string BuildLegoRulesJson()
        {
            return File.ReadAllText(Path.Combine(BondRoot(), "packs", "lego", BondRuleRows.FileName));
        }

        public static string BuildLegoWordsJson()
        {
            return File.ReadAllText(Path.Combine(BondRoot(), "packs", "lego", "words.bond.json"));
        }


        public static byte[] BuildMinimalTlb(uint duration = 120, bool loop = true)
        {
            byte[] tlb = new byte[96];
            Span<byte> s = tlb;
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(0), 0x31424C54u);  // Magic
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4), 6u);           // Version
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(8), loop ? 1u : 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(12), duration);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(16), 0u);          // TrackCount
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(20), 1u);          // StageCount
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(24), 0u);          // PairCount
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(28), 80u);         // PairOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(32), 80u);         // StageOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(36), 96u);         // PoolOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(40), 96u);         // FrameOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(44), 96u);         // HotLength
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(48), 96u);         // Bytes
            // Stage 0 at offset 80
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(80), 0u);          // Start
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(84), duration);    // End
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(88), 96u);         // ProgramOffset
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(92), 0u);          // ProgramCount
            return tlb;
        }

        public static byte[] BuildMinimalLibrary(int count = 4, uint duration = 120)
        {
            byte[] tlb = BuildMinimalTlb(duration, loop: true);
            var parts = new LibraryPart[count];
            for (int i = 0; i < count; i++)
                parts[i] = new LibraryPart { Name = "Clip" + i.ToString("D2"), Tlb = tlb };
            return LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);
        }
    }
}
