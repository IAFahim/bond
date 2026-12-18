using System;
using System.Collections.Generic;
using Bond;
using Unity.Entities;

namespace Bond.Unity.Sv.Tl
{
    public sealed class BondSvTlStageBridge : IBondSceneClips
    {
        public readonly BondTlStage Stage;

        uint frame;
        uint asked;

        public BondSvTlStageBridge(BondTlStage stage)
        {
            Stage = stage ?? throw new ArgumentNullException(nameof(stage));
        }

        public string Name => "tl.unity";

        public string RestoreRefusal => Stage.WasReplaced(asked) ? Name + ", because a scene or a timeline was loaded after that frame" : Name;

        public IReadOnlyList<string> ClipNames => Stage.ClipNames;

        public bool TryGetEntity(int unit, out Entity entity) => Stage.TryGetEntity(unit, out entity);

        public void Handle(ref BondOp op, uint target)
        {
            if (BondPorts.IsTl((byte)op.Kind)) Stage.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => Stage.Capture(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges)
        {
            this.frame = frame + 1;
            Stage.Step(frame, outEdges);
        }

        public bool CanRestore(uint frame)
        {
            asked = frame;
            return Stage.CanRestore(frame);
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!Stage.Restore(frame)) return false;
            this.frame = frame;
            return true;
        }

        public bool PrepareRestore(uint frame) => Stage.PrepareRestore(frame, this.frame);

        public bool CommitRestore(uint frame)
        {
            this.frame = frame;
            return true;
        }

        public void CancelRestore() => Stage.CancelRestore();

        public void Dispose() => Stage.Dispose();
    }
}
