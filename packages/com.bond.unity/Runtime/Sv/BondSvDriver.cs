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

    /// <summary>Optional Unity host bridge (tl, gi, sa) attached to a <c>BondSvDriver</c> without cross-library coupling. The frame loop that drives it is the engine-free <c>Sv.Bond.BondDriver</c>.</summary>
    public interface IBondHostBridge : IHostBridge
    {
    }

    /// <summary>One line of the driver's trace: what happened, on which frame.</summary>
    public struct BondSvTraceLine
    {
        public uint Frame;
        public string Text;
    }

    /// <summary>
    /// Bond driving a real sv world in Unity. The frame itself (Apply, sv step, Observe, inputs, bridges, rewind)
    /// is the engine-free <c>Sv.Bond.BondDriver</c>, the same code plain .NET runs; this class adds what is Unity's:
    /// the split around <c>SvStepSystem</c>, stepping at a chosen rate, the trace, and rewinds that replay to now.
    /// Main thread only, like the Bond and sv's host.
    /// </summary>
    public sealed class BondSvDriver<TKernels, THost> : BondDriver<TKernels, THost>, IBondSvDriver
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public readonly SvWorld<TKernels> World;

        /// <summary>Steps per second while running. 0 or less: one step per update.</summary>
        public float StepsPerSecond = 30f;
        public bool Paused;

        public long FiresTotal => Bond.Stats.Fires;

        /// <summary>Edges of the last observed frame (sv events and injected inputs), for display.</summary>
        public readonly List<Edge> LastEdges = new List<Edge>(64);

        readonly List<BondSvTraceLine> trace = new List<BondSvTraceLine>(256);
        readonly List<IBondHostBridge> unityBridges = new List<IBondHostBridge>(3);
        float accumulator;
        bool stepping;
        long frameBeforeStep;

        public BondSvDriver(BondLoop bond, SvWorld<TKernels> world, THost host = default, int maxEdges = 4096)
            : base(bond, LoopOf(world), host, 1f / 60f, maxEdges)
        {
            World = world;
        }

        static FrameLoop<TKernels> LoopOf(SvWorld<TKernels> world) => (world ?? throw new ArgumentNullException(nameof(world))).Loop;

        /// <summary>The frame Bond applies next. sv's frame counter runs in step with it.</summary>
        public uint Frame => Bond.NextFrame;

        public IReadOnlyList<BondSvTraceLine> Trace => trace;

        public long NotesWritten { get; private set; }

        public IReadOnlyList<IBondHostBridge> Bridges => unityBridges;

        public void AddBridge(IBondHostBridge bridge)
        {
            if (bridge == null) return;
            unityBridges.Add(bridge);
            base.AddBridge(bridge);
        }

        public T FindBridge<T>() where T : class, IBondHostBridge
        {
            for (int i = 0; i < unityBridges.Count; i++)
                if (unityBridges[i] is T match) return match;
            return null;
        }

        public void Note(string text)
        {
            if (trace.Count == trace.Capacity) trace.RemoveAt(0);
            trace.Add(new BondSvTraceLine { Frame = Bond.NextFrame, Text = text });
            NotesWritten++;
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

        public bool BeforeStep(float deltaTime)
        {
            stepping = false;
            if (IsDisposed || World.IsDisposed || Paused) return false;
            if (StepsPerSecond > 0f)
            {
                accumulator += deltaTime;
                float period = 1f / StepsPerSecond;
                if (accumulator < period) return false;
                accumulator -= period;
                if (accumulator > period) accumulator = period;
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

        protected override void Applied(uint frame)
        {
            frameBeforeStep = World.Frame;
            if (LastApply != FrameResult.Ok) Note("Apply frame " + frame + ": " + LastApply);
        }

        protected override void Observed(uint frame)
        {
            LastEdges.Clear();
            ReadOnlySpan<Edge> observed = ObservedEdges;
            for (int i = 0; i < observed.Length; i++) LastEdges.Add(observed[i]);
            if (LastObserve != FrameResult.Ok) Note("Observe frame " + frame + ": " + LastObserve);
            if (LastFired > 0) Note(LastFired + (LastFired == 1 ? " rule fired" : " rules fired") + " on " + LastEdgeCount + " edges");
        }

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

        uint Reachable(uint targetFrame)
        {
            uint framesPerEpoch = (uint)Math.Max(1, World.Loop.World.FramesPerEpoch);
            uint floor = OldestRewindable + framesPerEpoch - 1;
            return targetFrame < floor ? floor : targetFrame;
        }

        /// <summary>
        /// Moves sv and Bond back to <paramref name="targetFrame"/> (sv to its nearest snapshot at or before it,
        /// Bond to the same frame) and replays forward to where it was. The journal replays, reactors recompute.
        /// </summary>
        public bool Rewind(uint targetFrame)
        {
            uint resume = Bond.NextFrame;
            uint target = Reachable(targetFrame);
            if (target >= resume)
            {
                Note("rewound to " + resume + " and replayed to " + resume);
                return true;
            }
            if (!RewindAndReplay(target, resume, out uint at))
            {
                Note("going back to " + target + " refused by " + RefusedBy);
                return false;
            }
            accumulator = 0f;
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
            uint target = Reachable(targetFrame);
            if (target >= at) return true;
            if (!TryGoBack(target, out at))
            {
                Note("going back to " + target + " refused by " + RefusedBy);
                return false;
            }
            accumulator = 0f;
            return true;
        }

        /// <summary>sv's digest of the current world: everything Bond applied is in it.</summary>
        public ulong Digest() => World.Digest();

        protected override void Disposing()
        {
            unityBridges.Clear();
        }
    }
}
