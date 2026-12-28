using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Tl;
using Tl.Unity;
using Unity.Collections;
using Unity.Entities;

namespace Bond.Unity.Timeline
{
    public unsafe struct BondTlHost : IHostOpHandler
    {
        public BufferLookup<TimelineRequest> Requests;
        public NativeHashMap<uint, Entity> SlotToEntity;

        public BondTlHost(BufferLookup<TimelineRequest> requests, NativeHashMap<uint, Entity> slotToEntity)
        {
            Requests = requests;
            SlotToEntity = slotToEntity;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            if (!SlotToEntity.IsCreated) return;
            uint slot = target == BondIds.NoSlot ? 0u : target;
            if (!SlotToEntity.TryGetValue(slot, out Entity entity)) return;
            if (!Requests.TryGetBuffer(entity, out DynamicBuffer<TimelineRequest> buf)) return;

            Request(buf, op);
        }

        public static ushort TimelineOf(in BondOp op)
        {
            switch ((byte)op.Kind)
            {
                case BondPorts.TlSeek:
                case BondPorts.TlReverse:
                case BondPorts.TlSetSpeed:
                    return op.A != 0 ? op.A : (ushort)op.B;
                case BondPorts.TlReset:
                    return 0;
                default:
                    return op.A != 0 ? op.A : (ushort)op.Amount;
            }
        }

        public static void Request(DynamicBuffer<TimelineRequest> buf, in BondOp op)
        {
            ushort tl = TimelineOf(op);
            switch ((byte)op.Kind)
            {
                case BondPorts.TlStart:
                    if (tl != 0) buf.Add(TimelineRequest.Start(-1, tl, 0, op.Grant));
                    break;
                case BondPorts.TlStop:
                    if (op.Grant != 0 && (op.Flags & OpFlags.Undo) != 0) buf.Add(TimelineRequest.StopInstance(-1, op.Grant));
                    else if (tl != 0) buf.Add(TimelineRequest.Stop(-1, tl));
                    else buf.Add(TimelineRequest.StopAll(-1));
                    break;
                case BondPorts.TlPause:
                    if (tl != 0) buf.Add(TimelineRequest.Pause(-1, tl));
                    break;
                case BondPorts.TlResume:
                    if (tl != 0) buf.Add(TimelineRequest.Resume(-1, tl));
                    break;
                case BondPorts.TlSeek:
                    if (tl != 0) buf.Add(TimelineRequest.Seek(-1, tl, (ushort)op.Amount));
                    break;
                case BondPorts.TlReverse:
                    if (tl != 0) buf.Add(TimelineRequest.Reverse(-1, tl, op.Amount != 0 && (op.Flags & OpFlags.Undo) == 0));
                    break;
                case BondPorts.TlSetSpeed:
                    if (tl != 0) buf.Add(TimelineRequest.SetSpeed(-1, tl, (ushort)(op.Amount <= 0 ? 16 : op.Amount)));
                    break;
                case BondPorts.TlReset:
                    buf.Add(TimelineRequest.Reset(-1));
                    break;
            }
        }
    }

    public sealed class BondTlHistory : IDisposable
    {
        private readonly int _window;
        private readonly uint[] _frames;
        private readonly bool[] _valid;
        private readonly TimelineSnapshot[] _snaps;
        private TimelineSnapshotter _snapshotter;
        private bool _disposed;

        public BondTlHistory(int snapshotWindow = 256)
        {
            _window = Math.Max(8, snapshotWindow);
            _frames = new uint[_window];
            _valid = new bool[_window];
            _snaps = new TimelineSnapshot[_window];
        }

        public bool CanRewind => !_disposed;

        public void Capture(EntityManager manager, uint frame)
        {
            if (_disposed) return;
            int idx = (int)(frame % (uint)_window);
            if (!_snaps[idx].IsCreated)
                _snaps[idx] = TimelineSnapshot.Create(Allocator.Persistent);
            if (_snapshotter.Capture(manager, ref _snaps[idx]))
            {
                _frames[idx] = frame;
                _valid[idx] = true;
            }
        }

        public bool Has(uint frame)
        {
            int idx = (int)(frame % (uint)_window);
            return !_disposed && _valid[idx] && _frames[idx] == frame && _snaps[idx].IsCreated;
        }

        public bool Restore(EntityManager manager, uint frame) => Restore(manager, frame, null);

        public bool Restore(EntityManager manager, uint frame, TimelineCompanionOwners companions)
        {
            if (_disposed) return false;
            int idx = (int)(frame % (uint)_window);
            if (!_valid[idx] || _frames[idx] != frame || !_snaps[idx].IsCreated)
                return false;
            return companions == null
                ? _snapshotter.Restore(manager, in _snaps[idx])
                : _snapshotter.Restore(manager, in _snaps[idx], companions);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _snapshotter.Dispose();
            for (int i = 0; i < _snaps.Length; i++)
            {
                if (_snaps[i].IsCreated)
                    _snaps[i].Dispose();
                _snaps[i] = default;
            }
        }
    }

    [DisableAutoCreation]
    public partial struct BondTlLookupSystem : ISystem
    {
        public BufferLookup<TimelineRequest> Requests;

        public void OnCreate(ref SystemState state)
        {
            Requests = state.GetBufferLookup<TimelineRequest>(false);
        }

        public void OnUpdate(ref SystemState state)
        {
        }
    }

    public sealed unsafe class BondTlWorld : IDisposable
    {
        public readonly World EcsWorld;
        public readonly TlLibrary Library;
        public readonly BondTlHistory History;
        public NativeHashMap<uint, Entity> SlotToEntity;

        private readonly List<uint> _slots = new List<uint>(32);
        private readonly Dictionary<uint, ushort[]> _beforeIds = new Dictionary<uint, ushort[]>(32);
        private ushort[] _afterScratch = new ushort[16];
        private global::Tl.Playback[] _playbacks = new global::Tl.Playback[16];

        private readonly SystemHandle _requestsSys;
        private readonly SystemHandle _advanceSys;
        private readonly SystemHandle _eventSys;
        private readonly SystemHandle _kindTickSys;
        private readonly SystemHandle _lookupSys;
        private readonly List<SystemHandle> _extraSystems = new List<SystemHandle>(4);
        private readonly bool _hasKinds;
        private bool _disposed;

        public BondTlWorld(int[] unitSlots = null, int snapshotWindow = 256, byte[] customLibraryBytes = null, params Type[] extraKindSystems)
        {
            EcsWorld = new World("bond-tl-world");
            byte[] libBytes = customLibraryBytes ?? BuildDefaultLibrary();
            Library = TlLibrary.FromBytes(libBytes);
            Library.Publish(EcsWorld.EntityManager);
            _hasKinds = !Library.Component.View.Kinds.IsEmpty;

            History = new BondTlHistory(snapshotWindow);
            SlotToEntity = new NativeHashMap<uint, Entity>(Math.Max(16, unitSlots != null ? unitSlots.Length : 16), Allocator.Persistent);

            _lookupSys = EcsWorld.CreateSystem<BondTlLookupSystem>();
            if (_hasKinds)
            {
                _kindTickSys = EcsWorld.CreateSystem<TimelineKindTickSystem>();
                if (extraKindSystems != null)
                {
                    for (int i = 0; i < extraKindSystems.Length; i++)
                    {
                        if (extraKindSystems[i] != null)
                            _extraSystems.Add(EcsWorld.CreateSystem(extraKindSystems[i]));
                    }
                }
            }
            else
            {
                _requestsSys = EcsWorld.CreateSystem<TimelineRequestSystem>();
                _advanceSys = EcsWorld.CreateSystem<TimelineAdvanceSystem>();
                _eventSys = EcsWorld.CreateSystem<TimelineEventSystem>();
            }

            if (unitSlots != null)
            {
                for (int i = 0; i < unitSlots.Length; i++)
                    RegisterUnit((uint)unitSlots[i]);
            }
        }

        public Entity RegisterUnit(uint slot)
        {
            if (SlotToEntity.TryGetValue(slot, out Entity existing))
                return existing;
            Entity entity = EcsWorld.EntityManager.CreateEntity(typeof(global::Tl.Unity.Playback), typeof(TimelineRequest));
            SlotToEntity[slot] = entity;
            _slots.Add(slot);
            _beforeIds[slot] = new ushort[16];
            return entity;
        }

        public BondTlHost GetHost()
        {
            ref var state = ref EcsWorld.Unmanaged.ResolveSystemStateRef(_lookupSys);
            ref var sys = ref EcsWorld.Unmanaged.GetUnsafeSystemRef<BondTlLookupSystem>(_lookupSys);
            sys.Requests.Update(ref state);
            return new BondTlHost(sys.Requests, SlotToEntity);
        }

        public void Handle(ref BondOp op, uint target)
        {
            GetHost().Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame)
        {
            if (_disposed) return;
            History.Capture(EcsWorld.EntityManager, frame);
        }

        public bool CanRestore(uint frame) => !_disposed && History.Has(frame);

        public bool RestoreSnapshot(uint frame)
        {
            if (_disposed) return false;
            return History.Restore(EcsWorld.EntityManager, frame);
        }

        public void Step(List<Edge> outEdges)
        {
            if (_disposed) return;
            EntityManager em = EcsWorld.EntityManager;
            em.CompleteAllTrackedJobs();

            int[] beforeCounts = new int[_slots.Count];
            for (int i = 0; i < _slots.Count; i++)
            {
                uint slot = _slots[i];
                if (!SlotToEntity.TryGetValue(slot, out Entity entity)) continue;
                var buf = em.GetBuffer<global::Tl.Unity.Playback>(entity, true);
                beforeCounts[i] = CollectPlayingSorted(buf, _beforeIds, slot);
            }

            if (_hasKinds)
            {
                _kindTickSys.Update(EcsWorld.Unmanaged);
                for (int i = 0; i < _extraSystems.Count; i++)
                    _extraSystems[i].Update(EcsWorld.Unmanaged);
            }
            else
            {
                _requestsSys.Update(EcsWorld.Unmanaged);
                _advanceSys.Update(EcsWorld.Unmanaged);
                _eventSys.Update(EcsWorld.Unmanaged);
            }
            em.CompleteAllTrackedJobs();

            if (outEdges == null) return;

            for (int i = 0; i < _slots.Count; i++)
            {
                uint slot = _slots[i];
                if (!SlotToEntity.TryGetValue(slot, out Entity entity)) continue;
                var buf = em.GetBuffer<global::Tl.Unity.Playback>(entity, true);
                int now = CollectPlayingSorted(buf, ref _afterScratch);
                ushort[] before = _beforeIds[slot];
                int was = beforeCounts[i];

                int b = 0, a = 0;
                while (b < was || a < now)
                {
                    ushort bv = b < was ? before[b] : ushort.MaxValue;
                    ushort av = a < now ? _afterScratch[a] : ushort.MaxValue;
                    if (b < was && a < now && bv == av) { b++; a++; }
                    else if (a >= now || (b < was && bv < av)) { outEdges.Add(new Edge(EdgeKind.ClipEnd, bv, slot)); b++; }
                    else { outEdges.Add(new Edge(EdgeKind.ClipStart, av, slot)); a++; }
                }
            }
        }

        public bool IsPlaying(uint slot, ushort timeline)
        {
            if (_disposed || !SlotToEntity.TryGetValue(slot, out Entity entity)) return false;
            var buf = EcsWorld.EntityManager.GetBuffer<global::Tl.Unity.Playback>(entity, true);
            for (int i = 0; i < buf.Length; i++)
            {
                var p = buf[i];
                if (p.Timeline == timeline && (p.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0)
                    return true;
            }
            return false;
        }

        public int TickOf(uint slot, ushort timeline)
        {
            if (_disposed || !SlotToEntity.TryGetValue(slot, out Entity entity)) return -1;
            int count = ReadPlaybacks(entity);
            for (int i = 0; i < count; i++)
            {
                if (_playbacks[i].Timeline == timeline)
                    return _playbacks[i].Tick;
            }
            return -1;
        }

        public int PlayingCount(uint slot)
        {
            if (_disposed || !SlotToEntity.TryGetValue(slot, out Entity entity)) return 0;
            var buf = EcsWorld.EntityManager.GetBuffer<global::Tl.Unity.Playback>(entity, true);
            int c = 0;
            for (int i = 0; i < buf.Length; i++)
                if (buf[i].Timeline != 0 && (buf[i].Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0)
                    c++;
            return c;
        }

        public string PlayingSummary(uint slot)
        {
            if (_disposed || !SlotToEntity.TryGetValue(slot, out Entity entity)) return "0x";
            int count = ReadPlaybacks(entity);
            string s = count + "x";
            for (int i = 0; i < count; i++)
            {
                var p = _playbacks[i];
                s += " " + p.Timeline + "@" + p.Tick + "/" + (int)p.Flags + "/" + p.Rate + "/" + p.Phase;
            }
            return s;
        }

        private int ReadPlaybacks(Entity entity)
        {
            EntityManager manager = EcsWorld.EntityManager;
            int count = manager.GetBuffer<global::Tl.Unity.Playback>(entity, true).Length;
            if (_playbacks.Length < count)
                _playbacks = new global::Tl.Playback[Math.Max(count, _playbacks.Length * 2)];
            fixed (global::Tl.Playback* playbacks = _playbacks)
                return TimelineTicks.Read(manager, entity, playbacks, count);
        }

        public static byte[] BuildDefaultLibrary(int count = 8, uint duration = 60)
        {
            byte[] oneShot = BuildMinimalTlb(duration, loop: false);
            byte[] looping = BuildMinimalTlb(duration, loop: true);
            var parts = new LibraryPart[count];
            for (int i = 0; i < count; i++)
            {
                string name = i == 0 ? "Clip01_Intro" : i == 1 ? "Clip02_Loop" : "Clip" + (i + 1).ToString("D2");
                parts[i] = new LibraryPart { Name = name, Tlb = i == 1 ? looping : oneShot };
            }
            return LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);
        }

        public static byte[] BuildMinimalTlb(uint duration = 60, bool loop = false)
        {
            byte[] tlb = new byte[96];
            Span<byte> s = tlb;
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(0), 0x31424C54u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4), 6u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(8), loop ? 1u : 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(12), duration);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(16), 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(20), 1u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(24), 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(28), 80u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(32), 80u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(36), 96u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(40), 96u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(44), 96u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(48), 96u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(80), 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(84), duration);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(88), 96u);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(92), 0u);
            return tlb;
        }

        private static int CollectPlayingSorted(DynamicBuffer<global::Tl.Unity.Playback> buf, Dictionary<uint, ushort[]> map, uint slot)
        {
            ushort[] arr = map[slot];
            int count = CollectPlayingSorted(buf, ref arr);
            map[slot] = arr;
            return count;
        }

        public static int CollectPlayingSorted(DynamicBuffer<global::Tl.Unity.Playback> buf, ref ushort[] into)
        {
            if (buf.Length > into.Length)
                into = new ushort[Math.Max(buf.Length, into.Length * 2)];
            int n = 0;
            for (int s = 0; s < buf.Length; s++)
            {
                var p = buf[s];
                if (p.Timeline == 0 || (p.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) != 0)
                    continue;
                int i = n++;
                while (i > 0 && into[i - 1] > p.Timeline)
                {
                    into[i] = into[i - 1];
                    i--;
                }
                into[i] = p.Timeline;
            }
            int unique = 0;
            for (int i = 0; i < n; i++)
                if (unique == 0 || into[unique - 1] != into[i])
                    into[unique++] = into[i];
            return unique;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            History.Dispose();
            if (SlotToEntity.IsCreated) SlotToEntity.Dispose();
            if (EcsWorld != null && EcsWorld.IsCreated)
            {
                EcsWorld.EntityManager.CompleteAllTrackedJobs();
                EcsWorld.Dispose();
            }
            Library?.Dispose();
        }
    }
}
