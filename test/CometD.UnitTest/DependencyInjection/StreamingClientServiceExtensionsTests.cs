#pragma warning disable SA1202 // test helpers precede tests
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using CometD.NetCore.Salesforce;
using CometD.NetCore.Salesforce.Resilience;
using CometD.UnitTest.TestHelpers;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using NetCoreForce.Client;
using NetCoreForce.Client.Models;

using Xunit;

namespace CometD.UnitTest.DependencyInjection
{
    public class StreamingClientServiceExtensionsTests
    {
        private class CustomStreamingClient : ResilientStreamingClient
        {
            public CustomStreamingClient(
                Func<AsyncExpiringLazy<AccessTokenResponse>> t,
                IOptions<SalesforceConfiguration> o,
                ILogger<ResilientStreamingClient> l)
                : base(t, o, l)
            {
            }
        }

        private static ServiceCollection NewServices(Dictionary<string, string?>? cfg = null, Mock<ISalesforceAuthenticator>? auth = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(cfg ?? new Dictionary<string, string?>
            {
                { "Salesforce:CometDUri", "/cometd/50.0" },
                { "Salesforce:Retry", "2" },
                { "Salesforce:BackoffPower", "0" },
            }).Build());

            if (auth != null)
            {
                services.AddSingleton(auth.Object);
            }

            return services;
        }

        private static Mock<ISalesforceAuthenticator> Auth(Action<int>? onCall = null, Func<int, Exception?>? fail = null)
        {
            var n = 0;
            var m = new Mock<ISalesforceAuthenticator>();
            m.Setup(a => a.AuthenticateAsync(It.IsAny<SalesforceConfiguration>(), It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    var i = Interlocked.Increment(ref n);
                    onCall?.Invoke(i);
                    var ex = fail?.Invoke(i);
                    if (ex != null)
                    {
                        throw ex;
                    }

                    return Task.FromResult(new SalesforceAuthenticationResult(TestData.Token("tok" + i), "v50.0"));
                });
            return m;
        }

        [Fact]
        public void NonGeneric_RegistersAllServices()
        {
            var services = NewServices(auth: Auth());
            var result = services.AddResilientStreamingClient();

            Assert.Same(services, result);
            using var sp = services.BuildServiceProvider();
            var streaming = sp.GetRequiredService<IStreamingClient>();
            Assert.IsType<ResilientStreamingClient>(streaming);
            Assert.Same(streaming, sp.GetRequiredService<IStreamingClient>());
            Assert.IsType<ResilientForceClient>(sp.GetRequiredService<IResilientForceClient>());
            Assert.NotNull(sp.GetRequiredService<Func<AsyncExpiringLazy<AccessTokenResponse>>>());
            Assert.NotNull(sp.GetRequiredService<Func<AsyncExpiringLazy<ForceClient>>>());
            Assert.NotNull(sp.GetRequiredService<ISalesforceAuthenticator>());
        }

        [Fact]
        public void Generic_RegistersCustomImplementationAsSingleton()
        {
            var services = NewServices(auth: Auth());
            services.AddResilientStreamingClient<CustomStreamingClient>();

            using var sp = services.BuildServiceProvider();
            var a = sp.GetRequiredService<IStreamingClient>();
            Assert.IsType<CustomStreamingClient>(a);
            Assert.Same(a, sp.GetRequiredService<IStreamingClient>());
            Assert.NotNull(sp.GetRequiredService<IResilientForceClient>());
        }

        [Fact]
        public void DefaultAuthenticator_IsSalesforceAuthenticator()
        {
            var services = NewServices();
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            Assert.IsType<SalesforceAuthenticator>(sp.GetRequiredService<ISalesforceAuthenticator>());
        }

        [Fact]
        public void PreRegisteredAuthenticator_Wins()
        {
            var auth = Auth();
            var services = NewServices(auth: auth);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            Assert.Same(auth.Object, sp.GetRequiredService<ISalesforceAuthenticator>());
        }

        [Fact]
        public void PreRegisteredStreamingClient_Wins_NonGeneric()
        {
            var custom = new Mock<IStreamingClient>().Object;
            var services = NewServices(auth: Auth());
            services.AddSingleton(custom);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            Assert.Same(custom, sp.GetRequiredService<IStreamingClient>());
        }

        [Fact]
        public void PreRegisteredStreamingClient_Wins_Generic()
        {
            var custom = new Mock<IStreamingClient>().Object;
            var services = NewServices(auth: Auth());
            services.AddSingleton(custom);
            services.AddResilientStreamingClient<CustomStreamingClient>();
            using var sp = services.BuildServiceProvider();
            Assert.Same(custom, sp.GetRequiredService<IStreamingClient>());
        }

        [Fact]
        public void PreRegisteredResilientForceClient_Wins()
        {
            var custom = new Mock<IResilientForceClient>().Object;
            var services = NewServices(auth: Auth());
            services.AddSingleton(custom);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            Assert.Same(custom, sp.GetRequiredService<IResilientForceClient>());
        }

        [Fact]
        public void ConfigureOptions_NonGeneric_IsApplied()
        {
            var services = NewServices();
            services.AddResilientStreamingClient(configureOptions: o => o.ClientId = "from-callback");
            using var sp = services.BuildServiceProvider();
            Assert.Equal("from-callback", sp.GetRequiredService<IOptionsMonitor<SalesforceConfiguration>>().Get(string.Empty).ClientId);
        }

        [Fact]
        public void ConfigureOptions_Generic_IsAppliedWithServiceProvider()
        {
            IServiceProvider? seen = null;
            var services = NewServices();
            services.AddResilientStreamingClient<CustomStreamingClient>(configureOptions: (o, sp) =>
            {
                seen = sp;
                o.ClientId = "generic-callback";
            });
            using var sp = services.BuildServiceProvider();
            Assert.Equal("generic-callback", sp.GetRequiredService<IOptionsMonitor<SalesforceConfiguration>>().Get(string.Empty).ClientId);
            Assert.NotNull(seen);
        }

        [Fact]
        public void SectionName_BindsConfiguration()
        {
            var services = NewServices(new Dictionary<string, string?> { { "Custom:ClientId", "bound" } });
            services.AddResilientStreamingClient(sectionName: "Custom");
            using var sp = services.BuildServiceProvider();
            Assert.Equal("bound", sp.GetRequiredService<IOptionsMonitor<SalesforceConfiguration>>().Get(string.Empty).ClientId);
        }

        [Fact]
        public void NamedOption_IsHonoredByTokenFactory()
        {
            SalesforceConfiguration? received = null;
            var auth = new Mock<ISalesforceAuthenticator>();
            auth.Setup(a => a.AuthenticateAsync(It.IsAny<SalesforceConfiguration>(), It.IsAny<CancellationToken>()))
                .Callback<SalesforceConfiguration, CancellationToken>((o, _) => received = o)
                .ReturnsAsync(new SalesforceAuthenticationResult(TestData.Token(), "v50.0"));

            var services = NewServices(
                new Dictionary<string, string?> { { "Salesforce:ClientId", "named-client" }, { "Salesforce:CometDUri", "/c" } },
                auth);
            services.AddResilientStreamingClient(optionName: "myName", configureOptions: o => o.Username = "u");
            using var sp = services.BuildServiceProvider();

            var token = sp.GetRequiredService<Func<AsyncExpiringLazy<AccessTokenResponse>>>()().Value().Result;

            Assert.Equal("tok", token.AccessToken);
            Assert.Equal("named-client", received!.ClientId);
            Assert.Equal("u", received.Username);
        }

        [Fact]
        public async Task TokenFactory_CachesWithinExpiry_AndReauthenticatesAfterInvalidate()
        {
            var auth = Auth();
            var services = NewServices(auth: auth);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            var lazy = sp.GetRequiredService<Func<AsyncExpiringLazy<AccessTokenResponse>>>()();

            var t1 = await lazy.Value();
            var t2 = await lazy.Value();
            Assert.Equal("tok1", t1.AccessToken);
            Assert.Same(t1, t2);
            auth.Verify(a => a.AuthenticateAsync(It.IsAny<SalesforceConfiguration>(), It.IsAny<CancellationToken>()), Times.Once);

            await lazy.Invalidate();
            var t3 = await lazy.Value();
            Assert.Equal("tok2", t3.AccessToken);
        }

        [Fact]
        public async Task TokenFactory_UnparsableExpiration_FallsBackToOneHour()
        {
            var auth = Auth();
            var services = NewServices(
                new Dictionary<string, string?> { { "Salesforce:TokenExpiration", "not-a-timespan" }, { "Salesforce:CometDUri", "/c" } },
                auth);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            var lazy = sp.GetRequiredService<Func<AsyncExpiringLazy<AccessTokenResponse>>>()();

            await lazy.Value();
            await lazy.Value();

            // a zero/invalid expiry would force re-authentication; the 1h fallback caches.
            auth.Verify(a => a.AuthenticateAsync(It.IsAny<SalesforceConfiguration>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task TokenFactory_RetriesAuthenticationOnFailure()
        {
            var auth = Auth(fail: i => i < 3 ? new InvalidOperationException("down") : null);
            var services = NewServices(auth: auth);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            var lazy = sp.GetRequiredService<Func<AsyncExpiringLazy<AccessTokenResponse>>>()();

            var token = await lazy.Value();

            Assert.Equal("tok3", token.AccessToken);
        }

        [Fact]
        public async Task TokenFactory_ExhaustedRetries_Throws()
        {
            var auth = Auth(fail: _ => new InvalidOperationException("down"));
            var services = NewServices(auth: auth);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            var lazy = sp.GetRequiredService<Func<AsyncExpiringLazy<AccessTokenResponse>>>()();

            await Assert.ThrowsAsync<InvalidOperationException>(() => lazy.Value());
            auth.Verify(a => a.AuthenticateAsync(It.IsAny<SalesforceConfiguration>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        }

        [Fact]
        public async Task ForceClientFactory_BuildsClientFromAuthenticator_AndReauthenticatesAfterInvalidate()
        {
            var auth = Auth();
            var services = NewServices(auth: auth);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();
            var lazy = sp.GetRequiredService<Func<AsyncExpiringLazy<ForceClient>>>()();

            var c1 = await lazy.Value();
            var c2 = await lazy.Value();
            Assert.NotNull(c1);
            Assert.Same(c1, c2);
            auth.Verify(a => a.AuthenticateAsync(It.IsAny<SalesforceConfiguration>(), It.IsAny<CancellationToken>()), Times.Once);

            await lazy.Invalidate();
            var c3 = await lazy.Value();
            Assert.NotSame(c1, c3);
        }

        [Fact]
        public void NonGeneric_StreamingAndResilientInterfaces_ResolveToSameInstance()
        {
            var services = NewServices(auth: Auth());
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();

            Assert.Same(sp.GetRequiredService<IStreamingClient>(), sp.GetRequiredService<IResilientStreamingClient>());
        }

        [Fact]
        public void Generic_StreamingAndResilientInterfaces_ResolveToSameInstance()
        {
            var services = NewServices(auth: Auth());
            services.AddResilientStreamingClient<CustomStreamingClient>();
            using var sp = services.BuildServiceProvider();

            var resilient = sp.GetRequiredService<IResilientStreamingClient>();
            Assert.IsType<CustomStreamingClient>(resilient);
            Assert.Same(sp.GetRequiredService<IStreamingClient>(), resilient);
        }

        [Fact]
        public void NonGeneric_NonResilientCustomClient_ResolvingResilientInterface_Throws()
        {
            var services = NewServices(auth: Auth());
            services.AddSingleton(new Mock<IStreamingClient>().Object);
            services.AddResilientStreamingClient();
            using var sp = services.BuildServiceProvider();

            var ex = Assert.Throws<InvalidOperationException>(() => sp.GetRequiredService<IResilientStreamingClient>());
            Assert.Equal("The registered IStreamingClient does not implement IResilientStreamingClient.", ex.Message);
        }

        [Fact]
        public void Generic_NonResilientCustomClient_ResolvingResilientInterface_Throws()
        {
            var services = NewServices(auth: Auth());
            services.AddSingleton(new Mock<IStreamingClient>().Object);
            services.AddResilientStreamingClient<CustomStreamingClient>();
            using var sp = services.BuildServiceProvider();

            var ex = Assert.Throws<InvalidOperationException>(() => sp.GetRequiredService<IResilientStreamingClient>());
            Assert.Equal("The registered IStreamingClient does not implement IResilientStreamingClient.", ex.Message);
        }
    }
}
