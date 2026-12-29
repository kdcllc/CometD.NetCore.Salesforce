using System;
using System.IO;

using Xunit;

namespace AuthApp.UnitTest
{
    [Collection(TestHelpers.CurrentDirectoryCollection.Name)]
    public class ConsoleHandlerTests : IDisposable
    {
        private readonly string _original = Directory.GetCurrentDirectory();
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "consolehandler-" + Guid.NewGuid().ToString("N"));

        public ConsoleHandlerTests()
        {
            Directory.CreateDirectory(_dir);
            Directory.SetCurrentDirectory(_dir);
        }

        public void Dispose()
        {
            Directory.SetCurrentDirectory(_original);
            Directory.Delete(_dir, true);
        }

        [Fact]
        public void GetUserSecretsId_NoCsproj_Throws()
        {
            var ex = Assert.Throws<Exception>(() => ConsoleHandler.GetUserSecretsId());
            Assert.Contains("project directory", ex.Message);
        }

        [Fact]
        public void GetUserSecretsId_CsprojWithoutId_Throws()
        {
            File.WriteAllText("a.csproj", "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");

            var ex = Assert.Throws<Exception>(() => ConsoleHandler.GetUserSecretsId());
            Assert.Contains("UserSecretsId", ex.Message);
        }

        [Fact]
        public void GetUserSecretsId_CsprojWithId_ReturnsValue()
        {
            File.WriteAllText("a.csproj", "<Project><PropertyGroup><UserSecretsId>abc-123</UserSecretsId></PropertyGroup></Project>");

            Assert.Equal("abc-123", ConsoleHandler.GetUserSecretsId());
        }
    }
}
