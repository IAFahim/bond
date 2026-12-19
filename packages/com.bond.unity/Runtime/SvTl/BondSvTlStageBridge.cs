using System;
using System.Collections.Generic;
using Bond;
using Unity.Entities;

namespace Bond.Unity.Sv.Tl
{
    public sealed class BondSvTlStageBridge : IBondSceneClips, IBondCueSource
    {
        public readonly BondTlStage Stage;

        uint asked;
        bool prepared;

        public BondSvTlStageBridge(BondTlStage stage)
        {
            Stage = stage ?? throw new ArgumentNullException(nameof(stage));
        }

        public string Name => "tl.unity";

        public bool Takes(byte kind) => BondPorts.IsTl(kind);

        public string RestoreRefusal => Stage.HasOtherObjects(asked) ? Name + ", because a scene, an object or a timeline was loaded or removed after that frame" : Name;

        public IReadOnlyList<string> ClipNames => Stage.ClipNames;

        public bool TryGetEntity(int unit, out Entity entity) => Stage.TryGetEntity(unit, out entity);

        public void Handle(ref BondOp op, uint target)
        {
            if (BondPorts.IsTl((byte)op.Kind)) Stage.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => Stage.Capture(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => Stage.Step(frame, outEdges);

        public bool CanRestore(uint frame)
        {
            asked = frame;
            return Stage.CanRestore(frame);
        }

        public bool RestoreSnapshot(uint frame) => Stage.Restore(frame);

        public bool PrepareRestore(uint frame) => prepared = Stage.PrepareRestore(frame);

        public bool CommitRestore(uint frame)
        {
            prepared = false;
            return true;
        }

        public void CancelRestore()
        {
            if (!prepared) return;
            prepared = false;
            Stage.CancelRestore();
        }

        public void BeginReplay() => Stage.BeginReplay();

        public void EndReplay() => Stage.EndReplay();

        public void TakeCues(List<BondSvCue> into) => Stage.TakeCues(into);

        public void Dispose() => Stage.Dispose();
    }
}
