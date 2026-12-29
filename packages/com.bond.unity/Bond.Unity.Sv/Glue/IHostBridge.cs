using System;
using System.Collections.Generic;
using Bond;

namespace Sv.Bond
{
    public interface IHostBridge : IDisposable
    {
        string Name { get; }
        bool Takes(byte kind) => true;
        void Handle(ref BondOp op, uint target);
        void CaptureSnapshot(uint frame);
        void Step(uint frame, float deltaTime, List<Edge> outEdges);
        bool RestoreSnapshot(uint frame);
        bool CanRestore(uint frame) => false;
        string RestoreRefusal => Name;
        bool PrepareRestore(uint frame) => true;
        bool CommitRestore(uint frame) => RestoreSnapshot(frame);
        void CancelRestore() { }
        void BeginReplay() { }
        void EndReplay() { }
    }
}
