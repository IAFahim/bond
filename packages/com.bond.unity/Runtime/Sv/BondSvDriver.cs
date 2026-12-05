using System;
using System.Collections.Generic;
using Bond;
using Sv.Bond;
using Sv.Host;
using Sv.Unity;

namespace Bond.Unity.Sv
{
    /// <summary>What the ECS systems see of a Bond driving an sv world: one call before sv steps, one after.</summary>
    public interface IBondSvDriver
    {
        /// <summary>Called before <c>SvStepSystem</c>. Returns false when sv must not step this update (paused, or between steps at the chosen rate).</summary>
        bool BeforeStep(float deltaTime);

        /// <summary>Called after <c>SvStepSystem</c>. Observes sv's events of the frame that just ran.</summary>
        void AfterStep();
    }

    /// <summary>Optional Unity host bridge (tl, gi, sa) attached to a <c>BondSvDriver</c> without cross-library coupling.</summary>
    public interface IBondHostBridge : IDisposable
    {
        string Name { get; }
        void Handle(ref BondOp op, uint target);
        void CaptureSnapshot(uint frame);
        void Step(uint frame, float deltaTime, List<Edge> outEdges);
        bool RestoreSnapshot(uint frame);
        bool CanRestore(uint frame) => true;
    }

    /// <summary>One line of the driver's trace: what happened, on which frame.</summary>
    public struct BondSvTraceLine
    {
        public uint Frame;
        public string Text;
    }

    /// <summary>
    /// Bond driving a real sv world (README section 9, item 4; issue #1). Each frame: Apply the frame's ops into
    /// sv (before <c>SvStepSystem</c>), sv steps, then sv's events of that frame go to <c>Observe</c> (after it).
    /// Commands come in at any time through <see cref="Admit"/>; reactors fire on sv's edges. Rewind moves sv and
    /// Bond back together and replays, so a late command or a changed history converges to the same state.
    /// Main thread only, like the Bond and sv's host.
    /// </summary>
    public sealed unsafe class BondSvDriver<TKernels, THost> : IBondSvDriver, IDisposable
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public readonly BondLoop Bond;
        public readonly SvWorld<TKernels> World;
        public THost Host;

        /// <summary>Steps per second while running. 0 or less: one step per update.</summary>
        public float StepsPerSecond = 30f;
        public bool Paused;

        public FrameResult LastApply { get; private set; }
        public FrameResult LastObserve { get; private set; }
        public int LastEdgeCount { get; private set; }
        public long FiresTotal => Bond.Stats.Fires;

        /// <summary>Edges of the last observed frame (sv events and injected inputs), for display.</summary>
        public readonly List<Edge> LastEdges = new List<Edge>(64);

        Edge* edges;
        Edge* scratch;
        int edgeCapacity;
        readonly List<Edge> pendingInputs = new List<Edge>(16);
        // Inputs are part of history like commands: the inputs observed on each frame, so a rewind replays them.
        readonly Dictionary<uint, Edge[]> inputHistory = new Dictionary<uint, Edge[]>();
        readonly List<BondSvTraceLine> trace = new List<BondSvTraceLine>(256);
        readonly List<IBondHostBridge> bridges = new List<IBondHostBridge>(3);
        readonly List<Edge> bridgeEdges = new List<Edge>(64);
        public float FixedDeltaTime = 1f / 60f;
        float accumulator;
        bool stepping;
        long frameBeforeStep;
        uint appliedFrame;
        bool disposed;

        public BondSvDriver(BondLoop bond, SvWorld<TKernels> world, THost host = default, int maxEdges = 4096)
        {
            Bond = bond;
            World = world ?? throw new ArgumentNullException(nameof(world));
            Host = host;
            edgeCapacity = Math.Max(64, maxEdges);
            edges = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
            scratch = (Edge*)Mem.Alloc((long)edgeCapacity * sizeof(Edge));
        }

        /// <summary>The frame Bond applies next. sv's frame counter runs in step with it.</summary>
        public uint Frame => Bond.NextFrame;

        public IReadOnlyList<BondSvTraceLine> Trace => trace;

        public long NotesWritten { get; private set; }

        public IReadOnlyList<IBondHostBridge> Bridges => bridges;

        public void AddBridge(IBondHostBridge bridge)
        {
            if (bridge != null) bridges.Add(bridge);
        }

        public T FindBridge<T>() where T : class, IBondHostBridge
        {
            for (int i = 0; i < bridges.Count; i++)
                if (bridges[i] is T match) return match;
            return null;
        }

        struct BridgeForwardHost : IHostOpHandler
        {
            public THost Inner;
            public List<IBondHostBridge> Bridges;

            public void Handle(ref BondOp op, uint target)
            {
                Inner.Handle(ref op, target);
                for (int i = 0; i < Bridges.Count; i++)
                    Bridges[i].Handle(ref op, target);
            }
        }

        public void Note(string text)
        {
            if (trace.Count == trace.Capacity) trace.RemoveAt(0);
            trace.Add(new BondSvTraceLine { Frame = Bond.NextFrame, Text = text });
            NotesWritten++;
        }

        /// <summary>An input edge (a button press, say) for the frame that runs next. It reaches Observe after sv steps.</summary>
        public void InjectInput(ushort inputId, uint slot, uint other = BondIds.NoSlot)
        {
            pendingInputs.Add(new Edge(EdgeKind.Input, inputId, slot, other));
        }

        /// <summary>Admits a command for the next frame. The verdict is recorded in the trace.</summary>
        public AdmitResult Admit(ref BondCommand cmd, ref BondContext ctx, ushort issuer, int confidenceBp)
        {
            AdmitResult r = Bond.Admit(ref cmd, ref ctx, issuer, confidenceBp, Bond.NextFrame);
            if (r.Late) Rewind(r.Frame);
            return r;
        }

        public AdmitResult Confirm(ushort issuer)
        {
            AdmitResult r = Bond.Confirm(issuer, Bond.NextFrame);
            if (r.Late) Rewind(r.Frame);
            return r;
        }

        public AdmitResult Close(uint grant, ushort issuer) => Bond.Close(grant, issuer, Bond.NextFrame);

        // ------------------------------------------------------------------ the frame

        public bool BeforeStep(float deltaTime)
        {
            stepping = false;
            if (disposed || World.IsDisposed || Paused) return false;
            if (StepsPerSecond > 0f)
            {
                accumulator += deltaTime;
                float period = 1f / StepsPerSecond;
                if (accumulator < period) return false;
                accumulator -= period;
                if (accumulator > period) accumulator = period;      // never run more than one step behind
            }
            ApplyNext();
            stepping = true;
            return true;
        }

        public void AfterStep()
        {
            if (!stepping) return;
            stepping = false;
            if (World.Frame == frameBeforeStep)
            {
                Note("sv did not step after Apply; Observe skipped (is SvStepSystem in the world?)");
                return;
            }
            ObserveLast();
        }

        /// <summary>One whole frame without ECS: Apply, sv Step, Observe. Used by Step while paused, by rewind replay, and by tests.</summary>
        public void Tick()
        {
            ApplyNext();
            World.Step();
            ObserveLast();
        }

        void ApplyNext()
        {
            uint frame = Bond.NextFrame;
            appliedFrame = frame;                // Apply moves NextFrame on; Observe takes the frame that was applied
            for (int i = 0; i < bridges.Count; i++) bridges[i].CaptureSnapshot(frame);
            if (bridges.Count == 0)
            {
                var sink = new SvBondSink<TKernels, THost>(World.Loop, Host);
                LastApply = Bond.Apply(frame, ref sink);
                Host = sink.Host;
            }
            else
            {
                var fwd = new BridgeForwardHost { Inner = Host, Bridges = bridges };
                var sink = new SvBondSink<TKernels, BridgeForwardHost>(World.Loop, fwd);
                LastApply = Bond.Apply(frame, ref sink);
                Host = sink.Host.Inner;
            }
            frameBeforeStep = World.Frame;
            if (LastApply != FrameResult.Ok) Note("Apply frame " + frame + ": " + LastApply);
        }

        void Room(int needed)
        {
            if (needed <= edgeCapacity) return;
            int capacity = Math.Max(needed, edgeCapacity * 2);
            Edge* grown = (Edge*)Mem.Alloc((long)capacity * sizeof(Edge));
            Mem.Copy(grown, edges, (long)edgeCapacity * sizeof(Edge));
            Mem.Free(edges);
            Mem.Free(scratch);
            edges = grown;
            scratch = (Edge*)Mem.Alloc((long)capacity * sizeof(Edge));
            edgeCapacity = capacity;
        }

        void ObserveLast()
        {
            FrameLoop<TKernels> loop = World.Loop;
            uint frame = appliedFrame;
            LastEdges.Clear();
            int count = 0;
            HostEvent* evs = loop.Events;
            Room(loop.EventCount);
            for (int i = 0; i < loop.EventCount; i++)
                edges[count++] = new Edge(evs[i].Entered ? EdgeKind.EventEnter : EdgeKind.EventLeave, (ushort)evs[i].Event, (uint)evs[i].Slot);
            inputHistory.TryGetValue(frame, out Edge[] earlier);
            if (earlier != null)
            {
                Room(count + earlier.Length);
                for (int i = 0; i < earlier.Length; i++) edges[count++] = earlier[i];
            }
            if (pendingInputs.Count > 0)
            {
                Room(count + pendingInputs.Count);
                for (int i = 0; i < pendingInputs.Count; i++) edges[count++] = pendingInputs[i];
                var all = new Edge[(earlier?.Length ?? 0) + pendingInputs.Count];
                earlier?.CopyTo(all, 0);
                pendingInputs.CopyTo(all, earlier?.Length ?? 0);
                inputHistory[frame] = all;
                pendingInputs.Clear();
            }
            if (bridges.Count > 0)
            {
                bridgeEdges.Clear();
                for (int i = 0; i < bridges.Count; i++)
                    bridges[i].Step(frame, FixedDeltaTime, bridgeEdges);
                Room(count + bridgeEdges.Count);
                for (int i = 0; i < bridgeEdges.Count; i++)
                    edges[count++] = bridgeEdges[i];
            }
            if ((frame & 63) == 0) ForgetInputsBefore(OldestRewindable);
            if (count > 1) Edges.Sort(edges, count, scratch);
            for (int i = 0; i < count; i++) LastEdges.Add(edges[i]);
            LastEdgeCount = count;

            long firesBefore = Bond.Stats.Fires;
            var reader = new SvStateReader<TKernels>(loop);
            LastObserve = Bond.Observe(frame, edges, count, ref reader);
            long fired = Bond.Stats.Fires - firesBefore;
            if (LastObserve != FrameResult.Ok) Note("Observe frame " + frame + ": " + LastObserve);
            if (fired > 0) Note(fired + (fired == 1 ? " rule fired" : " rules fired") + " on " + count + " edges");
        }

        // ------------------------------------------------------------------ rewind

        /// <summary>The oldest frame a rewind can reach: Bond keeps KeepBack frames, sv its own snapshots.</summary>
        public uint OldestRewindable
        {
            get
            {
                uint next = Bond.NextFrame;
                uint keep = (uint)Math.Max(0, Bond.Config.KeepBack);
                return next > keep ? next - keep : 0u;
            }
        }

        /// <summary>
        /// Moves sv and Bond back to <paramref name="targetFrame"/> (sv to its nearest snapshot at or before it,
        /// Bond to the same frame) and replays forward to where it was. The journal replays, reactors recompute.
        /// </summary>
        public bool Rewind(uint targetFrame)
        {
            uint resume = Bond.NextFrame;
            var waiting = pendingInputs.ToArray();      // pressed for the next new frame, not for the replayed ones
            pendingInputs.Clear();
            if (!GoBack(targetFrame, out uint at)) { pendingInputs.AddRange(waiting); return false; }
            while (Bond.NextFrame < resume) Tick();
            pendingInputs.AddRange(waiting);
            Note("rewound to " + at + " and replayed to " + resume);
            return true;
        }

        /// <summary>
        /// Moves sv and Bond back to <paramref name="targetFrame"/> and stays there. The journal keeps the commands
        /// of the later frames, so running on replays the same history unless something new is said.
        /// </summary>
        public bool GoBack(uint targetFrame, out uint at)
        {
            at = Bond.NextFrame;
            if (targetFrame >= at) return true;
            uint framesPerEpoch = (uint)Math.Max(1, World.Loop.World.FramesPerEpoch);
            if (targetFrame < OldestRewindable + framesPerEpoch - 1) targetFrame = OldestRewindable + framesPerEpoch - 1;
            if (targetFrame >= at) return true;
            uint earliest = targetFrame - (framesPerEpoch - 1);
            if (earliest < Bond.Input.BaseFrame) { Note("going back to " + targetFrame + " refused by Bond"); return false; }
            for (int i = 0; i < bridges.Count; i++)
                for (uint frame = earliest; frame <= targetFrame; frame++)
                    if (!bridges[i].CanRestore(frame))
                    {
                        Note("going back to " + targetFrame + " refused by " + bridges[i].Name);
                        return false;
                    }
            uint epoch = World.Loop.World.EpochAtOrBefore(targetFrame);
            if (!World.Loop.Rewind(epoch)) { Note("going back to " + targetFrame + " refused by sv"); return false; }
            uint svFrame = (uint)World.Loop.World.Frame;
            if (!Bond.Rewind(svFrame))
                throw new InvalidOperationException("Going back to " + svFrame + " passed its checks but Bond refused it; sv is already back there.");
            for (int i = 0; i < bridges.Count; i++)
                if (!bridges[i].RestoreSnapshot(svFrame))
                    throw new InvalidOperationException("Going back to " + svFrame + " passed its checks but " + bridges[i].Name + " could not restore it; sv and Bond are already back there.");
            accumulator = 0f;
            at = svFrame;
            return true;
        }

        void ForgetInputsBefore(uint frame)
        {
            List<uint> old = null;
            foreach (uint f in inputHistory.Keys) if (f < frame) (old ??= new List<uint>()).Add(f);
            if (old != null) foreach (uint f in old) inputHistory.Remove(f);
        }

        /// <summary>sv's digest of the current world: everything Bond applied is in it.</summary>
        public ulong Digest() => World.Digest();

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = 0; i < bridges.Count; i++) bridges[i].Dispose();
            bridges.Clear();
            Mem.Free(edges);
            Mem.Free(scratch);
        }
    }
}
