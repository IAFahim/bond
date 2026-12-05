using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Bond.Unity.Sv;
using Gi;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.Gi
{
    public sealed class BondGiHostState : IDisposable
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

        public struct ActiveSource
        {
            public bool Active;
            public uint Key;
            public global::Gi.World.SourceId Source;
            public float X;
            public float Y;
            public sbyte Gain;
        }

        private sealed class Snapshot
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
                GiBytes = new byte[4096];
                Sources = new ActiveSource[maxSources];
                EntityX = new float[trackedEntities];
                EntityY = new float[trackedEntities];
                EntityTracked = new bool[trackedEntities];
                InArea = new bool[trackedEntities];
            }
        }

        private readonly ActiveSource[] _sources;
        private readonly float[] _entityX;
        private readonly float[] _entityY;
        private readonly bool[] _entityTracked;
        private readonly bool[] _inArea;
        private readonly Snapshot[] _snapshots;
        private bool _disposed;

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
        {
            WorldId = global::Gi.World.New();
            GridId = global::Gi.Grid.New(WorldId, gridPower, 0f, 0f, gridSize);
            LayerId = global::Gi.Layer.New(WorldId);
            StampId = global::Gi.Stamp.Box(WorldId, (ushort)stampWidth, (ushort)stampHeight, stampValue);
            global::Gi.World.Process(WorldId);

            AreaId = areaId;
            Threshold = threshold;
            DefaultGain = defaultGain;
            TrackedEntities = Math.Max(1, trackedEntities);
            MaxSources = Math.Max(1, maxSources);
            SnapshotWindow = Math.Max(8, snapshotWindow);

            _sources = new ActiveSource[MaxSources];
            _entityX = new float[TrackedEntities];
            _entityY = new float[TrackedEntities];
            _entityTracked = new bool[TrackedEntities];
            _inArea = new bool[TrackedEntities];
            _snapshots = new Snapshot[SnapshotWindow];
            for (int i = 0; i < SnapshotWindow; i++)
                _snapshots[i] = new Snapshot(MaxSources, TrackedEntities);
        }

        public void SetEntityPosition(int slot, float x, float y)
        {
            if ((uint)slot >= (uint)TrackedEntities) return;
            _entityX[slot] = x;
            _entityY[slot] = y;
            _entityTracked[slot] = true;
        }

        public short QuerySlot(int slot)
        {
            if (_disposed || (uint)slot >= (uint)TrackedEntities || !_entityTracked[slot]) return 0;
            return global::Gi.World.QueryAt(WorldId, GridId, LayerId, _entityX[slot], _entityY[slot]);
        }

        public short QueryAt(float x, float y)
        {
            if (_disposed) return 0;
            return global::Gi.World.QueryAt(WorldId, GridId, LayerId, x, y);
        }

        public int FindSourceIndex(uint key)
        {
            for (int i = 0; i < MaxSources; i++)
                if (_sources[i].Active && _sources[i].Key == key) return i;
            return -1;
        }

        public void PlaceOrUpdate(uint key, float x, float y, sbyte gain)
        {
            if (_disposed) return;
            int idx = FindSourceIndex(key);
            if (idx >= 0)
            {
                global::Gi.World.Move(WorldId, _sources[idx].Source, x, y);
                global::Gi.World.SetGain(WorldId, _sources[idx].Source, gain);
                _sources[idx].X = x;
                _sources[idx].Y = y;
                _sources[idx].Gain = gain;
                return;
            }

            for (int i = 0; i < MaxSources; i++)
            {
                if (!_sources[i].Active)
                {
                    var id = global::Gi.World.Place(WorldId, LayerId, x, y, StampId, gain, out var status);
                    if (status == global::Gi.World.WriteStatus.Applied)
                    {
                        _sources[i] = new ActiveSource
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
            if (_disposed) return;
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            global::Gi.World.Move(WorldId, _sources[idx].Source, x, y);
            _sources[idx].X = x;
            _sources[idx].Y = y;
        }

        public void SetGain(uint key, sbyte gain)
        {
            if (_disposed) return;
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            global::Gi.World.SetGain(WorldId, _sources[idx].Source, gain);
            _sources[idx].Gain = gain;
        }

        public void RemoveSource(uint key)
        {
            if (_disposed) return;
            int idx = FindSourceIndex(key);
            if (idx < 0) return;
            global::Gi.World.Remove(WorldId, _sources[idx].Source);
            _sources[idx] = default;
        }

        public void CaptureSnapshot(uint frame)
        {
            if (_disposed) return;
            Snapshot snap = _snapshots[frame % (uint)SnapshotWindow];
            int size = global::Gi.World.SnapshotSize(WorldId);
            if (size == 0)
            {
                global::Gi.World.Process(WorldId);
                size = global::Gi.World.SnapshotSize(WorldId);
            }
            if (size <= 0) return;

            if (snap.GiBytes.Length < size)
                snap.GiBytes = new byte[Math.Max(size, snap.GiBytes.Length * 2)];

            if (!global::Gi.World.TrySnapshot(WorldId, snap.GiBytes, out int written))
                return;

            snap.Frame = frame;
            snap.GiByteCount = written;
            snap.Valid = true;
            Array.Copy(_sources, snap.Sources, MaxSources);
            Array.Copy(_entityX, snap.EntityX, TrackedEntities);
            Array.Copy(_entityY, snap.EntityY, TrackedEntities);
            Array.Copy(_entityTracked, snap.EntityTracked, TrackedEntities);
            Array.Copy(_inArea, snap.InArea, TrackedEntities);
        }

        public bool CanRestore(uint frame)
        {
            if (_disposed) return false;
            Snapshot snap = _snapshots[frame % (uint)SnapshotWindow];
            return snap.Valid && snap.Frame == frame && snap.GiByteCount > 0;
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame))
                return false;
            Snapshot snap = _snapshots[frame % (uint)SnapshotWindow];
            byte freshWorld = global::Gi.World.New();
            if (!global::Gi.World.TryRestore(freshWorld, new ReadOnlySpan<byte>(snap.GiBytes, 0, snap.GiByteCount)))
            {
                global::Gi.World.Free(freshWorld);
                return false;
            }

            global::Gi.World.Free(WorldId);
            WorldId = freshWorld;
            Array.Copy(snap.Sources, _sources, MaxSources);
            Array.Copy(snap.EntityX, _entityX, TrackedEntities);
            Array.Copy(snap.EntityY, _entityY, TrackedEntities);
            Array.Copy(snap.EntityTracked, _entityTracked, TrackedEntities);
            Array.Copy(snap.InArea, _inArea, TrackedEntities);
            return true;
        }

        public void Step(List<Edge> outEdges)
        {
            if (_disposed) return;
            global::Gi.World.Process(WorldId);
            for (int e = 0; e < TrackedEntities; e++)
            {
                if (!_entityTracked[e]) continue;
                short val = global::Gi.World.QueryAt(WorldId, GridId, LayerId, _entityX[e], _entityY[e]);
                bool nowIn = val >= Threshold;
                if (nowIn != _inArea[e])
                {
                    _inArea[e] = nowIn;
                    EdgeKind kind = nowIn ? EdgeKind.AreaEnter : EdgeKind.AreaLeave;
                    outEdges?.Add(new Edge(kind, AreaId, (uint)e));
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            global::Gi.World.Free(WorldId);
        }
    }

    public unsafe struct BondGiHost : IHostOpHandler
    {
        public BondGiHostState State;

        public BondGiHost(BondGiHostState state)
        {
            State = state;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            if (State == null) return;
            uint key = op.Grant != 0 ? op.Grant : (target != BondIds.NoSlot ? (0x80000000u | target) : 0xFFFFFFFFu);

            switch ((byte)op.Kind)
            {
                case BondPorts.GiPlace:
                {
                    float x;
                    float y;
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

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvGiBridge : IBondHostBridge
    {
        public readonly BondGiHostState State;

        public BondSvGiBridge(BondGiHostState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "com.gi.entities";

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
}
