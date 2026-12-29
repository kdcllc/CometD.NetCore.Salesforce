using System;
using System.Threading.Tasks;

using CometD.NetCore.Salesforce;
using CometD.NetCore.Salesforce.Resilience;

using Xunit;

namespace CometD.UnitTest.Resilience
{
    public class SalesforceAuthenticatorTests
    {
        [Theory]
        [InlineData("rt", "user", true)]
        [InlineData("rt", "", true)]
        [InlineData("", "", true)]
        [InlineData("  ", " ", true)]
        [InlineData("", "user", false)]
        public void UseRefreshTokenFlow_SelectsFlow(string refreshToken, string username, bool expected)
        {
            var o = new SalesforceConfiguration { RefreshToken = refreshToken, Username = username };
            Assert.Equal(expected, SalesforceAuthenticator.UseRefreshTokenFlow(o));
        }

        [Fact]
        public void GetTokenUrl_ConcatenatesLoginUrlAndOAuthUri()
        {
            var o = new SalesforceConfiguration { LoginUrl = "https://login.invalid", OAuthUri = "/services/oauth2/token" };
            Assert.Equal("https://login.invalid/services/oauth2/token", SalesforceAuthenticator.GetTokenUrl(o));
        }

        [Fact]
        public async Task AuthenticateAsync_NullOptions_Throws()
        {
            await Assert.ThrowsAsync<ArgumentNullException>("options", () => new SalesforceAuthenticator().AuthenticateAsync(null!));
        }

        [Fact]
        public void AuthenticationResult_ExposesValues()
        {
            var token = new NetCoreForce.Client.Models.AccessTokenResponse { AccessToken = "a" };
            var r = new SalesforceAuthenticationResult(token, "v50.0");
            Assert.Same(token, r.AccessInfo);
            Assert.Equal("v50.0", r.ApiVersion);
        }
    }
}
