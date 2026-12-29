using System;
using System.IO;
using System.Linq;

using AuthApp.Internal;
using AuthApp.UnitTest.TestHelpers;

using McMaster.Extensions.CommandLineUtils;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using TextCopy;

using Xunit;

namespace AuthApp.UnitTest
{
    [Collection(CurrentDirectoryCollection.Name)]
    public sealed class HostBuilderExtensionsTests : IDisposable
    {
        private readonly string _dir = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "authapp-tests-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }

        [Fact]
        public void CreateDefaultBuilder_ExposesInputSettingsUnderSectionName()
        {
            using var host = HostBuilderExtensions.CreateDefaultBuilder(Options(Path.Combine(_dir, "none.json"))).Build();

            var section = host.Services.GetRequiredService<IConfiguration>().GetSection("Salesforce");
            var bound = section.Get<SfConfig>();

            Assert.NotNull(bound);
            Assert.Equal("cid", bound.ClientId);
            Assert.Equal("sec", bound.ClientSecret);
            Assert.Equal("https://test.salesforce.com", bound.LoginUrl);
            Assert.Equal("/services/oauth2/token", bound.OAuthUri);
            Assert.Equal("/services/oauth2/authorize", bound.OAuthorizeUri);
        }

        [Fact]
        public void CreateDefaultBuilder_HonorsCustomSectionName()
        {
            using var host = HostBuilderExtensions.CreateDefaultBuilder(Options(Path.Combine(_dir, "none.json"), "Custom")).Build();

            var config = host.Services.GetRequiredService<IConfiguration>();

            Assert.Equal("cid", config["Custom:ClientId"]);
            Assert.Null(config["Salesforce:ClientId"]);
        }

        [Fact]
        public void CreateDefaultBuilder_HonorsHostingEnvironmentAndContentRoot()
        {
            using var host = HostBuilderExtensions.CreateDefaultBuilder(Options(Path.Combine(_dir, "none.json"))).Build();

            var env = host.Services.GetRequiredService<IHostEnvironment>();

            Assert.Equal("Development", env.EnvironmentName);
            Assert.Equal(_dir, env.ContentRootPath);
        }

        [Fact]
        public void CreateDefaultBuilder_LoadsConfigFileAndEnvironmentOverride()
        {
            File.WriteAllText(Path.Combine(_dir, "custom.json"), "{\"Extra\":{\"A\":\"base\",\"B\":\"base\"}}");
            File.WriteAllText(Path.Combine(_dir, "custom.Development.json"), "{\"Extra\":{\"B\":\"override\"}}");

            using var host = HostBuilderExtensions.CreateDefaultBuilder(Options(Path.Combine(_dir, "custom.json"))).Build();

            var config = host.Services.GetRequiredService<IConfiguration>();
            Assert.Equal("base", config["Extra:A"]);
            Assert.Equal("override", config["Extra:B"]);
        }

        [Fact]
        public void CreateDefaultBuilder_WithoutConfigFile_UsesCurrentDirectoryAppSettings()
        {
            var previous = Directory.GetCurrentDirectory();
            File.WriteAllText(Path.Combine(_dir, "appsettings.json"), "{\"Extra\":{\"A\":\"fromcwd\"}}");
            try
            {
                Directory.SetCurrentDirectory(_dir);
                using var host = HostBuilderExtensions.CreateDefaultBuilder(Options()).Build();

                Assert.Equal("fromcwd", host.Services.GetRequiredService<IConfiguration>()["Extra:A"]);
            }
            finally
            {
                Directory.SetCurrentDirectory(previous);
            }
        }

        [Fact]
        public void CreateDefaultBuilder_RegistersPromisedServices()
        {
            var options = Options(Path.Combine(_dir, "none.json"));

            using var host = HostBuilderExtensions.CreateDefaultBuilder(options).Build();

            Assert.Same(options, host.Services.GetRequiredService<HostBuilderOptions>());
            Assert.IsType<Clipboard>(host.Services.GetRequiredService<IClipboard>());
            Assert.Same(PhysicalConsole.Singleton, host.Services.GetRequiredService<IConsole>());
            Assert.NotEmpty(host.Services.GetServices<IHostedService>());
        }

        [Fact]
        public void CreateDefaultBuilder_SuppressesConsoleLifetimeStatusMessages()
        {
            using var host = HostBuilderExtensions.CreateDefaultBuilder(Options(Path.Combine(_dir, "none.json"))).Build();

            var lifetime = host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ConsoleLifetimeOptions>>();

            Assert.True(lifetime.Value.SuppressStatusMessages);
        }

        [Fact]
        public void GetUserSecretsId_WithoutCsproj_Throws()
        {
            var previous = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(_dir);
                var ex = Assert.Throws<Exception>(() => ConsoleHandler.GetUserSecretsId());
                Assert.Contains("project directory", ex.Message);
            }
            finally
            {
                Directory.SetCurrentDirectory(previous);
            }
        }

        [Fact]
        public void GetUserSecretsId_ReturnsIdFromCsproj()
        {
            File.WriteAllText(
                Path.Combine(_dir, "app.csproj"),
                "<Project><PropertyGroup><X>1</X></PropertyGroup><PropertyGroup><UserSecretsId>abc-123</UserSecretsId></PropertyGroup></Project>");
            var previous = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(_dir);
                Assert.Equal("abc-123", ConsoleHandler.GetUserSecretsId());
            }
            finally
            {
                Directory.SetCurrentDirectory(previous);
            }
        }

        [Fact]
        public void GetUserSecretsId_CsprojWithoutId_Throws()
        {
            File.WriteAllText(Path.Combine(_dir, "app.csproj"), "<Project><PropertyGroup><X>1</X></PropertyGroup></Project>");
            var previous = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(_dir);
                var ex = Assert.Throws<Exception>(() => ConsoleHandler.GetUserSecretsId());
                Assert.Contains("UserSecretsId", ex.Message);
            }
            finally
            {
                Directory.SetCurrentDirectory(previous);
            }
        }

        private static HostBuilderOptions Options(string configFile = null, string section = "Salesforce") => new HostBuilderOptions
        {
            ConfigFile = configFile,
            SectionName = section,
            HostingEnviroment = "Development",
            Settings = new SfConfig { ClientId = "cid", ClientSecret = "sec", LoginUrl = "https://test.salesforce.com" },
        };
    }
}
