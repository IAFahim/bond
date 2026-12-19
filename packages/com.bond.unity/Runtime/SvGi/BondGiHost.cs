using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Bond.Unity.Sv;
using Gi.Entities;
using Sv.Bond;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.Gi
{
    public sealed class BondGiHostState : GiBridgeState
    {
        public BondGiHostState(
            ushort areaId = 0,
            short threshold = 10,
            sbyte defaultGain = 25,
            int trackedEntities = 256,
            int maxSources = 256,
            int snapshotWindow = 256,
            int gridPower = 6,
            float gridSize = 64f,
            int stampWidth = 3,
            int stampHeight = 3,
            sbyte stampValue = 25)
            : base(areaId, threshold, defaultGain, trackedEntities, maxSources, snapshotWindow, gridPower, gridSize, stampWidth, stampHeight, stampValue)
        {
        }

        public BondGiHostState(short sceneThreshold, sbyte sceneDefaultGain, int sceneTrackedEntities, int sceneMaxSources, int sceneSnapshotWindow)
            : base(worldId: 0, gridId: 0, layerId: 0, stampId: 0, areaId: 0, threshold: sceneThreshold, defaultGain: sceneDefaultGain,
                trackedEntities: sceneTrackedEntities, maxSources: sceneMaxSources, snapshotWindow: sceneSnapshotWindow, ownerHistory: null, sharedWithOwner: true)
        {
        }
    }

    public struct BondGiHost : IHostOpHandler
    {
        public BondGiHostState State;

        public BondGiHost(BondGiHostState state)
        {
            State = state;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            var core = new GiBondBridge(State);
            core.Handle(ref op, target);
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvGiBridge : IBondHostBridge
    {
        public readonly BondGiHostState State;

        public BondSvGiBridge(BondGiHostState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "com.gi.entities";

        public bool Takes(byte kind) => GiBondBridge.Takes(kind);

        [UnityEngine.Scripting.Preserve]

        public static IBondHostBridge Create(int[] unitSlots, float[] unitX, float[] unitY, int historyFrames)
        {
            int maxSlot = 64;
            if (unitSlots != null)
            {
                for (int i = 0; i < unitSlots.Length; i++)
                    if (unitSlots[i] + 1 > maxSlot) maxSlot = unitSlots[i] + 1;
            }

            int window = Math.Max(64, historyFrames + 16);
            var state = new BondGiHostState(
                areaId: 0,
                threshold: 10,
                defaultGain: 25,
                trackedEntities: maxSlot,
                maxSources: 256,
                snapshotWindow: window);

            if (unitSlots != null && unitX != null && unitY != null)
            {
                int n = Math.Min(unitSlots.Length, Math.Min(unitX.Length, unitY.Length));
                for (int i = 0; i < n; i++)
                    state.SetEntityPosition(unitSlots[i], unitX[i], unitY[i]);
            }

            return new BondSvGiBridge(state);
        }

        [UnityEngine.Scripting.Preserve]
        public static IBondHostBridge CreateForScene(World world, int[] unitSlots, float[] unitX, float[] unitY, int historyFrames, Action<string> note)
        {
            return BondSvGiSceneBridge.Create(world, unitSlots, unitX, unitY, historyFrames, note);
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsGi((byte)op.Kind)) return;
            var host = new BondGiHost(State);
            host.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public void Dispose() => State.Dispose();
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvGiSceneBridge : IBondHostBridge
    {
        public readonly BondGiHostState State;
        public readonly BondGiAura Aura;

        readonly World world;
        readonly EntityQuery frames;
        readonly EntityQuery units;
        readonly int[] unitSlots;
        readonly Action<string> note;
        byte boundWorld;
        int boundRevision;
        bool bound;
        bool toldNotRunning;
        int toldClamped;
        int toldWithoutPlace;
        int toldRefused;
        GiPlane plane;

        public int DroppedWhileNotRunning { get; private set; }

        BondSvGiSceneBridge(World world, BondGiAura aura, int[] unitSlots, float[] unitX, float[] unitY, int historyFrames, Action<string> note)
        {
            this.world = world;
            this.note = note;
            this.unitSlots = unitSlots ?? Array.Empty<int>();
            Aura = aura;
            int tracked = 64;
            for (int i = 0; i < this.unitSlots.Length; i++)
                if (this.unitSlots[i] + 1 > tracked) tracked = this.unitSlots[i] + 1;
            State = new BondGiHostState(aura.AreaThreshold, aura.Gain, tracked, 256, Math.Max(64, historyFrames + 16));
            if (unitX != null && unitY != null)
            {
                int n = Math.Min(this.unitSlots.Length, Math.Min(unitX.Length, unitY.Length));
                for (int i = 0; i < n; i++)
                    State.SetEntityPosition(this.unitSlots[i], unitX[i], unitY[i]);
            }
            EntityManager em = world.EntityManager;
            frames = em.CreateEntityQuery(ComponentType.ReadOnly<GiFrame>());
            units = em.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>(), ComponentType.ReadOnly<LocalToWorld>());
        }

        public static IBondHostBridge Create(World world, int[] unitSlots, float[] unitX, float[] unitY, int historyFrames, Action<string> note)
        {
            if (world == null || !world.IsCreated) return null;
            EntityManager em = world.EntityManager;
            using EntityQuery auras = em.CreateEntityQuery(ComponentType.ReadOnly<BondGiAura>());
            int count = auras.CalculateEntityCount();
            if (count == 0) return null;
            if (count > 1)
                note?.Invoke("gi: " + count + " Bond Gi Aura objects in the scene; place_aura uses the first. Keep one.");
            using NativeArray<BondGiAura> found = auras.ToComponentDataArray<BondGiAura>(Allocator.Temp);
            var bridge = new BondSvGiSceneBridge(world, found[0], unitSlots, unitX, unitY, historyFrames, note);
            note?.Invoke("gi: place_aura writes into the scene's Gi field (layer " + found[0].Layer.Index + ", stamp " + found[0].Stamp.Index + " of the profile)");
            return bridge;
        }

        public string Name => "com.gi.entities (scene field)";

        public bool Takes(byte kind) => GiBondBridge.Takes(kind);

        bool Ready()
        {
            if (!world.IsCreated) return false;
            GiRuntime.CompleteAll();
            EntityManager em = world.EntityManager;
            em.CompleteDependencyBeforeRO<GiFrame>();
            GiFrame frame = frames.IsEmptyIgnoreFilter ? default : frames.GetSingleton<GiFrame>();
            if (!frame.Alive
                || !frame.Tables.TryGrid(0, out byte grid)
                || !frame.Tables.TryLayer(Aura.Layer, out byte layer)
                || !frame.Tables.TryStamp(Aura.Stamp, out byte stamp))
            {
                bound = false;
                if (!toldNotRunning)
                    note?.Invoke("gi: the scene's Gi field is not running, or the aura's layer or stamp is not in its profile; auras wait for it");
                toldNotRunning = true;
                return false;
            }
            toldNotRunning = false;
            int revision = global::Gi.World.Revision(frame.World);
            if (!bound || frame.World != boundWorld || revision != boundRevision || layer != State.LayerId || stamp != State.StampId)
            {
                State.Rebind(frame.World, grid, layer, stamp);
                boundWorld = frame.World;
                boundRevision = revision;
                bound = true;
            }
            plane = frame.Plane;
            FollowTheUnits(em);
            return true;
        }

        void FollowTheUnits(EntityManager em)
        {
            if (units.IsEmptyIgnoreFilter) return;
            em.CompleteDependencyBeforeRO<LocalToWorld>();
            using NativeArray<BondUnit> which = units.ToComponentDataArray<BondUnit>(Allocator.Temp);
            using NativeArray<LocalToWorld> where = units.ToComponentDataArray<LocalToWorld>(Allocator.Temp);
            for (int i = 0; i < which.Length; i++)
            {
                int unit = which[i].Index;
                if ((uint)unit >= (uint)unitSlots.Length) continue;
                var place = where[i].Position;
                plane.Project(place.x, place.y, place.z, out float x, out float y);
                if (State.TryEntityPosition((uint)unitSlots[unit], out float wasX, out float wasY) && wasX == x && wasY == y) continue;
                State.SetEntityPosition(unitSlots[unit], x, y);
            }
        }

        void TellWhatGiDidNotTake()
        {
            if (State.ClampedGains != toldClamped)
            {
                note?.Invoke("gi: an aura asked for more than Gi's gain limit and got " + GiBridgeState.MaxGain + "; raise the stamp's Value for a stronger aura");
                toldClamped = State.ClampedGains;
            }
            if (State.AurasWithoutPlace != toldWithoutPlace)
            {
                note?.Invoke("gi: an aura named no place and its unit has no place in the field, so nothing was placed");
                toldWithoutPlace = State.AurasWithoutPlace;
            }
            if (State.RefusedPlaces != toldRefused)
            {
                note?.Invoke("gi: the scene's Gi field refused an aura (too many, or the stamp does not fit the layer)");
                toldRefused = State.RefusedPlaces;
            }
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsGi((byte)op.Kind)) return;
            if (!Ready())
            {
                DroppedWhileNotRunning++;
                return;
            }
            var host = new BondGiHost(State);
            host.Handle(ref op, target);
            TellWhatGiDidNotTake();
        }

        public void CaptureSnapshot(uint frame)
        {
            if (Ready()) State.CaptureSnapshot(frame);
        }

        public void Step(uint frame, float deltaTime, List<Edge> outEdges)
        {
            if (Ready()) State.Step(outEdges);
        }

        public bool RestoreSnapshot(uint frame) => Ready() && State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => Ready() && State.CanRestore(frame);

        public string RestoreRefusal => bound ? "gi" : "gi (the scene's Gi field is not running)";

        public bool PrepareRestore(uint frame) => Ready() && State.CanRestore(frame);

        public bool CommitRestore(uint frame) => Ready() && State.RestoreSnapshot(frame);

        public void Dispose()
        {
            if (world.IsCreated && bound && global::Gi.World.Revision(boundWorld) == boundRevision)
            {
                GiRuntime.CompleteAll();
                State.RemoveOwnSources();
            }
            State.Dispose();
        }
    }
}
