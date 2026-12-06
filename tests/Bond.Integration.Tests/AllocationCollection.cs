using Xunit;

namespace Bond.Integration.Tests
{
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class AllocationCollection
    {
        public const string Name = "Warm allocation";
    }
}
