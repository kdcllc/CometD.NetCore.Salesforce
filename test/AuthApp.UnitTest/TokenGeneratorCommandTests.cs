using System.Linq;

using McMaster.Extensions.CommandLineUtils;

using Xunit;

namespace AuthApp.UnitTest
{
    public class TokenGeneratorCommandTests
    {
        [Fact]
        public void Parse_ShortOptions_MapToProperties()
        {
            var (app, _) = Parse("-k", "key", "-s", "secret", "-l", "https://x.test", "-c", "cfg.json", "-e", "Staging", "-sn", "Sec", "-us", "-a", "https://v.vault", "-ax");

            var cmd = app.Model;
            Assert.Equal("key", cmd.ClientId);
            Assert.Equal("secret", cmd.ClientSecret);
            Assert.Equal("https://x.test", cmd.LoginUrl);
            Assert.Equal("cfg.json", cmd.ConfigFile);
            Assert.Equal("Staging", cmd.HostingEnviroment);
            Assert.Equal("Sec", cmd.SectionName);
            Assert.True(cmd.UserSecrets);
            Assert.Equal("https://v.vault", cmd.AzureVault);
            Assert.True(cmd.UseAzureKeyPrefix);
        }

        [Fact]
        public void Parse_LongOptions_MapToProperties()
        {
            var (app, _) = Parse("--key", "k", "--secret", "s", "--login", "u", "--configfile", "c", "--environment", "e", "--section", "n", "--usesecrets");

            var cmd = app.Model;
            Assert.Equal("k", cmd.ClientId);
            Assert.Equal("s", cmd.ClientSecret);
            Assert.Equal("u", cmd.LoginUrl);
            Assert.Equal("c", cmd.ConfigFile);
            Assert.Equal("e", cmd.HostingEnviroment);
            Assert.Equal("n", cmd.SectionName);
            Assert.True(cmd.UserSecrets);
        }

        [Fact]
        public void Parse_NoArguments_LeavesDefaults()
        {
            var (app, _) = Parse();

            var cmd = app.Model;
            Assert.Null(cmd.ClientId);
            Assert.Null(cmd.ClientSecret);
            Assert.Null(cmd.LoginUrl);
            Assert.Null(cmd.SectionName);
            Assert.False(cmd.UserSecrets);
            Assert.False(cmd.Verbose.HasValue);
        }

        [Fact]
        public void Options_ExposeExpectedTemplates()
        {
            var (app, _) = Parse();

            var templates = app.GetOptions().Select(o => string.Join("|", new[] { o.ShortName, o.LongName }.Where(n => n != null))).ToList();

            foreach (var expected in new[] { "k|key", "s|secret", "l|login", "a|azure", "ax|azureprefix", "c|configfile", "us|usesecrets", "e|environment", "sn|section" })
            {
                Assert.Contains(expected, templates);
            }

            Assert.Contains(app.GetOptions(), o => o.LongName == "verbose" && o.OptionType == CommandOptionType.SingleOrNoValue);
        }

        [Fact]
        public void Parse_VerboseFlag_IsRecognizedAsOption()
        {
            var (app, result) = Parse("--verbose");

            var verbose = app.GetOptions().Single(o => o.LongName == "verbose");
            Assert.True(verbose.HasValue());
            Assert.NotNull(result);
        }

        [Fact]
        public void Command_HasGetTokensName()
        {
            var app = Build();
            app.Conventions.UseDefaultConventions();

            Assert.Equal("get-tokens", app.Name);
        }

        [Fact]
        public async System.Threading.Tasks.Task Execute_MissingRequiredConfig_ReturnsExitCode1()
        {
            var console = PhysicalConsole.Singleton;
            var code = await CommandLineApplication.ExecuteAsync<TokenGeneratorCommand>(console, new[] { "-e", "Development" });

            Assert.Equal(1, code);
        }

        private static CommandLineApplication<TokenGeneratorCommand> Build() =>
            new CommandLineApplication<TokenGeneratorCommand>(PhysicalConsole.Singleton, System.IO.Directory.GetCurrentDirectory());

        private static (CommandLineApplication<TokenGeneratorCommand> App, object Result) Parse(params string[] args)
        {
            var app = Build();
            app.Conventions.UseDefaultConventions();
            return (app, app.Parse(args));
        }
    }
}
