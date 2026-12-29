using System;
using System.Threading;
using System.Threading.Tasks;

using CometD.NetCore.Salesforce;
using CometD.NetCore.Salesforce.Resilience;

using Microsoft.Extensions.Options;

using NetCoreForce.Client.Models;

namespace CometD.UnitTest.TestHelpers
{
    public static class TestData
    {
        public static AccessTokenResponse Token(string accessToken = "tok") => new AccessTokenResponse
        {
            InstanceUrl = "https://test.invalid",
            AccessToken = accessToken
        };

        public static IOptions<SalesforceConfiguration> Options(SalesforceConfiguration? c = null) =>
            Microsoft.Extensions.Options.Options.Create(c ?? new SalesforceConfiguration { CometDUri = "/cometd/50.0", Retry = 2, BackoffPower = 0 });

        /// <summary>Lazy whose factory counts how often it produced a new value.</summary>
        public static AsyncExpiringLazy<T> CountingLazy<T>(Func<int, T> make, Action<int>? onCreate = null, TimeSpan? validFor = null)
        {
            var count = 0;
            return new AsyncExpiringLazy<T>(data =>
            {
                if (data.Result == null || DateTime.UtcNow > data.ValidUntil.Subtract(TimeSpan.FromSeconds(30)))
                {
                    var n = Interlocked.Increment(ref count);
                    onCreate?.Invoke(n);
                    return Task.FromResult(new AsyncExpirationValue<T>
                    {
                        Result = make(n),
                        ValidUntil = DateTimeOffset.UtcNow.Add(validFor ?? TimeSpan.FromHours(1))
                    });
                }

                return Task.FromResult(data);
            });
        }
    }
}
