using Bond.Lego;
using Bond.Unity.SvLego;
using NUnit.Framework;
using Sv.Unity;
using Unity.Entities;

namespace Bond.Unity.Sv.Tests
{
    public sealed class BondSvEditModeTests
    {
        static BondSvLegoSession NewSession(System.Action<BondSvLegoWorldSettings> change = null)
        {
            var settings = UnityEngine.ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            change?.Invoke(settings);
            return new BondSvLegoSession(settings);
        }

        sealed class EcsRig : System.IDisposable
        {
            public readonly World World;
            public readonly SimulationSystemGroup Sim;
            public readonly BondSvLegoSession S;
            readonly Entity sv, bond;

            public EcsRig()
            {
                World = new World("bond-sv-test");
                Sim = World.GetOrCreateSystemManaged<SimulationSystemGroup>();
                Sim.AddSystemToUpdateList(World.GetOrCreateSystem<SvStepSystem>());
                Sim.AddSystemToUpdateList(World.GetOrCreateSystem<BondSvApplySystem>());
                Sim.AddSystemToUpdateList(World.GetOrCreateSystem<BondSvObserveSystem>());
                Sim.SortSystems();
                S = NewSession();
                S.Driver.StepsPerSecond = 0f;
                sv = SvEntities.Publish(World.EntityManager, S.World);
                bond = BondSvEntities.Publish(World.EntityManager, S.Driver);
            }

            public void Run(int updates)
            {
                for (int i = 0; i < updates; i++) Sim.Update();
            }

            public void Dispose()
            {
                BondSvEntities.Unpublish(World.EntityManager, bond);
                SvEntities.Unpublish(World.EntityManager, sv);
                World.Dispose();
                S.Dispose();
            }
        }

        [TestCase(false, 3u)]
        [TestCase(false, 6u)]
        [TestCase(true, 3u)]
        [TestCase(true, 6u)]
        public unsafe void AFramePacketWithConflictingHeaderAndOpFramesIsNotApplied(bool changeSecondOp, uint changedFrame)
        {
            var settings = UnityEngine.ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            try
            {
                settings.Cast.Clear();
                settings.Cast.Add(new BondSvLegoCastMember { Template = LegoPackSv.Template.dummy, Name = "WireHero" });
                settings.Cast.Add(new BondSvLegoCastMember { Template = LegoPackSv.Template.dummy, Name = "WireOther" });
                byte[] packet = new byte[BondWire.ByteSize(2)];
                int firstBefore, secondBefore, firstAfter, secondAfter;
                ulong validDigest, validBond, validJournal;
                using (var sender = new BondSvLegoSession(settings))
                {
                    while (sender.Frame < 2) sender.Step();
                    firstBefore = sender.Health(0);
                    secondBefore = sender.Health(1);
                    var first = sender.Say("hit", 0, 5, 0, BondSvLegoSession.Designer, 10000);
                    var second = sender.Say("hit", 1, 5, 0, BondSvLegoSession.Designer, 10000);
                    Assert.That((first.Verdict, second.Verdict, first.Frame, second.Frame), Is.EqualTo((Verdict.Accepted, Verdict.Accepted, 2u, 2u)));
                    Assert.That(sender.Driver.ExportFramePacket(2, packet, out int count), Is.EqualTo(packet.Length));
                    Assert.That(count, Is.EqualTo(2));
                    System.Span<BondOp> validOps = stackalloc BondOp[2];
                    Assert.That(BondWire.DecodeFrame(packet, out uint packetFrame, out _, out _, validOps, out int opCount), Is.EqualTo(BondWireReadResult.Ok));
                    Assert.That((packetFrame, opCount, validOps[0].Frame, validOps[1].Frame), Is.EqualTo((2u, 2, 2u, 2u)));
                    Assert.That(validOps[0].Seq, Is.Not.EqualTo(validOps[1].Seq));

                    while (sender.Frame < 4) sender.Step();
                    firstAfter = sender.Health(0);
                    secondAfter = sender.Health(1);
                    Assert.That(firstAfter, Is.LessThan(firstBefore));
                    Assert.That(secondAfter, Is.LessThan(secondBefore));
                    validDigest = sender.World.Digest();
                    validBond = sender.Bond.StateHash();
                    validJournal = sender.Bond.Input.FrameHash(2);
                }

                using (var control = new BondSvLegoSession(settings))
                {
                    while (control.Frame < 4) control.Step();
                    Assert.That((control.Health(0), control.Health(1)), Is.EqualTo((firstBefore, secondBefore)));
                    Assert.That(control.Driver.ImportFramePacket(packet, out uint frame), Is.True, control.Driver.RefusedBy);
                    Assert.That((frame, control.Frame, control.World.Frame, control.Bond.Input.Used, control.World.Digest(), control.Bond.StateHash(),
                        control.Bond.Input.FrameHash(2), control.Health(0), control.Health(1)),
                        Is.EqualTo((2u, 4u, 4L, 2, validDigest, validBond, validJournal, firstAfter, secondAfter)));
                    Assert.That(control.Driver.ImportFramePacket(packet, out frame), Is.True);
                    Assert.That((frame, control.Bond.Input.Used, control.World.Digest()), Is.EqualTo((2u, 2, validDigest)));
                }

                using var receiver = new BondSvLegoSession(settings);
                while (receiver.Frame < 4) receiver.Step();
                Assert.That((receiver.Health(0), receiver.Health(1)), Is.EqualTo((firstBefore, secondBefore)));
                int used = receiver.Bond.Input.Used;
                ulong digest = receiver.World.Digest(), bond = receiver.Bond.StateHash();
                ulong journal2 = receiver.Bond.Input.FrameHash(2), journalChanged = receiver.Bond.Input.FrameHash(changedFrame);
                byte[] bad = (byte[])packet.Clone();
                int offset = changeSecondOp ? BondWire.HeaderBytes + sizeof(BondOp) : 4;
                fixed (byte* bytes = bad) *(uint*)(bytes + offset) = changedFrame;
                System.Span<BondOp> decoded = stackalloc BondOp[2];
                var result = BondWire.DecodeFrame(bad, out uint badFrame, out _, out _, decoded, out int badCount);
                bool took = receiver.Driver.ImportFramePacket(bad, out uint reported);

                Assert.That((result, badFrame, badCount, took, reported, receiver.Frame, receiver.World.Frame, receiver.Bond.Input.Used,
                    receiver.World.Digest(), receiver.Bond.StateHash(), receiver.Bond.Input.FrameHash(2), receiver.Bond.Input.FrameHash(changedFrame),
                    receiver.Health(0), receiver.Health(1)),
                    Is.EqualTo((BondWireReadResult.InvalidPacket, 0u, 0, false, 0u, 4u, 4L, used,
                    digest, bond, journal2, journalChanged, firstBefore, secondBefore)));

                Assert.That(receiver.Driver.ImportFramePacket(packet, out reported), Is.True, receiver.Driver.RefusedBy);
                Assert.That((reported, receiver.Frame, receiver.World.Frame, receiver.Bond.Input.Used, receiver.World.Digest(), receiver.Bond.StateHash(),
                    receiver.Bond.Input.FrameHash(2), receiver.Health(0), receiver.Health(1)),
                    Is.EqualTo((2u, 4u, 4L, 2, validDigest, validBond, validJournal, firstAfter, secondAfter)));
                Assert.That(receiver.Driver.ImportFramePacket(packet, out reported), Is.True);
                Assert.That((reported, receiver.Bond.Input.Used, receiver.World.Digest()), Is.EqualTo((2u, 2, validDigest)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void GoingBackFurtherThanTheStartKeepsTheCast()
        {
            using var s = NewSession();
            Assert.That(s.GoBack(5), Is.True, "nothing to undo yet");
            s.Say("hit", 2, 0, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 10; i++) s.Step();
            int health = s.Health(2), most = s.MaxHealth(2);
            ulong digest = s.World.Digest(), bond = s.Bond.StateHash();
            Assert.That(most, Is.GreaterThan(health).And.GreaterThan(0));
            Assert.That(s.RewindAndReplay(30), Is.True);
            Assert.That((s.World.Digest(), s.Bond.StateHash()), Is.EqualTo((digest, bond)));
            Assert.That(s.GoBack(30), Is.True);
            Assert.That((s.Frame, s.MaxHealth(2)), Is.EqualTo((1u, most)));
            while (s.Frame < 10) s.Step();
            Assert.That((s.World.Digest(), s.Bond.StateHash(), s.Health(2)), Is.EqualTo((digest, bond, health)));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public unsafe void AHostChangeBetweenEcsUpdatesCannotBeLostByRewind(bool kill, bool replay)
        {
            using var rig = new EcsRig();
            var s = rig.S;
            rig.Run(6);
            Assert.That((s.Frame, s.World.Frame, s.Driver.HostChangedAt), Is.EqualTo((6u, 6L, 0L)));
            int neighbor = s.Units[0].Slot;
            int changed = s.Units[1].Slot;
            var core = s.World.Loop.World;
            ulong previous = s.World.Digest();
            if (kill)
                Assert.That(s.World.Kill(changed), Is.True);
            else
                changed = s.World.Spawn((int)LegoPackSv.Template.rifleman);
            var state = kill ? global::Sv.SlotState.Dying : global::Sv.SlotState.Live;
            Assert.That(core.StateOf(changed), Is.EqualTo(state), "the real host mutation was admitted");
            Assert.That(core.StateOf(neighbor), Is.EqualTo(global::Sv.SlotState.Live));
            s.World.Loop.Log.Commands(6, out int pending);
            Assert.That(pending, Is.EqualTo(1));
            ulong digest = s.World.Digest(), bond = s.Bond.StateHash();
            Assert.That(digest, Is.Not.EqualTo(previous));
            int health = s.Health(0);
            Assert.That(s.GoBack(0), Is.True);
            Assert.That(s.World.Digest(), Is.EqualTo(digest));

            bool accepted = replay ? s.RewindAndReplay(2) : s.GoBack(2);
            s.World.Loop.Log.Commands(6, out int after);
            Assert.That((accepted, s.Frame, s.World.Frame, s.World.Digest(), s.Bond.StateHash(),
                core.StateOf(changed), after, s.Health(0)),
                Is.EqualTo((false, 6u, 6L, digest, bond, state, 1, health)));
            Assert.That(s.Driver.RefusedBy, Is.EqualTo("the host's own sv spawns and kills, which Bond cannot replay"));
            Assert.That(s.Driver.HostChangedAt, Is.EqualTo(6L));
            Assert.That(core.StateOf(neighbor), Is.EqualTo(global::Sv.SlotState.Live));

            rig.Run(4);
            Assert.That((s.Frame, s.World.Frame, core.StateOf(changed) == global::Sv.SlotState.Live), Is.EqualTo((10u, 10L, !kill)));
            ulong resumed = s.World.Digest(), replayBond = s.Bond.StateHash();
            Assert.That(s.RewindAndReplay(2), Is.True, s.Driver.RefusedBy);
            Assert.That((s.Frame, s.World.Frame, s.World.Digest(), s.Bond.StateHash()),
                Is.EqualTo((10u, 10L, resumed, replayBond)));
        }

        [Test]
        public void BondDrivesTheLegoSvWorldAroundSvStepSystem()
        {
            using var rig = new EcsRig();
            var s = rig.S;
            rig.Run(5);
            Assert.That(s.World.Frame, Is.EqualTo(5), "sv stepped once per update");
            Assert.That((long)s.Frame, Is.EqualTo(s.World.Frame), "Bond and sv count the same frames");

            Assert.That(s.ArmPackRule(0, out bool hashOk).Verdict, Is.EqualTo(Verdict.Accepted));
            Assert.That(hashOk, Is.True, "the armed rule has its row's hash");
            rig.Run(1);
            Assert.That(s.ArmedRules().Count, Is.EqualTo(1));
            const int rifleman = 1;
            int power = s.Power(rifleman);
            s.PressInput("HitButton", rifleman);
            rig.Run(3);
            Assert.That(s.Power(rifleman), Is.EqualTo(power + 35), "the input edge reached Observe, the rule fired, and the grant landed in sv\n" + Diagnose(s));
            Assert.That(s.Driver.FiresTotal, Is.EqualTo(1));

            const int beast = 2;
            int health = s.Health(beast);
            Assert.That(s.Say("hit", beast, 30, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            rig.Run(2);
            Assert.That(s.Health(beast), Is.LessThan(health), "the hit went through sv's rules");

            rig.Run(40);
            int shieldedPower = s.Power(3);
            s.PressInput("HitButton", 3);
            rig.Run(5);
            Assert.That(s.Power(3), Is.EqualTo(shieldedPower + 35), "the shielded unit got its boost");
            ulong digest = s.World.Digest();
            ulong bondHash = s.Bond.StateHash();
            uint frame = s.Frame;
            Assert.That(s.RewindAndReplay(30), Is.True);
            Assert.That(s.Frame, Is.EqualTo(frame));
            Assert.That(s.World.Digest(), Is.EqualTo(digest), "sv digest after rewind and replay");
            Assert.That(s.Bond.StateHash(), Is.EqualTo(bondHash), "Bond state after rewind and replay");

            rig.Run(180);
            Assert.That(s.Power(rifleman), Is.EqualTo(power), "the timed grant closed");
        }

        static string Diagnose(BondSvLegoSession s)
        {
            var sb = new System.Text.StringBuilder();
            var st = s.Bond.Stats;
            sb.Append("fires=").Append(st.Fires).Append(" suppressed=").Append(st.Suppressed).Append(" derivedRejected=").Append(st.DerivedRejected)
              .Append(" derivedDropped=").Append(st.DerivedDropped).Append(" badEdges=").Append(st.BadEdges).Append(" grantsOpened=").Append(st.GrantsOpened)
              .Append(" lastEdges=").Append(s.Driver.LastEdgeCount).Append(" apply=").Append(s.Driver.LastApply).Append(" observe=").Append(s.Driver.LastObserve).Append('\n');
            foreach (var line in s.Driver.Trace) sb.Append('[').Append(line.Frame).Append("] ").Append(line.Text).Append('\n');
            return sb.ToString();
        }

        [Test]
        public void EveryPackRuleHasItsRowsHashAndArms()
        {
            for (int i = 0; i < BondGeneratedRules.Count; i++)
            {
                using var s = NewSession();
                Assert.That(s.PackRuleHash(i, out TextError error), Is.EqualTo(BondGeneratedRules.Hashes[i]), BondGeneratedRules.Names[i] + " " + error);
                Assert.That(s.ArmPackRule(i, out bool hashOk).Verdict, Is.EqualTo(Verdict.Accepted), BondGeneratedRules.Names[i]);
                Assert.That(hashOk, Is.True);
                s.Step();
                Assert.That(s.ArmedRules().Count, Is.EqualTo(1));
            }
        }

        [Test]
        public void TheStudioChecksEveryPackRuleWithThePacksNames()
        {
            var pack = new global::Bond.Unity.SvLego.Editor.BondLegoStudioPack();
            for (int i = 0; i < BondGeneratedRules.Count; i++)
            {
                global::Bond.Unity.Editor.BondStudioCheck check = pack.Check(BondGeneratedRules.Texts[i]);
                Assert.That(check.Report, Does.Not.StartWith("error"), BondGeneratedRules.Names[i]);
                Assert.That(check.Canonical, Does.StartWith(BondGeneratedRules.Texts[i]));
            }
            Assert.That(pack.Check("WHEN input Hit THEN Shield 80 for 60 frames").Report, Does.StartWith("error"));
        }

        [Test]
        public void ExportWritesTypedArmedRulesAndLeavesOutPackRules()
        {
            using var s = NewSession();
            Assert.That(s.ArmPackRule(0, out _).Verdict, Is.EqualTo(Verdict.Accepted));
            Assert.That(s.ArmRule("WHEN input JumpButton IF Shield = 0 THEN heal 15").Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step();
            var skipped = new System.Collections.Generic.List<string>();
            var rows = s.ArmedRuleRows(skipped);
            Assert.That(rows.Count, Is.EqualTo(1));
            Assert.That(rows[0], Does.Contain("\"when\":{\"input\":\"JumpButton\"}"));
            Assert.That(rows[0], Does.Contain("\"then\":[{\"verb\":\"heal\",\"amount\":15}]"));
            Assert.That(skipped.Count, Is.EqualTo(1));
            Assert.That(skipped[0], Does.Contain("already a pack rule"));
            string file = BondRuleExport.AppendRows("{\n  \"rules\": [\n    { \"name\": \"a\" }\n  ]\n}\n", rows, out int added);
            Assert.That(added, Is.EqualTo(1));
            Assert.That(file, Does.Contain("{ \"name\": \"a\" },\n    {\"name\":\"armed_"));
            Assert.That(BondRuleExport.AppendRows(file, s.ArmedRuleRows(null), out added), Is.EqualTo(file));
            Assert.That(added, Is.EqualTo(0));
        }

        [Test]
        public void WordsAndExactTextArmTheSameRule()
        {
            using var s = NewSession();
            var exact = s.CheckRule("WHEN input HitButton IF Health < 50% of MaxHealth THEN boost_power 80 for 60 frames");
            var words = s.CheckRule("When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames.");
            Assert.That(exact.Ok && words.Ok, Is.True, exact.Summary + " / " + words.Summary);
            Assert.That(words.Exact, Is.EqualTo(exact.Exact));
            Assert.That(exact.Words, Is.EqualTo("When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames."));
            Assert.That(exact.Scenarios, Is.GreaterThanOrEqualTo(3), "a firing case and a case on each side of the boundary");
            Assert.That(s.ArmRule(words.Words).Verdict, Is.EqualTo(Verdict.Accepted));

            var bad = s.CheckRule("When Nope is pressed, then boost_power 5.");
            Assert.That(bad.Ok, Is.False);
            Assert.That(bad.Error, Is.EqualTo(TextError.UnknownName));

            Assert.That(s.ArmRule(BondGeneratedRules.Texts[2]).Verdict, Is.EqualTo(Verdict.Accepted));
            var second = s.CheckRule(BondGeneratedRules.Texts[3]);
            Assert.That(second.Ok, Is.True);
            Assert.That(second.Summary, Does.Not.StartWith("Not a rule"));
        }

        [Test]
        public void APlayersUnsureCommandWaitsForConfirm()
        {
            using var s = NewSession();
            const int tank = 7;
            int health = s.Health(tank);
            AdmitResult asked = s.Say("hit", tank, 40, 0, BondSvLegoSession.Player, 5000);
            Assert.That(asked.Verdict, Is.EqualTo(Verdict.NeedsConfirm), "5000 bp is between askAt 100 and acceptAt 7500 for a Low-risk verb");
            s.Step(); s.Step();
            Assert.That(s.Health(tank), Is.EqualTo(health), "nothing happens before the confirm");
            Assert.That(s.Confirm(BondSvLegoSession.Player).Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step(); s.Step();
            Assert.That(s.Health(tank), Is.LessThan(health));
            Assert.That(s.Say("hit", tank, 40, 0, BondSvLegoSession.Player, 50).Verdict, Is.EqualTo(Verdict.Rejected), "under askAt (100 bp): refused");
        }
    
        [Test]
        public void TheCastTheSpeedAndTheHistoryComeFromTheWorldSettings()
        {
            using var s = NewSession(w =>
            {
                w.Cast = new System.Collections.Generic.List<BondSvLegoCastMember>
                {
                    new BondSvLegoCastMember { Template = LegoPackSv.Template.rifleman },
                    new BondSvLegoCastMember { Template = LegoPackSv.Template.tank },
                    new BondSvLegoCastMember { Template = LegoPackSv.Template.tank, Name = "Big tank" },
                };
                w.HistoryFrames = 16;
                w.StepsPerSecond = 7;
                w.StartPaused = true;
            });
            Assert.That(s.Units.Count, Is.EqualTo(3));
            Assert.That(s.Units[0].Name, Is.EqualTo("rifleman"), "an empty name shows the template");
            Assert.That(s.Units[2].Name, Is.EqualTo("Big tank"));
            Assert.That(s.Units[2].Template, Is.EqualTo(LegoPackSv.Template.tank));
            Assert.That(s.Bond.Config.KeepBack, Is.EqualTo(16));
            Assert.That(s.Driver.StepsPerSecond, Is.EqualTo(7f));
            Assert.That(s.Driver.Paused, Is.True);

            for (int i = 0; i < 40; i++) s.Step();
            Assert.That(s.Driver.OldestRewindable, Is.EqualTo(s.Frame - 16u), "a rewind reaches History Frames back, no further");
            ulong digest = s.World.Digest();
            Assert.That(s.RewindAndReplay(16), Is.True);
            Assert.That(s.World.Digest(), Is.EqualTo(digest), "rewind and replay at the edge of the history");

            using var big = NewSession(w => w.HistoryFrames = 300);
            Assert.That(big.Bond.Config.KeepBack, Is.EqualTo(300));
            Assert.That(big.Bond.Config.Window, Is.EqualTo(512), "Bond's window grows to hold the history");
        }

        [Test]
        public void AnEmptyCastRefusesCommandsInsteadOfThrowing()
        {
            using var s = NewSession(w => w.Cast.Clear());
            Assert.That(s.Units.Count, Is.EqualTo(0));
            Assert.That(s.Say("hit", 0, 10, 0, BondSvLegoSession.Designer, 10000).Reason, Is.EqualTo(Reason.NoTarget));
            Assert.That(s.PressInput("HitButton", 0), Is.False);
            s.Step();
            Assert.That(s.Frame, Is.EqualTo(1u));
        }

        [Test]
        public void DisposingTheEcsWorldReleasesTheDriverItsHandleHeld()
        {
            var world = new World("bond-release-test");
            world.GetOrCreateSystem<BondSvApplySystem>();
            System.WeakReference driver = PublishDriverAndDropEveryOtherReference(world.EntityManager);
            world.Dispose();
            CollectEverything();
            Assert.That(driver.IsAlive, Is.False, "the apply system frees the driver's GCHandle when its world is destroyed");
        }

        static void CollectEverything()
        {
            for (int i = 0; i < 3; i++)
            {
                System.GC.Collect();
                System.GC.WaitForPendingFinalizers();
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static System.WeakReference PublishDriverAndDropEveryOtherReference(EntityManager manager)
        {
            var session = NewSession();
            BondSvEntities.Publish(manager, session.Driver);
            var weak = new System.WeakReference(session.Driver);
            session.Dispose();
            return weak;
        }
    }
}
