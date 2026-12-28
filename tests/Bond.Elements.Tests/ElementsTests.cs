using System;
using System.Collections.Generic;
using System.IO;
using Py;
using Xunit;

namespace Bond.Elements.Tests
{
    static class Packs
    {
        public static readonly string Dir = Find();
        public static readonly string Law = File.ReadAllText(Path.Combine(Dir, "elements.sv.json"));
        public static List<ElementsMaterial> Materials() => ElementsJson.Materials(File.ReadAllText(Path.Combine(Dir, "materials.json")));
        public static ElementsTuning Tuning() => ElementsJson.Tuning(File.ReadAllText(Path.Combine(Dir, "glue.json")));
        public static ElementsScene Scene() => ElementsJson.Scene(File.ReadAllText(Path.Combine(Dir, "scene.json")));

        public static ElementsScene Empty(float windX = 4f)
        {
            var scene = new ElementsScene { GridPower = 6, GridX = -16f, GridZ = -16f, GridSize = 32f, GroundHalfSize = 16f, Gravity = new V3(0f, -9.81f, 0f) };
            if (windX != 0f) scene.Wind.Add(new WindVolume { Region = new Aabb(new V3(-16f, -1f, -16f), new V3(16f, 12f, 16f)), Velocity = new V3(windX, 0f, 0f), Drag = 0.4f, Filter = Filter.Default });
            return scene;
        }

        public static ElementsThing Tile(string name, string material, float x, float z) =>
            new ElementsThing { Name = name, Group = material, Material = material, Position = new V3(x, 0.05f, z), HalfSize = new V3(0.5f, 0.05f, 0.5f) };

        public static ElementsThing Post(string name, string material, float x, float z) =>
            new ElementsThing { Name = name, Group = material, Material = material, Position = new V3(x, 0.6f, z), HalfSize = new V3(0.1f, 0.5f, 0.1f), Solid = true };

        public static ElementsThing Crate(string name, float x, float z) =>
            new ElementsThing { Name = name, Group = "crate", Material = "wood", Position = new V3(x, 0.5f, z), HalfSize = new V3(0.4f, 0.4f, 0.4f), Body = ElementsBody.Dynamic, Mass = 20f };

        public static ElementsCommand Say(int frame, string verb, string target, int amount) => new ElementsCommand { Frame = frame, Verb = verb, Target = target, Amount = amount };

        public static ElementsSession Open(ElementsScene scene) => new ElementsSession(Law, Materials(), Tuning(), scene);

        public static int FirstFrame(ElementsSession s, string name, int eventIndex, int frames)
        {
            int row = s.RowOf(name);
            for (int f = 0; f < frames; f++)
            {
                s.Tick();
                if (s.Level(row, eventIndex)) return (int)s.Frame;
            }

            return -1;
        }

        static string Find()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 10 && dir != null; i++)
            {
                string candidate = Path.Combine(dir, "packs", "elements");
                if (File.Exists(Path.Combine(candidate, "elements.sv.json"))) return candidate;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }

            throw new DirectoryNotFoundException("packs/elements");
        }
    }

    [Collection("Gi worlds")]
    public class LawTests
    {
        [Fact]
        public void HeatSpreadUsesTheSameBudgetAsTheSession()
        {
            var scene = Packs.Scene();
            var tuning = Packs.Tuning();
            var spread = new ElementsHeatSpread { Neighbours = 4, Share = 0.25f, Decay = 1f };
            tuning.HeatSpread = spread;
            Assert.Throws<ArgumentException>(() => ElementsSession.ValidateHeatSpread(tuning, scene));
            Assert.Throws<ArgumentException>(() => new ElementsSession(Packs.Law, Packs.Materials(), tuning, scene));
            spread.Share = 0.125f;
            spread.Decay = 0.25f;
            spread.WindPerMps = 0.0625f;
            ElementsSession.ValidateHeatSpread(tuning, scene);
            using var session = new ElementsSession(Packs.Law, Packs.Materials(), tuning, scene);
            session.Tick();
            spread.Decay = 0.25f + 0.25f / 65536f;
            ElementsSession.ValidateHeatSpread(tuning, scene);
            spread.Decay = 0.25f + 1f / 65536f;
            Assert.Throws<ArgumentException>(() => ElementsSession.ValidateHeatSpread(tuning, scene));
            Assert.Throws<ArgumentException>(() => new ElementsSession(Packs.Law, Packs.Materials(), tuning, scene));
        }

        [Fact]
        public void EveryMaterialBecomesATemplate()
        {
            var materials = Packs.Materials();
            using var pack = ElementsPack.Compose(Packs.Law, materials).Compile();
            foreach (var m in materials) Assert.True(pack.Template(m.Name) >= 0);
            Assert.Equal(7, materials.Count);
        }

        [Fact]
        public void AFlameIgnitesDryGrassNextToIt()
        {
            var scene = Packs.Empty();
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Things.Add(Packs.Tile("grass", "grass", 1f, 0f));
            scene.Script.Add(Packs.Say(1, "light", "torch", 600));
            using var s = Packs.Open(scene);
            int lit = Packs.FirstFrame(s, "grass", s.Ids.OnFire, 400);
            Assert.InRange(lit, 2, 400);
        }

        static (int East, int West) Race(ElementsTuning tuning)
        {
            var scene = Packs.Empty(4f);
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Things.Add(Packs.Tile("east", "grass", 1f, 0f));
            scene.Things.Add(Packs.Tile("west", "grass", -1f, 0f));
            scene.Script.Add(Packs.Say(1, "light", "torch", 600));
            using var s = new ElementsSession(Packs.Law, Packs.Materials(), tuning, scene);
            int east = -1, west = -1;
            for (int f = 0; f < 900 && (east < 0 || west < 0); f++)
            {
                s.Tick();
                if (east < 0 && s.Level(s.RowOf("east"), s.Ids.OnFire)) east = f;
                if (west < 0 && s.Level(s.RowOf("west"), s.Ids.OnFire)) west = f;
            }

            return (east, west);
        }

        [Fact]
        public void FireSpreadsFasterDownwindThanUpwind()
        {
            var (east, west) = Race(Packs.Tuning());
            Assert.True(east > 0);
            Assert.True(west < 0 || west > east * 2, "east lit at " + east + ", west at " + west);
        }

        [Fact]
        public void WithoutHeatSpreadTheFlameLeansDownwind()
        {
            var tuning = Packs.Tuning();
            tuning.HeatSpread = null;
            tuning.HeatStamp = new ElementsStamp { Radius = 4, Value = 100, Per = 100 };
            tuning.DownwindSeconds = 0.15f;
            var (east, west) = Race(tuning);
            Assert.True(east > 0);
            Assert.True(west < 0 || west > east * 2, "east lit at " + east + ", west at " + west);
        }

        [Fact]
        public void SpreadingHeatDoesNotEnterWetCells()
        {
            var tuning = Packs.Tuning();
            tuning.WetStamp = new ElementsStamp { Radius = 2, Value = 100, Per = 50 };
            var scene = Packs.Empty(0f);
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Things.Add(Packs.Tile("pond", "water", 1.5f, 0f));
            scene.Script.Add(Packs.Say(1, "light", "torch", 600));
            using var s = new ElementsSession(Packs.Law, Packs.Materials(), tuning, scene);
            s.Run(60);
            Assert.True(s.Level(s.RowOf("torch"), s.Ids.OnFire));
            Assert.True(s.FieldAt(ElementsSession.WetLayer, 35, 32) >= tuning.HeatSpread.WetBlocks);
            Assert.Equal(0, s.FieldAt(ElementsSession.HeatLayer, 35, 32));
            Assert.True(s.FieldAt(ElementsSession.HeatLayer, 29, 32) > 0);
        }

        [Fact]
        public void AWetThingRefusesToIgnite()
        {
            var scene = Packs.Empty();
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Things.Add(Packs.Tile("dry", "grass", 1f, 0f));
            scene.Things.Add(Packs.Tile("soaked", "grass", 0f, 1f));
            scene.Script.Add(Packs.Say(0, "splash", "soaked", 900));
            scene.Script.Add(Packs.Say(1, "light", "torch", 600));
            using var s = Packs.Open(scene);
            s.Run(400);
            Assert.True(s.Level(s.RowOf("dry"), s.Ids.OnFire) || s.Level(s.RowOf("dry"), s.Ids.BurnedOut));
            Assert.False(s.Level(s.RowOf("soaked"), s.Ids.OnFire));
            Assert.True(s.Lane(s.RowOf("soaked"), s.Ids.Wet) > 0);
            Assert.True(s.Lane(s.RowOf("soaked"), s.Ids.Heat) >= s.Lane(s.RowOf("soaked"), s.Pack.Lane("IgniteAt")));
        }

        [Fact]
        public void WaterPutsOutAFire()
        {
            var scene = Packs.Empty(0f);
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Script.Add(Packs.Say(1, "light", "torch", 600));
            scene.Script.Add(Packs.Say(60, "splash", "torch", 500));
            using var s = Packs.Open(scene);
            int row = s.RowOf("torch");
            bool wasBurning = false, wentOut = false;
            for (int f = 0; f < 120; f++)
            {
                s.Tick();
                wasBurning |= s.Level(row, s.Ids.OnFire);
                wentOut |= s.Level(row, s.Ids.Extinguished);
            }

            Assert.True(wasBurning);
            Assert.True(wentOut);
            Assert.False(s.Level(row, s.Ids.OnFire));
            Assert.True(s.Lane(row, s.Ids.Fuel) > 0);
        }

        [Fact]
        public void FuelRunsOutAndTheThingBurnsOut()
        {
            var scene = Packs.Empty(0f);
            scene.Things.Add(Packs.Tile("grass", "grass", 0f, 0f));
            scene.Script.Add(Packs.Say(1, "light", "grass", 900));
            using var s = Packs.Open(scene);
            int fuel = Packs.Materials().Find(m => m.Name == "grass").Fuel;
            int burnt = Packs.FirstFrame(s, "grass", s.Ids.BurnedOut, fuel + 60);
            Assert.InRange(burnt, fuel, fuel + 10);
            Assert.False(s.Level(s.RowOf("grass"), s.Ids.OnFire));
        }

        [Fact]
        public void HeatMeltsIceAndRestoresItsPhysicsMaterial()
        {
            var scene = Packs.Empty(0f);
            scene.Things.Add(Packs.Tile("ice", "ice", 0f, 0f));
            scene.Script.Add(Packs.Say(5, "light", "ice", 600));
            using var s = Packs.Open(scene);
            int id = s.BodyOf(0);
            ushort original = s.Py.Bodies[id].Material;
            s.Run(4);
            Assert.True(s.Level(0, s.Ids.Frozen));
            Assert.NotEqual(0u, s.Py.Bodies[id].Mode & Modes.Frozen);
            Assert.Equal(Packs.Tuning().FrozenFriction, s.Py.Materials[s.Py.Bodies[id].Material].Friction);
            s.Run(2);
            Assert.True(s.Level(0, s.Ids.Thawed));
            Assert.Equal(0u, s.Py.Bodies[id].Mode & Modes.Frozen);
            Assert.Equal(original, s.Py.Bodies[id].Material);
            Assert.False(s.Level(0, s.Ids.OnFire));
        }

        [Fact]
        public void WetConductionEndsWhenTheLinkDries()
        {
            var scene = Packs.Empty(0f);
            scene.Things.Add(Packs.Tile("left", "metal", 0f, 0f));
            scene.Things.Add(Packs.Tile("link", "cloth", 2f, 0f));
            scene.Things.Add(Packs.Tile("right", "metal", 4f, 0f));
            scene.Script.Add(Packs.Say(0, "strike", "left", 50));
            scene.Script.Add(Packs.Say(8, "splash", "link", 5));
            scene.Script.Add(Packs.Say(16, "light", "link", 600));
            var materials = Packs.Materials();
            materials.Find(m => m.Name == "cloth").ConductsWhenWet = true;
            using var s = new ElementsSession(Packs.Law, materials, Packs.Tuning(), scene);
            int right = s.RowOf("right");
            s.Run(6);
            Assert.False(s.Level(right, s.Ids.Charged));
            s.Run(8);
            Assert.True(s.Level(right, s.Ids.Charged));
            s.Run(16);
            Assert.True(s.Level(s.RowOf("left"), s.Ids.Charged));
            Assert.False(s.Level(right, s.Ids.Charged));
            ulong end = s.Digest();
            s.RewindAndReplay(5);
            Assert.Equal(end, s.Digest());
        }

        [Fact]
        public void ColdFreezesAWetCrateAndFireThawsIt()
        {
            var scene = Packs.Empty(0f);
            scene.Things.Add(new ElementsThing { Name = "ice.a", Group = "ice", Material = "ice", Position = new V3(1.2f, 0.5f, 0f), HalfSize = new V3(0.45f, 0.45f, 0.45f), Solid = true });
            scene.Things.Add(new ElementsThing { Name = "ice.b", Group = "ice", Material = "ice", Position = new V3(2.2f, 0.5f, 0f), HalfSize = new V3(0.45f, 0.45f, 0.45f), Solid = true });
            scene.Things.Add(Packs.Crate("crate", 0f, 0f));
            scene.Things.Add(Packs.Post("torch.w", "wood", -0.7f, 0f));
            scene.Things.Add(Packs.Post("torch.n", "wood", 0f, 0.7f));
            scene.Things.Add(Packs.Post("torch.s", "wood", 0f, -0.7f));
            scene.Script.Add(Packs.Say(0, "splash", "crate", 300));
            scene.Script.Add(Packs.Say(200, "light", "torch.w", 1500));
            scene.Script.Add(Packs.Say(200, "light", "torch.n", 1500));
            scene.Script.Add(Packs.Say(200, "light", "torch.s", 1500));
            using var s = Packs.Open(scene);
            int row = s.RowOf("crate");
            int frozenAt = -1, thawedAt = -1;
            for (int f = 0; f < 600; f++)
            {
                s.Tick();
                if (frozenAt < 0 && s.Level(row, s.Ids.Frozen)) frozenAt = f;
                if (frozenAt >= 0 && thawedAt < 0 && s.Level(row, s.Ids.Thawed)) thawedAt = f;
            }

            Assert.InRange(frozenAt, 1, 199);
            Assert.True(thawedAt > 200, "thawed at " + thawedAt);
            Assert.False(s.Level(row, s.Ids.Frozen));
        }

        [Fact]
        public void ChargeRunsAlongMetalIntoWaterAndStopsWithTheStrike()
        {
            var scene = Packs.Empty(0f);
            for (int i = 0; i < 4; i++) scene.Things.Add(Packs.Post("post." + i, "metal", i * 2f, 0f));
            scene.Things.Add(Packs.Tile("water", "water", 8f, 0f));
            scene.Things.Add(Packs.Tile("dry", "grass", 3f, 3f));
            scene.Script.Add(Packs.Say(5, "strike", "post.0", 40));
            using var s = Packs.Open(scene);
            s.Run(30);
            for (int i = 0; i < 4; i++) Assert.True(s.Level(s.RowOf("post." + i), s.Ids.Charged), "post " + i);
            Assert.True(s.Level(s.RowOf("water"), s.Ids.Charged));
            Assert.False(s.Level(s.RowOf("dry"), s.Ids.Charged));
            s.Run(40);
            for (int i = 0; i < 4; i++) Assert.Equal(0, s.Lane(s.RowOf("post." + i), s.Ids.Charge));
            Assert.Equal(0, s.Lane(s.RowOf("water"), s.Ids.Charge));
        }

        [Fact]
        public void ContactWithThePondSoaksABodyWhoseCentreIsAboveTheSurface()
        {
            var scene = Packs.Empty(0f);
            scene.Water.Add(new WaterVolume { Region = new Aabb(new V3(-2f, -2f, -2f), new V3(2f, 0.4f, 2f)), Up = new V3(0f, 1f, 0f), Surface = 0.3f, Density = 600f, Filter = Filter.Default });
            scene.Things.Add(Packs.Crate("edge", 2.2f, 0f));
            scene.Things.Add(Packs.Crate("dry", 3.4f, 0f));
            using var s = Packs.Open(scene);
            s.Tick();
            Assert.True(s.Lane(s.RowOf("edge"), s.Ids.Wet) > 0);
            Assert.Equal(0, s.Lane(s.RowOf("dry"), s.Ids.Wet));
        }

        [Fact]
        public void ZeroHeatReachLeavesTheTorchBurningAlone()
        {
            var tuning = Packs.Tuning();
            tuning.HeatStamp.Radius = 0;
            using var s = new ElementsSession(Packs.Law, Packs.Materials(), tuning, Packs.Scene());
            s.Run(300);
            Assert.True(s.Level(s.RowOf("torch"), s.Ids.OnFire));
            for (int r = 0; r < s.Count; r++)
                if (s.GroupOf(r) == "grass") Assert.Equal(0, s.FlagsOf(r) & (ElementsSession.Burning | ElementsSession.Charred));
        }

        [Fact]
        public void AShortHistoryRefusesOnlyExpiredFrames()
        {
            var tuning = Packs.Tuning();
            tuning.HistoryFrames = 5;
            using var s = new ElementsSession(Packs.Law, Packs.Materials(), tuning, Packs.Scene());
            s.Run(15);
            ulong end = s.Digest();
            Assert.False(s.CanRewind(9));
            Assert.Throws<InvalidOperationException>(() => s.Rewind(9));
            s.RewindAndReplay(10);
            Assert.Equal(end, s.Digest());
        }

        [Fact]
        public void AFloatingThingGetsWet()
        {
            var scene = Packs.Empty(0f);
            scene.Water.Add(new WaterVolume { Region = new Aabb(new V3(-2f, -2f, -2f), new V3(2f, 0.4f, 2f)), Up = new V3(0f, 1f, 0f), Surface = 0.3f, Density = 600f, LinearDrag = 2f, AngularDrag = 1f, Filter = Filter.Default });
            scene.Things.Add(new ElementsThing { Name = "drift", Group = "crate", Material = "wood", Position = new V3(0f, 0.2f, 0f), HalfSize = new V3(0.3f, 0.3f, 0.3f), Body = ElementsBody.Dynamic, Mass = 6f });
            using var s = Packs.Open(scene);
            s.Run(20);
            Assert.True(s.Lane(s.RowOf("drift"), s.Ids.Wet) > 0);
        }
    }

    [Collection("Gi worlds")]
    public class SceneTests
    {
        const string PinnedDigest = "8fc2ff71579cbd77";

        [Fact]
        public void TheSceneShowsEveryLaw()
        {
            using var s = Packs.Open(Packs.Scene());
            bool frostyFroze = false, frostyThawed = false, soakedBurnt = false, fenceCharged = false, waterCharged = false;
            for (int f = 0; f < 900; f++)
            {
                s.Tick();
                frostyFroze |= s.Level(s.RowOf("crate.frosty"), s.Ids.Frozen);
                frostyThawed |= frostyFroze && s.Level(s.RowOf("crate.frosty"), s.Ids.Thawed);
                soakedBurnt |= s.Level(s.RowOf("crate.soaked"), s.Ids.OnFire);
                fenceCharged |= s.Level(s.RowOf("fence.5"), s.Ids.Charged);
                waterCharged |= s.Level(s.RowOf("pond.0.9"), s.Ids.Charged);
            }

            Assert.True(frostyFroze);
            Assert.True(frostyThawed);
            Assert.False(soakedBurnt);
            Assert.True(fenceCharged);
            Assert.True(waterCharged);
            for (int z = 0; z < 8; z++) Assert.False(s.Level(s.RowOf("grass.19." + z), s.Ids.BurnedOut), "shore grass 19." + z);
            Assert.True(s.Level(s.RowOf("grass.18.4"), s.Ids.BurnedOut) || s.Level(s.RowOf("grass.17.4"), s.Ids.BurnedOut));
            Assert.Equal(0, s.AdmitRefusals);
        }

        [Fact]
        public void TheSceneDigestIsPinned()
        {
            using var s = Packs.Open(Packs.Scene());
            s.Run(600);
            ulong digest = s.Digest();
            Assert.Equal(PinnedDigest, digest.ToString("x16"));
            using var again = Packs.Open(Packs.Scene());
            again.Run(600);
            Assert.Equal(digest, again.Digest());
        }

        [Fact]
        public void RewindAndReplayMatchEveryFrame()
        {
            using var s = Packs.Open(Packs.Scene());
            var digests = new ulong[481];
            for (int f = 0; f < 480; f++)
            {
                s.Tick();
                digests[s.Frame] = s.Digest();
            }

            s.Rewind(420);
            for (uint f = 420; f < 480; f++)
            {
                s.Tick();
                Assert.Equal(digests[s.Frame].ToString("x16"), s.Digest().ToString("x16"));
            }

        }

        [Fact]
        public void ADeepRewindReplaysToTheSameDigest()
        {
            using var s = Packs.Open(Packs.Scene());
            s.Run(480);
            ulong end = s.Digest();
            s.RewindAndReplay(390);
            Assert.Equal(end.ToString("x16"), s.Digest().ToString("x16"));
        }

        [Fact]
        public void RewindToZeroRestoresSpawnsAndReplaysTheScriptOnce()
        {
            var scene = Packs.Scene();
            using var s = Packs.Open(scene);
            ulong start = s.Digest();
            s.Run(60);
            ulong end = s.Digest();
            s.Rewind(0);
            Assert.Equal(scene.Things.Count, s.Sv.Count);
            Assert.Equal(start, s.Digest());
            s.Run(60);
            Assert.Equal(end, s.Digest());
            Assert.Equal(0, s.AdmitRefusals);
            Assert.Equal(0L, s.Sv.Dropped);
        }

        [Fact]
        public void RewindRestoresTheGridClockAndItsPublishedState()
        {
            using var s = Packs.Open(Packs.Scene());
            s.Run(150);
            int tick = Gi.World.Tick(s.GiWorldId);
            byte[] image = new byte[Gi.World.SnapshotSize(s.GiWorldId)];
            Assert.True(Gi.World.TrySnapshot(s.GiWorldId, image, out _));
            s.Run(60);
            s.Rewind(150);
            Assert.Equal(tick, Gi.World.Tick(s.GiWorldId));
            byte[] restored = new byte[Gi.World.SnapshotSize(s.GiWorldId)];
            Assert.True(Gi.World.TrySnapshot(s.GiWorldId, restored, out _));
            Assert.Equal(image, restored);
        }

        [Fact]
        public void WindAboveAFireEndsWhenDousedAndReturnsOnRewind()
        {
            var scene = Packs.Empty(0f);
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Script.Add(Packs.Say(0, "light", "torch", 600));
            scene.Script.Add(Packs.Say(10, "splash", "torch", 500));
            using var s = Packs.Open(scene);
            s.Run(5);
            Assert.Equal(1, s.Volumes.Wind.Length);
            var updraft = s.Volumes.Wind[0];
            Assert.Equal(Packs.Tuning().UpdraftSpeed, updraft.Velocity.y);
            Assert.Equal(s.PositionOf(0).y, updraft.Region.min.y);
            s.Run(15);
            Assert.Equal(0, s.Volumes.Wind.Length);
            s.Rewind(5);
            Assert.Equal(1, s.Volumes.Wind.Length);
            Assert.Equal(updraft, s.Volumes.Wind[0]);
        }

        [Fact]
        public void EmptyHistoryCanRewindWithoutRunningPhysics()
        {
            using var s = Packs.Open(Packs.Empty());
            s.Run(120);
            ulong end = s.Digest();
            s.RewindAndReplay(60);
            Assert.Equal(end, s.Digest());
        }

        [Fact]
        public void WaterCarriesAStrikeBeyondItsSourceAndDoesNotLatch()
        {
            var scene = Packs.Empty(0f);
            for (int i = 0; i < 6; i++) scene.Things.Add(Packs.Tile("water." + i, "water", i, 0f));
            scene.Things.Add(Packs.Post("far", "metal", 7f, 0f));
            scene.Things.Add(Packs.Tile("isolated", "water", -6f, 0f));
            scene.Script.Add(Packs.Say(0, "strike", "water.0", 40));
            using var s = Packs.Open(scene);
            s.Run(10);
            Assert.True(s.Level(s.RowOf("far"), s.Ids.Charged));
            Assert.False(s.Level(s.RowOf("isolated"), s.Ids.Charged));
            s.Run(40);
            for (int i = 0; i < s.Count; i++) Assert.Equal(0, s.Lane(i, s.Ids.Charge));
        }

        [Fact]
        public void WarmFramesAllocateNothing()
        {
            using var s = Packs.Open(Packs.Scene());
            s.Run(300);
            long before = GC.GetAllocatedBytesForCurrentThread();
            s.Run(200);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0L, after - before);
        }

        [Fact]
        public void AnEmptySessionAllocatesNothing()
        {
            using var s = Packs.Open(Packs.Empty());
            s.Run(200);
            long before = GC.GetAllocatedBytesForCurrentThread();
            s.Run(200);
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
