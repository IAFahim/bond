using System;
using System.Collections.Generic;
using Bond;
using Bond.Unity.Sv;
using Bond.Unity.Timeline;

namespace Bond.Unity.Sv.Tl
{
    public sealed class BondSvTlBridge : IBondHostBridge
    {
        public readonly BondTlWorld World;

        public BondSvTlBridge(BondTlWorld world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
        }

        public string Name => "tl.unity";

        public static IBondHostBridge Create(int[] unitSlots, int historyFrames)
        {
            int window = Math.Max(64, historyFrames + 16);
            return new BondSvTlBridge(new BondTlWorld(unitSlots, window));
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsTl((byte)op.Kind)) return;
            World.GetHost().Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => World.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => World.Step(outEdges);

        public bool RestoreSnapshot(uint frame) => World.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => World.CanRestore(frame);

        public void Dispose() => World.Dispose();
    }
}
