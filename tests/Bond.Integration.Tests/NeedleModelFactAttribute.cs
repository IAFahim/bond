using System;
using System.IO;
using Xunit;

namespace Bond.Integration.Tests
{
    internal sealed class NeedleModelFactAttribute : FactAttribute
    {
        internal static string ModelPath => Path.GetFullPath(Path.Combine(
            TestArenaHelper.BondRoot(), "..", "needle-cs", "ref", "hf", "needle3.cact"));

        public NeedleModelFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("BOND_REQUIRE_NEEDLE") != "1" && !File.Exists(ModelPath))
                Skip = "Missing Needle model at " + ModelPath;
        }
    }
}
