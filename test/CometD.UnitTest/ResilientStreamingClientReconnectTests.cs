#pragma warning disable SA1202 // test helpers precede tests
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using CometD.NetCore.Bayeux;
using CometD.NetCore.Bayeux.Client;
using CometD.NetCore.Client;
using CometD.NetCore.Client.Transport;
using CometD.NetCore.Salesforce;
using CometD.NetCore.Salesforce.Internal;
using CometD.UnitTest.TestHelpers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using NetCoreForce.Client.Models;

using Xunit;

namespace CometD.UnitTest
{
    public class ResilientStreamingClientReconnectTests
    {
        private const string AuthError = "403::Handshake denied";

        private sealed class TestClient : ResilientStreamingClient
        {
            public TestClient(
                Func<AsyncExpiringLazy<AccessTokenResponse>> t,
                IOptions<SalesforceConfiguration> o,
                ILogger<ResilientStreamingClient> l,
                Func<string, LongPollingTransport, IBayeuxSession> factory)
                : base(t, o, l, factory)
            {
            }

            public void RaiseError(string e) => ErrorExtension_ConnectionError(this, e);

            public void RaiseException(Exception e) => ErrorExtension_ConnectionException(this, e);
        }

        private sealed class CountingBayeuxClient : BayeuxClient
        {
            public CountingBayeuxClient(string url, params ClientTransport[] transports)
                : base(url, transports)
            {
            }

            public int ChannelCount => Channels.Count;
        }

        private sealed class Harness
        {
            public List<FakeBayeuxSession> Sessions { get; } = new List<FakeBayeuxSession>();

            public TestLogger<ResilientStreamingClient> Logger { get; } = new TestLogger<ResilientStreamingClient>();

            public List<StreamingClientErrorEventArgs> Errors { get; } = new List<StreamingClientErrorEventArgs>();

            public int Reconnects { get; set; }

            public int TokenCreations { get; private set; }

            public TestClient Client { get; }

            public FakeBayeuxSession Current => Sessions[Sessions.Count - 1];

            public Harness(
                bool autoResubscribe = true,
                int retry = 2,
                Action<FakeBayeuxSession, int>? configure = null,
                Func<int, bool>? failToken = null)
            {
                var cfg = new SalesforceConfiguration { CometDUri = "/cometd/50.0", Retry = retry, BackoffPower = 0, AutoResubscribe = autoResubscribe };
                Func<AsyncExpiringLazy<AccessTokenResponse>> tokens = () => TestData.CountingLazy(
                    n =>
                    {
                        if (failToken != null && failToken(n))
                        {
                            throw new InvalidOperationException("token factory down");
                        }

                        return TestData.Token("tok" + n);
                    },
                    _ => TokenCreations++);

                Client = new TestClient(
                    tokens,
                    TestData.Options(cfg),
                    Logger,
                    (_, __) =>
                    {
                        var s = new FakeBayeuxSession();
                        configure?.Invoke(s, Sessions.Count);
                        Sessions.Add(s);
                        return s;
                    });
                Client.Error += (_, e) => Errors.Add(e);
                Client.Reconnect += (_, __) => Reconnects++;
            }
        }

        private static long Id(ReplayToken t)
        {
            Assert.True(t.TryGetInt64(out var v));
            return v;
        }

        private static IMessageListener L() => Mock.Of<IMessageListener>();

        // (a)
        [Fact]
        public void AuthError_NewSession_Handshakes_ResubscribesFromLastToken_ThenRaisesReconnect()
        {
            var h = new Harness();
            var l1 = L();
            var l2 = L();
            h.Client.SubscribeTopic("/t1", l1, 5);
            h.Client.SubscribeTopic("/t2", l2, -1);
            h.Sessions[0].Channels["/t1"].Token = (ReplayToken)42;
            var seenAtReconnect = false;
            h.Client.Reconnect += (_, __) =>
                seenAtReconnect = h.Sessions[1].Channels["/t1"].Subscribers.Contains(l1);

            h.Client.RaiseError(AuthError);

            Assert.Equal(2, h.Sessions.Count);
            Assert.True(h.Sessions[0].IsDisposed);
            Assert.Contains("Handshake", h.Sessions[1].Calls);
            Assert.Equal(42, Id(h.Sessions[1].Channels["/t1"].Token));
            Assert.Equal(new[] { l1 }, h.Sessions[1].Channels["/t1"].Subscribers);
            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t2"].Token));
            Assert.Equal(new[] { l2 }, h.Sessions[1].Channels["/t2"].Subscribers);
            Assert.Equal(1, h.Reconnects);
            Assert.True(seenAtReconnect);
            Assert.Equal(2, h.TokenCreations);
        }

        // (b)
        [Fact]
        public void RepeatedSubscribe_GivesOneSubscription()
        {
            var h = new Harness();
            var l = L();
            h.Client.SubscribeTopic("/t", l, 1);
            h.Client.SubscribeTopic("/t", l, 9);

            Assert.Single(h.Sessions[0].Channels["/t"].Subscribers);
        }

        [Fact]
        public void SubscribeFromReconnectHandler_WithOlderReplayId_KeepsOneSubscriptionAndNewerToken()
        {
            var h = new Harness();
            var l = L();
            h.Client.SubscribeTopic("/t", l, 3);
            h.Sessions[0].Channels["/t"].Token = (ReplayToken)42;
            h.Client.Reconnect += (_, __) => h.Client.SubscribeTopic("/t", l, 3);

            h.Client.RaiseError(AuthError);

            var ch = h.Sessions[1].Channels["/t"];
            Assert.Single(ch.Subscribers);
            Assert.Equal(42, Id(ch.Token));
        }

        [Fact]
        public void NotConnectedReconnect_ThenHandshakeAndSubscribeInHandler_LeavesOneSubscription()
        {
            var h = new Harness(configure: (s, i) => s.HandshakeReachesConnected = i == 0);
            var l = L();
            h.Client.SubscribeTopic("/t", l, 3);
            h.Client.Reconnect += (_, __) =>
            {
                h.Client.Handshake();
                h.Client.SubscribeTopic("/t", l, 3);
            };

            h.Client.RaiseError(AuthError);

            Assert.Single(h.Sessions[1].Channels["/t"].Subscribers);
        }

        // (c)
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ResubscribeOnRehandshake_FollowsAutoResubscribe(bool auto)
        {
            var h = new Harness(autoResubscribe: auto);
            Assert.Equal(auto, h.Sessions[0].ResubscribeOnRehandshake);

            h.Client.RaiseError(AuthError);

            Assert.Equal(2, h.Sessions.Count);
            Assert.Equal(auto, h.Sessions[1].ResubscribeOnRehandshake);
        }

        // (d)
        [Fact]
        public void InvalidReplayId_InvokesStrategy_ResubscribesMatchingTopicFromMinusOne()
        {
            var h = new Harness();
            int? got = null;
            h.Client.InvalidReplayIdStrategy = id => got = id;
            var l1 = L();
            var l2 = L();
            h.Client.SubscribeTopic("/t1", l1, 100);
            h.Client.SubscribeTopic("/t2", l2, 200);

            h.Client.RaiseError("400::The replayId {100} you provided was invalid.");

            Assert.Equal(100, got);
            Assert.Equal(2, h.Sessions.Count);
            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t1"].Token));
            Assert.Equal(200, Id(h.Sessions[1].Channels["/t2"].Token));
            Assert.Equal(1, h.TokenCreations); // access token not invalidated
            Assert.Equal(1, h.Reconnects);
        }

        [Fact]
        public void InvalidReplayId_NoMatch_ResetsAllTopics()
        {
            var h = new Harness();
            h.Client.SubscribeTopic("/t1", L(), 100);
            h.Client.SubscribeTopic("/t2", L(), 200);

            h.Client.RaiseError("400::The replayId {999} you provided was invalid.");

            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t1"].Token));
            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t2"].Token));
        }

        // (m)
        [Theory]
        [InlineData("The replayId you provided was invalid.")]
        [InlineData("replayId {abc} you provided was invalid")]
        [InlineData("replayId {99999999999} you provided was invalid")]
        public void InvalidReplayId_Unparseable_StillResumesAllFromMinusOne_SkipsStrategy(string message)
        {
            var h = new Harness();
            var invoked = false;
            h.Client.InvalidReplayIdStrategy = _ => invoked = true;
            var l = L();
            h.Client.SubscribeTopic("/t1", l, 100);
            h.Client.SubscribeTopic("/t2", L(), 200);

            h.Client.RaiseError(message);

            Assert.False(invoked);
            Assert.Equal(2, h.Sessions.Count);
            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t1"].Token));
            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t2"].Token));
            Assert.Equal(new[] { l }, h.Sessions[1].Channels["/t1"].Subscribers);
        }

        // (q)
        [Fact]
        public void InvalidReplayId_LiveTokenEqualsRejectedId_ResubscribesFromMinusOne()
        {
            var h = new Harness();
            h.Client.SubscribeTopic("/t", L(), 3);
            h.Sessions[0].Channels["/t"].Token = (ReplayToken)7; // live token is the rejected id

            h.Client.RaiseError("400::The replayId {7} you provided was invalid.");

            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t"].Token));
        }

        // (e)
        [Fact]
        public void Error_RaisedForHandledAuthError()
        {
            var h = new Harness();
            h.Client.RaiseError(AuthError);

            var e = Assert.Single(h.Errors);
            Assert.True(e.Handled);
            Assert.Equal(AuthError, e.Message);
            Assert.Null(e.Exception);
        }

        [Fact]
        public void Error_RaisedForUnhandledError()
        {
            var h = new Harness();
            h.Client.RaiseError("500::boom");

            var e = Assert.Single(h.Errors);
            Assert.False(e.Handled);
            Assert.Equal("500::boom", e.Message);
        }

        [Fact]
        public void Error_RaisedForException()
        {
            var h = new Harness();
            var ex = new InvalidOperationException("kaboom");
            h.Client.RaiseException(ex);

            var e = Assert.Single(h.Errors);
            Assert.False(e.Handled);
            Assert.Same(ex, e.Exception);
        }

        // (n)
        [Fact]
        public void RoutineTimeoutException_DoesNotRaiseError()
        {
            var h = new Harness();
            h.Client.RaiseException(new TimeoutException("The operation has timed out."));
            Assert.Empty(h.Errors);
        }

        // (f)
        [Fact]
        public void FailureInReconnectPath_RaisesError_DoesNotThrow_NoReconnect()
        {
            var h = new Harness(failToken: n => n >= 2);

            var ex = Record.Exception(() => h.Client.RaiseError(AuthError));

            Assert.Null(ex);
            var e = Assert.Single(h.Errors);
            Assert.False(e.Handled);
            Assert.Equal("reconnect failed", e.Message);
            Assert.IsType<InvalidOperationException>(e.Exception);
            Assert.Equal(0, h.Reconnects);
        }

        // (g)
        [Fact]
        public void ThrowingHandlers_AreSwallowed_Logged_AndOthersStillRun()
        {
            var h = new Harness();
            var secondError = false;
            var secondReconnect = false;
            h.Client.Error += (_, __) => throw new InvalidOperationException("bad error handler");
            h.Client.Reconnect += (_, __) => throw new InvalidOperationException("bad reconnect handler");
            h.Client.Error += (_, __) => secondError = true;
            h.Client.Reconnect += (_, __) => secondReconnect = true;

            var ex = Record.Exception(() => h.Client.RaiseError(AuthError));

            Assert.Null(ex);
            Assert.True(secondError);
            Assert.True(secondReconnect);
            Assert.Contains(h.Logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Error handler threw"));
            Assert.Contains(h.Logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Reconnect handler threw"));
        }

        // (h)
        [Fact]
        public void AutoResubscribeOff_AuthError_NoHandshakeNoResubscribe()
        {
            var h = new Harness(autoResubscribe: false);
            h.Client.SubscribeTopic("/t", L(), 5);

            h.Client.RaiseError(AuthError);

            Assert.Equal(2, h.Sessions.Count);
            Assert.DoesNotContain("Handshake", h.Sessions[1].Calls);
            Assert.Empty(h.Sessions[1].Channels);
            Assert.Equal(1, h.Reconnects);
        }

        [Fact]
        public void AutoResubscribeOff_InvalidReplayId_OnlyStrategyAndUnhandledError()
        {
            var h = new Harness(autoResubscribe: false);
            int? got = null;
            h.Client.InvalidReplayIdStrategy = id => got = id;

            h.Client.RaiseError("400::The replayId {55} you provided was invalid.");

            Assert.Equal(55, got);
            Assert.Single(h.Sessions);
            Assert.Equal(0, h.Reconnects);
            var e = Assert.Single(h.Errors);
            Assert.False(e.Handled);
        }

        [Fact]
        public void AutoResubscribeOff_SubscribeFromReconnectHandler_Subscribes_NoGuard()
        {
            var h = new Harness(autoResubscribe: false);
            var l = L();
            h.Client.Reconnect += (_, __) =>
            {
                h.Client.SubscribeTopic("/t", l, 1);
                h.Client.SubscribeTopic("/t", l, 1);
            };

            h.Client.RaiseError(AuthError);

            Assert.Equal(2, h.Sessions[1].Channels["/t"].Subscribers.Count);
        }

        [Fact]
        public void AutoResubscribeOff_TryGetLastReplayId_ReturnsFalse()
        {
            var h = new Harness(autoResubscribe: false);
            h.Client.SubscribeTopic("/t", L(), 5);
            Assert.False(h.Client.TryGetLastReplayId("/t", out _));
        }

        // (l)
        [Fact]
        public void Reconnect_IsSingleFlight()
        {
            var h = new Harness();
            var fired = false;
            h.Client.Reconnect += (_, __) =>
            {
                if (!fired)
                {
                    fired = true;
                    h.Client.RaiseError(AuthError); // trigger during a reconnect
                }
            };

            h.Client.RaiseError(AuthError);

            Assert.Equal(2, h.Sessions.Count);
            Assert.Equal(1, h.Reconnects);
        }

        [Fact]
        public void Reconnect_BoundedAfterMaxAttempts_ThenReportsExhausted()
        {
            var h = new Harness(retry: 0, configure: (s, i) => s.HandshakeReachesConnected = i == 0);

            for (var i = 0; i < 3; i++)
            {
                h.Client.RaiseError(AuthError);
            }

            Assert.Equal(4, h.Sessions.Count);

            h.Client.RaiseError(AuthError);

            Assert.Equal(4, h.Sessions.Count);
            Assert.Contains(h.Errors, e => e.Message == "reconnect attempts exhausted" && !e.Handled);

            h.Client.RaiseError(AuthError); // already exhausted: ignored
            Assert.Equal(4, h.Sessions.Count);
            Assert.Single(h.Errors, e => e.Message == "reconnect attempts exhausted");
        }

        [Fact]
        public void Reconnect_CounterResetsAfterConnectedReconnect()
        {
            // sessions 1 and 2 fail to connect, session 3 connects; then 3 more failures are allowed
            var h = new Harness(retry: 0, configure: (s, i) => s.HandshakeReachesConnected = i == 0 || i == 3);

            for (var i = 0; i < 6; i++)
            {
                h.Client.RaiseError(AuthError);
            }

            Assert.Equal(7, h.Sessions.Count);
            Assert.DoesNotContain(h.Errors, e => e.Message == "reconnect attempts exhausted");

            h.Client.RaiseError(AuthError);

            Assert.Equal(7, h.Sessions.Count);
            Assert.Contains(h.Errors, e => e.Message == "reconnect attempts exhausted");
        }

        [Fact]
        public void Reconnect_AppHandshakeFromHandler_DoesNotResetCounter_ButHandshakeAfterExhaustionDoes()
        {
            var h = new Harness(retry: 0, configure: (s, i) => s.HandshakeReachesConnected = false);
            h.Client.Reconnect += (_, __) => h.Client.Handshake();

            for (var i = 0; i < 3; i++)
            {
                h.Client.RaiseError(AuthError);
            }

            h.Client.RaiseError(AuthError);
            Assert.Equal(4, h.Sessions.Count);
            Assert.Contains(h.Errors, e => e.Message == "reconnect attempts exhausted");

            h.Client.Handshake(); // outside a handler: restarts
            h.Client.RaiseError(AuthError);

            Assert.Equal(5, h.Sessions.Count);
        }

        [Fact]
        public void Reconnect_BoundFollowsRetryWhenAboveThree()
        {
            var h = new Harness(retry: 5, configure: (s, i) => s.HandshakeReachesConnected = i == 0);

            for (var i = 0; i < 5; i++)
            {
                h.Client.RaiseError(AuthError);
            }

            Assert.Equal(6, h.Sessions.Count);
            Assert.DoesNotContain(h.Errors, e => e.Message == "reconnect attempts exhausted");

            h.Client.RaiseError(AuthError);

            Assert.Equal(6, h.Sessions.Count);
            Assert.Contains(h.Errors, e => e.Message == "reconnect attempts exhausted");
        }

        // (p)
        [Fact]
        public void HandshakeNotReachingConnected_RaisesError_StillResubscribes()
        {
            var h = new Harness(configure: (s, i) => s.HandshakeReachesConnected = i == 0);
            var l = L();
            h.Client.SubscribeTopic("/t", l, 5);

            h.Client.RaiseError(AuthError);

            Assert.Contains(h.Errors, e => !e.Handled && e.Message != null && e.Message.Contains("did not reach CONNECTED"));
            Assert.Equal(new[] { l }, h.Sessions[1].Channels["/t"].Subscribers);
        }

        [Fact]
        public void SubscribeStepThrowing_DoesNotResetCounter_AndRaisesError()
        {
            var h = new Harness(retry: 0, configure: (s, i) =>
            {
                if (i > 0)
                {
                    s.ThrowOnSubscribe = new InvalidOperationException("subscribe failed");
                }
            });
            h.Client.SubscribeTopic("/t", L(), 5);

            for (var i = 0; i < 3; i++)
            {
                h.Client.RaiseError(AuthError);
            }

            Assert.Equal(3, h.Errors.Count(e => e.Message == "reconnect failed" && e.Exception != null));
            Assert.Equal(4, h.Sessions.Count);

            h.Client.RaiseError(AuthError);

            Assert.Equal(4, h.Sessions.Count);
            Assert.Contains(h.Errors, e => e.Message == "reconnect attempts exhausted");
        }

        // (i)
        [Fact]
        public void TryGetLastReplayId_TrackedReturnsLiveValue_UntrackedFalse()
        {
            var h = new Harness();
            h.Client.SubscribeTopic("/t", L(), 5);

            Assert.True(h.Client.TryGetLastReplayId("/t", out var id));
            Assert.Equal(5, id);

            h.Sessions[0].Channels["/t"].Token = (ReplayToken)77;
            Assert.True(h.Client.TryGetLastReplayId(" /t ", out id));
            Assert.Equal(77, id);

            Assert.False(h.Client.TryGetLastReplayId("/other", out id));
            Assert.Equal(0, id);
        }

        // (j)
        [Fact]
        public void UnsubscribeTopic_StopsTracking_SoReconnectDoesNotResubscribe()
        {
            var h = new Harness();
            var l = L();
            var keep = L();
            h.Client.SubscribeTopic("/gone", l, 5);
            h.Client.SubscribeTopic("/kept", keep, 5);

            Assert.True(h.Client.UnsubscribeTopic("/gone", l));
            h.Client.RaiseError(AuthError);

            Assert.False(h.Sessions[1].Channels.ContainsKey("/gone"));
            Assert.Equal(new[] { keep }, h.Sessions[1].Channels["/kept"].Subscribers);
        }

        [Fact]
        public void Disconnect_StopsTracking_AndSubscribeWorksAgainAfterHandshake()
        {
            var h = new Harness();
            var l = L();
            h.Client.SubscribeTopic("/t", l, 5);

            h.Client.Disconnect();
            h.Client.RaiseError(AuthError);
            Assert.False(h.Sessions[1].Channels.ContainsKey("/t"));

            h.Client.Disconnect();
            h.Client.Handshake();
            h.Client.SubscribeTopic("/t", l, 5);

            Assert.Equal(new[] { l }, h.Current.Channels["/t"].Subscribers);
        }

        // (r)
        [Fact]
        public void Adapter_GetReplayToken_NeverSubscribed_ReturnsNull_AndTracksCreatedChannels()
        {
            var transport = new LongPollingTransport(
                new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase),
                new System.Collections.Specialized.NameValueCollection());
            var client = new CountingBayeuxClient("https://test.invalid/cometd/50.0", transport);
            using var adapter = new BayeuxSessionAdapter(client);

            var before = client.ChannelCount;
            Assert.Null(adapter.GetReplayToken("/never"));
            Assert.Equal(before, client.ChannelCount); // the probe created no channel
            Assert.Null(adapter.GetReplayToken("/never"));
            Assert.Equal(before, client.ChannelCount);

            adapter.GetChannel("/made", (ReplayToken)9);
            Assert.Equal(9, Id(adapter.GetReplayToken("/made")!.Value));
            Assert.Null(adapter.GetReplayToken("/never"));
        }

        [Theory]
        [InlineData("403::Handshake denied")]
        [InlineData("403:denied_by_security_policy:create_denied")]
        [InlineData("403::unknown client")]
        [InlineData("401::Authentication invalid")]
        public void EveryAuthMessage_ResubscribesOnNewSession(string message)
        {
            var h = new Harness();
            var l = L();
            h.Client.SubscribeTopic("/t", l, 5);

            h.Client.RaiseError(message);

            Assert.Equal(new[] { l }, h.Sessions[1].Channels["/t"].Subscribers);
        }

        [Fact]
        public void StrategyThrowing_RaisesError_ButStillReconnects()
        {
            var h = new Harness();
            h.Client.InvalidReplayIdStrategy = _ => throw new InvalidOperationException("strategy");
            h.Client.SubscribeTopic("/t", L(), 9);

            var ex = Record.Exception(() => h.Client.RaiseError("replayId {9} you provided was invalid"));

            Assert.Null(ex);
            Assert.Contains(h.Errors, e => !e.Handled && e.Exception is InvalidOperationException);
            Assert.Equal(2, h.Sessions.Count);
            Assert.Equal(-1, Id(h.Sessions[1].Channels["/t"].Token));
        }

        [Fact]
        public void FailedReconnect_LeavesStaleSession_NextHandshakeRecoversAndResubscribes()
        {
            var h = new Harness(failToken: n => n == 2);
            var l = L();
            h.Client.SubscribeTopic("/t", l, 5);
            h.Client.RaiseError(AuthError); // token factory throws: no new session
            Assert.Single(h.Sessions);

            h.Client.Handshake();

            Assert.Equal(2, h.Sessions.Count);
            Assert.Equal(new[] { l }, h.Sessions[1].Channels["/t"].Subscribers);
            Assert.Contains("Handshake", h.Sessions[1].Calls);
        }

        [Fact]
        public void OldSessionIsDisposedOnReconnect_AndNewOneIsNot()
        {
            var h = new Harness();
            h.Client.RaiseError(AuthError);
            Assert.True(h.Sessions[0].IsDisposed);
            Assert.False(h.Sessions[1].IsDisposed);
        }

        [Fact]
        public void UnsubscribeTopic_WithoutListener_RemovesAllListeners_FromReconnect()
        {
            var h = new Harness();
            h.Client.SubscribeTopic("/t", L(), 5);
            h.Client.SubscribeTopic("/t", L(), 5);

            Assert.True(h.Client.UnsubscribeTopic("/t"));
            Assert.Equal(1, h.Sessions[0].Channels["/t"].UnsubscribeAllCount);
            h.Client.RaiseError(AuthError);

            Assert.False(h.Sessions[1].Channels.ContainsKey("/t"));
            Assert.False(h.Client.TryGetLastReplayId("/t", out _));
        }

        [Fact]
        public void TwoListenersOnOneTopic_BothResubscribed()
        {
            var h = new Harness();
            var a = L();
            var b = L();
            h.Client.SubscribeTopic("/t", a, 5);
            h.Client.SubscribeTopic("/t", b, 5);

            h.Client.RaiseError(AuthError);

            Assert.Equal(new[] { a, b }, h.Sessions[1].Channels["/t"].Subscribers);
        }

        [Fact]
        public void FailedSubscribe_DoesNotTrackTheTopic()
        {
            var h = new Harness(configure: (s, _) => s.ThrowOnSubscribe = new InvalidOperationException("nope"));

            Assert.Throws<InvalidOperationException>(() => h.Client.SubscribeTopic("/t", L(), 5));

            Assert.False(h.Client.TryGetLastReplayId("/t", out _));
        }

        [Fact]
        public void TryGetLastReplayId_NullOrNonNumericToken_ReturnsFalse()
        {
            var h = new Harness();
            h.Client.SubscribeTopic("/t", L(), 5);
            Assert.False(h.Client.TryGetLastReplayId(null!, out _));

            h.Sessions[0].Channels["/t"].Token = new ReplayToken("opaque-token");
            Assert.False(h.Client.TryGetLastReplayId("/t", out _));
        }

        [Fact]
        public void Reconnect_RaisesHandledError_AfterReconnectEvent()
        {
            var h = new Harness();
            var order = new List<string>();
            h.Client.Reconnect += (_, __) => order.Add("reconnect");
            h.Client.Error += (_, e) => order.Add(e.Handled ? "error-handled" : "error");

            h.Client.RaiseError(AuthError);

            Assert.Equal(new[] { "reconnect", "error-handled" }, order);
        }

        [Fact]
        public void Dispose_AfterDisposal_ReconnectTriggerIsIgnored()
        {
            var h = new Harness();
            h.Client.Dispose();

            var ex = Record.Exception(() => h.Client.RaiseError(AuthError));

            Assert.Null(ex);
            Assert.Single(h.Sessions);
            Assert.Equal(0, h.Reconnects);
        }

        // lifecycle
        [Fact]
        public void Dispose_DisposesCurrentSession()
        {
            var h = new Harness();
            h.Client.Dispose();
            Assert.True(h.Sessions[0].IsDisposed);
        }
    }
}
