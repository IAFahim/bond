using System;
using System.Collections.Generic;
using Py;
using Sv.Columns;
using GiLayer = Gi.Layer;
using GiGrid = Gi.Grid;
using GiStamp = Gi.Stamp;
using GiWorld = Gi.World;
using SourceId = Gi.World.SourceId;

namespace Bond.Elements
{
    public sealed unsafe class ElementsSession : IDisposable
    {
        public const int Layers = 4;
        public const int HeatLayer = 0, ColdLayer = 1, WetLayer = 2, ShockLayer = 3;
        public const byte Burning = 1, Frozen = 2, Charred = 4;
        public const int MaxGain = 16;

        public readonly CompiledPack Pack;
        public readonly ElementsLanes Ids;
        public readonly ColumnWorld Sv;
        public World Py;
        public VolumeSet Volumes;
        public readonly BondLoop Loop;
        public readonly int Count;
        public readonly int History;

        readonly ElementsTuning tuning;
        readonly ElementsScene scene;
        readonly string[] names;
        readonly string[] groups;
        readonly int[] slotOf;
        readonly int[] rowOfSlot;
        readonly int[] bodyOf;
        readonly int[] moving;
        readonly V3[] movingOrigins;
        readonly int[] conductors;
        readonly int[] networkOf;
        readonly int[] networkLevel;
        readonly bool[] isConductor;
        readonly bool[] needsWater;
        readonly bool[] connected;
        readonly V3[] conductorPosition;
        bool networkReady;
        readonly sbyte[] flameGain;
        readonly sbyte[] coldGain;
        readonly ushort[] baseMaterial;
        readonly ushort icyMaterial;
        readonly ushort charredMaterial;
        readonly int[] watched;
        readonly int[] scriptVerb;
        readonly uint[] scriptSlot;
        readonly int[] scriptFrame;
        readonly int[] scriptAmount;
        readonly Dictionary<string, int> rowByName = new Dictionary<string, int>();

        byte gi;
        byte grid;
        byte heatField;
        bool spread;
        readonly byte[] layer = new byte[Layers];
        readonly byte[] stamp = new byte[Layers];
        bool ownsGi;
        bool disposed;
        readonly SourceId[] sources;
        readonly sbyte[] gains;
        readonly byte[] flags;
        readonly int[] scalars;
        readonly int[] active = new int[Layers];
        readonly bool[] sensedLast = new bool[Layers];
        int burningCount;
        uint furthest;
        int scriptNext;

        readonly float* xs;
        readonly float* ys;
        readonly short* values;
        readonly SourceId* excludes;
        readonly Edge* edges;
        readonly Edge* edgeScratch;
        readonly int edgeCapacity;
        int edgeCount;
        readonly ColumnLaneSet[] sets;
        readonly VerbRow* verbs;
        readonly byte* issuerClass;
        readonly short* field;
        readonly int fieldCells;
        readonly Snapshot[] ring;
        readonly float scale;
        readonly int[] per = new int[Layers];

        sealed class Snapshot
        {
            public uint Frame;
            public bool Valid;
            public byte* Py;
            public int PyCapacity;
            public byte* Gi;
            public int GiCapacity;
            public int GiLength;
            public V3[] MovingOrigins;
            public sbyte[] Gains;
            public byte[] Flags;
            public int[] Scalars;
        }

        public ElementsSession(string lawJson, IReadOnlyList<ElementsMaterial> materials, ElementsTuning tuning, ElementsScene scene)
        {
            this.tuning = tuning;
            this.scene = scene;
            if (scene.GridPower < 5 || scene.GridPower > 14 || !(scene.GridSize > 0))
                throw new ArgumentException("Gi needs grid.power between 5 and 14 and positive grid.size");
            if (tuning.HistoryFrames < 0 || tuning.HistoryFrames > BondConfig.Default.KeepBack)
                throw new ArgumentException("historyFrames must be between 0 and " + BondConfig.Default.KeepBack);
            if (!(tuning.GiUnitsPerMeter > 0) || tuning.ConductReach < 0)
                throw new ArgumentException("giUnitsPerMeter must be positive and conductReach nonnegative");
            if (tuning.ChargePerShockGain < 1) throw new ArgumentException("chargePerShockGain must be positive");
            Pack = ElementsPack.Compose(lawJson, materials).Compile();
            try
            {
                Ids = new ElementsLanes(Pack);
                History = tuning.HistoryFrames;
                scale = tuning.GiUnitsPerMeter;
                Count = scene.Things.Count;

                var byName = new Dictionary<string, ElementsMaterial>();
                for (int i = 0; i < materials.Count; i++) byName[materials[i].Name] = materials[i];
                var perTemplate = new Dictionary<int, int>();
                for (int i = 0; i < Count; i++)
                {
                    if (!byName.ContainsKey(scene.Things[i].Material))
                        throw new ArgumentException("thing " + scene.Things[i].Name + " uses material " + scene.Things[i].Material + ", which materials.json does not define");
                    int t = Pack.Template(scene.Things[i].Material);
                    perTemplate.TryGetValue(t, out int n);
                    perTemplate[t] = n + 1;
                }

                int capacity = ColumnWorld.Rows;
                foreach (var pair in perTemplate) capacity += (pair.Value + ColumnWorld.Rows - 1) / ColumnWorld.Rows * ColumnWorld.Rows;
                Sv = new ColumnWorld(Pack, capacity, 1, 1, KernelChoice.Best, History);

                var spawnSlot = new int[Count];
                for (int i = 0; i < Count; i++) spawnSlot[i] = Sv.Spawn(Pack.Template(scene.Things[i].Material));
                var order = new int[Count];
                for (int i = 0; i < Count; i++) order[i] = i;
                var keys = (int[])spawnSlot.Clone();
                Array.Sort(keys, order);

                names = new string[Count];
                groups = new string[Count];
                slotOf = new int[Count];
                bodyOf = new int[Count];
                flameGain = new sbyte[Count];
                coldGain = new sbyte[Count];
                baseMaterial = new ushort[Count];
                rowOfSlot = new int[capacity];
                for (int i = 0; i < capacity; i++) rowOfSlot[i] = -1;
                sources = new SourceId[Count * Layers];
                gains = new sbyte[Count * Layers];
                flags = new byte[Count];
                scalars = new int[Layers * 2 + 2];

                Py = World.Create(Count + 2);
                Py.Gravity = scene.Gravity;
                icyMaterial = AddFriction(tuning.FrozenFriction);
                charredMaterial = AddFriction(tuning.CharredFriction);
                if (scene.GroundHalfSize > 0f)
                {
                    int ground = Py.Shapes.AddBox(default, new V3(scene.GroundHalfSize, 0.5f, scene.GroundHalfSize), Q.Identity);
                    Py.AddStatic(ground, new Pose(Q.Identity, new V3(scene.GridX + scene.GridSize * 0.5f, -0.5f, scene.GridZ + scene.GridSize * 0.5f)), Filter.Default);
                }

                Volumes = VolumeSet.Create(scene.Wind.Count + Count + 1);
                for (int i = 0; i < scene.Water.Count; i++) Volumes.Water.Add(scene.Water[i]);

                BuildGi();

                xs = (float*)Mem.Alloc(Math.Max(1, Count) * 4L);
                ys = (float*)Mem.Alloc(Math.Max(1, Count) * 4L);
                values = (short*)Mem.Alloc(Math.Max(1, Count) * 2L);
                excludes = (SourceId*)Mem.Alloc(Math.Max(1, Count) * (long)sizeof(SourceId) * Layers);

                var movingRows = new List<int>();
                var conductorRows = new List<int>();
                needsWater = new bool[Count];
                for (int r = 0; r < Count; r++)
                {
                    int i = order[r];
                    ElementsThing thing = scene.Things[i];
                    ElementsMaterial m = byName[thing.Material];
                    names[r] = thing.Name;
                    groups[r] = thing.Group;
                    if (string.IsNullOrWhiteSpace(thing.Name) || !rowByName.TryAdd(thing.Name, r))
                        throw new ArgumentException("Every thing needs a unique name. Check '" + thing.Name + "'.");
                    slotOf[r] = spawnSlot[i];
                    rowOfSlot[spawnSlot[i]] = r;
                    flameGain[r] = Clamp(m.Burns > 0 ? m.FlameHeat : 0);
                    coldGain[r] = Clamp(m.ColdAura);
                    int shape = Py.Shapes.AddBox(default, thing.HalfSize, Q.Identity);
                    var pose = new Pose(Q.Identity, thing.Position);
                    bodyOf[r] = thing.Body == ElementsBody.Dynamic
                        ? Py.AddDynamic(shape, pose, thing.Mass, Filter.Default, 0, (ulong)(r + 1))
                        : Py.AddStatic(shape, pose, Filter.Default, 0, (ulong)(r + 1));
                    if (thing.Body != ElementsBody.Dynamic && !thing.Solid)
                    {
                        ref Body b = ref Py.Bodies.Ptr[bodyOf[r]];
                        b.BaseMode |= Modes.NoCollide;
                        b.Mode |= Modes.NoCollide;
                    }

                    baseMaterial[r] = 0;
                    if (thing.Body == ElementsBody.Dynamic) movingRows.Add(r);
                    needsWater[r] = m.ConductsWhenWet && m.Conducts == 0;
                    if (m.Conducts > 0 || needsWater[r]) conductorRows.Add(r);
                    xs[r] = thing.Position.x * scale;
                    ys[r] = thing.Position.z * scale;
                    V3 offset = Downwind(thing.Position);
                    gains[r * Layers + WetLayer] = stamp[WetLayer] == 0 ? (sbyte)0 : Clamp(m.WetAura);
                    if (gains[r * Layers + WetLayer] != 0) active[WetLayer]++;
                    Emit(r, HeatLayer, m.Burns > 0, xs[r] + offset.x, ys[r] + offset.z);
                    Emit(r, ColdLayer, m.ColdAura > 0, xs[r], ys[r]);
                    Emit(r, WetLayer, m.WetAura > 0, xs[r], ys[r]);
                    Emit(r, ShockLayer, m.Conducts > 0 || needsWater[r], xs[r], ys[r]);
                    if (InWater(r)) Sv.Set(slotOf[r], Ids.InWater, 1);
                }

                Py.MarkSpansDirty();
                moving = movingRows.ToArray();
                movingOrigins = new V3[moving.Length];
                conductors = conductorRows.ToArray();
                isConductor = new bool[Count];
                networkOf = new int[conductors.Length];
                foreach (int row in conductors) isConductor[row] = true;
                connected = new bool[conductors.Length];
                conductorPosition = new V3[conductors.Length];
                networkLevel = new int[conductors.Length];
                GiWorld.Process(gi);

                watched = new[] { Ids.Ignite, Ids.OnFire, Ids.Extinguished, Ids.BurnedOut, Ids.Frozen, Ids.Thawed, Ids.Charged, Ids.Ash };
                sets = new ColumnLaneSet[Count * (Layers + 1)];
                edgeCapacity = Math.Max(1, Count) * watched.Length + 64;
                edges = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
                edgeScratch = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
                fieldCells = 1 << (scene.GridPower * 2);
                field = (short*)Mem.Alloc(fieldCells * 2L);

                int verbCount = tuning.Verbs.Count;
                verbs = (VerbRow*)Mem.Alloc(Math.Max(1, verbCount) * (long)sizeof(VerbRow));
                for (int v = 0; v < verbCount; v++)
                {
                    VerbRow* row = verbs + v;
                    *row = default;
                    row->Recipe = Recipe.Send;
                    row->Risk = RiskClass.Low;
                    row->IssuerClasses = 1;
                    row->WhoMask = (ushort)(1 << (int)Who.MyTarget);
                    row->Flags = VerbFlags.NeedsTarget | VerbFlags.ClampAmount;
                    row->Channel = (byte)Pack.Channel(tuning.Verbs[v].Channel);
                    row->Min = 1;
                    row->Max = tuning.Verbs[v].MaxAmount;
                    row->MaxTargets = 1;
                }

                issuerClass = (byte*)Mem.Alloc(BondIds.IssuerSlots);
                for (int i = 0; i < BondIds.IssuerSlots; i++) issuerClass[i] = 15;
                issuerClass[0] = 0x80;
                BondTables tables = default;
                tables.Verbs = verbs;
                tables.VerbCount = verbCount;
                tables.IssuerClass = issuerClass;
                Loop = BondLoop.Create(BondConfig.Default, tables);

                int scripted = scene.Script.Count;
                var scriptOrder = new int[scripted];
                var scriptKeys = new long[scripted];
                for (int i = 0; i < scripted; i++)
                {
                    if (scene.Script[i].Frame < 0) throw new ArgumentException("Script frames must be nonnegative");
                    scriptOrder[i] = i;
                    scriptKeys[i] = ((long)scene.Script[i].Frame << 32) | (uint)i;
                }
                Array.Sort(scriptKeys, scriptOrder);
                scriptVerb = new int[scripted];
                scriptSlot = new uint[scripted];
                scriptFrame = new int[scripted];
                scriptAmount = new int[scripted];
                for (int k = 0; k < scripted; k++)
                {
                    ElementsCommand c = scene.Script[scriptOrder[k]];
                    int verb = tuning.Verbs.FindIndex(x => x.Name == c.Verb);
                    if (verb < 0) throw new ArgumentException("script verb " + c.Verb + " is not in glue.json verbs");
                    if (!rowByName.TryGetValue(c.Target, out int row)) throw new ArgumentException("script target " + c.Target + " is not in the scene");
                    scriptVerb[k] = verb;
                    scriptSlot[k] = (uint)slotOf[row];
                    scriptFrame[k] = c.Frame;
                    scriptAmount[k] = c.Amount;
                }

                ring = new Snapshot[Count == 0 ? 0 : History];
                for (int i = 0; i < ring.Length; i++)
                    ring[i] = new Snapshot { MovingOrigins = new V3[moving.Length], Gains = new sbyte[gains.Length], Flags = new byte[flags.Length], Scalars = new int[scalars.Length] };
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public uint Frame => Loop.NextFrame;

        public string NameOf(int row) => names[row];

        public string GroupOf(int row) => groups[row];

        public int SlotOf(int row) => slotOf[row];

        public int RowOf(string name) => rowByName.TryGetValue(name, out int row) ? row : -1;

        public int BodyOf(int row) => bodyOf[row];

        public byte FlagsOf(int row) => flags[row];

        public byte GiWorldId => gi;

        public byte GiGridId => grid;

        public byte GiLayerId(int which) => FieldLayer(which);

        byte FieldLayer(int which) => which == HeatLayer ? heatField : layer[which];

        public int Lane(int row, int lane) => Sv.Get(slotOf[row], lane);

        public bool Level(int row, int eventIndex) => Sv.Event(slotOf[row], eventIndex);

        public V3 PositionOf(int row) => Py.Bodies.Ptr[bodyOf[row]].Pose.pos;

        public void Tick()
        {
            uint frame = Loop.NextFrame;
            if (Count == 0)
            {
                var idle = new SvReader { Sv = Sv };
                var none = new SvSink { Writer = Sv.Writer(0) };
                Loop.Apply(frame, ref none);
                Loop.Observe(frame, edges, 0, ref idle);
                return;
            }

            if (History > 0) Capture(frame);
            if (frame >= furthest) Admit(frame);
            var sink = new SvSink { Writer = Sv.Writer(0) };
            Loop.Apply(frame, ref sink);
            Sense();
            Sv.Step();
            React();
            GiWorld.Process(gi);
            Physics();

            var reader = new SvReader { Sv = Sv };
            if (edgeCount > 1) Edges.Sort(edges, edgeCount, edgeScratch);
            Loop.Observe(frame, edges, edgeCount, ref reader);
            if (frame + 1 > furthest) furthest = frame + 1;
        }

        public void Run(int frames)
        {
            for (int i = 0; i < frames; i++) Tick();
        }

        public bool CanRewind(uint frame)
        {
            if (History == 0 || frame >= Loop.NextFrame) return false;
            if (Count == 0) return Loop.NextFrame - frame <= History && Loop.CanRewind(frame);
            Snapshot s = ring[frame % (uint)History];
            return s.Valid && s.Frame == frame && frame >= (uint)Sv.OldestFrame && Loop.CanRewind(frame);
        }

        public void Rewind(uint frame)
        {
            if (!CanRewind(frame)) throw new InvalidOperationException("frame " + frame + " is outside the elements history");
            if (Count != 0)
            {
                Snapshot s = ring[frame % (uint)History];
                byte restored = GiWorld.New();
                if (!GiWorld.TryRestore(restored, new ReadOnlySpan<byte>(s.Gi, s.GiLength)))
                {
                    GiWorld.Free(restored);
                    throw new InvalidOperationException("Gi refused the snapshot for frame " + frame);
                }

                GiWorld.Free(gi);
                gi = restored;
                Py.Restore(s.Py);
                Sv.Rewind((int)frame);
                if (frame == 0)
                {
                    foreach (ElementsThing thing in scene.Things)
                        Sv.Spawn(Pack.Template(thing.Material));
                    for (int r = 0; r < Count; r++)
                        if (InWater(r)) Sv.Set(slotOf[r], Ids.InWater, 1);
                }

                Array.Copy(s.Gains, gains, gains.Length);
                Array.Copy(s.Flags, flags, flags.Length);
                Array.Copy(s.Scalars, scalars, scalars.Length);
                Array.Copy(s.MovingOrigins, movingOrigins, movingOrigins.Length);
                LoadScalars();
                networkReady = false;
                if (frame == 0) Volumes.Wind.Clear();
                else UpdateWind();
            }

            if (!Loop.Rewind(frame)) throw new InvalidOperationException("bond refused to rewind to frame " + frame);
        }

        public void RewindAndReplay(uint frame)
        {
            uint end = Loop.NextFrame;
            Rewind(frame);
            while (Loop.NextFrame < end) Tick();
        }

        public ulong Digest()
        {
            ulong h = Hash64.Mix(Sv.Digest());
            h = Hash64.Mix(h ^ Py.Digest());
            h = Hash64.Mix(h ^ FieldDigest());
            h = Hash64.Mix(h ^ Loop.StateHash());
            for (int i = 0; i < gains.Length; i++) h = Hash64.Mix(h ^ (ulong)(byte)gains[i] ^ ((ulong)i << 8));
            for (int i = 0; i < flags.Length; i++) h = Hash64.Mix(h ^ flags[i] ^ ((ulong)i << 8));
            return h;
        }

        public ulong FieldDigest()
        {
            int side = 1 << scene.GridPower;
            ulong h = 0x9E3779B97F4A7C15ul;
            for (int l = 0; l < Layers; l++)
            {
                GiWorld.QueryRegion(gi, grid, layer[l], 0, 0, side, side, field);
                for (int c = 0; c < fieldCells; c++)
                    if (field[c] != 0) h = Hash64.Mix(h ^ (ulong)(ushort)field[c] ^ ((ulong)c << 16) ^ ((ulong)l << 48));
            }

            if (spread)
            {
                GiWorld.QueryRegion(gi, grid, heatField, 0, 0, side, side, field);
                for (int c = 0; c < fieldCells; c++)
                    if (field[c] != 0) h = Hash64.Mix(h ^ (ulong)(ushort)field[c] ^ ((ulong)c << 16) ^ ((ulong)Layers << 48));
            }

            return h;
        }

        public int FieldSide => 1 << scene.GridPower;

        public float FieldOriginX => scene.GridX - HalfCell;

        public float FieldOriginZ => scene.GridZ - HalfCell;

        float HalfCell => scene.GridSize / (1 << scene.GridPower) * 0.5f;

        public float FieldSize => scene.GridSize;

        public void CopyField(int which, short* destination) => GiWorld.QueryRegion(gi, grid, FieldLayer(which), 0, 0, FieldSide, FieldSide, destination);

        public short FieldAt(int which, int cellX, int cellY)
        {
            short v;
            GiWorld.QueryRegion(gi, grid, FieldLayer(which), cellX, cellY, 1, 1, &v);
            return v;
        }

        void Admit(uint frame)
        {
            while (scriptNext < scriptFrame.Length && scriptFrame[scriptNext] < (int)frame) scriptNext++;
            while (scriptNext < scriptFrame.Length && scriptFrame[scriptNext] == (int)frame)
            {
                var cmd = new BondCommand { Verb = (ushort)scriptVerb[scriptNext], Who = Who.MyTarget, Amount = scriptAmount[scriptNext] };
                cmd.Presence |= Has.Amount;
                BondContext ctx = BondContext.Empty(frame);
                ctx.Target = scriptSlot[scriptNext];
                ctx.Speaker = scriptSlot[scriptNext];
                ctx.Aimed = scriptSlot[scriptNext];
                AdmitResult result = Loop.Admit(ref cmd, ref ctx, 0, 10000, frame);
                if (result.Verdict != Verdict.Accepted) AdmitRefusals++;
                scriptNext++;
            }
        }

        public int AdmitRefusals { get; private set; }

        void Sense()
        {
            for (int k = 0; k < moving.Length; k++)
            {
                int r = moving[k];
                V3 p = PositionOf(r);
                movingOrigins[k] = p;
                xs[r] = p.x * scale;
                ys[r] = p.z * scale;
            }

            bool any = moving.Length > 0 || conductors.Length > 0;
            bool* sense = stackalloc bool[Layers];
            for (int l = 0; l < Layers; l++)
            {
                sense[l] = active[l] > 0 || sensedLast[l];
                any |= sense[l];
            }

            if (!any) return;
            ColumnView view = Sv.View;
            int n = 0;
            for (int l = 0; l < Layers; l++)
            {
                if (!sense[l]) continue;
                GiWorld.SenseColumn(gi, FieldLayer(l), xs, ys, excludes + l * Count, Count, values, null);
                int lane = l == HeatLayer ? Ids.HeatSensed : l == ColdLayer ? Ids.ColdSensed : l == WetLayer ? Ids.WetSensed : Ids.ShockSensed;
                for (int r = 0; r < Count; r++)
                {
                    if (l == ShockLayer && isConductor[r]) continue;
                    int v = values[r] > 0 ? values[r] / per[l] : 0;
                    if (view.Get(slotOf[r], lane) != v) sets[n++] = new ColumnLaneSet(slotOf[r], lane, v);
                }

                sensedLast[l] = active[l] > 0 || (spread && l == HeatLayer && GiWorld.QueryMax(gi, grid, heatField, out _, out _) > 0);
            }

            if (conductors.Length > 0)
            {
                UpdateConnections(view);
                Array.Clear(networkLevel, 0, networkLevel.Length);
                for (int k = 0; k < conductors.Length; k++)
                {
                    int slot = slotOf[conductors[k]];
                    if (!connected[k] || view.Get(slot, Ids.Struck) <= 0) continue;
                    int charge = view.Get(slot, Ids.Charge);
                    if (charge > networkLevel[networkOf[k]]) networkLevel[networkOf[k]] = charge;
                }

                for (int k = 0; k < conductors.Length; k++)
                {
                    int slot = slotOf[conductors[k]];
                    int v = view.Get(slot, Ids.Struck) > 0 ? 0 : networkLevel[networkOf[k]];
                    if (view.Get(slot, Ids.ShockSensed) != v) sets[n++] = new ColumnLaneSet(slot, Ids.ShockSensed, v);
                }
            }

            for (int k = 0; k < moving.Length; k++)
            {
                int r = moving[k];
                int v = InWater(r) ? 1 : 0;
                if (view.Get(slotOf[r], Ids.InWater) != v) sets[n++] = new ColumnLaneSet(slotOf[r], Ids.InWater, v);
            }

            if (n == 0) return;
            if (n > 1) Array.Sort(sets, 0, n);
            Sv.ApplySortedLaneSets(new ReadOnlySpan<ColumnLaneSet>(sets, 0, n));
        }

        void UpdateConnections(ColumnView view)
        {
            bool changed = !networkReady;
            bool struck = false;
            for (int k = 0; k < conductors.Length; k++)
            {
                int r = conductors[k];
                int slot = slotOf[r];
                bool live = !needsWater[r] || view.Get(slot, Ids.Wet) > 0;
                struck |= live && view.Get(slot, Ids.Struck) > 0;
                V3 position = PositionOf(r), old = conductorPosition[k];
                changed |= live != connected[k] || position.x != old.x || position.y != old.y || position.z != old.z;
                connected[k] = live;
                conductorPosition[k] = position;
            }

            if (!changed) return;
            networkReady = false;
            if (!struck) return;
            float reach = tuning.ConductReach * tuning.ConductReach;
            for (int a = 0; a < conductors.Length; a++)
            {
                networkOf[a] = a;
                if (!connected[a]) continue;
                for (int b = 0; b < a; b++)
                {
                    if (!connected[b]) continue;
                    V3 delta = conductorPosition[a] - conductorPosition[b];
                    if (delta.x * delta.x + delta.y * delta.y + delta.z * delta.z > reach) continue;
                    int ra = Root(networkOf, a), rb = Root(networkOf, b);
                    if (ra != rb) networkOf[Math.Max(ra, rb)] = Math.Min(ra, rb);
                }
            }

            for (int k = 0; k < conductors.Length; k++) networkOf[k] = Root(networkOf, k);
            networkReady = true;
        }

        void React()
        {
            edgeCount = 0;
            int chunks = Sv.Chunks;
            for (int chunk = 0; chunk < chunks; chunk++)
            {
                if (Sv.ChunkAlive(chunk) == 0) continue;
                for (int w = 0; w < watched.Length; w++)
                {
                    int e = watched[w];
                    ulong mask = Sv.ChunkEntered(chunk, e);
                    while (mask != 0)
                    {
                        int bit = Tz(mask);
                        mask &= mask - 1;
                        int slot = chunk * ColumnWorld.Rows + bit;
                        if (edgeCount < edgeCapacity) edges[edgeCount++] = new Edge(EdgeKind.EventEnter, (ushort)e, (uint)slot);
                        int r = rowOfSlot[slot];
                        if (r >= 0) Entered(r, e);
                    }
                }
            }

            if (conductors.Length > 0)
            {
                ColumnView view = Sv.View;
                int per = tuning.ChargePerShockGain;
                for (int k = 0; k < conductors.Length; k++)
                {
                    int r = conductors[k];
                    int charge = needsWater[r] && view.Get(slotOf[r], Ids.Wet) == 0 ? 0 : view.Get(slotOf[r], Ids.Charge);
                    SetGain(r, ShockLayer, Clamp(charge / per));
                }
            }

            for (int k = 0; k < moving.Length; k++)
            {
                int r = moving[k];
                for (int l = 0; l < Layers; l++)
                {
                    SourceId id = sources[r * Layers + l];
                    if (gains[r * Layers + l] == 0 || id.Generation == 0) continue;
                    float x = xs[r], y = ys[r];
                    if (l == HeatLayer)
                    {
                        V3 o = Downwind(Py.Bodies.Ptr[bodyOf[r]].Pose.pos);
                        x += o.x;
                        y += o.z;
                    }

                    GiWorld.Move(gi, id, x, y);
                }
            }
        }

        void Entered(int r, int e)
        {
            if (e == Ids.OnFire)
            {
                if ((flags[r] & Burning) == 0) { flags[r] |= Burning; burningCount++; }
                SetGain(r, HeatLayer, flameGain[r]);
            }
            else if (e == Ids.Extinguished || e == Ids.BurnedOut)
            {
                if ((flags[r] & Burning) != 0) { flags[r] &= unchecked((byte)~Burning); burningCount--; }
                SetGain(r, HeatLayer, 0);
                if (e == Ids.BurnedOut)
                {
                    flags[r] |= Charred;
                    if ((flags[r] & Frozen) == 0) SetMaterial(r, charredMaterial);
                }
            }
            else if (e == Ids.Frozen)
            {
                flags[r] |= Frozen;
                SetGain(r, ColdLayer, coldGain[r]);
                SetFrozen(r, true);
                SetMaterial(r, icyMaterial);
            }
            else if (e == Ids.Thawed)
            {
                flags[r] &= unchecked((byte)~Frozen);
                SetGain(r, ColdLayer, 0);
                SetFrozen(r, false);
                SetMaterial(r, (flags[r] & Charred) != 0 ? charredMaterial : baseMaterial[r]);
            }
        }

        void Physics()
        {
            UpdateWind();
            Volumes.Apply(ref Py);
            Py.Step();
        }

        void UpdateWind()
        {
            Volumes.Wind.Clear();
            for (int i = 0; i < scene.Wind.Count; i++) Volumes.Wind.Add(scene.Wind[i]);
            if (burningCount > 0)
            {
                float half = tuning.UpdraftHalfWidth;
                int k = 0;
                for (int r = 0; r < Count; r++)
                {
                    if ((flags[r] & Burning) == 0) continue;
                    while (k < moving.Length && moving[k] < r) k++;
                    V3 p = k < moving.Length && moving[k] == r ? movingOrigins[k] : PositionOf(r);
                    Volumes.Wind.Add(new WindVolume
                    {
                        Region = new Aabb(new V3(p.x - half, p.y, p.z - half), new V3(p.x + half, p.y + tuning.UpdraftHeight, p.z + half)),
                        Velocity = new V3(0f, tuning.UpdraftSpeed, 0f),
                        Drag = tuning.UpdraftDrag,
                        Filter = Filter.Default,
                    });
                }
            }
        }

        static void Reserve(ref byte* buffer, ref int capacity, int size)
        {
            if (capacity >= size) return;
            int next = checked(size + (size >> 1));
            byte* replacement = (byte*)Mem.Alloc(next);
            Mem.Free(buffer);
            buffer = replacement;
            capacity = next;
        }

        void Capture(uint frame)
        {
            Snapshot s = ring[frame % (uint)History];
            s.Valid = false;
            Reserve(ref s.Py, ref s.PyCapacity, Py.SnapshotSize);
            Py.Capture(s.Py);
            Reserve(ref s.Gi, ref s.GiCapacity, GiWorld.SnapshotSize(gi));
            if (!GiWorld.TrySnapshot(gi, new Span<byte>(s.Gi, s.GiCapacity), out s.GiLength))
                throw new InvalidOperationException("Gi needs a processed field before capture at frame " + frame);
            Array.Copy(movingOrigins, s.MovingOrigins, movingOrigins.Length);
            SaveScalars();
            Array.Copy(gains, s.Gains, gains.Length);
            Array.Copy(flags, s.Flags, flags.Length);
            Array.Copy(scalars, s.Scalars, scalars.Length);
            s.Frame = frame;
            s.Valid = true;
        }

        void Emit(int r, int l, bool on, float x, float y)
        {
            int at = r * Layers + l;
            if (on && stamp[l] != 0)
            {
                sources[at] = GiWorld.Place(gi, layer[l], x, y, stamp[l], gains[at], out var status);
                if (status != GiWorld.WriteStatus.Applied)
                    throw new ArgumentException("Cannot place " + names[r] + " on Gi layer " + l + " (" + status + ")");
            }
            excludes[l * Count + r] = sources[at];
        }

        void BuildGi()
        {
            gi = GiWorld.New();
            ownsGi = true;
            float half = HalfCell * scale;
            grid = GiGrid.New(gi, scene.GridPower, scene.GridX * scale - half, scene.GridZ * scale - half, scene.GridSize * scale);
            for (int l = 0; l < Layers; l++) layer[l] = GiLayer.New(gi);
            ConfigureStamp(HeatLayer, tuning.HeatStamp, "heatStamp");
            ConfigureStamp(ColdLayer, tuning.ColdStamp, "coldStamp");
            ConfigureStamp(WetLayer, tuning.WetStamp, "wetStamp");
            ConfigureStamp(ShockLayer, tuning.ShockStamp, "shockStamp");
            heatField = layer[HeatLayer];
            spread = tuning.HeatSpread != null;
            if (!spread) return;
            ElementsHeatSpread h = tuning.HeatSpread;
            GiLayer.Flow flow = HeatFlow(h, scene);
            heatField = h.WetBlocks > 0
                ? GiLayer.Spread(gi, layer[HeatLayer], flow, layer[WetLayer], (short)Math.Min((int)short.MaxValue, h.WetBlocks))
                : GiLayer.Spread(gi, layer[HeatLayer], flow);
        }

        public static void ValidateHeatSpread(ElementsTuning tuning, ElementsScene scene)
        {
            if (tuning.HeatSpread != null) HeatFlow(tuning.HeatSpread, scene);
        }

        static GiLayer.Flow HeatFlow(ElementsHeatSpread h, ElementsScene scene)
        {
            V3 wind = WindAtGridCentre(scene);
            if (!GiLayer.Flow.TryCreate(h.Neighbours, Q16(h.Share), Q16(h.Decay), Q16(h.WindPerMps * wind.x), Q16(h.WindPerMps * wind.z), out GiLayer.Flow flow))
                throw new ArgumentException("heatSpread needs 4 or 8 neighbours and share, decay and wind rates that add up to at most one");
            return flow;
        }

        static int Q16(float rate) => (int)Math.Round(rate * (double)GiLayer.Flow.One);

        static V3 WindAtGridCentre(ElementsScene scene)
        {
            V3 p = new V3(scene.GridX + scene.GridSize * 0.5f, 0f, scene.GridZ + scene.GridSize * 0.5f);
            for (int i = 0; i < scene.Wind.Count; i++)
            {
                Aabb a = scene.Wind[i].Region;
                if (p.x >= a.min.x && p.x <= a.max.x && p.y >= a.min.y && p.y <= a.max.y && p.z >= a.min.z && p.z <= a.max.z) return scene.Wind[i].Velocity;
            }

            return default;
        }

        void ConfigureStamp(int which, ElementsStamp spec, string name)
        {
            if (spec.Radius == 0) return;
            if (spec.Radius < 0 || spec.Radius > 128 || spec.Value < 1 || spec.Value > 127 || spec.Per < 1)
                throw new ArgumentException(name + " needs radius 0..128, value 1..127 and positive per");
            per[which] = spec.Per;
            stamp[which] = GiStamp.Cone(gi, (ushort)spec.Radius, (sbyte)spec.Value);
        }

        void SaveScalars()
        {
            for (int l = 0; l < Layers; l++)
            {
                scalars[l] = active[l];
                scalars[Layers + l] = sensedLast[l] ? 1 : 0;
            }

            scalars[Layers * 2] = burningCount;
            scalars[Layers * 2 + 1] = scriptNext;
        }

        void LoadScalars()
        {
            for (int l = 0; l < Layers; l++)
            {
                active[l] = scalars[l];
                sensedLast[l] = scalars[Layers + l] != 0;
            }

            burningCount = scalars[Layers * 2];
            scriptNext = scalars[Layers * 2 + 1];
        }

        void SetGain(int r, int l, sbyte gain)
        {
            int at = r * Layers + l;
            if (gains[at] == gain) return;
            SourceId id = sources[at];
            if (id.Generation == 0) return;
            if (gains[at] == 0) active[l]++;
            if (gain == 0) active[l]--;
            gains[at] = gain;
            GiWorld.SetGain(gi, id, gain);
        }

        void SetFrozen(int r, bool on)
        {
            ref Body b = ref Py.Bodies.Ptr[bodyOf[r]];
            uint mode = on ? b.BaseMode | Modes.Frozen : b.BaseMode & ~Modes.Frozen;
            if (mode == b.BaseMode) return;
            Py.Wake(bodyOf[r]);
            b.BaseMode = mode;
            b.Mode = on ? b.Mode | Modes.Frozen : b.Mode & ~Modes.Frozen;
            if (on)
            {
                Py.Motions.Ptr[bodyOf[r]].Linear = default;
                Py.Motions.Ptr[bodyOf[r]].Angular = default;
            }

            Py.MarkSpansDirty();
        }

        void SetMaterial(int r, ushort material)
        {
            ref Body b = ref Py.Bodies.Ptr[bodyOf[r]];
            if (b.Material == material) return;
            b.Material = material;
            Py.MarkSpansDirty();
        }

        ushort AddFriction(float friction)
        {
            Material m = Material.Default;
            m.Friction = friction;
            return Py.AddMaterial(m);
        }

        V3 Downwind(V3 p)
        {
            if (spread) return default;
            for (int i = 0; i < scene.Wind.Count; i++)
            {
                Aabb a = scene.Wind[i].Region;
                if (p.x >= a.min.x && p.x <= a.max.x && p.y >= a.min.y && p.y <= a.max.y && p.z >= a.min.z && p.z <= a.max.z)
                    return new V3(scene.Wind[i].Velocity.x * tuning.DownwindSeconds * scale, 0f, scene.Wind[i].Velocity.z * tuning.DownwindSeconds * scale);
            }

            return default;
        }

        bool InWater(int row)
        {
            if (Volumes.Water.Length == 0) return false;
            ref Body body = ref Py.Bodies[bodyOf[row]];
            Aabb box = Aabb.Transform(body.Pose, Py.Shapes.Shapes[body.Shape].LocalBounds);
            for (int i = 0; i < Volumes.Water.Length; i++)
            {
                ref WaterVolume water = ref Volumes.Water[i];
                V3 min = M.Max(box.min, water.Region.min), max = M.Min(box.max, water.Region.max);
                if (min.x >= max.x || min.y >= max.y || min.z >= max.z) continue;
                V3 up = water.Up;
                V3 low = new V3(up.x >= 0f ? min.x : max.x, up.y >= 0f ? min.y : max.y, up.z >= 0f ? min.z : max.z);
                if (M.Dot(low, up) < water.Surface) return true;
            }

            return false;
        }

        static int Root(int[] parent, int i)
        {
            while (parent[i] != i) i = parent[i];
            return i;
        }

        static sbyte Clamp(int v) => (sbyte)(v < 0 ? 0 : v > MaxGain ? MaxGain : v);

        static int Tz(ulong v)
        {
            int n = 0;
            while ((v & 1ul) == 0) { v >>= 1; n++; }
            return n;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Sv?.Dispose();
            Pack?.Dispose();
            if (Py.Bodies.IsCreated) Py.Dispose();
            Volumes.Dispose();
            if (ownsGi) GiWorld.Free(gi);
            Loop.Dispose();
            Mem.Free(xs);
            Mem.Free(ys);
            Mem.Free(values);
            Mem.Free(excludes);
            Mem.Free(edges);
            Mem.Free(edgeScratch);
            Mem.Free(field);
            Mem.Free(verbs);
            Mem.Free(issuerClass);
            if (ring == null) return;
            foreach (Snapshot s in ring)
            {
                if (s == null) continue;
                Mem.Free(s.Py);
                Mem.Free(s.Gi);
            }
        }

        struct SvSink : IOpSink
        {
            public RecordWriter Writer;

            public void Op(ref BondOp op)
            {
                if (op.Kind == OpKind.Send) Writer.Send((int)op.Target, op.RecordChannel, op.Amount, op.B == 0 ? 1 : (int)op.B);
            }

            public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
            {
                if (op.Kind != OpKind.Send) return;
                for (int c = 0; c < chunkCount; c++)
                {
                    ulong m = words[c];
                    while (m != 0)
                    {
                        int bit = Tz(m);
                        m &= m - 1;
                        Writer.Send(c * 64 + bit, op.RecordChannel, op.Amount, op.B == 0 ? 1 : (int)op.B);
                    }
                }
            }
        }

        struct SvReader : IStateReader
        {
            public ColumnWorld Sv;

            public int Read(uint slot, ushort lane) => Sv.IsAlive((int)slot) && lane < Sv.View.Lanes ? Sv.Get((int)slot, lane) : 0;

            public bool Level(uint slot, ushort eventId) => Sv.IsAlive((int)slot) && Sv.Event((int)slot, eventId);

            public int TemplateOf(uint slot) => Sv.IsAlive((int)slot) ? Sv.TemplateOf((int)slot) : -1;
        }
    }
}
