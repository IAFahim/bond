using System;
using System.Collections.Generic;
using Bond;

namespace Sv.Bond
{
    public interface IHostBridge : IDisposable
    {
        string Name { get; }
        void Handle(ref BondOp op, uint target);
        void CaptureSnapshot(uint frame);
        void Step(uint frame, float deltaTime, List<Edge> outEdges);
        bool RestoreSnapshot(uint frame);
        bool CanRestore(uint frame) => false;
    }
}
