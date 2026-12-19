using System.Collections.Generic;

namespace Bond.Unity.Editor
{
    public struct BondStudioCheck
    {
        public string Canonical;
        public string Report;
        public string Scenario;
    }

    public interface IBondStudioPack
    {
        string Name { get; }

        IReadOnlyList<string> Rules { get; }

        BondStudioCheck Check(string rule);
    }
}
