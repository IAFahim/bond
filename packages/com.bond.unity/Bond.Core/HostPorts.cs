using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    public static class BondPorts
    {
        public const byte TlStart = 64;
        public const byte TlStop = 65;
        public const byte TlPause = 66;
        public const byte TlResume = 67;
        public const byte TlSeek = 68;
        public const byte TlReverse = 69;
        public const byte TlSetSpeed = 70;
        public const byte TlReset = 71;

        public const byte GiPlace = 72;
        public const byte GiMove = 73;
        public const byte GiRemove = 74;
        public const byte GiStamp = 75;
        public const byte GiSetGain = 76;

        public const byte SaPlayClip = 80;
        public const byte SaTransition = 81;
        public const byte SaStop = 82;
        public const byte SaSetSpeed = 83;

        public const byte KernelSetParam = 88;
        public const byte KernelTrigger = 89;

        public const byte WireControl = 96;

        public const byte PyImpulse = 104;
        public const byte PySetEnable = 105;
        public const byte PySetLayer = 106;
        public const byte PyJointOpen = 107;
        public const byte PyJointClose = 108;
        public const byte PySetTimeScale = 109;
        public const byte PyTeleport = 110;
        public const byte PyLast = 119;

        public const byte CustomFirst = 128;

        public const ushort SaClipEdgeFirst = 0x8000;
        public const ushort SaClipEdgeLast = 0xFFFE;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ushort SaClipEdge(ushort clip) { return clip <= SaClipEdgeLast - SaClipEdgeFirst ? (ushort)(SaClipEdgeFirst + clip) : ushort.MaxValue; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSaClipEdge(uint id) { return id >= SaClipEdgeFirst && id <= SaClipEdgeLast; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsTl(byte kind) { return kind >= TlStart && kind <= TlReset; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsGi(byte kind) { return kind >= GiPlace && kind < SaPlayClip; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSa(byte kind) { return kind >= SaPlayClip && kind < KernelSetParam; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsKernel(byte kind) { return kind >= KernelSetParam && kind < WireControl; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPy(byte kind) { return kind >= PyImpulse && kind <= PyLast; }
    }

    public unsafe interface IHostOpHandler
    {
        void Handle(ref BondOp op, uint target);
    }

    public unsafe struct NoHostOpHandler : IHostOpHandler
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target) { }
    }

    public enum BondWireReadResult : byte
    {
        Ok,
        InvalidPacket,
        UnsupportedVersion,
    }

    public static unsafe class BondWire
    {
        public const uint Magic = 0x444E4F42u;
        public const int HeaderBytes = 32;
        public const uint Version = 1;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct WireHeader
        {
            public uint Magic;
            public uint Frame;
            public int OpCount;
            public uint Version;
            public ulong PackHash;
            public ulong StateHash;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ByteSize(int opCount) { return HeaderBytes + opCount * sizeof(BondOp); }

        public static int WriteFrame(BondLoop bond, uint frame, ulong packHash, Span<byte> destination, out int opCount)
        {
            int count = bond.Input.CountAt(frame);
            opCount = count;
            int total = ByteSize(count);
            if (destination.Length < total) return -1;

            WireHeader hdr = default;
            hdr.Magic = Magic;
            hdr.Frame = frame;
            hdr.OpCount = count;
            hdr.Version = Version;
            hdr.PackHash = packHash;
            hdr.StateHash = bond.StateHash();

            fixed (byte* dst = destination)
            {
                *(WireHeader*)dst = hdr;
                if (count > 0)
                    bond.CopyInputFrame(frame, (BondOp*)(dst + HeaderBytes), count);
            }
            return total;
        }

        public static bool ReadFrame(
            ReadOnlySpan<byte> packet,
            out uint frame,
            out ulong packHash,
            out ulong stateHash,
            Span<BondOp> opsOut,
            out int opCount)
        {
            return DecodeFrame(packet, out frame, out packHash, out stateHash, opsOut, out opCount) == BondWireReadResult.Ok;
        }

        public static BondWireReadResult DecodeFrame(
            ReadOnlySpan<byte> packet,
            out uint frame,
            out ulong packHash,
            out ulong stateHash,
            Span<BondOp> opsOut,
            out int opCount)
        {
            frame = 0;
            packHash = 0;
            stateHash = 0;
            opCount = 0;
            if (packet.Length < HeaderBytes) return BondWireReadResult.InvalidPacket;

            WireHeader hdr;
            fixed (byte* src = packet)
            {
                hdr = *(WireHeader*)src;
                if (hdr.Magic != Magic) return BondWireReadResult.InvalidPacket;
                if (hdr.Version != Version) return BondWireReadResult.UnsupportedVersion;
                if (hdr.OpCount < 0 || hdr.OpCount > (packet.Length - HeaderBytes) / sizeof(BondOp) || opsOut.Length < hdr.OpCount)
                    return BondWireReadResult.InvalidPacket;
                BondOp* source = (BondOp*)(src + HeaderBytes);
                for (int i = 0; i < hdr.OpCount; i++)
                    if (source[i].Frame != hdr.Frame)
                        return BondWireReadResult.InvalidPacket;
                frame = hdr.Frame;
                packHash = hdr.PackHash;
                stateHash = hdr.StateHash;
                opCount = hdr.OpCount;
                if (hdr.OpCount > 0)
                {
                    fixed (BondOp* dst = opsOut)
                        Mem.Copy(dst, source, (long)hdr.OpCount * sizeof(BondOp));
                }
            }
            return BondWireReadResult.Ok;
        }
    }
}
