using System.Threading;
using System.Threading.Tasks;

using NetCoreForce.Client.Models;

namespace CometD.NetCore.Salesforce.Resilience
{
    /// <summary>
    /// The result of a Salesforce authentication.
    /// </summary>
    public class SalesforceAuthenticationResult
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SalesforceAuthenticationResult"/> class.
        /// </summary>
        /// <param name="accessInfo">The access token response.</param>
        /// <param name="apiVersion">The API version.</param>
        public SalesforceAuthenticationResult(AccessTokenResponse accessInfo, string apiVersion)
        {
            AccessInfo = accessInfo;
            ApiVersion = apiVersion;
        }

        /// <summary>
        /// Gets the access token response.
        /// </summary>
        public AccessTokenResponse AccessInfo { get; }

        /// <summary>
        /// Gets the Salesforce API version.
        /// </summary>
        public string ApiVersion { get; }
    }

    /// <summary>
    /// Obtains Salesforce access tokens. Replaceable seam for the token factories.
    /// </summary>
    public interface ISalesforceAuthenticator
    {
        /// <summary>
        /// Authenticates with Salesforce using the provided options.
        /// </summary>
        /// <param name="options">The Salesforce configuration.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The access token response and API version.</returns>
        Task<SalesforceAuthenticationResult> AuthenticateAsync(
            SalesforceConfiguration options,
            CancellationToken cancellationToken = default);
    }
}
