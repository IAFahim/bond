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

    public sealed class BondSession<TKernels, THost> : BondDriver<TKernels, THost>
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public readonly TlBridgeState Tl;
        public readonly GiBridgeState Gi;
        public readonly SaBridgeState Sa;

        readonly int tlIndex = -1;
        readonly int giIndex = -1;
        readonly int saIndex = -1;
        SessionTimes timesBefore;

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
            : base(bond, loop, host, fixedDeltaTime, maxEdges, maxRemoteOps)
        {
            ForwardOpsToBridges = false;
            PackHash = packHash;
            Tl = tl;
            Gi = gi;
            Sa = sa;
            if (tl != null)
            {
                tlIndex = BridgeCount;
                AddBridge(new TlHostBridge(tl));
            }
            if (gi != null)
            {
                giIndex = BridgeCount;
                AddBridge(new GiHostBridge(gi));
            }
            if (sa != null)
            {
                saIndex = BridgeCount;
                AddBridge(new SaHostBridge(sa));
            }
        }

        public SessionTimes Times
        {
            get
            {
                SessionTimes t = timesBefore;
                t.Frames += Timing.Frames;
                t.Snapshots += Timing.Snapshots;
                t.BondApply += Timing.Apply;
                t.SvStep += Timing.SvStep;
                t.SvEdges += Timing.Edges;
                t.TlAdvance += tlIndex < 0 ? 0 : BridgeTicks(tlIndex);
                t.GiStep += giIndex < 0 ? 0 : BridgeTicks(giIndex);
                t.SaStep += saIndex < 0 ? 0 : BridgeTicks(saIndex);
                t.BondObserve += Timing.Observe;
                return t;
            }
            set
            {
                timesBefore = value;
                ResetTiming();
            }
        }

        public void InjectInputEdge(ushort inputId, uint slot, uint other = BondIds.NoSlot) => InjectInput(inputId, slot, other);

        public bool Rewind(uint targetFrame) => RewindAndReplay(targetFrame, targetFrame, out _);
    }
}
