using System;
using System.Threading;
using System.Threading.Tasks;

using CometD.NetCore.Salesforce;
using CometD.NetCore.Salesforce.Resilience;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using NetCoreForce.Client;
using NetCoreForce.Client.Models;

using Polly;

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>
    /// An extension method for <see cref="CometD.NetCore.Salesforce"/>.
    /// </summary>
    public static class StreamingClientServiceExtensions
    {
        /// <summary>
        /// Add custom implementation for <see cref="IStreamingClient"/>.
        /// There can be only one implementation registered with DI at any time.
        /// </summary>
        /// <param name="services">The DI services.</param>
        /// <param name="sectionName">The section name for the root options configuration. The default value is Salesforce.</param>
        /// <param name="optionName"></param>
        /// <param name="configureOptions">The option configuration that can be override the configuration provides.</param>
        /// <returns></returns>
        public static IServiceCollection AddResilientStreamingClient<T>(
            this IServiceCollection services,
            string sectionName = "Salesforce",
            string optionName = "",
            Action<SalesforceConfiguration, IServiceProvider>? configureOptions = default)
            where T : IStreamingClient
        {
            services.AddChangeTokenOptions<SalesforceConfiguration>(
                sectionName,
                optionName: optionName,
                configureAction: (o, sp) => configureOptions?.Invoke(o, sp));

            services.AddResilentForceClient(optionName);

            services.TryAdd(new ServiceDescriptor(typeof(IStreamingClient), typeof(T), ServiceLifetime.Singleton));
            services.TryAddSingleton<IResilientStreamingClient>(sp => sp.GetRequiredService<IStreamingClient>() as IResilientStreamingClient
                ?? throw new InvalidOperationException("The registered IStreamingClient does not implement IResilientStreamingClient."));

            return services;
        }


        /// <summary>
        /// Adds ForecClient Resilient version of it with Refresh Token Authentication.
        /// <see cref="!:https://help.salesforce.com/articleView?id=remoteaccess_oauth_refresh_token_flow.htm%26type%3D5"/>
        /// Can be used in the code with <see cref="IResilientForceClient"/>.
        /// </summary>
        /// <param name="services">The DI services.</param>
        /// <param name="sectionName">The section name for the root options configuration. The default value is Salesforce.</param>
        /// <param name="optionName"></param>
        /// <param name="configureOptions">The option configuration that can be override the configuration provides.</param>
        /// <returns></returns>
        public static IServiceCollection AddResilientStreamingClient(
            this IServiceCollection services,
            string sectionName = "Salesforce",
            string optionName = "",
            Action<SalesforceConfiguration>? configureOptions = default)
        {
            services.AddChangeTokenOptions<SalesforceConfiguration>(
                sectionName,
                optionName: optionName,
                configureAction: x => configureOptions?.Invoke(x));

            services.AddResilentForceClient(optionName);

            services.TryAddSingleton<ResilientStreamingClient>();
            services.TryAddSingleton<IStreamingClient>(sp => sp.GetRequiredService<ResilientStreamingClient>());
            services.TryAddSingleton<IResilientStreamingClient>(sp => sp.GetRequiredService<IStreamingClient>() as IResilientStreamingClient
                ?? throw new InvalidOperationException("The registered IStreamingClient does not implement IResilientStreamingClient."));

            return services;
        }

        private static IServiceCollection AddResilentForceClient(this IServiceCollection services, string optionName)
        {
            services.TryAddSingleton<IResilientForceClient, ResilientForceClient>();
            services.TryAddSingleton<ISalesforceAuthenticator, SalesforceAuthenticator>();

            services.TryAddSingleton<Func<AsyncExpiringLazy<AccessTokenResponse>>>(sp => () =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<SalesforceConfiguration>>().Get(optionName);
                var authenticator = sp.GetRequiredService<ISalesforceAuthenticator>();

                return new AsyncExpiringLazy<AccessTokenResponse>(async data =>
                {
                    if (data.Result == null
                        || DateTime.UtcNow > data.ValidUntil.Subtract(TimeSpan.FromSeconds(30)))
                    {
                        var auth = await AuthenticateWithRetryAsync(authenticator, options);

                        return new AsyncExpirationValue<AccessTokenResponse>
                        {
                            Result = auth.AccessInfo,
                            ValidUntil = DateTimeOffset.UtcNow.Add(GetTokenExpiration(options))
                        };
                    }

                    return data;
                });
            });

            services.AddSingleton<Func<AsyncExpiringLazy<ForceClient>>>(sp => () =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<SalesforceConfiguration>>().Get(optionName);
                var authenticator = sp.GetRequiredService<ISalesforceAuthenticator>();

                return new AsyncExpiringLazy<ForceClient>(async data =>
                {
                    if (data.Result == null
                        || DateTime.UtcNow > data.ValidUntil.Subtract(TimeSpan.FromSeconds(30)))
                    {
                        var auth = await AuthenticateWithRetryAsync(authenticator, options);

                        var client = new ForceClient(
                            auth.AccessInfo.InstanceUrl,
                            auth.ApiVersion,
                            auth.AccessInfo.AccessToken);

                        return new AsyncExpirationValue<ForceClient>
                        {
                            Result = client,
                            ValidUntil = DateTimeOffset.UtcNow.Add(GetTokenExpiration(options))
                        };
                    }

                    return data;
                });
            });

            return services;
        }

        private static TimeSpan GetTokenExpiration(SalesforceConfiguration options)
        {
            return TimeSpan.TryParse(options.TokenExpiration, out var tokenExpiration)
                ? tokenExpiration
                : TimeSpan.FromHours(1);
        }

        private static Task<SalesforceAuthenticationResult> AuthenticateWithRetryAsync(
            ISalesforceAuthenticator authenticator,
            SalesforceConfiguration options)
        {
            var policy = Policy
                .Handle<Exception>()
                .WaitAndRetryAsync(
                    retryCount: options.Retry,
                    sleepDurationProvider: (retryAttempt) => TimeSpan.FromSeconds(Math.Pow(options.BackoffPower, retryAttempt)));

            return policy.ExecuteAsync(() => authenticator.AuthenticateAsync(options));
        }
    }
}
