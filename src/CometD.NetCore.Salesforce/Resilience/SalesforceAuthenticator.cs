using System;
using System.Threading;
using System.Threading.Tasks;

using NetCoreForce.Client;

namespace CometD.NetCore.Salesforce.Resilience
{
    /// <summary>
    /// Default <see cref="ISalesforceAuthenticator"/> using NetCoreForce <see cref="AuthenticationClient"/>.
    /// </summary>
    public class SalesforceAuthenticator : ISalesforceAuthenticator
    {
        /// <inheritdoc/>
        public async Task<SalesforceAuthenticationResult> AuthenticateAsync(
            SalesforceConfiguration options,
            CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var auth = new AuthenticationClient();
            var tokenUrl = GetTokenUrl(options);

            if (UseRefreshTokenFlow(options))
            {
                await auth.TokenRefreshAsync(
                    options.RefreshToken,
                    options.ClientId,
                    options.ClientSecret,
                    tokenUrl);
            }
            else
            {
                await auth.UsernamePasswordAsync(
                    options.ClientId,
                    options.ClientSecret,
                    options.Username,
                    options.Password + options.UserPasswordToken,
                    tokenUrl);
            }

            return new SalesforceAuthenticationResult(auth.AccessInfo, auth.ApiVersion);
        }

        internal static bool UseRefreshTokenFlow(SalesforceConfiguration options)
        {
            return !string.IsNullOrWhiteSpace(options.RefreshToken)
                || string.IsNullOrWhiteSpace(options.Username);
        }

        internal static string GetTokenUrl(SalesforceConfiguration options)
        {
            return $"{options.LoginUrl}{options.OAuthUri}";
        }
    }
}
