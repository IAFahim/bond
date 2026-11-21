using System;

namespace Sv.Bond
{
    /// <summary>
    /// 22-bit EffectKey.Source encoding for Bond stat grants inside sv:
    /// bit 21 (0x200000) marks Bond provenance, low 21 bits carry the Bond grant id (1..2097151).
    /// </summary>
    public static class SvBondSource
    {
        public const uint TagBit = 0x200000u;
        public const uint GrantMask = 0x1FFFFFu;

        public static int FromGrant(uint grantId)
        {
            if (grantId == 0 || grantId > GrantMask)
                throw new ArgumentOutOfRangeException(nameof(grantId), "Bond grantId must be in 1..0x1FFFFF.");
            return unchecked((int)(TagBit | grantId));
        }

        public static bool IsBondSource(int source)
        {
            uint u = unchecked((uint)source);
            return (u & TagBit) != 0 && (u & GrantMask) != 0;
        }

        public static uint GrantIdOf(int source)
        {
            return unchecked((uint)source) & GrantMask;
        }
    }
}
