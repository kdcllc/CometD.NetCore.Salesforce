using System.Collections.Generic;

using CometD.NetCore.Salesforce;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

using Xunit;

namespace CometD.UnitTest
{
    public class SalesforceConfigurationTests
    {
        [Fact]
        public void Defaults_AreExpected()
        {
            var c = new SalesforceConfiguration();

            Assert.Equal(2, c.BackoffPower);
            Assert.Equal("01:00:00", c.TokenExpiration);
            Assert.Equal("OAuth", c.TokenType);
            Assert.Equal(0, c.Retry);
            Assert.Equal(0, c.ReplayId);
            Assert.Null(c.ReadTimeOut);
            foreach (var s in new[] { c.ClientId, c.ClientSecret, c.Username, c.Password, c.UserPasswordToken, c.LoginUrl,
                c.OrganizationUrl, c.PublishEndpoint, c.RefreshToken, c.CometDUri, c.EventOrTopicUri, c.OAuthUri, c.CustomEvent })
            {
                Assert.Equal(string.Empty, s);
            }
        }

        [Fact]
        public void Binds_FromSalesforceSection()
        {
            var dic = new Dictionary<string, string?>
            {
                { "Salesforce:ClientId", "cid" },
                { "Salesforce:LoginUrl", "https://login.invalid" },
                { "Salesforce:Retry", "3" },
                { "Salesforce:BackoffPower", "5" },
                { "Salesforce:ReadTimeOut", "999" },
                { "Salesforce:TokenType", "Bearer" },
                { "Salesforce:ReplayId", "-2" },
            };

            IConfiguration? configuration = null;
            new HostBuilder()
                .ConfigureAppConfiguration((_, b) => configuration = b.AddInMemoryCollection(dic).Build())
                .Build();

            var bound = configuration!.GetSection("Salesforce").Get<SalesforceConfiguration>()!;

            Assert.Equal("cid", bound.ClientId);
            Assert.Equal("https://login.invalid", bound.LoginUrl);
            Assert.Equal(3, bound.Retry);
            Assert.Equal(5, bound.BackoffPower);
            Assert.Equal(999L, bound.ReadTimeOut);
            Assert.Equal("Bearer", bound.TokenType);
            Assert.Equal(-2, bound.ReplayId);
            Assert.Equal("01:00:00", bound.TokenExpiration);
        }

        [Fact]
        public void AutoResubscribe_DefaultsToTrue()
        {
            Assert.True(new SalesforceConfiguration().AutoResubscribe);
        }

        [Fact]
        public void AutoResubscribe_BindsFalseFromConfiguration()
        {
            var dic = new Dictionary<string, string?> { { "Salesforce:AutoResubscribe", "false" } };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(dic).Build();

            var bound = configuration.GetSection("Salesforce").Get<SalesforceConfiguration>()!;

            Assert.False(bound.AutoResubscribe);
        }
    }
}
