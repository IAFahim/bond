using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Tl;
using Xunit;

namespace Bond.Integration.Tests
{
    public unsafe class TlBridgeTests
    {
        static byte[] Library(int timelines, uint duration, bool loop)
        {
            byte[] tlb = TestArenaHelper.BuildMinimalTlb(duration, loop);
            var parts = new LibraryPart[timelines];
            for (int i = 0; i < timelines; i++)
                parts[i] = new LibraryPart { Name = "Clip" + i.ToString("D3"), Tlb = tlb };
            return LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);
        }

        static string Edges(List<Edge> edges)
        {
            var sorted = new List<Edge>(edges);
            sorted.Sort((x, y) => global::Bond.Edges.Compare(in x, in y));
            var text = new List<string>();
            foreach (Edge edge in sorted)
                text.Add(edge.Slot + ":" + edge.Kind + ":" + edge.Id);
            return string.Join(" ", text);
        }

        static string Playbacks(TlBridgeState tl)
        {
            PlaybackView view = tl.Players.View;
            var text = new List<string>();
            for (int e = 0; e < tl.TrackedEntities; e++)
            {
                Playback* run = view.RunOf(e);
                for (int s = 0; s < view.SlotCountOf(e); s++)
                    text.Add(e + "/" + run[s].Timeline + "@" + run[s].Tick + "f" + (int)run[s].Flags + "r" + run[s].Rate + "p" + run[s].Phase + "c" + run[s].Channel);
            }
            return string.Join(" ", text);
        }

        static void AssertPlaying(PlaybackTable players, int entity, params (ushort Timeline, uint Key)[] expected)
        {
            PlaybackView view = players.View;
            Playback* run = view.RunOf(entity);
            var playing = new List<(ushort Timeline, uint Key)>();
            for (int slot = 0; slot < view.SlotCountOf(entity); slot++)
            {
                Playback playback = run[slot];
                if (playback.Timeline != 0 && (playback.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0)
                    playing.Add((playback.Timeline, players.InstanceKeyOf(entity, slot)));
            }
            playing.Sort();
            Assert.Equal(expected, playing);
        }

        [Fact]
        public void LowHealthEntryPlaysOnlyTheAffectedUnitsNamedReactionAndReplays()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson().Replace("\"IntroClip\"", "\"Retreat\""));
            using var tables = LiveTables.Build(plan, cfg);
            var names = new PackRuleNames(plan.Schema, cfg, tables.Output.VerbIndexByName);
            using var loop = new FrameLoop<HostKernels>(pack, new HostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
            byte[] tlb = TestArenaHelper.BuildMinimalTlb(12, loop: false);
            using var world = new TimelineWorld(LibraryAssembler.Assemble(new[] { new LibraryPart { Name = "Retreat", Tlb = tlb } }, 60u, LibrarySettings.Default));
            using var players = new PlaybackTable(64, 4);
            using var tl = new TlBridgeState(world, players);
            BondConfig config = BondConfig.Default;
            config.InputDelay = 0;
            var bond = BondLoop.Create(config, tables.Tables);
            try
            {
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                driver.AddBridge(new TlHostBridge(tl));
                int unit = loop.Spawn(0), other = loop.Spawn(0);
                Assert.True(loop.World.Write(unit, (ushort)Intrinsic.Shield, 20));
                BondContext ctx = BondContext.Empty(0);
                ctx.Speaker = (uint)other;
                ctx.Target = (uint)unit;
                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes("WHEN event LowHealth starts THEN play_tl Retreat"), ref names, out ReactorDef def);
                Assert.True(parsed.Ok, parsed.Error + " at " + parsed.Position);
                int id = bond.DefineReactor(ref def);
                Assert.True(id >= 0);
                var arm = new BondCommand { Verb = (ushort)tables.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)id };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict);
                int starts = 0;
                void Tick(int frames)
                {
                    for (int i = 0; i < frames; i++)
                    {
                        driver.Tick();
                        foreach (Edge e in driver.ObservedEdges)
                            if (e.Kind == EdgeKind.ClipStart)
                            {
                                Assert.Equal((uint)unit, e.Slot);
                                Assert.Equal((ushort)1, e.Id);
                                starts++;
                            }
                    }
                }
                void Say(string verb, int amount, int frames = 3)
                {
                    var cmd = new BondCommand { Verb = (ushort)tables.VerbIndex(verb), Who = Who.MyTarget, Amount = amount, Presence = Has.Amount };
                    Assert.Equal(Verdict.Accepted, bond.Admit(ref cmd, ref ctx, 0, 10000, (uint)loop.Frame).Verdict);
                    Tick(frames);
                }
                int Health() => loop.Read(unit, (int)Intrinsic.Health);
                bool Low() => loop.Level(unit, (ushort)Event.LowHealth);
                Tick(2);
                Say("hit", 10);
                Assert.Equal(100, Health()); Assert.Equal(0, starts); // shield absorbed it
                Say("hit", 80);
                Assert.Equal(30, Health()); Assert.False(Low()); Assert.Equal(0, starts); // strict entry
                Say("hit", 1);
                Assert.Equal(29, Health()); Assert.True(Low()); Assert.Equal(1, starts);
                long fires = bond.Stats.Fires;
                Say("hit", 9, 20);
                Assert.Equal(20, Health()); Assert.True(Low()); Assert.Equal(1, starts); Assert.Equal(fires, bond.Stats.Fires);
                AssertPlaying(players, unit); // first reaction already ended
                Say("heal", 19);
                Assert.Equal(39, Health()); Assert.True(Low()); Assert.Equal(1, starts);
                Say("heal", 1);
                Assert.Equal(40, Health()); Assert.False(Low()); Assert.Equal(1, starts);
                uint before = (uint)loop.Frame;
                Say("hit", 11);
                Assert.Equal(29, Health()); Assert.True(Low()); Assert.Equal(2, starts);
                Assert.Equal(100, loop.Read(other, (int)Intrinsic.Health));
                AssertPlaying(players, other);
                uint end = (uint)loop.Frame;
                ulong digest = loop.LastDigest;
                string playback = Playbacks(tl);
                Assert.True(driver.TryGoBack(before, out uint back), driver.RefusedBy);
                Assert.Equal(before, back); Assert.Equal(40, Health()); Assert.False(Low());
                starts = 0;
                Tick((int)(end - before));
                Assert.Equal(1, starts); Assert.Equal(digest, loop.LastDigest); Assert.Equal(playback, Playbacks(tl));
            }
            finally { bond.Dispose(); }
        }

        [Fact]
        public void GrantCloseStopsOnlyItsInstanceAndRewindRestoresBothKeys()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var loop = new FrameLoop<HostKernels>(pack, new HostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
            using var world = new TimelineWorld(Library(1, 60, loop: true));
            using var players = new PlaybackTable(64, 4);
            using var tl = new TlBridgeState(world, players);
            BondConfig config = BondConfig.Default;
            config.InputDelay = 0;
            var bond = BondLoop.Create(config, tables.Tables);
            try
            {
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                driver.AddBridge(new TlHostBridge(tl));

                int entity = loop.Spawn(0);
                BondContext context = BondContext.Empty(0);
                context.Speaker = (uint)entity;
                var play = new BondCommand { Verb = (ushort)tables.VerbIndex("play_tl"), Who = Who.Me, Frames = 60, Presence = Has.Frames };
                AdmitResult first = bond.Admit(ref play, ref context, 0, 10000, 0);
                AdmitResult second = bond.Admit(ref play, ref context, 0, 10000, 0);
                Assert.Equal((Verdict.Accepted, 1u), (first.Verdict, first.FirstGrant));
                Assert.Equal((Verdict.Accepted, 2u), (second.Verdict, second.FirstGrant));
                driver.Tick();
                AssertPlaying(players, entity, (1, 1u), (1, 2u));

                Assert.Equal(Verdict.Accepted, bond.Close(first.FirstGrant, 0, 1).Verdict);
                driver.Tick();
                AssertPlaying(players, entity, (1, 2u));

                Assert.True(driver.TryGoBack(1, out uint restoredFrame), driver.RefusedBy);
                Assert.Equal(1u, restoredFrame);
                AssertPlaying(players, entity, (1, 1u), (1, 2u));
                driver.Tick();
                AssertPlaying(players, entity, (1, 2u));
            }
            finally
            {
                bond.Dispose();
            }
        }

        static PlaybackFlags FlagsOf(PlaybackTable players, int entity, ushort timeline)
        {
            PlaybackView view = players.View;
            Playback* run = view.RunOf(entity);
            for (int slot = 0; slot < view.SlotCountOf(entity); slot++)
                if (run[slot].Timeline == timeline) return run[slot].Flags;
            throw new InvalidOperationException("timeline " + timeline + " is not playing on " + entity);
        }

        [Fact]
        public void PauseAndReverseHoldForTheirFramesThenLetGoAndRewindExactly()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var loop = new FrameLoop<HostKernels>(pack, new HostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
            using var world = new TimelineWorld(Library(2, 600, loop: true));
            using var players = new PlaybackTable(64, 4);
            using var tl = new TlBridgeState(world, players);
            BondConfig config = BondConfig.Default;
            config.InputDelay = 0;
            var bond = BondLoop.Create(config, tables.Tables);
            try
            {
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                driver.AddBridge(new TlHostBridge(tl));
                int entity = loop.Spawn(0);
                BondContext context = BondContext.Empty(0);
                context.Speaker = (uint)entity;
                AdmitResult Say(string verb, int clip, int frames)
                {
                    var cmd = new BondCommand { Verb = (ushort)tables.VerbIndex(verb), Who = Who.Me, Amount = clip, Presence = Has.Amount };
                    if (frames > 0) { cmd.Frames = frames; cmd.Presence |= Has.Frames; }
                    return bond.Admit(ref cmd, ref context, 0, 10000, (uint)loop.Frame);
                }

                Assert.Equal(Verdict.Accepted, Say("play_tl", 1, 0).Verdict);
                Assert.Equal(Verdict.Accepted, Say("play_tl", 2, 0).Verdict);
                for (int i = 0; i < 3; i++) driver.Tick();
                uint pauseFrame = (uint)loop.Frame;
                Assert.Equal(Verdict.Accepted, Say("pause_tl", 1, 5).Verdict);
                Assert.Equal(Verdict.Accepted, Say("reverse_tl", 2, 8).Verdict);
                driver.Tick();
                Assert.Equal(PlaybackFlags.Paused, FlagsOf(players, entity, 1) & PlaybackFlags.Paused);
                Assert.Equal(PlaybackFlags.Reverse, FlagsOf(players, entity, 2) & PlaybackFlags.Reverse);

                for (int i = 0; i < 5; i++) driver.Tick();
                Assert.Equal(PlaybackFlags.None, FlagsOf(players, entity, 1) & PlaybackFlags.Paused);
                Assert.Equal(PlaybackFlags.Reverse, FlagsOf(players, entity, 2) & PlaybackFlags.Reverse);
                for (int i = 0; i < 3; i++) driver.Tick();
                Assert.Equal(PlaybackFlags.None, FlagsOf(players, entity, 2) & PlaybackFlags.Reverse);
                string straight = Playbacks(tl);
                uint end = (uint)loop.Frame;

                Assert.True(driver.TryGoBack(pauseFrame, out uint back), driver.RefusedBy);
                Assert.Equal(pauseFrame, back);
                while ((uint)loop.Frame < end) driver.Tick();
                Assert.Equal(straight, Playbacks(tl));

                Assert.Equal(Verdict.Accepted, Say("pause_tl", 1, 0).Verdict);
                driver.Tick();
                Assert.Equal(PlaybackFlags.Paused, FlagsOf(players, entity, 1) & PlaybackFlags.Paused);
                Assert.Equal(Verdict.Accepted, Say("resume_tl", 1, 0).Verdict);
                driver.Tick();
                Assert.Equal(PlaybackFlags.None, FlagsOf(players, entity, 1) & PlaybackFlags.Paused);
            }
            finally
            {
                bond.Dispose();
            }
        }

        static uint TickOf(PlaybackTable players, int entity, ushort timeline)
        {
            PlaybackView view = players.View;
            Playback* run = view.RunOf(entity);
            for (int slot = 0; slot < view.SlotCountOf(entity); slot++)
                if (run[slot].Timeline == timeline) return run[slot].Tick;
            throw new InvalidOperationException("timeline " + timeline + " is not playing on " + entity);
        }

        [Fact]
        public void SeekTakesTheClipAndTheFrameFromOneCommandOrRuleAndRewindsExactly()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var config = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var tables = LiveTables.Build(plan, config);
            var names = new PackRuleNames(plan.Schema, config, tables.Output.VerbIndexByName);
            using var loop = new FrameLoop<HostKernels>(pack, new HostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
            using var world = new TimelineWorld(Library(2, 600, loop: true));
            using var players = new PlaybackTable(64, 4);
            using var tl = new TlBridgeState(world, players);
            BondConfig bondConfig = BondConfig.Default;
            bondConfig.InputDelay = 0;
            var bond = BondLoop.Create(bondConfig, tables.Tables);
            try
            {
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                driver.AddBridge(new TlHostBridge(tl));
                int entity = loop.Spawn(0);
                BondContext context = BondContext.Empty(0);
                context.Speaker = (uint)entity;
                context.Target = (uint)entity;
                AdmitResult Say(string verb, int amount, int with = -1)
                {
                    var cmd = new BondCommand { Verb = (ushort)tables.VerbIndex(verb), Who = Who.Me, Amount = amount, Presence = Has.Amount };
                    if (with >= 0) { cmd.Arg0 = (uint)with; cmd.Presence |= Has.Arg0; }
                    return bond.Admit(ref cmd, ref context, 0, 10000, (uint)loop.Frame);
                }

                Assert.Equal(Verdict.Accepted, Say("play_tl", 1).Verdict);
                Assert.Equal(Verdict.Accepted, Say("play_tl", 2).Verdict);
                for (int i = 0; i < 5; i++) driver.Tick();
                uint before = TickOf(players, entity, 1);
                Assert.True(TickOf(players, entity, 2) < 40, "clip 2 is already past the frame the test seeks to");

                uint seekFrame = (uint)loop.Frame;
                Assert.Equal(Verdict.Accepted, Say("seek_tl", 2, 400).Verdict);
                driver.Tick();
                uint landed = TickOf(players, entity, 2);
                Assert.InRange(landed, 400u, 402u);
                Assert.Equal(before + 1, TickOf(players, entity, 1));
                Assert.NotEqual(Verdict.Accepted, Say("seek_tl", 2, 70000).Verdict);

                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes("WHEN value Health drops THEN seek_tl IntroClip with 300"), ref names, out ReactorDef def);
                Assert.True(parsed.Ok, parsed.Error + " at " + parsed.Position);
                ReactorDef boundary = def;
                boundary.E0.Arg0 = ushort.MaxValue;
                Assert.Equal(Reason.None, BondLoop.CheckEffect(ref tables.Tables, ref boundary.E0));
                boundary.E0.Arg0++;
                Assert.Equal(Reason.BadArgument, BondLoop.CheckEffect(ref tables.Tables, ref boundary.E0));
                Assert.Equal(-1, bond.DefineReactor(ref boundary));
                var text = new byte[256];
                TextResult written = RuleText.Write(ref def, text, ref names);
                Assert.True(written.Ok, written.Error.ToString());
                Assert.Equal("WHEN value Health drops THEN seek_tl IntroClip with 300", Encoding.UTF8.GetString(text, 0, written.Position));
                int id = bond.DefineReactor(ref def);
                Assert.True(id >= 0);
                var arm = new BondCommand { Verb = (ushort)tables.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)id };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref context, 0, 10000, (uint)loop.Frame).Verdict);
                for (int i = 0; i < 3; i++) driver.Tick();
                Assert.True(TickOf(players, entity, 1) < 300, "the rule fired before any hit");

                var hit = new BondCommand { Verb = (ushort)tables.VerbIndex("hit"), Who = Who.MyTarget, Amount = 10, Presence = Has.Amount };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref hit, ref context, 0, 10000, (uint)loop.Frame).Verdict);
                for (int i = 0; i < 4; i++) driver.Tick();
                Assert.InRange(TickOf(players, entity, 1), 300u, 305u);
                string straight = Playbacks(tl);
                uint end = (uint)loop.Frame;

                Assert.True(driver.TryGoBack(seekFrame, out uint back), driver.RefusedBy);
                Assert.Equal(seekFrame, back);
                Assert.True(TickOf(players, entity, 2) < 40, "rewind left clip 2 where the seek put it");
                while ((uint)loop.Frame < end) driver.Tick();
                Assert.Equal(straight, Playbacks(tl));
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Theory]
        [InlineData(0u, OpFlags.None)]
        [InlineData(0u, OpFlags.Undo)]
        [InlineData(17u, OpFlags.None)]
        public void StopWithoutGrantUndoStopsEveryInstanceOfTheTimeline(uint grant, OpFlags flags)
        {
            using var world = new TimelineWorld(Library(2, 60, loop: true));
            using var players = new PlaybackTable(4, 4);
            using var tl = new TlBridgeState(world, players);
            var host = new TlBondBridge(tl);
            const int entity = 1;
            var start = new BondOp { Kind = (OpKind)BondPorts.TlStart, A = 1 };
            host.Handle(ref start, entity);
            start.Grant = 17;
            host.Handle(ref start, entity);
            start.Grant = 0;
            start.A = 2;
            host.Handle(ref start, entity);
            tl.Advance(null);
            AssertPlaying(players, entity, (1, 0u), (1, 17u), (2, 0u));

            var stop = new BondOp { Kind = (OpKind)BondPorts.TlStop, A = 1, Grant = grant, Flags = flags };
            host.Handle(ref stop, entity);
            tl.Advance(null);
            AssertPlaying(players, entity, (2, 0u));

            stop.A = 0;
            host.Handle(ref stop, entity);
            tl.Advance(null);
            AssertPlaying(players, entity);
        }

        [Fact]
        public void EveryTimelineIdRaisesItsStartAndEndEdgesNotOnlyTheFirst64()
        {
            using var world = new TimelineWorld(Library(70, 4, loop: false));
            using var players = new PlaybackTable(8, 4);
            using var tl = new TlBridgeState(world, players, trackedEntities: 8);
            var edges = new List<Edge>();

            players.Start(1, 3);
            players.Start(1, 66);
            players.Start(2, 70);
            tl.Advance(edges);
            Assert.Equal("1:ClipStart:3 1:ClipStart:66 2:ClipStart:70", Edges(edges));

            var ends = new List<Edge>();
            for (int frame = 0; frame < 8; frame++)
            {
                edges.Clear();
                tl.Advance(edges);
                ends.AddRange(edges);
            }
            Assert.Equal("1:ClipEnd:3 1:ClipEnd:66 2:ClipEnd:70", Edges(ends));
        }

        [Fact]
        public void TimelinesThatFeedKindsRewindExactlyThroughThePlaybackImage()
        {
            using var world = new TimelineWorld(Library(12, 7, loop: false));
            using var players = new PlaybackTable(8, 4);
            using var kinds = new KindStore(world, players);
            using var tl = new TlBridgeState(world, players, trackedEntities: 8, snapshotWindow: 32);

            void Requests(uint frame)
            {
                if (frame == 1) { players.Start(5, 2); players.Start(1, 9); }
                if (frame == 3) players.Pause(1, 9);
                if (frame == 6) { players.Resume(1, 9); players.Start(5, 11); }
                if (frame == 8) players.Reverse(5, 11, true);
                if (frame == 10) players.Stop(5, 2);
            }

            var firstEdges = new string[20];
            var firstPlaybacks = new string[20];
            var edges = new List<Edge>();
            for (uint frame = 0; frame < 20; frame++)
            {
                tl.CaptureSnapshot(frame);
                Requests(frame);
                edges.Clear();
                tl.Advance(edges);
                firstEdges[frame] = Edges(edges);
                firstPlaybacks[frame] = Playbacks(tl);
            }
            Assert.Equal("1:ClipStart:9 5:ClipStart:2", firstEdges[1]);
            Assert.Contains("ClipEnd:9", string.Join(" ", firstEdges));

            Assert.True(tl.CanRewind);
            Assert.True(tl.RestoreSnapshot(4));
            for (uint frame = 4; frame < 20; frame++)
            {
                tl.CaptureSnapshot(frame);
                Requests(frame);
                edges.Clear();
                tl.Advance(edges);
                Assert.Equal(firstEdges[frame], Edges(edges));
                Assert.Equal(firstPlaybacks[frame], Playbacks(tl));
            }

            Assert.False(tl.RestoreSnapshot(40));
            tl.Dispose();
            Assert.False(tl.CanRewind);
        }

        [Fact]
        public void ReadingEdgesKeepsTlsHorizonOnAndGivesTheSameEdgesAsATableWithout()
        {
            var parts = new LibraryPart[12];
            for (int i = 0; i < parts.Length; i++)
                parts[i] = new LibraryPart { Name = "Clip" + i.ToString("D3"), Tlb = TestArenaHelper.BuildMinimalTlb((uint)(3 + i * 5), loop: i % 4 == 0) };
            byte[] library = LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);
            using var world = new TimelineWorld(library);
            using var lazy = new PlaybackTable(16, 4, 255);
            using var lazyKinds = new KindStore(world, lazy);
            using var eager = new PlaybackTable(16, 4, 0);
            using var eagerKinds = new KindStore(world, eager);
            using var tlLazy = new TlBridgeState(world, lazy, trackedEntities: 16);
            using var tlEager = new TlBridgeState(world, eager, trackedEntities: 16);
            var lazyEdges = new List<Edge>();
            var eagerEdges = new List<Edge>();
            var seen = 0;
            uint seed = 12345;
            for (uint frame = 0; frame < 400; frame++)
            {
                seed = seed * 1664525u + 1013904223u;
                if ((seed >> 29) < 3)
                {
                    int entity = (int)((seed >> 8) % 16);
                    ushort timeline = (ushort)(1 + (seed >> 16) % 12);
                    if ((seed & 1) == 0) { lazy.Start(entity, timeline); eager.Start(entity, timeline); }
                    else { lazy.Stop(entity, timeline); eager.Stop(entity, timeline); }
                }
                tlLazy.CaptureSnapshot(frame);
                tlEager.CaptureSnapshot(frame);
                lazyEdges.Clear();
                eagerEdges.Clear();
                tlLazy.Advance(lazyEdges);
                tlEager.Advance(eagerEdges);
                Assert.Equal(Edges(eagerEdges), Edges(lazyEdges));
                seen += lazyEdges.Count;
            }
            Assert.True(seen > 20, "only " + seen + " edges");
            Assert.NotEqual(0, lazy.HorizonLimit);
        }

        [Fact]
        public void RewindThenReplayGivesTheSameEdgesAndPlaybacksEveryFrame()
        {
            using var world = new TimelineWorld(Library(80, 9, loop: false));
            using var players = new PlaybackTable(8, 4);
            using var tl = new TlBridgeState(world, players, trackedEntities: 8, snapshotWindow: 64);

            void Requests(uint frame)
            {
                if (frame == 1) { players.Start(0, 2); players.Start(0, 65); players.Start(3, 79); }
                if (frame == 3) players.Pause(0, 65);
                if (frame == 4) players.SetSpeed(3, 79, 24);
                if (frame == 7) { players.Resume(0, 65); players.Seek(0, 2, 1); }
                if (frame == 9) players.Reverse(3, 79, true);
                if (frame == 12) players.Start(6, 70);
            }

            var firstEdges = new string[24];
            var firstPlaybacks = new string[24];
            var edges = new List<Edge>();
            for (uint frame = 0; frame < 24; frame++)
            {
                tl.CaptureSnapshot(frame);
                Requests(frame);
                edges.Clear();
                tl.Advance(edges);
                firstEdges[frame] = Edges(edges);
                firstPlaybacks[frame] = Playbacks(tl);
            }
            Assert.Contains("ClipStart:65", firstEdges[1]);
            Assert.Contains("ClipEnd:79", string.Join(" ", firstEdges));

            Assert.True(tl.CanRewind);
            Assert.True(tl.RestoreSnapshot(5));
            for (uint frame = 5; frame < 24; frame++)
            {
                tl.CaptureSnapshot(frame);
                Requests(frame);
                edges.Clear();
                tl.Advance(edges);
                Assert.Equal(firstEdges[frame], Edges(edges));
                Assert.Equal(firstPlaybacks[frame], Playbacks(tl));
            }
        }
    }
}
