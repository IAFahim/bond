using System;
using System.Collections.Generic;
using Bond;
using Tl;

namespace Sv.Bond
{
    public sealed unsafe class TlBridgeState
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

        sealed class Snapshot
        {
            public uint Frame;
            public bool Valid;
            public readonly int[] Counts;
            public readonly Playback[] Playbacks;

            public Snapshot(int entities, int slotsPerEntity)
            {
                Counts = new int[entities];
                Playbacks = new Playback[entities * slotsPerEntity];
            }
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
            snapshots = new Snapshot[SnapshotWindow];
            for (int i = 0; i < SnapshotWindow; i++)
                snapshots[i] = new Snapshot(TrackedEntities, maxSlotsPerEntity);
        }

        public bool CanRewind => Players.Kinds == null;

        public void CaptureSnapshot(uint frame)
        {
            if (!CanRewind)
                return;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            snap.Frame = frame;
            snap.Valid = true;
            PlaybackView view = Players.View;
            for (int e = 0; e < TrackedEntities; e++)
            {
                int count = Math.Min(view.CountOf(e), maxSlotsPerEntity);
                snap.Counts[e] = count;
                int baseIdx = e * maxSlotsPerEntity;
                Playback* run = view.RunOf(e);
                for (int s = 0; s < count; s++)
                    snap.Playbacks[baseIdx + s] = run[s];
            }
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRewind)
                return false;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            if (!snap.Valid || snap.Frame != frame)
                return false;

            for (int e = 0; e < TrackedEntities; e++)
                Players.Reset(e);
            World.ApplyRequests(Players);

            for (int e = 0; e < TrackedEntities; e++)
            {
                int count = snap.Counts[e];
                int baseIdx = e * maxSlotsPerEntity;
                for (int s = 0; s < count; s++)
                {
                    Playback p = snap.Playbacks[baseIdx + s];
                    if (p.Timeline != 0)
                        Players.Start(e, p.Timeline, p.Tick);
                }
            }
            World.ApplyRequests(Players);

            PlaybackView view = Players.View;
            for (int e = 0; e < TrackedEntities; e++)
            {
                int count = snap.Counts[e];
                int liveCount = view.CountOf(e);
                int copyCount = Math.Min(count, liveCount);
                int baseIdx = e * maxSlotsPerEntity;
                Playback* run = view.RunOf(e);
                for (int s = 0; s < copyCount; s++)
                    run[s] = snap.Playbacks[baseIdx + s];
            }
            return true;
        }

        public void Advance(List<Edge> outEdges)
        {
            PlaybackView view = Players.SystemView;
            for (int e = 0; e < TrackedEntities; e++)
                playingBeforeCount[e] = PlayingOf(view, e, playingBefore, e * maxSlotsPerEntity);

            if (Players.Kinds != null)
                World.Tick(Players, forward: true);
            else
            {
                World.ApplyRequests(Players);
                World.Advance(Players, forward: true);
            }

            if (outEdges == null)
                return;
            view = Players.SystemView;
            for (int e = 0; e < TrackedEntities; e++)
            {
                int was = playingBeforeCount[e];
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
            int count = view.CountOf(entity);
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
                    if (tl != 0) State.Players.Start(entity, tl, 0);
                    break;
                case BondPorts.TlStop:
                    if (tl != 0) State.Players.Stop(entity, tl);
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
                    if (revTl != 0) State.Players.Reverse(entity, revTl, op.Amount != 0);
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
