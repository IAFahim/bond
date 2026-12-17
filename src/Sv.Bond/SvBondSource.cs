using System;

namespace Sv.Bond
{
    public static class SvBondSource
    {
        public const uint TagBit = 0x80000000u;
        public const uint GrantMask = 0x7FFFFFFFu;

        public static int FromGrant(uint grantId)
        {
            if (grantId == 0 || grantId > GrantMask)
                throw new ArgumentOutOfRangeException(nameof(grantId), "Bond grantId must be in 1..0x7FFFFFFF.");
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
