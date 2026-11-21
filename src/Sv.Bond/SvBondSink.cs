using System.Runtime.CompilerServices;
using Bond;
using Sv.Host;

namespace Sv.Bond
{
    public unsafe struct SvBondSink<TKernels, THost> : IOpSink
        where TKernels : struct, IPackKernels
        where THost : struct, IHostOpHandler
    {
        public FrameLoop<TKernels> Loop;
        public THost Host;

        public SvBondSink(FrameLoop<TKernels> loop, THost host)
        {
            Loop = loop;
            Host = host;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Op(ref BondOp op)
        {
            switch (op.Kind)
            {
                case OpKind.Send:
                {
                    int src = op.Source == BondIds.NoSlot ? EffectKey.NoSource : (int)op.Source;
                    Loop.Send((int)op.Target, src, op.RecordKind, op.RecordChannel, op.Amount, op.B == 0 ? 1 : op.B, Origin.Direct);
                    break;
                }
                case OpKind.StatAdd:
                {
                    StatOp s = StatOp.Add((int)op.Target, op.A, (ShapeKind)op.Shape, op.Amount, SvBondSource.FromGrant(op.Grant), long.MaxValue, (StatLayer)op.Layer);
                    Loop.Modify(in s);
                    break;
                }
                case OpKind.StatRemoveSource:
                {
                    StatOp s = StatOp.RemoveSource((int)op.Target, SvBondSource.FromGrant(op.Grant));
                    Loop.Modify(in s);
                    break;
                }
                default:
                    if (op.Kind >= OpKind.HostFirst)
                        Host.Handle(ref op, op.Target);
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
        {
            switch (op.Kind)
            {
                case OpKind.Send:
                {
                    var v = new SendVisitor
                    {
                        Loop = Loop,
                        Source = op.Source == BondIds.NoSlot ? EffectKey.NoSource : (int)op.Source,
                        RecordKind = op.RecordKind,
                        RecordChannel = op.RecordChannel,
                        Amount = op.Amount,
                        Hits = op.B == 0 ? 1 : op.B,
                    };
                    ChunkMask.ForEach(words, chunkCount, ref v);
                    break;
                }
                case OpKind.StatAdd:
                {
                    var v = new StatAddVisitor
                    {
                        Loop = Loop,
                        Stat = op.A,
                        Shape = (ShapeKind)op.Shape,
                        Amount = op.Amount,
                        Source = SvBondSource.FromGrant(op.Grant),
                        Layer = (StatLayer)op.Layer,
                    };
                    ChunkMask.ForEach(words, chunkCount, ref v);
                    break;
                }
                case OpKind.StatRemoveSource:
                {
                    var v = new StatRemoveVisitor
                    {
                        Loop = Loop,
                        Source = SvBondSource.FromGrant(op.Grant),
                    };
                    ChunkMask.ForEach(words, chunkCount, ref v);
                    break;
                }
                default:
                    if (op.Kind >= OpKind.HostFirst)
                    {
                        var v = new HostVisitor { Host = Host, Op = op };
                        ChunkMask.ForEach(words, chunkCount, ref v);
                        Host = v.Host;
                    }
                    break;
            }
        }

        struct SendVisitor : ISlotVisitor
        {
            public FrameLoop<TKernels> Loop;
            public int Source;
            public byte RecordKind;
            public byte RecordChannel;
            public int Amount;
            public int Hits;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Visit(uint slot)
            {
                Loop.Send((int)slot, Source, RecordKind, RecordChannel, Amount, Hits, Origin.Direct);
            }
        }

        struct StatAddVisitor : ISlotVisitor
        {
            public FrameLoop<TKernels> Loop;
            public ushort Stat;
            public ShapeKind Shape;
            public int Amount;
            public int Source;
            public StatLayer Layer;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Visit(uint slot)
            {
                StatOp s = StatOp.Add((int)slot, Stat, Shape, Amount, Source, long.MaxValue, Layer);
                Loop.Modify(in s);
            }
        }

        struct StatRemoveVisitor : ISlotVisitor
        {
            public FrameLoop<TKernels> Loop;
            public int Source;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Visit(uint slot)
            {
                StatOp s = StatOp.RemoveSource((int)slot, Source);
                Loop.Modify(in s);
            }
        }

        struct HostVisitor : ISlotVisitor
        {
            public THost Host;
            public BondOp Op;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Visit(uint slot)
            {
                Host.Handle(ref Op, slot);
            }
        }
    }
}
