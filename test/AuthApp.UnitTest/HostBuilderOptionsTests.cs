using AuthApp.Internal;

using Microsoft.Extensions.Logging;

using Xunit;

namespace AuthApp.UnitTest
{
    public class HostBuilderOptionsTests
    {
        [Fact]
        public void Defaults_AreProductionEnvironmentAndSalesforceSection()
        {
            var options = new HostBuilderOptions();

            Assert.Equal("Production", options.HostingEnviroment);
            Assert.Equal("Salesforce", options.SectionName);
            Assert.False(options.Verbose);
            Assert.False(options.UserSecrets);
            Assert.False(options.UseAzureKeyPrefix);
            Assert.Null(options.ConfigFile);
            Assert.Null(options.AzureVault);
            Assert.Null(options.Settings);
        }

        [Fact]
        public void CLIToolName_IsSalesforce()
        {
            Assert.Equal("salesforce", Constants.CLIToolName);
        }

        [Fact]
        public void Properties_RoundTripAssignedValues()
        {
            var options = new HostBuilderOptions { Level = LogLevel.Debug, SectionName = "Custom", HostingEnviroment = "Development" };

            Assert.Equal(LogLevel.Debug, options.Level);
            Assert.Equal("Custom", options.SectionName);
            Assert.Equal("Development", options.HostingEnviroment);
        }
    }
}
