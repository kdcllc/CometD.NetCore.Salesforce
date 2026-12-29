using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

using AuthApp.Internal;

using Xunit;

namespace AuthApp.UnitTest
{
    public class SfConfigTests
    {
        [Fact]
        public void Defaults_AreSalesforceOAuthEndpoints()
        {
            var config = new SfConfig();

            Assert.Equal("/services/oauth2/token", config.OAuthUri);
            Assert.Equal("/services/oauth2/authorize", config.OAuthorizeUri);
            Assert.Null(config.ClientId);
            Assert.Null(config.ClientSecret);
            Assert.Null(config.LoginUrl);
        }

        [Fact]
        public void Validate_ValidInstance_HasNoErrors()
        {
            var results = Validate(new SfConfig { ClientId = "id", ClientSecret = "secret", LoginUrl = "https://login.salesforce.com" });

            Assert.Empty(results);
        }

        [Fact]
        public void Validate_MissingRequiredValues_ReportsEachRequiredMember()
        {
            var members = Validate(new SfConfig()).SelectMany(r => r.MemberNames).ToList();

            Assert.Contains(nameof(SfConfig.ClientId), members);
            Assert.Contains(nameof(SfConfig.ClientSecret), members);
            Assert.Contains(nameof(SfConfig.LoginUrl), members);
        }

        [Fact]
        public void Validate_NonUrlLoginUrl_ReportsLoginUrlOnly()
        {
            var results = Validate(new SfConfig { ClientId = "id", ClientSecret = "secret", LoginUrl = "not a url" });

            var error = Assert.Single(results);
            Assert.Contains(nameof(SfConfig.LoginUrl), error.MemberNames);
        }

        private static List<ValidationResult> Validate(SfConfig config)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(config, new ValidationContext(config), results, validateAllProperties: true);
            return results;
        }
    }
}
