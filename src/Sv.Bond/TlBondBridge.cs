using System;
using System.Collections.Generic;
using Bond;
using Tl;

namespace Sv.Bond
{
    public sealed unsafe class TlBridgeState : IDisposable
    {
        public readonly TimelineWorld World;
        public readonly PlaybackTable Players;
        public readonly int TrackedEntities;
        public readonly int SnapshotWindow;

        readonly Snapshot[] snapshots;
        readonly int maxSlotsPerEntity;
        readonly ushort[] playingBefore;
        readonly int[] playingBeforeCount;
        readonly ushort[] playingAfter;
        readonly ushort[] singleBefore;
        bool disposed;

        struct Snapshot
        {
            public uint Frame;
            public bool Valid;
            public PlaybackImage Image;
        }

        public TlBridgeState(TimelineWorld world, PlaybackTable players, int trackedEntities = 64, int snapshotWindow = 256)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Players = players ?? throw new ArgumentNullException(nameof(players));
            TrackedEntities = Math.Min(trackedEntities, players.EntityCapacity);
            SnapshotWindow = Math.Max(8, snapshotWindow);
            maxSlotsPerEntity = PlaybackTable.MaxSlots;
            playingBefore = new ushort[TrackedEntities * maxSlotsPerEntity];
            playingBeforeCount = new int[TrackedEntities];
            playingAfter = new ushort[maxSlotsPerEntity];
            singleBefore = new ushort[TrackedEntities];
            snapshots = new Snapshot[SnapshotWindow];
        }

        public bool CanRewind => !disposed;

        public void CaptureSnapshot(uint frame)
        {
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            snap.Image ??= new PlaybackImage();
            Players.Save(snap.Image);
            snap.Frame = frame;
            snap.Valid = true;
        }

        public bool CanRestore(uint frame)
        {
            if (!CanRewind)
                return false;
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            return snap.Valid && snap.Frame == frame;
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame))
                return false;
            Players.Restore(snapshots[frame % (uint)SnapshotWindow].Image);
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = 0; i < snapshots.Length; i++)
            {
                snapshots[i].Image?.Dispose();
                snapshots[i] = default;
            }
        }

        public void Advance(List<Edge> outEdges)
        {
            if (outEdges == null)
            {
                if (Players.Kinds != null)
                    World.Tick(Players, forward: true);
                else
                {
                    World.ApplyRequests(Players);
                    World.Advance(Players, forward: true);
                }
                return;
            }

            PlaybackView view = Players.SystemView;
            int tracked = TrackedEntities;
            for (int e = 0; e < tracked; e++)
            {
                int count = view.SlotCountOf(e);
                if (count == 0)
                {
                    playingBeforeCount[e] = 0;
                    continue;
                }
                if (count == 1)
                {
                    Playback p = view.RunOf(e)[0];
                    if (p.Timeline != 0 && (p.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0)
                    {
                        playingBeforeCount[e] = 1;
                        singleBefore[e] = p.Timeline;
                    }
                    else
                    {
                        playingBeforeCount[e] = 0;
                    }
                    continue;
                }
                int unique = PlayingOf(view, e, playingBefore, e * maxSlotsPerEntity);
                playingBeforeCount[e] = unique;
                if (unique == 1)
                    singleBefore[e] = playingBefore[e * maxSlotsPerEntity];
            }

            if (Players.Kinds != null)
                World.Tick(Players, forward: true);
            else
            {
                World.ApplyRequests(Players);
                World.Advance(Players, forward: true);
            }

            view = Players.SystemView;
            for (int e = 0; e < tracked; e++)
            {
                int was = playingBeforeCount[e];
                int count = view.SlotCountOf(e);
                if (was <= 1 && count <= 1)
                {
                    ushort afterTl = 0;
                    if (count == 1)
                    {
                        Playback p = view.RunOf(e)[0];
                        if (p.Timeline != 0 && (p.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0)
                            afterTl = p.Timeline;
                    }
                    if (was == 0)
                    {
                        if (afterTl != 0)
                            outEdges.Add(new Edge(EdgeKind.ClipStart, afterTl, (uint)e));
                    }
                    else
                    {
                        ushort beforeTl = singleBefore[e];
                        if (afterTl == 0)
                            outEdges.Add(new Edge(EdgeKind.ClipEnd, beforeTl, (uint)e));
                        else if (beforeTl != afterTl)
                        {
                            if (beforeTl < afterTl)
                            {
                                outEdges.Add(new Edge(EdgeKind.ClipEnd, beforeTl, (uint)e));
                                outEdges.Add(new Edge(EdgeKind.ClipStart, afterTl, (uint)e));
                            }
                            else
                            {
                                outEdges.Add(new Edge(EdgeKind.ClipStart, afterTl, (uint)e));
                                outEdges.Add(new Edge(EdgeKind.ClipEnd, beforeTl, (uint)e));
                            }
                        }
                    }
                    continue;
                }
                if (was == 1)
                    playingBefore[e * maxSlotsPerEntity] = singleBefore[e];
                int now = PlayingOf(view, e, playingAfter, 0);
                int b = e * maxSlotsPerEntity, bEnd = b + was, a = 0;
                while (b < bEnd || a < now)
                {
                    ushort before = b < bEnd ? playingBefore[b] : ushort.MaxValue;
                    ushort after = a < now ? playingAfter[a] : ushort.MaxValue;
                    if (b < bEnd && a < now && before == after) { b++; a++; }
                    else if (a >= now || (b < bEnd && before < after)) { outEdges.Add(new Edge(EdgeKind.ClipEnd, before, (uint)e)); b++; }
                    else { outEdges.Add(new Edge(EdgeKind.ClipStart, after, (uint)e)); a++; }
                }
            }
        }

        static int PlayingOf(PlaybackView view, int entity, ushort[] into, int at)
        {
            int count = view.SlotCountOf(entity);
            Playback* run = view.RunOf(entity);
            int n = 0;
            for (int s = 0; s < count; s++)
            {
                Playback p = run[s];
                if (p.Timeline == 0 || (p.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) != 0)
                    continue;
                int i = n++;
                while (i > 0 && into[at + i - 1] > p.Timeline)
                {
                    into[at + i] = into[at + i - 1];
                    i--;
                }
                into[at + i] = p.Timeline;
            }
            int unique = 0;
            for (int i = 0; i < n; i++)
                if (unique == 0 || into[at + unique - 1] != into[at + i])
                    into[at + unique++] = into[at + i];
            return unique;
        }
    }

    public sealed class TlHostBridge : IHostBridge
    {
        public readonly TlBridgeState State;

        public TlHostBridge(TlBridgeState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "tl";

        public bool Takes(byte kind) => BondPorts.IsTl(kind);

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsTl((byte)op.Kind)) return;
            var host = new TlBondBridge(State);
            host.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Advance(outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public void Dispose()
        {
        }
    }

    public unsafe struct TlBondBridge : IHostOpHandler
    {
        public TlBridgeState State;

        public TlBondBridge(TlBridgeState state)
        {
            State = state;
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (State == null) return;
            int entity = target == BondIds.NoSlot ? 0 : (int)target;
            if ((uint)entity >= (uint)State.Players.EntityCapacity) return;

            ushort tl = op.A != 0 ? op.A : (ushort)op.Amount;
            switch ((byte)op.Kind)
            {
                case BondPorts.TlStart:
                    if (tl != 0) State.Players.Start(entity, tl, 0, op.Grant);
                    break;
                case BondPorts.TlStop:
                    if (op.Grant != 0 && (op.Flags & OpFlags.Undo) != 0) State.Players.StopInstance(entity, op.Grant);
                    else if (tl != 0) State.Players.Stop(entity, tl);
                    else State.Players.StopAll(entity);
                    break;
                case BondPorts.TlPause:
                    if (tl != 0) State.Players.Pause(entity, tl);
                    break;
                case BondPorts.TlResume:
                    if (tl != 0) State.Players.Resume(entity, tl);
                    break;
                case BondPorts.TlSeek:
                {
                    ushort seekTl = op.A != 0 ? op.A : (ushort)op.B;
                    if (seekTl != 0) State.Players.Seek(entity, seekTl, (ushort)op.Amount);
                    break;
                }
                case BondPorts.TlReverse:
                {
                    ushort revTl = op.A != 0 ? op.A : (ushort)op.B;
                    if (revTl != 0) State.Players.Reverse(entity, revTl, op.Amount != 0 && (op.Flags & OpFlags.Undo) == 0);
                    break;
                }
                case BondPorts.TlSetSpeed:
                {
                    ushort spdTl = op.A != 0 ? op.A : (ushort)op.B;
                    ushort rate = (ushort)(op.Amount <= 0 ? 16 : op.Amount);
                    if (spdTl != 0) State.Players.SetSpeed(entity, spdTl, rate);
                    break;
                }
                case BondPorts.TlReset:
                    State.Players.Reset(entity);
                    break;
            }
        }
    }
}
