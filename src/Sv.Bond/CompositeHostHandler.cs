using System.Runtime.CompilerServices;
using Bond;

namespace Sv.Bond
{
    public struct CompositeHostHandler<T1, T2, T3> : IHostOpHandler
        where T1 : struct, IHostOpHandler
        where T2 : struct, IHostOpHandler
        where T3 : struct, IHostOpHandler
    {
        public T1 Tl;
        public T2 Gi;
        public T3 Sa;

        public CompositeHostHandler(T1 tl, T2 gi, T3 sa)
        {
            Tl = tl;
            Gi = gi;
            Sa = sa;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            byte kind = (byte)op.Kind;
            if (BondPorts.IsTl(kind)) Tl.Handle(ref op, target);
            else if (BondPorts.IsGi(kind)) Gi.Handle(ref op, target);
            else if (BondPorts.IsSa(kind)) Sa.Handle(ref op, target);
        }
    }
}
