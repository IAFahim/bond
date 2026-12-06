using System;
using System.Collections.Generic;
using Bond;
using Gi;

namespace Sv.Bond
{
    public class GiBridgeState : IDisposable
    {
        public byte WorldId { get; private set; }
        public readonly byte GridId;
        public readonly byte LayerId;
        public readonly byte StampId;
        public readonly ushort AreaId;
        public readonly short Threshold;
        public readonly sbyte DefaultGain;
        public readonly int TrackedEntities;
        public readonly int MaxSources;
        public readonly int SnapshotWindow;
        public readonly bool OwnsWorld;
        byte spareWorld;

        public struct ActiveSource
        {
            public bool Active;
            public uint Key;
            public Gi.World.SourceId Source;
            public float X;
            public float Y;
            public sbyte Gain;
        }

        readonly ActiveSource[] sources;
        readonly float[] entityX;
        readonly float[] entityY;
        readonly bool[] entityTracked;
        readonly bool[] inArea;
        readonly Snapshot[] snapshots;
        bool disposed;

        sealed class Snapshot
        {
            public uint Frame;
            public bool Valid;
            public byte[] GiBytes;
            public int GiByteCount;
            public readonly ActiveSource[] Sources;
            public readonly float[] EntityX;
            public readonly float[] EntityY;
            public readonly bool[] EntityTracked;
            public readonly bool[] InArea;

            public Snapshot(int maxSources, int trackedEntities)
            {
                Sources = new ActiveSource[maxSources];
                EntityX = new float[trackedEntities];
                EntityY = new float[trackedEntities];
                EntityTracked = new bool[trackedEntities];
                InArea = new bool[trackedEntities];
            }
        }

        public GiBridgeState(
            byte worldId,
            byte gridId,
            byte layerId,
            byte stampId,
            ushort areaId = 0,
            short threshold = 1,
            sbyte defaultGain = 10,
            int trackedEntities = 64,
            int maxSources = 256,
            int snapshotWindow = 256)
        {
            WorldId = worldId;
            GridId = gridId;
            LayerId = layerId;
            StampId = stampId;
            AreaId = areaId;
            Threshold = threshold;
            DefaultGain = defaultGain;
            TrackedEntities = trackedEntities;
            MaxSources = maxSources;
            SnapshotWindow = Math.Max(8, snapshotWindow);

            sources = new ActiveSource[MaxSources];
            entityX = new float[TrackedEntities];
            entityY = new float[TrackedEntities];
            entityTracked = new bool[TrackedEntities];
            inArea = new bool[TrackedEntities];
            snapshots = new Snapshot[SnapshotWindow];
            for (int i = 0; i < SnapshotWindow; i++)
                snapshots[i] = new Snapshot(MaxSources, TrackedEntities);
        }

        public static GiBridgeState WithOwnWorld(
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
        {
            return new GiBridgeState(areaId, threshold, defaultGain, trackedEntities, maxSources, snapshotWindow, gridPower, gridSize, stampWidth, stampHeight, stampValue);
        }

        protected GiBridgeState(
            ushort areaId,
            short threshold,
            sbyte defaultGain,
            int trackedEntities,
            int maxSources,
            int snapshotWindow,
            int gridPower,
            float gridSize,
            int stampWidth,
            int stampHeight,
            sbyte stampValue)
            : this(NewWorld(gridPower, gridSize, stampWidth, stampHeight, stampValue, out byte grid, out byte layer, out byte stamp), grid, layer, stamp,
                areaId, threshold, defaultGain, Math.Max(1, trackedEntities), Math.Max(1, maxSources), snapshotWindow)
        {
            OwnsWorld = true;
            try
            {
                spareWorld = Gi.World.New();
            }
            catch
            {
                Gi.World.Free(WorldId);
                throw;
            }
            for (int i = 0; i < SnapshotWindow; i++)
                snapshots[i].GiBytes = new byte[4096];
        }

        static byte NewWorld(int gridPower, float gridSize, int stampWidth, int stampHeight, sbyte stampValue, out byte grid, out byte layer, out byte stamp)
        {
            byte world = Gi.World.New();
            try
            {
                grid = Gi.Grid.New(world, gridPower, 0f, 0f, gridSize);
                layer = Gi.Layer.New(world);
                stamp = Gi.Stamp.Box(world, (ushort)stampWidth, (ushort)stampHeight, stampValue);
                Gi.World.Process(world);
                return world;
            }
            catch
            {
                Gi.World.Free(world);
                throw;
            }
        }

        public void SetEntityPosition(int entity, float x, float y)
        {
            if ((uint)entity >= (uint)TrackedEntities) return;
            entityX[entity] = x;
            entityY[entity] = y;
            entityTracked[entity] = true;
        }

        public short QueryEntity(int entity)
        {
            if (disposed || (uint)entity >= (uint)TrackedEntities || !entityTracked[entity]) return 0;
            return Gi.World.QueryAt(WorldId, GridId, LayerId, entityX[entity], entityY[entity]);
        }

        public short QuerySlot(int slot) => QueryEntity(slot);

        public short QueryAt(float x, float y)
        {
            if (disposed) return 0;
            return Gi.World.QueryAt(WorldId, GridId, LayerId, x, y);
        }

        public int FindSourceIndex(uint key)
        {
            for (int i = 0; i < MaxSources; i++)
                if (sources[i].Active && sources[i].Key == key) return i;
            return -1;
        }

        public void PlaceOrUpdate(uint key, float x, float y, sbyte gain)
        {
            if (disposed) return;
            int idx = FindSourceIndex(key);
            if (idx >= 0)
            {
                Gi.World.Move(WorldId, sources[idx].Source, x, y);
                Gi.World.SetGain(WorldId, sources[idx].Source, gain);
                sources[idx].X = x;
                sources[idx].Y = y;
                sources[idx].Gain = gain;
                return;
            }

            for (int i = 0; i < MaxSources; i++)
            {
                if (!sources[i].Active)
                {
                    Gi.World.SourceId id = Gi.World.Place(WorldId, LayerId, x, y, StampId, gain, out Gi.World.WriteStatus status);
                    if (status == Gi.World.WriteStatus.Applied)
                    {
                        sources[i] = new ActiveSource
                        {
                            Active = true,
                            Key = key,
                            Source = id,
                            X = x,
                            Y = y,
                            Gain = gain,
                        };
                    }
                    return;
                }
            }
        }

        public void MoveSource(uint key, float x, float y)
        {
            if (disposed) return;
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            Gi.World.Move(WorldId, sources[idx].Source, x, y);
            sources[idx].X = x;
            sources[idx].Y = y;
        }

        public void SetGain(uint key, sbyte gain)
        {
            if (disposed) return;
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            Gi.World.SetGain(WorldId, sources[idx].Source, gain);
            sources[idx].Gain = gain;
        }

        public void RemoveSource(uint key)
        {
            if (disposed) return;
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            Gi.World.Remove(WorldId, sources[idx].Source);
            sources[idx] = default;
        }

        public void CaptureSnapshot(uint frame)
        {
            if (disposed) return;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            if (OwnsWorld)
            {
                snap.Valid = false;
                int size = Gi.World.SnapshotSize(WorldId);
                if (size == 0)
                {
                    Gi.World.Process(WorldId);
                    size = Gi.World.SnapshotSize(WorldId);
                }
                if (size <= 0) return;
                if (snap.GiBytes.Length < size)
                    snap.GiBytes = new byte[Math.Max(size, snap.GiBytes.Length * 2)];
                if (!Gi.World.TrySnapshot(WorldId, snap.GiBytes, out int written))
                    return;
                snap.GiByteCount = written;
            }
            snap.Frame = frame;
            snap.Valid = true;
            Array.Copy(sources, snap.Sources, MaxSources);
            Array.Copy(entityX, snap.EntityX, TrackedEntities);
            Array.Copy(entityY, snap.EntityY, TrackedEntities);
            Array.Copy(entityTracked, snap.EntityTracked, TrackedEntities);
            Array.Copy(inArea, snap.InArea, TrackedEntities);
        }

        public bool CanRestore(uint frame)
        {
            if (disposed) return false;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            return snap.Valid && snap.Frame == frame && (!OwnsWorld || snap.GiByteCount > 0);
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame))
                return false;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];

            if (OwnsWorld)
            {
                if (!Gi.World.TryRestore(spareWorld, new ReadOnlySpan<byte>(snap.GiBytes, 0, snap.GiByteCount)))
                    return false;
                byte restored = spareWorld;
                Gi.World.Free(WorldId);
                spareWorld = Gi.World.New();
                WorldId = restored;
            }
            else
                Gi.World.Clear(WorldId);

            Array.Copy(snap.Sources, sources, MaxSources);
            Array.Copy(snap.EntityX, entityX, TrackedEntities);
            Array.Copy(snap.EntityY, entityY, TrackedEntities);
            Array.Copy(snap.EntityTracked, entityTracked, TrackedEntities);
            Array.Copy(snap.InArea, inArea, TrackedEntities);
            if (OwnsWorld)
                return true;

            for (int i = 0; i < MaxSources; i++)
            {
                if (!sources[i].Active) continue;
                sources[i].Source = Gi.World.Place(WorldId, LayerId, sources[i].X, sources[i].Y, StampId, sources[i].Gain, out Gi.World.WriteStatus status);
                if (status != Gi.World.WriteStatus.Applied)
                    sources[i].Active = false;
            }
            Gi.World.Process(WorldId);
            return true;
        }

        public void Step(List<Edge> outEdges)
        {
            if (disposed) return;
            Gi.World.Process(WorldId);
            for (int e = 0; e < TrackedEntities; e++)
            {
                if (!entityTracked[e]) continue;
                short val = Gi.World.QueryAt(WorldId, GridId, LayerId, entityX[e], entityY[e]);
                bool nowIn = val >= Threshold;
                if (nowIn != inArea[e])
                {
                    inArea[e] = nowIn;
                    EdgeKind kind = nowIn ? EdgeKind.AreaEnter : EdgeKind.AreaLeave;
                    outEdges?.Add(new Edge(kind, AreaId, (uint)e));
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!OwnsWorld) return;
            Gi.World.Free(WorldId);
            Gi.World.Free(spareWorld);
        }
    }

    public sealed class GiHostBridge : IHostBridge
    {
        public readonly GiBridgeState State;
        readonly bool ownsState;

        public GiHostBridge(GiBridgeState state, bool ownsState = false)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            this.ownsState = ownsState;
        }

        public string Name => "gi";

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsGi((byte)op.Kind)) return;
            var host = new GiBondBridge(State);
            host.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public void Dispose()
        {
            if (ownsState) State.Dispose();
        }
    }

    public unsafe struct GiBondBridge : IHostOpHandler
    {
        public GiBridgeState State;

        public GiBondBridge(GiBridgeState state)
        {
            State = state;
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (State == null) return;
            uint key = op.Grant != 0 ? op.Grant : (target != BondIds.NoSlot ? (0x80000000u | target) : 0xFFFFFFFFu);

            switch ((byte)op.Kind)
            {
                case BondPorts.GiPlace:
                {
                    float x, y;
                    sbyte gain;
                    if (op.Grant == 0)
                    {
                        x = op.Amount;
                        y = op.B;
                        gain = State.DefaultGain;
                        if (target != BondIds.NoSlot)
                            State.SetEntityPosition((int)target, x, y);
                    }
                    else
                    {
                        x = 0f;
                        y = 0f;
                        gain = op.Amount != 0 ? (sbyte)Math.Clamp(op.Amount, -127, 127) : State.DefaultGain;
                    }
                    State.PlaceOrUpdate(key, x, y, gain);
                    break;
                }
                case BondPorts.GiMove:
                {
                    float x = op.Amount;
                    float y = op.B;
                    if (target != BondIds.NoSlot)
                        State.SetEntityPosition((int)target, x, y);
                    State.MoveSource(key, x, y);
                    break;
                }
                case BondPorts.GiRemove:
                    State.RemoveSource(key);
                    break;
                case BondPorts.GiSetGain:
                    State.SetGain(key, (sbyte)Math.Clamp(op.Amount, -127, 127));
                    break;
            }
        }
    }
}
