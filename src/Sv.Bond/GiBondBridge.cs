using System;
using System.Collections.Generic;
using Bond;
using Gi;

namespace Sv.Bond
{
    public sealed class GiBridgeState
    {
        public readonly byte WorldId;
        public readonly byte GridId;
        public readonly byte LayerId;
        public readonly byte StampId;
        public readonly ushort AreaId;
        public readonly short Threshold;
        public readonly sbyte DefaultGain;
        public readonly int TrackedEntities;
        public readonly int MaxSources;
        public readonly int SnapshotWindow;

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

        sealed class Snapshot
        {
            public uint Frame;
            public bool Valid;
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

        public void SetEntityPosition(int entity, float x, float y)
        {
            if ((uint)entity >= (uint)TrackedEntities) return;
            entityX[entity] = x;
            entityY[entity] = y;
            entityTracked[entity] = true;
        }

        public short QueryEntity(int entity)
        {
            if ((uint)entity >= (uint)TrackedEntities || !entityTracked[entity]) return 0;
            return Gi.World.QueryAt(WorldId, GridId, LayerId, entityX[entity], entityY[entity]);
        }

        public int FindSourceIndex(uint key)
        {
            for (int i = 0; i < MaxSources; i++)
                if (sources[i].Active && sources[i].Key == key) return i;
            return -1;
        }

        public void PlaceOrUpdate(uint key, float x, float y, sbyte gain)
        {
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
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            Gi.World.Move(WorldId, sources[idx].Source, x, y);
            sources[idx].X = x;
            sources[idx].Y = y;
        }

        public void SetGain(uint key, sbyte gain)
        {
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            Gi.World.SetGain(WorldId, sources[idx].Source, gain);
            sources[idx].Gain = gain;
        }

        public void RemoveSource(uint key)
        {
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            Gi.World.Remove(WorldId, sources[idx].Source);
            sources[idx] = default;
        }

        public void CaptureSnapshot(uint frame)
        {
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            snap.Frame = frame;
            snap.Valid = true;
            Array.Copy(sources, snap.Sources, MaxSources);
            Array.Copy(entityX, snap.EntityX, TrackedEntities);
            Array.Copy(entityY, snap.EntityY, TrackedEntities);
            Array.Copy(entityTracked, snap.EntityTracked, TrackedEntities);
            Array.Copy(inArea, snap.InArea, TrackedEntities);
        }

        public bool RestoreSnapshot(uint frame)
        {
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            if (!snap.Valid || snap.Frame != frame)
                return false;

            Gi.World.Clear(WorldId);
            Array.Copy(snap.Sources, sources, MaxSources);
            Array.Copy(snap.EntityX, entityX, TrackedEntities);
            Array.Copy(snap.EntityY, entityY, TrackedEntities);
            Array.Copy(snap.EntityTracked, entityTracked, TrackedEntities);
            Array.Copy(snap.InArea, inArea, TrackedEntities);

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
