using System;
using System.Collections.Generic;
using System.Diagnostics;
using Bond;
using Sv.Host;

namespace Sv.Bond
{
    public struct SessionTimes
    {
        public int Frames;
        public long Snapshots;
        public long BondApply;
        public long SvStep;
        public long SvEdges;
        public long TlAdvance;
        public long GiStep;
        public long SaStep;
        public long BondObserve;

        public long Total => Snapshots + BondApply + SvStep + SvEdges + TlAdvance + GiStep + SaStep + BondObserve;

        public double MicrosecondsPerFrame(long stage) => Frames == 0 ? 0 : stage * 1e6 / Stopwatch.Frequency / Frames;
    }

    public sealed unsafe class BondSession<TKernels, THost> : IDisposable
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public readonly BondLoop Bond;
        public readonly FrameLoop<TKernels> Loop;
        public THost Host;
        public readonly TlBridgeState Tl;
        public readonly GiBridgeState Gi;
        public readonly SaBridgeState Sa;
        public readonly float FixedDeltaTime;
        public readonly ulong PackHash;
        public SessionTimes Times;

        Edge* edgeBuffer;
        Edge* edgeScratch;
        readonly BondOp* remoteOpBuffer;
        int edgeCapacity;
        readonly int maxRemoteOps;
        readonly List<Edge> tempEdges;
        readonly List<Edge> pendingInputEdges;
        // Inputs are history like commands: the inputs observed on each frame, so Rewind replays them.
        readonly Dictionary<uint, Edge[]> inputHistory = new Dictionary<uint, Edge[]>();
        bool disposed;

        public BondSession(
            BondLoop bond,
            FrameLoop<TKernels> loop,
            THost host = default,
            TlBridgeState tl = null,
            GiBridgeState gi = null,
            SaBridgeState sa = null,
            float fixedDeltaTime = 1f / 60f,
            ulong packHash = 0UL,
            int maxEdges = 4096,
            int maxRemoteOps = 4096)
        {
            Bond = bond;
            Loop = loop ?? throw new ArgumentNullException(nameof(loop));
            Host = host;
            Tl = tl;
            Gi = gi;
            Sa = sa;
            FixedDeltaTime = fixedDeltaTime;
            PackHash = packHash;
            edgeCapacity = Math.Max(64, maxEdges);
            this.maxRemoteOps = Math.Max(64, maxRemoteOps);
            edgeBuffer = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
            edgeScratch = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
            remoteOpBuffer = (BondOp*)Mem.Alloc((long)this.maxRemoteOps * sizeof(BondOp));
            tempEdges = new List<Edge>(128);
            pendingInputEdges = new List<Edge>(32);
        }

        public void InjectInputEdge(ushort inputId, uint slot, uint other = BondIds.NoSlot)
        {
            pendingInputEdges.Add(new Edge(EdgeKind.Input, inputId, slot, other));
        }

        public int InputFramesKept => inputHistory.Count;

        public void Tick()
        {
            uint frame = Bond.NextFrame;
            long started = Stopwatch.GetTimestamp();

            Tl?.CaptureSnapshot(frame);
            Gi?.CaptureSnapshot(frame);
            Sa?.CaptureSnapshot(frame);
            long snapshotted = Stopwatch.GetTimestamp();

            var sink = new SvBondSink<TKernels, THost>(Loop, Host);
            Bond.Apply(frame, ref sink);
            Host = sink.Host;
            long applied = Stopwatch.GetTimestamp();

            Loop.Step();
            long stepped = Stopwatch.GetTimestamp();

            tempEdges.Clear();
            int svEvents = Loop.EventCount;
            HostEvent* evs = Loop.Events;
            for (int i = 0; i < svEvents; i++)
            {
                EdgeKind k = evs[i].Entered ? EdgeKind.EventEnter : EdgeKind.EventLeave;
                tempEdges.Add(new Edge(k, (ushort)evs[i].Event, (uint)evs[i].Slot));
            }

            inputHistory.TryGetValue(frame, out Edge[] earlier);
            if (earlier != null) tempEdges.AddRange(earlier);
            if (pendingInputEdges.Count > 0)
            {
                tempEdges.AddRange(pendingInputEdges);
                var all = new Edge[(earlier?.Length ?? 0) + pendingInputEdges.Count];
                earlier?.CopyTo(all, 0);
                pendingInputEdges.CopyTo(all, earlier?.Length ?? 0);
                inputHistory[frame] = all;
                pendingInputEdges.Clear();
            }
            if ((frame & 63) == 0) ForgetInputsBefore(Bond.Input.BaseFrame);
            long edged = Stopwatch.GetTimestamp();

            Tl?.Advance(tempEdges);
            long tlDone = Stopwatch.GetTimestamp();
            Gi?.Step(tempEdges);
            long giDone = Stopwatch.GetTimestamp();
            Sa?.Step(FixedDeltaTime, tempEdges);
            long saDone = Stopwatch.GetTimestamp();

            int count = tempEdges.Count;
            if (count > edgeCapacity)
            {
                Mem.Free(edgeBuffer);
                Mem.Free(edgeScratch);
                edgeCapacity = Math.Max(count, edgeCapacity * 2);
                edgeBuffer = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
                edgeScratch = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
            }
            for (int i = 0; i < count; i++)
                edgeBuffer[i] = tempEdges[i];

            if (count > 1)
                Edges.Sort(edgeBuffer, count, edgeScratch);

            var reader = new SvStateReader<TKernels>(Loop);
            Bond.Observe(frame, edgeBuffer, count, ref reader);
            long observed = Stopwatch.GetTimestamp();

            Times.Frames++;
            Times.Snapshots += snapshotted - started;
            Times.BondApply += applied - snapshotted;
            Times.SvStep += stepped - applied;
            Times.SvEdges += edged - stepped;
            Times.TlAdvance += tlDone - edged;
            Times.GiStep += giDone - tlDone;
            Times.SaStep += saDone - giDone;
            Times.BondObserve += observed - saDone;
        }

        public bool Rewind(uint targetFrame) => RewindAndReplay(targetFrame, targetFrame);

        bool RewindAndReplay(uint targetFrame, uint replayTo)
        {
            if (targetFrame > Bond.NextFrame)
                return false;
            if (targetFrame == Bond.NextFrame)
                return true;
            if (!EveryPartReaches(targetFrame))
                return false;

            uint svEpoch = Loop.World.EpochAtOrBefore(targetFrame);
            if (!Loop.Rewind(svEpoch))
                return false;

            uint svFrame = (uint)Loop.World.Frame;
            if (!Bond.Rewind(svFrame)
                || Tl != null && !Tl.RestoreSnapshot(svFrame)
                || Gi != null && !Gi.RestoreSnapshot(svFrame)
                || Sa != null && !Sa.RestoreSnapshot(svFrame))
                throw new InvalidOperationException("Rewind to frame " + targetFrame + " passed its checks but a part could not reach sv's frame " + svFrame + "; the session is now partly rewound.");

            var waiting = pendingInputEdges.ToArray();
            pendingInputEdges.Clear();
            while (Bond.NextFrame < replayTo)
                Tick();
            pendingInputEdges.AddRange(waiting);

            return true;
        }

        void ForgetInputsBefore(uint frame)
        {
            foreach (uint kept in inputHistory.Keys)
                if (kept < frame) inputHistory.Remove(kept);
        }

        bool EveryPartReaches(uint targetFrame)
        {
            uint framesPerEpoch = (uint)Math.Max(1, Loop.World.FramesPerEpoch);
            uint earliest = targetFrame >= framesPerEpoch - 1 ? targetFrame - (framesPerEpoch - 1) : 0;
            uint depth = Bond.NextFrame - earliest;
            if (Tl != null && (!Tl.CanRewind || depth > Tl.SnapshotWindow))
                return false;
            if (Gi != null && depth > Gi.SnapshotWindow)
                return false;
            if (Sa != null && depth > Sa.SnapshotWindow)
                return false;
            return earliest >= Bond.Input.BaseFrame;
        }

        public int ExportFramePacket(uint frame, Span<byte> dst, out int opCount)
        {
            return BondWire.WriteFrame(Bond, frame, PackHash, dst, out opCount);
        }

        public bool ImportFramePacket(ReadOnlySpan<byte> pkt, out uint pktFrame)
        {
            var buf = new Span<BondOp>(remoteOpBuffer, maxRemoteOps);
            if (!BondWire.ReadFrame(pkt, out pktFrame, out _, out _, buf, out int count))
                return false;

            uint resumeTo = Bond.NextFrame;
            if (count > Bond.Input.Capacity - Bond.Input.Used)
                return false;
            for (int i = 0; i < count; i++)
                if (remoteOpBuffer[i].IsMasked && !Bond.Masks.IsLive(remoteOpBuffer[i].Mask))
                    return false;
            if (count > 0)
            {
                bool needRewind = false, added = true;
                int start = 0;
                while (added && start < count)
                {
                    ushort issuer = remoteOpBuffer[start].Issuer;
                    uint seq = remoteOpBuffer[start].Seq;
                    uint opFrame = remoteOpBuffer[start].Frame;
                    int end = start + 1;
                    while (end < count &&
                           remoteOpBuffer[end].Issuer == issuer &&
                           remoteOpBuffer[end].Seq == seq &&
                           remoteOpBuffer[end].Frame == opFrame)
                        end++;

                    int cmdOps = end - start;
                    while (cmdOps > 0)
                    {
                        int chunk = Math.Min(cmdOps, BondIds.MaxOpsPerCommand);
                        JournalAdd add = Bond.AddRemote(remoteOpBuffer + start, chunk);
                        if (add == JournalAdd.Invalid || add == JournalAdd.Full)
                        {
                            added = false;
                            break;
                        }
                        if (add == JournalAdd.OkLate)
                            needRewind = true;
                        start += chunk;
                        cmdOps -= chunk;
                    }
                }

                if (needRewind && pktFrame < resumeTo && !RewindAndReplay(pktFrame, resumeTo))
                    return false;
                return added;
            }
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Mem.Free(edgeBuffer);
            Mem.Free(edgeScratch);
            Mem.Free(remoteOpBuffer);
        }
    }
}
