using System;

namespace Sv.Bond
{
    /// <summary>
    /// How a Bond grant id becomes an sv stat-modifier source. sv keeps a modifier's Source as an
    /// opaque int: RemoveSource compares it and the state hash mixes it, nothing else reads it.
    /// Every source sv itself uses is a slot or an id, so it is never negative. Bond grant ids are
    /// below 2^31 (issuer &lt;&lt; 23 | counter), so bit 31 tags them: the source is negative,
    /// one-to-one with the grant id, and never equal to a source sv made.
    /// </summary>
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
