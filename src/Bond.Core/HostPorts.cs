using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    /// <summary>
    /// Standardized HostOp port ranges (OpKind 64..255) so Bond connects to sv, tl, Gi, SA,
    /// ecs-kernels, and P2P transports (Pinhole.Net) with zero coupling inside Bond.Core.
    /// </summary>
    public static class BondPorts
    {
        // tl / tl.unity (64..71)
        public const byte TlStart = 64;
        public const byte TlStop = 65;
        public const byte TlPause = 66;
        public const byte TlResume = 67;
        public const byte TlSeek = 68;
        public const byte TlReverse = 69;
        public const byte TlSetSpeed = 70;
        public const byte TlReset = 71;

        // Gi / grid-influence (72..79)
        public const byte GiPlace = 72;
        public const byte GiMove = 73;
        public const byte GiRemove = 74;
        public const byte GiStamp = 75;
        public const byte GiSetGain = 76;

        // SA / sa-motion (80..87)
        public const byte SaPlayClip = 80;
        public const byte SaTransition = 81;
        public const byte SaStop = 82;
        public const byte SaSetSpeed = 83;

        // ecs-kernels (88..95)
        public const byte KernelSetParam = 88;
        public const byte KernelTrigger = 89;

        // Transport / P2P control (96..127)
        public const byte WireControl = 96;

        // Open game / custom extension ports (128..255)
        public const byte CustomFirst = 128;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsTl(byte kind) { return kind >= TlStart && kind <= TlReset; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsGi(byte kind) { return kind >= GiPlace && kind < SaPlayClip; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSa(byte kind) { return kind >= SaPlayClip && kind < KernelSetParam; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsKernel(byte kind) { return kind >= KernelSetParam && kind < WireControl; }
    }

    /// <summary>Struct-constrained zero-virtual-call handler for HostOpKind >= 64.</summary>
    public unsafe interface IHostOpHandler
    {
        void Handle(ref BondOp op, uint target);
    }

    /// <summary>No-op handler eliminated by JIT / Burst when unused.</summary>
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

    /// <summary>
    /// Zero-allocation deterministic frame wire codec for P2P / Pinhole.Net replication.
    /// Encodes one input frame of BondOps with PackHash and StateHash.
    /// </summary>
    public static unsafe class BondWire
    {
        public const uint Magic = 0x444E4F42u; // "BOND"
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

        /// <summary>
        /// Writes a frame's input ops into destination (0 B managed allocation).
        /// Returns total byte count written, or -1 if destination is too small.
        /// </summary>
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

        /// <summary>
        /// Reads and validates a wire frame packet into caller-provided BondOp span (0 B managed allocation).
        /// </summary>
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
                frame = hdr.Frame;
                packHash = hdr.PackHash;
                stateHash = hdr.StateHash;
                opCount = hdr.OpCount;
                if (hdr.OpCount > 0)
                {
                    fixed (BondOp* dst = opsOut)
                        Mem.Copy(dst, src + HeaderBytes, (long)hdr.OpCount * sizeof(BondOp));
                }
            }
            return BondWireReadResult.Ok;
        }
    }
}
