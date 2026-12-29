using Xunit;

namespace AuthApp.UnitTest.TestHelpers
{
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class CurrentDirectoryCollection
    {
        public const string Name = "CurrentDirectory";
    }
}
