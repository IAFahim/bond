using Xunit;

namespace Bond.Integration.Tests
{
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class GiWorldsCollection
    {
        public const string Name = "Gi worlds";
    }
}
