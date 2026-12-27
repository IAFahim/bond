using System;
using System.Collections.Generic;
using Bond;
using Sv.Bond;
using Sv.Host;
using Sv.Unity;

namespace Bond.Unity.Sv
{
    public interface IBondSvDriver
    {
        bool BeforeStep(float deltaTime);

        void AfterStep();
    }

    public interface IBondSceneReactions
    {
        bool Listening { get; }
        void React(int unit, EdgeKind kind, ushort id, int otherUnit);
    }

    public interface IBondHostBridge : IHostBridge
    {
    }

    public struct BondSvCue
    {
        public uint Slot;
        public BondCommand Command;
    }

    public interface IBondCueSource
    {
        void TakeCues(List<BondSvCue> into);
    }

    public struct BondSvTraceLine
    {
        public uint Frame;
        public string Text;
    }

    public sealed class BondSvDriver<TKernels, THost> : BondDriver<TKernels, THost>, IBondSvDriver, IBondSceneReactions
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public readonly SvWorld<TKernels> World;

        public float StepsPerSecond = 30f;
        public bool Paused;

        int[] sceneSlots;

        public void ListenToScene(int[] unitSlots) => sceneSlots = unitSlots;

        bool IBondSceneReactions.Listening => sceneSlots != null && !Paused && !IsDisposed;

        void IBondSceneReactions.React(int unit, EdgeKind kind, ushort id, int otherUnit)
        {
            if (sceneSlots != null && (uint)unit < (uint)sceneSlots.Length && !Paused && !IsDisposed)
            {
                uint other = (uint)otherUnit < (uint)sceneSlots.Length ? (uint)sceneSlots[otherUnit] : BondIds.NoSlot;
                InjectSceneEdge(new Edge(kind, id, (uint)sceneSlots[unit], other));
            }
        }

        public long FiresTotal => Bond.Stats.Fires;

        public readonly List<Edge> LastEdges = new List<Edge>(64);

        public ushort CueIssuer;
        public int CueConfidenceBp = 10000;
        public Action<BondSvCue, AdmitResult> CueAdmitted;

        readonly List<BondSvCue> cues = new List<BondSvCue>(8);

        readonly List<BondSvTraceLine> trace = new List<BondSvTraceLine>(256);
        readonly List<IBondHostBridge> unityBridges = new List<IBondHostBridge>(3);
        float accumulator;
        bool stepping;
        long frameBeforeStep;
        long untakenTold;

        public Func<ushort, string> NameVerb;

        public BondSvDriver(BondLoop bond, SvWorld<TKernels> world, THost host = default, int maxEdges = 4096)
            : base(bond, LoopOf(world), host, 1f / 60f, maxEdges)
        {
            World = world;
        }

        static FrameLoop<TKernels> LoopOf(SvWorld<TKernels> world) => (world ?? throw new ArgumentNullException(nameof(world))).Loop;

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

        public string VerbText(ushort verb) => NameVerb != null ? NameVerb(verb) : "verb " + verb;

        public void Note(string text)
        {
            if (trace.Count == trace.Capacity) trace.RemoveAt(0);
            trace.Add(new BondSvTraceLine { Frame = Bond.NextFrame, Text = text });
            NotesWritten++;
        }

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

        public int AdmitCues()
        {
            if (IsDisposed) return 0;
            cues.Clear();
            for (int i = 0; i < unityBridges.Count; i++)
                if (unityBridges[i] is IBondCueSource source) source.TakeCues(cues);
            for (int i = 0; i < cues.Count; i++)
            {
                BondSvCue cue = cues[i];
                BondCommand cmd = cue.Command;
                BondContext ctx = BondContext.Empty(Bond.NextFrame);
                ctx.Speaker = cue.Slot;
                ctx.Target = cue.Slot;
                ctx.Aimed = cue.Slot;
                AdmitResult r = Admit(ref cmd, ref ctx, CueIssuer, CueConfidenceBp);
                if (CueAdmitted != null) CueAdmitted(cue, r);
                else Note("timeline cue on slot " + cue.Slot + ": verb " + cmd.Verb + " -> " + r.Verdict);
            }
            return cues.Count;
        }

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
            AdmitCues();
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
            if (UntakenOps != untakenTold)
            {
                Note(UntakenOps - untakenTold + " op(s) of " + VerbText(LastUntakenVerb) + " (host port " + LastUntakenKind + ") reached no host bridge and did nothing; install the package that handles it");
                untakenTold = UntakenOps;
            }
        }

        protected override void Observed(uint frame)
        {
            LastEdges.Clear();
            ReadOnlySpan<Edge> observed = ObservedEdges;
            for (int i = 0; i < observed.Length; i++) LastEdges.Add(observed[i]);
            if (LastObserve != FrameResult.Ok) Note("Observe frame " + frame + ": " + LastObserve);
            if (LastFired > 0) Note(LastFired + (LastFired == 1 ? " rule fired" : " rules fired") + " on " + LastEdgeCount + " edges");
        }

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

        public ulong Digest() => World.Digest();

        protected override void Disposing()
        {
            unityBridges.Clear();
        }
    }
}
