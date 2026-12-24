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

    public class LawTests
    {
        [Fact]
        public void EveryMaterialBecomesATemplate()
        {
            var materials = Packs.Materials();
            var pack = ElementsPack.Compose(Packs.Law, materials).Compile();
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

        [Fact]
        public void FireSpreadsFasterDownwindThanUpwind()
        {
            var scene = Packs.Empty(4f);
            scene.Things.Add(Packs.Post("torch", "wood", 0f, 0f));
            scene.Things.Add(Packs.Tile("east", "grass", 1f, 0f));
            scene.Things.Add(Packs.Tile("west", "grass", -1f, 0f));
            scene.Script.Add(Packs.Say(1, "light", "torch", 600));
            using var s = Packs.Open(scene);
            int east = -1, west = -1;
            for (int f = 0; f < 900 && (east < 0 || west < 0); f++)
            {
                s.Tick();
                if (east < 0 && s.Level(s.RowOf("east"), s.Ids.OnFire)) east = f;
                if (west < 0 && s.Level(s.RowOf("west"), s.Ids.OnFire)) west = f;
            }

            Assert.True(east > 0);
            Assert.True(west < 0 || west > east * 2, "east lit at " + east + ", west at " + west);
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

    public class SceneTests
    {
        const string PinnedDigest = "ee94ed0b480d6548";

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
