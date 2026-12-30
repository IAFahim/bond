using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Bond;
using Sv.Host;

namespace Sv.Bond
{
    public struct DriverTimes
    {
        public int Frames;
        public long Snapshots;
        public long Apply;
        public long SvStep;
        public long Edges;
        public long Bridges;
        public long Observe;

        public long Total => Snapshots + Apply + SvStep + Edges + Bridges + Observe;

        public double MicrosecondsPerFrame(long stage) => Frames == 0 ? 0 : stage * 1e6 / Stopwatch.Frequency / Frames;
    }

    public unsafe class BondDriver<TKernels, THost> : IDisposable
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public readonly BondLoop Bond;
        public readonly FrameLoop<TKernels> Loop;
        public THost Host;
        public float FixedDeltaTime;
        public ulong PackHash;
        public DriverTimes Timing;
        public DriverTimes LastFrameTiming;

        public FrameResult LastApply { get; private set; }
        public FrameResult LastObserve { get; private set; }
        public int LastEdgeCount { get; private set; }
        public long LastFired { get; private set; }
        public string RefusedBy { get; private set; }
        public long UntakenOps { get; private set; }
        public byte LastUntakenKind { get; private set; }
        public ushort LastUntakenVerb { get; private set; }

        public long HostChangedAt { get; private set; } = -1;

        protected bool ForwardOpsToBridges = true;

        const int InputForgetInterval = 64;
        const int MaxPooledInputs = 256;
        readonly List<IHostBridge> bridges = new List<IHostBridge>(4);
        long[] bridgeTicks = Array.Empty<long>();
        long[] lastBridgeTicks = Array.Empty<long>();
        readonly List<Edge> frameEdges = new List<Edge>(128);
        readonly List<Edge> bridgeEdges = new List<Edge>(64);
        readonly List<Edge> pendingInputs = new List<Edge>(16);
        readonly ValueWatch values = new ValueWatch();
        public ValueWatch ValueEdges => values;
        readonly Dictionary<uint, InputFrame> inputHistory = new Dictionary<uint, InputFrame>();
        Stack<Edge[]>[] freeInputFrames;
        readonly List<uint> forgetting = new List<uint>(16);
        Edge* edges;
        Edge* scratch;
        int edgeCapacity;
        readonly BondOp* remoteOps;
        readonly int maxRemoteOps;
        readonly ImportedCommand[] imported;
        uint appliedFrame;
        bool frameOpen;
        bool disposed;

        public BondDriver(BondLoop bond, FrameLoop<TKernels> loop, THost host = default, float fixedDeltaTime = 1f / 60f, int maxEdges = 4096, int maxRemoteOps = 4096)
        {
            Bond = bond;
            Loop = loop ?? throw new ArgumentNullException(nameof(loop));
            Host = host;
            FixedDeltaTime = fixedDeltaTime;
            edgeCapacity = Math.Max(64, maxEdges);
            edges = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
            scratch = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
            this.maxRemoteOps = Math.Max(64, maxRemoteOps);
            remoteOps = (BondOp*)Mem.Alloc((long)this.maxRemoteOps * sizeof(BondOp));
            imported = new ImportedCommand[this.maxRemoteOps];
        }

        protected bool IsDisposed => disposed;

        public int BridgeCount => bridges.Count;

        public IHostBridge BridgeAt(int index) => bridges[index];

        public long BridgeTicks(int index) => bridgeTicks[index];

        public long LastBridgeTicks(int index) => lastBridgeTicks[index];

        public int InputFramesKept => inputHistory.Count;

        public ReadOnlySpan<Edge> ObservedEdges => new ReadOnlySpan<Edge>(edges, LastEdgeCount);

        public void AddBridge(IHostBridge bridge)
        {
            if (bridge == null) return;
            bridges.Add(bridge);
            Array.Resize(ref bridgeTicks, bridges.Count);
            Array.Resize(ref lastBridgeTicks, bridges.Count);
        }

        public bool HostTakes(byte kind)
        {
            if (typeof(THost) != typeof(NoHostOpHandler)) return true;
            for (int i = 0; i < bridges.Count; i++)
                if (bridges[i].Takes(kind)) return true;
            return false;
        }

        public void ResetTiming()
        {
            Timing = default;
            LastFrameTiming = default;
            Array.Clear(bridgeTicks, 0, bridgeTicks.Length);
            Array.Clear(lastBridgeTicks, 0, lastBridgeTicks.Length);
        }

        public void InjectInput(ushort inputId, uint slot, uint other = BondIds.NoSlot)
        {
            pendingInputs.Add(new Edge(EdgeKind.Input, inputId, slot, other));
        }

        protected void InjectSceneEdge(Edge edge)
        {
            pendingInputs.Add(edge);
        }

        public void Tick()
        {
            ApplyNext();
            long started = Stopwatch.GetTimestamp();
            Loop.Step();
            LastFrameTiming.SvStep = Stopwatch.GetTimestamp() - started;
            ObserveLast();
        }

        public void ApplyNext()
        {
            uint frame = Bond.NextFrame;
            NoteHostChanges();
            appliedFrame = frame;
            frameOpen = true;
            long started = Stopwatch.GetTimestamp();
            for (int i = 0; i < bridges.Count; i++)
                bridges[i].CaptureSnapshot(frame);
            long snapshotted = Stopwatch.GetTimestamp();

            if (!ForwardOpsToBridges || (bridges.Count == 0 && typeof(THost) != typeof(NoHostOpHandler)))
            {
                var sink = new SvBondSink<TKernels, THost>(Loop, Host);
                LastApply = Bond.Apply(frame, ref sink);
                Host = sink.Host;
            }
            else
            {
                var forward = new ForwardToBridges { Inner = Host, Bridges = bridges };
                var sink = new SvBondSink<TKernels, ForwardToBridges>(Loop, forward);
                LastApply = Bond.Apply(frame, ref sink);
                Host = sink.Host.Inner;
                if (sink.Host.Untaken != 0)
                {
                    UntakenOps += sink.Host.Untaken;
                    LastUntakenKind = sink.Host.LastUntakenKind;
                    LastUntakenVerb = sink.Host.LastUntakenVerb;
                }
            }

            LastFrameTiming = default;
            LastFrameTiming.Snapshots = snapshotted - started;
            LastFrameTiming.Apply = Stopwatch.GetTimestamp() - snapshotted;
            Applied(frame);
        }

        public void ObserveLast()
        {
            uint frame = appliedFrame;
            long started = Stopwatch.GetTimestamp();

            frameEdges.Clear();
            int svEvents = Loop.EventCount;
            HostEvent* evs = Loop.Events;
            for (int i = 0; i < svEvents; i++)
                frameEdges.Add(new Edge(evs[i].Entered ? EdgeKind.EventEnter : EdgeKind.EventLeave, (ushort)evs[i].Event, (uint)evs[i].Slot));
            values.Observe(Bond.Reactors, Loop.World, frameEdges);

            inputHistory.TryGetValue(frame, out InputFrame earlier);
            if (earlier.Count != 0)
                AppendInputFrame(frameEdges, earlier.Edges, earlier.Count);
            if (pendingInputs.Count > 0)
            {
                frameEdges.AddRange(pendingInputs);
                int total = earlier.Count + pendingInputs.Count;
                if (earlier.Edges == null || total > earlier.Edges.Length)
                {
                    Edge[] old = earlier.Edges;
                    earlier.Edges = RentInputFrame(total);
                    if (old != null)
                    {
                        Array.Copy(old, earlier.Edges, earlier.Count);
                        RecycleInputFrame(old);
                    }
                }
                pendingInputs.CopyTo(earlier.Edges, earlier.Count);
                earlier.Count = total;
                inputHistory[frame] = earlier;
                pendingInputs.Clear();
            }
            if ((frame & (InputForgetInterval - 1)) == 0)
                ForgetInputsBefore(Bond.Input.BaseFrame);
            long edged = Stopwatch.GetTimestamp();

            long bridgeStarted = edged;
            for (int i = 0; i < bridges.Count; i++)
            {
                bridgeEdges.Clear();
                bridges[i].Step(frame, FixedDeltaTime, bridgeEdges);
                frameEdges.AddRange(bridgeEdges);
                long now = Stopwatch.GetTimestamp();
                lastBridgeTicks[i] = now - bridgeStarted;
                bridgeTicks[i] += lastBridgeTicks[i];
                bridgeStarted = now;
            }
            long bridged = bridgeStarted;

            int count = frameEdges.Count;
            Room(count);
            for (int i = 0; i < count; i++)
                edges[i] = frameEdges[i];
            if (count > 1)
                global::Bond.Edges.Sort(edges, count, scratch);
            LastEdgeCount = count;

            long firesBefore = Bond.Stats.Fires;
            var reader = new SvStateReader<TKernels>(Loop);
            LastObserve = Bond.Observe(frame, edges, count, ref reader);
            LastFired = Bond.Stats.Fires - firesBefore;
            long observed = Stopwatch.GetTimestamp();

            LastFrameTiming.Frames = 1;
            LastFrameTiming.Edges = edged - started;
            LastFrameTiming.Bridges = bridged - edged;
            LastFrameTiming.Observe = observed - bridged;
            Timing.Frames++;
            Timing.Snapshots += LastFrameTiming.Snapshots;
            Timing.Apply += LastFrameTiming.Apply;
            Timing.SvStep += LastFrameTiming.SvStep;
            Timing.Edges += LastFrameTiming.Edges;
            Timing.Bridges += LastFrameTiming.Bridges;
            Timing.Observe += LastFrameTiming.Observe;
            frameOpen = false;
            Observed(frame);
        }

        protected virtual void Applied(uint frame)
        {
        }

        protected virtual void Observed(uint frame)
        {
        }

        public bool CanGoBack(uint targetFrame, out uint start)
        {
            RefusedBy = null;
            start = Bond.NextFrame;
            if (frameOpen)
            {
                RefusedBy = "the frame in progress";
                return false;
            }
            if (targetFrame > start)
            {
                RefusedBy = "the future";
                return false;
            }
            if (targetFrame == start)
                return true;

            NoteHostChanges();
            long begin = Loop.World.Journal.BeginOf(Loop.World.EpochAtOrBefore(targetFrame));
            if (begin < 0 || begin > targetFrame)
            {
                RefusedBy = "sv";
                return false;
            }
            if (HostChangedAt >= begin)
            {
                RefusedBy = "the host's own sv spawns and kills, which Bond cannot replay";
                return false;
            }
            start = (uint)begin;
            if (!Bond.CanRewind(start))
            {
                RefusedBy = "Bond";
                return false;
            }
            for (int i = 0; i < bridges.Count; i++)
                if (!bridges[i].CanRestore(start))
                {
                    RefusedBy = bridges[i].RestoreRefusal;
                    return false;
                }
            return true;
        }

        static bool SinkTakes(ref BondOp op)
        {
            if (op.Kind != OpKind.StatAdd && op.Kind != OpKind.StatRemoveSource) return true;
            return op.Grant != 0 && op.Grant <= SvBondSource.GrantMask;
        }

        void NoteHostChanges()
        {
            long frame = Loop.World.Frame;
            Loop.Log.Commands(frame, out int count);
            if (count != 0)
                HostChangedAt = frame;
        }

        public bool TryGoBack(uint targetFrame, out uint at)
        {
            if (!CanGoBack(targetFrame, out at))
                return false;
            if (at == Bond.NextFrame)
                return true;

            frameOpen = true;
            int prepared = 0;
            bool unwindingFault = false;
            try
            {
                for (; prepared < bridges.Count; prepared++)
                    if (!bridges[prepared].PrepareRestore(at))
                    {
                        RefusedBy = bridges[prepared].RestoreRefusal;
                        return false;
                    }

                uint epoch = Loop.World.EpochAtOrBefore(targetFrame);
                if (!Loop.Rewind(epoch))
                {
                    RefusedBy = "sv";
                    return false;
                }
                uint svFrame = (uint)Loop.World.Frame;
                if (svFrame != at)
                    throw new InvalidOperationException("sv went back to " + svFrame + ", not to the start of its epoch " + at + "; Bond and the bridges were not moved.");
                if (!Bond.Rewind(svFrame))
                    throw new InvalidOperationException("Going back to " + svFrame + " passed its checks but Bond refused it; sv is already back there.");
                int ready = prepared;
                prepared = 0;
                string failed = null;
                Exception cause = null;
                for (int i = 0; i < ready; i++)
                {
                    try
                    {
                        if (bridges[i].CommitRestore(svFrame)) continue;
                    }
                    catch (Exception e)
                    {
                        cause ??= e;
                    }
                    failed ??= bridges[i].Name;
                }
                if (failed != null)
                    throw new InvalidOperationException("Going back to " + svFrame + " passed its checks but " + failed + " could not restore it; sv, Bond and the other bridges are already back there.", cause);
                values.Reseed(Bond.Reactors, Loop.World);
                RefusedBy = null;
                return true;
            }
            catch
            {
                unwindingFault = true;
                throw;
            }
            finally
            {
                try
                {
                    UnwindBridges(prepared, unwindingFault, cancelRestore: true);
                }
                finally
                {
                    frameOpen = false;
                }
            }
        }

        public bool RewindAndReplay(uint targetFrame, uint replayTo, out uint at)
        {
            int count = pendingInputs.Count;
            Edge[] waiting = null;
            if (count != 0)
            {
                waiting = RentInputFrame(count);
                pendingInputs.CopyTo(waiting);
                pendingInputs.Clear();
            }
            int begun = 0;
            bool unwindingFault = false;
            try
            {
                for (; begun < bridges.Count; begun++)
                    bridges[begun].BeginReplay();
                bool back = TryGoBack(targetFrame, out at);
                if (back)
                    while (Bond.NextFrame < replayTo)
                        Tick();
                return back;
            }
            catch
            {
                unwindingFault = true;
                throw;
            }
            finally
            {
                if (waiting != null)
                {
                    AppendInputFrame(pendingInputs, waiting, count);
                    RecycleInputFrame(waiting);
                }
                UnwindBridges(begun, unwindingFault, cancelRestore: false);
            }
        }

        void UnwindBridges(int count, bool unwindingFault, bool cancelRestore)
        {
            Exception first = null;
            while (count > 0)
            {
                try
                {
                    IHostBridge bridge = bridges[--count];
                    if (cancelRestore) bridge.CancelRestore();
                    else bridge.EndReplay();
                }
                catch (Exception fault)
                {
                    first ??= fault;
                }
            }
            if (!unwindingFault && first != null) ExceptionDispatchInfo.Capture(first).Throw();
        }

        public int ExportFramePacket(uint frame, Span<byte> dst, out int opCount)
        {
            return BondWire.WriteFrame(Bond, frame, PackHash, dst, out opCount);
        }

        public bool ImportFramePacket(ReadOnlySpan<byte> pkt, out uint pktFrame)
        {
            var buf = new Span<BondOp>(remoteOps, maxRemoteOps);
            if (!BondWire.ReadFrame(pkt, out pktFrame, out ulong packHash, out _, buf, out int count) || packHash != PackHash)
                return false;
            for (int i = 0; i < count; i++)
                if (!SinkTakes(ref remoteOps[i]))
                    return false;

            uint resumeTo = Bond.NextFrame;
            int added = 0;
            uint earliestLate = uint.MaxValue;
            int start = 0;
            while (start < count)
            {
                ushort issuer = remoteOps[start].Issuer;
                uint seq = remoteOps[start].Seq;
                uint opFrame = remoteOps[start].Frame;
                int end = start + 1;
                while (end < count && remoteOps[end].Issuer == issuer && remoteOps[end].Seq == seq && remoteOps[end].Frame == opFrame)
                    end++;

                JournalAdd add = Bond.AddRemote(remoteOps + start, end - start);
                if (add == JournalAdd.Ok || add == JournalAdd.OkLate)
                {
                    imported[added++] = new ImportedCommand { Frame = opFrame, Issuer = issuer, Seq = seq };
                    if (opFrame < resumeTo && opFrame < earliestLate)
                        earliestLate = opFrame;
                }
                else if (add != JournalAdd.Duplicate)
                {
                    TakeBack(added);
                    return false;
                }
                start = end;
            }

            if (earliestLate != uint.MaxValue && !RewindAndReplay(earliestLate, resumeTo, out _))
            {
                TakeBack(added);
                return false;
            }
            return true;
        }

        void TakeBack(int added)
        {
            for (int i = added - 1; i >= 0; i--)
                Bond.CancelCommand(imported[i].Frame, imported[i].Issuer, imported[i].Seq);
        }

        void Room(int needed)
        {
            if (needed <= edgeCapacity) return;
            int capacity = Math.Max(needed, edgeCapacity * 2);
            Mem.Free(edges);
            Mem.Free(scratch);
            edges = (Edge*)Mem.Alloc((long)capacity * sizeof(Edge));
            scratch = (Edge*)Mem.Alloc((long)capacity * sizeof(Edge));
            edgeCapacity = capacity;
        }

        void ForgetInputsBefore(uint frame)
        {
            forgetting.Clear();
            foreach (uint kept in inputHistory.Keys)
                if (kept < frame) forgetting.Add(kept);
            for (int i = 0; i < forgetting.Count; i++)
            {
                uint expired = forgetting[i];
                RecycleInputFrame(inputHistory[expired].Edges);
                inputHistory.Remove(expired);
            }
        }

        static int InputBucket(int count, out int capacity)
        {
            if (count <= 8)
            {
                capacity = count;
                return count - 1;
            }
            int bucket = 8;
            for (capacity = 16; capacity < count; capacity *= 2)
                bucket++;
            return bucket;
        }

        static void AppendInputFrame(List<Edge> dst, Edge[] edges, int count)
        {
            if (count == edges.Length)
                dst.AddRange(edges);
            else
                for (int i = 0; i < count; i++)
                    dst.Add(edges[i]);
        }

        Edge[] RentInputFrame(int count)
        {
            if (count > MaxPooledInputs) return new Edge[count];
            int bucket = InputBucket(count, out int capacity);
            Stack<Edge[]> free = freeInputFrames?[bucket];
            return free != null && free.Count != 0 ? free.Pop() : new Edge[capacity];
        }

        void RecycleInputFrame(Edge[] edges)
        {
            if (edges.Length > MaxPooledInputs) return;
            int bucket = InputBucket(edges.Length, out _);
            if (freeInputFrames == null)
                freeInputFrames = new Stack<Edge[]>[InputBucket(MaxPooledInputs, out _) + 1];
            Stack<Edge[]> free = freeInputFrames[bucket];
            if (free == null)
                freeInputFrames[bucket] = free = new Stack<Edge[]>();
            if (free.Count < InputForgetInterval)
                free.Push(edges);
        }

        struct InputFrame
        {
            public Edge[] Edges;
            public int Count;
        }

        protected virtual void Disposing()
        {
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Disposing();
            for (int i = 0; i < bridges.Count; i++)
                bridges[i].Dispose();
            bridges.Clear();
            freeInputFrames = null;
            Mem.Free(edges);
            Mem.Free(scratch);
            Mem.Free(remoteOps);
        }

        struct ImportedCommand
        {
            public uint Frame;
            public ushort Issuer;
            public uint Seq;
        }

        struct ForwardToBridges : IHostOpHandler
        {
            public THost Inner;
            public List<IHostBridge> Bridges;
            public int Untaken;
            public byte LastUntakenKind;
            public ushort LastUntakenVerb;

            public void Handle(ref BondOp op, uint target)
            {
                Inner.Handle(ref op, target);
                bool taken = typeof(THost) != typeof(NoHostOpHandler);
                for (int i = 0; i < Bridges.Count; i++)
                {
                    taken |= Bridges[i].Takes((byte)op.Kind);
                    Bridges[i].Handle(ref op, target);
                }
                if (taken) return;
                Untaken++;
                LastUntakenKind = (byte)op.Kind;
                LastUntakenVerb = op.Verb;
            }
        }
    }
}
