using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Bond.Unity.Sv;
using Sv.Bond;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.Gi
{
    public sealed class BondGiHostState : GiBridgeState
    {
        public BondGiHostState(
            ushort areaId = 0,
            short threshold = 10,
            sbyte defaultGain = 25,
            int trackedEntities = 256,
            int maxSources = 256,
            int snapshotWindow = 256,
            int gridPower = 6,
            float gridSize = 64f,
            int stampWidth = 3,
            int stampHeight = 3,
            sbyte stampValue = 25)
            : base(areaId: areaId, threshold: threshold, defaultGain: defaultGain, trackedEntities: trackedEntities, maxSources: maxSources,
                snapshotWindow: snapshotWindow, gridPower: gridPower, gridSize: gridSize, stampWidth: stampWidth, stampHeight: stampHeight, stampValue: stampValue)
        {
        }
    }

    public struct BondGiHost : IHostOpHandler
    {
        public BondGiHostState State;

        public BondGiHost(BondGiHostState state)
        {
            State = state;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            var core = new GiBondBridge(State);
            core.Handle(ref op, target);
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvGiBridge : IBondHostBridge
    {
        public readonly BondGiHostState State;

        public BondSvGiBridge(BondGiHostState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "com.gi.entities";

        [UnityEngine.Scripting.Preserve]

        public static IBondHostBridge Create(int[] unitSlots, float[] unitX, float[] unitY, int historyFrames)
        {
            int maxSlot = 64;
            if (unitSlots != null)
            {
                for (int i = 0; i < unitSlots.Length; i++)
                    if (unitSlots[i] + 1 > maxSlot) maxSlot = unitSlots[i] + 1;
            }

            int window = Math.Max(64, historyFrames + 16);
            var state = new BondGiHostState(
                areaId: 0,
                threshold: 10,
                defaultGain: 25,
                trackedEntities: maxSlot,
                maxSources: 256,
                snapshotWindow: window);

            if (unitSlots != null && unitX != null && unitY != null)
            {
                int n = Math.Min(unitSlots.Length, Math.Min(unitX.Length, unitY.Length));
                for (int i = 0; i < n; i++)
                    state.SetEntityPosition(unitSlots[i], unitX[i], unitY[i]);
            }

            return new BondSvGiBridge(state);
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsGi((byte)op.Kind)) return;
            var host = new BondGiHost(State);
            host.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public void Dispose() => State.Dispose();
    }
}
