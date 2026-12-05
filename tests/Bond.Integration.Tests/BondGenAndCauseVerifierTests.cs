using System;
using System.Collections.Generic;
using Bond;
using Bond.Gen;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;

namespace Bond.Integration.Tests
{
    public unsafe class BondGenAndCauseVerifierTests
    {
        [Fact]
        public void EmitIsDeterministicAndProducesValidArtifacts()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg1 = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            BondPackConfig cfg2 = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());

            CompiledBondOutput out1 = BondEmitter.Emit(plan, cfg1);
            CompiledBondOutput out2 = BondEmitter.Emit(plan, cfg2);

            Assert.Equal(out1.PackHash, out2.PackHash);
            Assert.Equal(out1.BondHash, out2.BondHash);
            Assert.NotEqual(0UL, out1.PackHash);
            Assert.NotEqual(0UL, out1.BondHash);
            Assert.Equal(out1.AllCauses.Count, out2.AllCauses.Count);

            Assert.Contains("public partial interface IBondGeneratedCommands", out1.SayCommandsCode);
            Assert.Contains("public unsafe struct BondSaySink : IBondGeneratedCommands", out1.SayCommandsCode);
            // A verb that takes names and Who keywords is one tool with a free-text target (issue #9): no <Verb>Named twin.
            Assert.DoesNotContain("Named(", out1.SayCommandsCode);
            Assert.Contains("void Hit([global::Needle.Arg(Inferred = true), Param(\"me, my_target, aimed, set, or a unit's name\")] Utf8Text32 target", out1.SayCommandsCode);
            Assert.Contains("cmd.Who = WhoOf(target.Span, 0x", out1.SayCommandsCode);
            Assert.Contains("public static Who WhoOf(ReadOnlySpan<byte> text, uint allowed)", out1.SayCommandsCode);
            Assert.DoesNotContain("Utf8Text32 named = default", out1.SayCommandsCode);
            Assert.DoesNotContain("CommandPresence", out1.SayCommandsCode);

            Assert.Contains("public unsafe sealed class BondGeneratedTables", out1.GeneratedBondTablesCode);
            Assert.Contains("public unsafe struct GeneratedRuleNames : IRuleNames", out1.GeneratedRuleNamesCode);
        }

        [Fact]
        public void CauseVerifierPassesWithAutoExtractedCausesAndCatchesOmittedCause()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();

            // 1. Full cause table (autoExtractSvCauses = true) passes cleanly on Lego dummy template
            BondPackConfig fullCfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(autoExtractSvCauses: true, includeHitCauses: true));
            using (var liveFull = global::Bond.Gen.LiveTables.Build(plan, fullCfg))
            {
                CauseVerifyReport report = CauseVerifier.Verify<HostKernels>(
                    pack,
                    ref liveFull.Tables,
                    liveFull.Output.AllCauses,
                    templateIds: new[] { 0 });

                Assert.True(report.ProbesRun > 0);
                Assert.True(report.EdgesObserved > 0);
                string missingDesc = string.Join(", ", report.MissingCauses.ConvertAll(m => $"v{m.Verb}:{m.Kind}:{m.EdgeId}@{(m.AtClose ? 1 : 0)}"));
                Assert.True(report.MissingCauses.Count == 0, $"Expected zero missing causes, got: [{missingDesc}]");
                Assert.True(report.ProbesSkipped > 0, "the Lego pack has host verbs and no host probe was given");
                Assert.False(report.IsComplete, "a run that skipped host verbs is not complete");

                CauseVerifyReport probed = CauseVerifier.Verify<HostKernels>(
                    pack,
                    ref liveFull.Tables,
                    liveFull.Output.AllCauses,
                    hostOpProbe: (FrameLoop<HostKernels> l, ref VerbRow r, int v, int slot, bool on) => { });
                Assert.Equal(0, probed.ProbesSkipped);
                Assert.Equal(0, probed.TemplatesLeftOut);
                Assert.True(probed.IsComplete, "every template, every verb: " + string.Join(", ", probed.MissingCauses.ConvertAll(m => $"v{m.Verb}:{m.Kind}:{m.EdgeId}@{(m.AtClose ? 1 : 0)}")));
            }

            // 2. Intentionally omitting LowHealth/Dead from hit (autoExtractSvCauses = false) is caught by CauseVerifier
            BondPackConfig brokenCfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(autoExtractSvCauses: false, includeHitCauses: false));
            using (var liveBroken = global::Bond.Gen.LiveTables.Build(plan, brokenCfg))
            {
                // Keep CausesKnown unset? No, mark hit as claiming zero causes so CauseVerifier flags omitted edges
                int hitIdx = liveBroken.VerbIndex("hit");
                liveBroken.Tables.Verbs[hitIdx].Flags |= VerbFlags.CausesKnown;
                liveBroken.Tables.Verbs[hitIdx].Causes = 0UL;

                var omittedList = new List<EmittedCause>();
                CauseVerifyReport badReport = CauseVerifier.Verify<HostKernels>(
                    pack,
                    ref liveBroken.Tables,
                    omittedList,
                    templateIds: new[] { 0 });

                Assert.False(badReport.IsComplete);
                Assert.Contains(badReport.MissingCauses, m => m.Verb == hitIdx && m.Kind == EdgeKind.EventEnter && m.EdgeId == (ushort)Event.LowHealth);
            }
        }
    }
}
