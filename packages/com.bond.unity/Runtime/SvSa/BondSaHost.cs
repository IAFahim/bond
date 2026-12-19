using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Bond.Unity.Sv;
using Sv.Bond;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.Sa
{
    public sealed class BondSaHostState : SaBridgeState
    {
        public BondSaHostState(float[] durations = null, int trackedEntities = 256, int maxStatesPerEntity = 8, int snapshotWindow = 256)
            : base(durations ?? DefaultDurations(), Math.Max(1, trackedEntities), maxStatesPerEntity, snapshotWindow)
        {
        }

        static float[] DefaultDurations()
        {
            var d = new float[16];
            d[0] = 1.0f;
            d[1] = 0.5f;
            for (int i = 2; i < d.Length; i++) d[i] = 1.0f;
            return d;
        }
    }

    public struct BondSaHost : IHostOpHandler
    {
        public BondSaHostState State;

        public BondSaHost(BondSaHostState state)
        {
            State = state;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            var core = new SaMotionBridge(State);
            core.Handle(ref op, target);
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvSaBridge : IBondHostBridge
    {
        public readonly BondSaHostState State;

        readonly bool[] playedElsewhere;

        public BondSvSaBridge(BondSaHostState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            playedElsewhere = new bool[state.TrackedEntities];
        }

        public void PlayElsewhere(uint slot)
        {
            if (slot < (uint)playedElsewhere.Length) playedElsewhere[slot] = true;
        }

        public bool PlaysElsewhere(uint slot) => slot < (uint)playedElsewhere.Length && playedElsewhere[slot];

        public string Name => "com.sa.motion.unity";

        public bool Takes(byte kind) => kind >= BondPorts.SaPlayClip && kind <= BondPorts.SaSetSpeed;

        [UnityEngine.Scripting.Preserve]

        public static IBondHostBridge Create(int[] unitSlots, int historyFrames)
        {
            int maxSlot = 64;
            if (unitSlots != null)
            {
                for (int i = 0; i < unitSlots.Length; i++)
                    if (unitSlots[i] + 1 > maxSlot) maxSlot = unitSlots[i] + 1;
            }
            int window = Math.Max(64, historyFrames + 16);
            return new BondSvSaBridge(new BondSaHostState(trackedEntities: maxSlot, snapshotWindow: window));
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsSa((byte)op.Kind) || PlaysElsewhere(target)) return;
            var host = new BondSaHost(State);
            host.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.StepForBond(deltaTime, outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public void Dispose()
        {
        }
    }
}
