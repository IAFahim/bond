using System;
using System.Collections.Generic;
using Bond;
using Bond.Author;
using Bond.Gen;
using Sv.Bond;
using Tl;
using Xunit;
using LegoKernels = Sv.Kernels.Lego.HostKernels;
using SvFrameLoop = Sv.Host.FrameLoop<Sv.Kernels.Lego.HostKernels>;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public unsafe class TlBridgeLawTests
    {
        static readonly ushort[] Speeds = { 16, 8, 32, 0, 48 };

        [Fact]
        public void AdvanceEdgesAndRestoresMatchThePlayingSetsBeforeAndAfter()
        {
            int checkedSteps = 0;
            for (int seed = 1; seed <= 160; seed++)
                checkedSteps += Play(seed);
            Assert.True(checkedSteps > 15000, checkedSteps + " checked steps");
        }

        [Fact]
        public void ASessionWithATimelineBridgeRewindsToItsFirstFrameAndReplaysIt()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            BondConfig config = BondConfig.Default;
            config.InputDelay = 0;
            var bond = BondLoop.Create(config, live.Tables);
            try
            {
                using var world = new TimelineWorld(TestArenaHelper.BuildMinimalLibrary(2, 40));
                using var players = new PlaybackTable(8, 2);
                using var tl = new TlBridgeState(world, players, 8, 16);
                using var loop = new SvFrameLoop(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<LegoKernels, NoHostOpHandler>(bond, loop, default, tl: tl, packHash: live.Output.PackHash);
                players.Start(3, 1, 0);
                string tlAtFirstFrame = Fingerprint(players, 8);
                while (bond.NextFrame < 12)
                    session.Tick();
                ulong bondBefore = bond.StateHash();
                ulong svBefore = loop.LastDigest;
                string tlBefore = Fingerprint(players, 8);
                Assert.NotEqual(tlAtFirstFrame, tlBefore);

                Assert.True(session.Rewind(0), "frame 0 was captured before the timeline table's first tick");
                while (bond.NextFrame < 12)
                    session.Tick();
                Assert.Equal(bondBefore, bond.StateHash());
                Assert.Equal(svBefore, loop.LastDigest);
                Assert.Equal(tlBefore, Fingerprint(players, 8));
            }
            finally
            {
                bond.Dispose();
            }
        }

        static int Play(int seed)
        {
            var random = new Random(seed);
            int timelines = 1 + random.Next(8);
            int entities = new[] { 1, 2, 7, 70 }[random.Next(4)];
            int slotsPerEntity = new[] { 1, 2, 4 }[random.Next(3)];
            int window = 8 << random.Next(2);
            var parts = new LibraryPart[timelines];
            for (int t = 0; t < timelines; t++)
                parts[t] = new LibraryPart
                {
                    Name = "Law" + t.ToString("D2"),
                    Tlb = TestArenaHelper.BuildMinimalTlb((uint)(2 + random.Next(30)), loop: random.Next(3) != 0),
                };
            byte[] library = LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);

            using var world = new TimelineWorld(library);
            using var silentWorld = new TimelineWorld(library);
            using var players = new PlaybackTable(entities, slotsPerEntity);
            using var silentPlayers = new PlaybackTable(entities, slotsPerEntity);
            using var bridge = new TlBridgeState(world, players, entities, window);
            using var silent = new TlBridgeState(silentWorld, silentPlayers, entities, window);
            var edges = new List<Edge>();
            var history = new Dictionary<uint, string>();
            uint frame = 0;
            int steps = 0;
            for (int turn = 0; turn < 200; turn++)
            {
                string where = "seed " + seed + " turn " + turn + " timelines " + timelines + " entities " + entities + " slots " + slotsPerEntity;
                int action = random.Next(100);
                if (action < 30)
                {
                    int op = random.Next(9);
                    int entity = random.Next(entities);
                    ushort timeline = (ushort)(1 + random.Next(timelines));
                    ushort tick = (ushort)random.Next(40);
                    ushort speed = Speeds[random.Next(Speeds.Length)];
                    bool reverse = random.Next(2) == 0;
                    foreach (var table in new[] { players, silentPlayers })
                    {
                        switch (op)
                        {
                            case 0: case 1: table.Start(entity, timeline, tick); break;
                            case 2: table.Stop(entity, timeline); break;
                            case 3: table.StopAll(entity); break;
                            case 4: table.Pause(entity, timeline); break;
                            case 5: table.Resume(entity, timeline); break;
                            case 6: table.Seek(entity, timeline, tick); break;
                            case 7: table.Reverse(entity, timeline, reverse); break;
                            case 8: table.SetSpeed(entity, timeline, speed); break;
                        }
                    }
                }
                else if (action < 34)
                {
                    ushort timeline = (ushort)(1 + random.Next(timelines));
                    for (int entity = 0; entity < entities; entity++)
                    {
                        players.Start(entity, timeline, 0);
                        silentPlayers.Start(entity, timeline, 0);
                    }
                }
                else if (action < 44)
                {
                    bridge.CaptureSnapshot(frame);
                    silent.CaptureSnapshot(frame);
                    history[frame] = Fingerprint(players, entities);
                }
                else if (action < 50 && history.Count > 0)
                {
                    uint target = frame - (uint)random.Next(Math.Min((int)frame + 1, window + 4));
                    bool kept = history.TryGetValue(target, out string saved) && Latest(history, target, window);
                    Assert.True(kept == bridge.RestoreSnapshot(target), where + " restore " + target);
                    Assert.True(kept == silent.RestoreSnapshot(target), where + " silent restore " + target);
                    if (kept)
                    {
                        Assert.True(saved == Fingerprint(players, entities), where + " state after restore " + target);
                        Assert.True(saved == Fingerprint(silentPlayers, entities), where + " silent state after restore " + target);
                    }
                }
                else
                {
                    var before = PlayingSets(players, entities);
                    edges.Clear();
                    bridge.Advance(edges);
                    silent.Advance(null);
                    var after = PlayingSets(players, entities);
                    var expected = new List<(uint, ushort, EdgeKind)>();
                    for (int e = 0; e < entities; e++)
                    {
                        var changed = new SortedSet<ushort>(after[e]);
                        changed.SymmetricExceptWith(before[e]);
                        foreach (ushort t in changed)
                            expected.Add(((uint)e, t, after[e].Contains(t) ? EdgeKind.ClipStart : EdgeKind.ClipEnd));
                    }
                    var actual = edges.ConvertAll(edge => (edge.Slot, edge.Id, edge.Kind));
                    Assert.True(System.Linq.Enumerable.SequenceEqual(expected, actual),
                        where + " edges expected " + Show(expected) + " got " + Show(actual));
                    Assert.All(edges, edge => Assert.Equal(BondIds.NoSlot, edge.Other));
                    Assert.True(Fingerprint(players, entities) == Fingerprint(silentPlayers, entities), where + " silent twin differs");
                    frame++;
                    steps++;
                }
            }
            return steps;
        }

        static SortedSet<ushort>[] PlayingSets(PlaybackTable players, int entities)
        {
            PlaybackView view = players.SystemView;
            var sets = new SortedSet<ushort>[entities];
            for (int e = 0; e < entities; e++)
            {
                sets[e] = new SortedSet<ushort>();
                Playback* run = view.RunOf(e);
                for (int s = 0; s < view.CountOf(e); s++)
                    if (run[s].Timeline != 0 && (run[s].Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0)
                        sets[e].Add(run[s].Timeline);
            }
            return sets;
        }

        static string Fingerprint(PlaybackTable players, int entities)
        {
            PlaybackView view = players.SystemView;
            var text = new System.Text.StringBuilder();
            for (int e = 0; e < entities; e++)
            {
                int count = view.CountOf(e);
                text.Append(e).Append(':').Append(count);
                Playback* run = view.RunOf(e);
                for (int s = 0; s < count; s++)
                {
                    Playback p = run[s];
                    text.Append('[').Append(p.Timeline).Append(',').Append(view.TickOf(run + s)).Append(',').Append(p.Channel)
                        .Append(',').Append((int)p.Flags).Append(',').Append(p.Rate).Append(',').Append(p.Phase)
                        .Append(',').Append(players.InstanceKeyOf(e, s)).Append(']');
                }
                text.Append(';');
            }
            return text.ToString();
        }

        static bool Latest(Dictionary<uint, string> history, uint target, int window)
        {
            foreach (uint frame in history.Keys)
                if (frame > target && frame % (uint)window == target % (uint)window) return false;
            return true;
        }

        static string Show(List<(uint Slot, ushort Id, EdgeKind Kind)> edges)
            => string.Join(",", edges.ConvertAll(e => e.Slot + ":" + e.Id + ":" + e.Kind));
    }
}
