#pragma warning disable SA1202 // test helpers precede tests
using System;
using System.Threading;
using System.Linq;

using CometD.NetCore.Bayeux.Client;
using CometD.NetCore.Salesforce;
using CometD.UnitTest.TestHelpers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using NetCoreForce.Client.Models;

using Xunit;

namespace CometD.UnitTest
{
    public class ResilientStreamingClientTests
    {
        private sealed class TestClient : ResilientStreamingClient
        {
            public TestClient(Func<AsyncExpiringLazy<AccessTokenResponse>> t, IOptions<SalesforceConfiguration> o, ILogger<ResilientStreamingClient> l)
                : base(t, o, l)
            {
            }

            internal TestClient(Func<AsyncExpiringLazy<AccessTokenResponse>> t, IOptions<SalesforceConfiguration> o, ILogger<ResilientStreamingClient> l, FakeBayeuxSession session)
                : base(t, o, l, (_, __) => session)
            {
            }

            public void RaiseError(string e) => ErrorExtension_ConnectionError(this, e);

            public void RaiseException(Exception e) => ErrorExtension_ConnectionException(this, e);

            public void RaiseMessage(string m) => ErrorExtension_ConnectionMessage(this, m);
        }

        private static (TestClient Client, TestLogger<ResilientStreamingClient> Logger, Func<int> TokenCreations, Func<int> FactoryCalls) Build()
        {
            var logger = new TestLogger<ResilientStreamingClient>();
            var created = 0;
            var factoryCalls = 0;
            Func<AsyncExpiringLazy<AccessTokenResponse>> f = () =>
            {
                factoryCalls++;
                return TestData.CountingLazy(n => TestData.Token("tok" + n), _ => created++);
            };

            return (new TestClient(f, TestData.Options(), logger, new FakeBayeuxSession()), logger, () => created, () => factoryCalls);
        }

        [Fact]
        public void Ctor_NullGuards()
        {
            Func<AsyncExpiringLazy<AccessTokenResponse>> f = () => TestData.CountingLazy(_ => TestData.Token());
            var log = new TestLogger<ResilientStreamingClient>();

            Assert.Throws<ArgumentNullException>("tokenResponse", () => new ResilientStreamingClient(null!, TestData.Options(), log));
            Assert.Throws<ArgumentNullException>("options", () => new ResilientStreamingClient(f, null!, log));
            Assert.Throws<ArgumentNullException>("logger", () => new ResilientStreamingClient(f, TestData.Options(), null!));
        }

        [Fact]
        public void IsConnected_FalseBeforeHandshake()
        {
            var (c, _, created, _) = Build();
            Assert.False(c.IsConnected);
            Assert.Equal(1, created()); // token fetched for the Bayeux client
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void SubscribeTopic_BlankTopic_Throws(string? topic)
        {
            var (c, _, _, _) = Build();
            Assert.Throws<ArgumentNullException>("topicName", () => c.SubscribeTopic(topic!, Mock.Of<IMessageListener>()));
        }

        [Fact]
        public void SubscribeTopic_NullListener_Throws()
        {
            var (c, _, _, _) = Build();
            Assert.Throws<ArgumentNullException>("listener", () => c.SubscribeTopic("/event/X__e", null!));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void UnsubscribeTopic_BlankTopic_Throws(string? topic)
        {
            var (c, _, _, _) = Build();
            Assert.Throws<ArgumentNullException>("topicName", () => c.UnsubscribeTopic(topic!));
        }

        [Fact]
        public void SubscribeThenUnsubscribe_Topic_Works_WithoutConnection()
        {
            var (c, _, _, _) = Build();
            var listener = Mock.Of<IMessageListener>();

            c.SubscribeTopic("  /event/X__e  ", listener, 5);

            Assert.True(c.UnsubscribeTopic("/event/X__e", listener, 5));
            Assert.True(c.UnsubscribeTopic("/event/X__e", null, 5));
        }

        [Fact]
        public void Dispose_IsIdempotent_AndBlocksHandshakeAndDisconnect()
        {
            var (c, _, _, _) = Build();

            c.Dispose();
            c.Dispose();

            Assert.Throws<ObjectDisposedException>(() => c.Handshake());
            Assert.Throws<ObjectDisposedException>(() => c.Handshake(10));
            Assert.Throws<ObjectDisposedException>(() => c.Disconnect());
            Assert.Throws<ObjectDisposedException>(() => c.Disconnect(10));
        }

        [Fact]
        public void Disconnect_BeforeHandshake_DoesNotThrow_AndLogsDisconnected()
        {
            var (c, logger, _, _) = Build();
            c.Disconnect(10);
            Assert.Contains(logger.Entries, e => e.Message.Contains("Disconnected"));
            Assert.False(c.IsConnected);
        }

        [Theory]
        [InlineData("403::Handshake denied")]
        [InlineData("403:denied_by_security_policy:create_denied")]
        [InlineData("403::unknown client")]
        [InlineData("401::Authentication invalid")]
        [InlineData("401::AUTHENTICATION INVALID")]
        public void AuthFailure_InvalidatesToken_Recreates_AndRaisesReconnect(string message)
        {
            var (c, logger, created, factoryCalls) = Build();
            bool? raised = null;
            object? sender = null;
            c.Reconnect += (s, v) =>
            {
                sender = s;
                raised = v;
            };

            c.RaiseError(message);

            Assert.True(raised);
            Assert.Same(c, sender);
            Assert.Equal(2, created()); // invalidated, then a new token fetched when the client was recreated
            Assert.Equal(1, factoryCalls()); // same lazy instance is reused
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains(message));
            Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Error);
        }

        [Fact]
        public void AuthFailure_WithoutSubscribers_DoesNotThrow()
        {
            var (c, _, created, _) = Build();
            c.RaiseError("403::Handshake denied");
            Assert.Equal(2, created());
        }

        [Fact]
        public void InvalidReplayId_InvokesStrategyWithParsedId()
        {
            var (c, _, _, _) = Build();
            int? got = null;
            c.InvalidReplayIdStrategy = id => got = id;

            c.RaiseError("400::The replayId {12345} you provided was invalid.  Please provide a valid ID, -2 to replay all events from the last 24 hrs, or -1 to get only new events.");

            Assert.Equal(12345, got);
        }

        [Fact]
        public void InvalidReplayId_DefaultStrategy_DoesNotThrow_AndLogsWarning()
        {
            var (c, logger, _, _) = Build();

            c.RaiseError("400::The replayId {77} you provided was invalid.");

            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("77"));
        }

        [Theory]
        [InlineData("The replayId you provided was invalid.")]
        [InlineData("} reversed { you provided was invalid")]
        [InlineData("replayId {abc} you provided was invalid")]
        [InlineData("replayId {} you provided was invalid")]
        [InlineData("replayId {99999999999} you provided was invalid")]
        [InlineData("replayId {-99999999999} you provided was invalid")]
        public void InvalidReplayId_MalformedOrOutOfRange_DoesNotThrow_AndSkipsStrategy(string message)
        {
            var (c, logger, _, _) = Build();
            var invoked = false;
            c.InvalidReplayIdStrategy = _ => invoked = true;

            var ex = Record.Exception(() => c.RaiseError(message));

            Assert.Null(ex);
            Assert.False(invoked);
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);
        }

        [Fact]
        public void InvalidReplayId_NullStrategy_DoesNotThrow()
        {
            var (c, _, _, _) = Build();
            c.InvalidReplayIdStrategy = null!;
            Assert.Null(Record.Exception(() => c.RaiseError("replayId {5} you provided was invalid")));
        }

        [Fact]
        public void OtherError_IsLoggedAsError_AndDoesNotReconnect()
        {
            var (c, logger, created, _) = Build();
            var reconnected = false;
            c.Reconnect += (_, _) => reconnected = true;

            c.RaiseError("500::something else");

            Assert.False(reconnected);
            Assert.Equal(1, created());
            var entry = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
            Assert.Contains("500::something else", entry.Message);
        }

        [Fact]
        public void ConnectionException_Timeout_LoggedAtDebug()
        {
            var (c, logger, _, _) = Build();
            c.RaiseException(new TimeoutException("The operation has timed out."));
            // message matches only via Message equality; TimeoutException keeps custom message
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Debug && e.Message == "The operation has timed out.");
            Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Error);
        }

        [Fact]
        public void ConnectionException_Other_LoggedAtError()
        {
            var (c, logger, _, _) = Build();
            c.RaiseException(new InvalidOperationException("kaboom"));
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("kaboom"));
        }

        [Fact]
        public void ConnectionException_Null_IsIgnored()
        {
            var (c, logger, _, _) = Build();
            var before = logger.Entries.Count;
            c.RaiseException(null!);
            Assert.Equal(before, logger.Entries.Count);
        }

        [Fact]
        public void ConnectionMessage_LoggedAtDebug()
        {
            var (c, logger, _, _) = Build();
            c.RaiseMessage("hello-msg");
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Debug && e.Message == "hello-msg");
        }
    }
}
