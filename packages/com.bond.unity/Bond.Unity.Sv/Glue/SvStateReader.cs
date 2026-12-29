using System.Runtime.CompilerServices;
using Bond;
using Sv.Host;

namespace Sv.Bond
{
    public unsafe struct SvStateReader<TKernels> : IStateReader
        where TKernels : struct, IPackKernels
    {
        public FrameLoop<TKernels> Loop;

        public SvStateReader(FrameLoop<TKernels> loop)
        {
            Loop = loop;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Read(uint slot, ushort lane)
        {
            return Loop.Read((int)slot, lane);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Level(uint slot, ushort eventId)
        {
            return Loop.Level((int)slot, eventId);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int TemplateOf(uint slot)
        {
            return Loop.World.TemplateOf((int)(slot >> 6));
        }
    }
}
