using System.Collections.Generic;

namespace Bond.Unity.Timeline.Editor
{
    public interface IBondCueVerbs
    {
        string PackName { get; }

        IReadOnlyList<string> Verbs { get; }
    }
}
