using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Net;
using System.Threading;

using CometD.NetCore.Bayeux;
using CometD.NetCore.Bayeux.Client;
using CometD.NetCore.Client;
using CometD.NetCore.Client.Extension;
using CometD.NetCore.Client.Transport;
using CometD.NetCore.Salesforce.Internal;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NetCoreForce.Client.Models;

namespace CometD.NetCore.Salesforce
{
    public class ResilientStreamingClient : IResilientStreamingClient
    {
        private readonly ILogger<ResilientStreamingClient> _logger;
        private readonly SalesforceConfiguration _options;
        private readonly AsyncExpiringLazy<AccessTokenResponse> _tokenResponse;

        // long polling duration
        private readonly int _readTimeOut = 120 * 1000;

        private readonly Func<string, LongPollingTransport, IBayeuxSession> _sessionFactory;
        private IBayeuxSession? _bayeuxClient = null;
        private bool _isDisposed = false;
        private ErrorExtension? _errorExtension;
        private LongPollingTransport? _clientTransport;
        private ReplayExtension? _replayIdExtension;

        // Handshake wait used by the reconnect routine.
        private const int ReconnectHandshakeTimeoutMs = 10 * 1000;

        // Guards _registry, _subscribedPairs, _attempts and _exhausted. Never held while raising events.
        private readonly object _sync = new object();
        private readonly Dictionary<string, TopicEntry> _registry = new Dictionary<string, TopicEntry>(StringComparer.Ordinal);
        private readonly HashSet<(string Topic, IMessageListener Listener)> _subscribedPairs = new HashSet<(string, IMessageListener)>();
        private int _reconnecting;
        private int _attempts;
        private bool _exhausted;

        // True when a reconnect tore the session down but has not yet created its replacement.
        private volatile bool _stale;

        // Greater than zero while this thread is inside an app Reconnect/Error handler.
        [ThreadStatic]
        private static int _handlerDepth;

        private enum ReconnectKind
        {
            AuthError,
            InvalidReplayId,
        }

        private sealed class TopicEntry
        {
            public List<IMessageListener> Listeners { get; } = new List<IMessageListener>();

            public ReplayToken Token { get; set; }
        }

        public Action<int> InvalidReplayIdStrategy { get; set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="ResilientStreamingClient"/> class.
        /// </summary>
        /// <param name="tokenResponse"></param>
        /// <param name="options"></param>
        /// <param name="logger"></param>
        public ResilientStreamingClient(
            Func<AsyncExpiringLazy<AccessTokenResponse>> tokenResponse,
            IOptions<SalesforceConfiguration> options,
            ILogger<ResilientStreamingClient> logger)
            : this(
                tokenResponse,
                options,
                logger,
                (endpoint, transport) => new BayeuxSessionAdapter(new BayeuxClient(endpoint, transport)))
        {
        }

        internal ResilientStreamingClient(
            Func<AsyncExpiringLazy<AccessTokenResponse>> tokenResponse,
            IOptions<SalesforceConfiguration> options,
            ILogger<ResilientStreamingClient> logger,
            Func<string, LongPollingTransport, IBayeuxSession> sessionFactory)
        {
            if (tokenResponse == null)
            {
                throw new ArgumentNullException(nameof(tokenResponse));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _sessionFactory = sessionFactory ?? throw new ArgumentNullException(nameof(sessionFactory));
            _options = options.Value;
            _tokenResponse = tokenResponse();

            InvalidReplayIdStrategy = replayId =>
                _logger.LogWarning("Invalid replay id {ReplayId} was provided; no strategy configured.", replayId);

            CreateBayeuxClient();
        }

        /// <summary>
        /// Finalizes an instance of the <see cref="ResilientStreamingClient"/> class.
        /// </summary>
        ~ResilientStreamingClient()
        {
            Dispose(false);
        }

        public event EventHandler<bool>? Reconnect;

        /// <inheritdoc/>
        public event EventHandler<StreamingClientErrorEventArgs>? Error;

        /// <inheritdoc/>
        public bool TryGetLastReplayId(string topicName, out long replayId)
        {
            replayId = default;
            if (!_options.AutoResubscribe || topicName == null)
            {
                return false;
            }

            topicName = topicName.Trim();
            lock (_sync)
            {
                if (!_registry.TryGetValue(topicName, out var entry))
                {
                    return false;
                }

                var token = _bayeuxClient?.GetReplayToken(topicName) ?? entry.Token;
                return token.TryGetInt64(out replayId);
            }
        }

        public bool IsConnected
        {
            get
            {
                if (_bayeuxClient == null)
                {
                    return false;
                }

                return _bayeuxClient.Connected;
            }
        }

        /// <inheritdoc/>
        public void Disconnect()
        {
            Disconnect(1000);
        }

        /// <inheritdoc/>
        public void Disconnect(int timeout)
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException("Cannot disconnect when disposed");
            }

            if (_options.AutoResubscribe)
            {
                // an explicit stop: forget every subscription
                lock (_sync)
                {
                    _registry.Clear();
                    _subscribedPairs.Clear();
                }
            }

            DisconnectSession(timeout);
        }

        /// <summary>
        /// The Handshake uses the default value of 1000 ms.
        /// </summary>
        public void Handshake()
        {
            Handshake(1000);
        }

        /// <inheritdoc/>
        public void Handshake(int timeout)
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException("Cannot connect when disposed");
            }

            EnsureFreshSession();

            if (_bayeuxClient == null)
            {
                return;
            }

            if (_options.AutoResubscribe)
            {
                lock (_sync)
                {
                    // only a DISCONNECTED session drops its subscriptions when it handshakes again
                    if (_bayeuxClient.Disconnected)
                    {
                        _subscribedPairs.Clear();
                    }

                    // restart after "reconnect attempts exhausted"; not from inside a handler or a running reconnect
                    if (_exhausted && _handlerDepth == 0 && Volatile.Read(ref _reconnecting) == 0)
                    {
                        _exhausted = false;
                        _attempts = 0;
                    }
                }
            }

            _logger.LogDebug("Handshaking...");
            _bayeuxClient.Handshake();
            _bayeuxClient.WaitFor(timeout, new[] { BayeuxClient.State.CONNECTED });
            _logger.LogDebug("Connected");
        }

        /// <inheritdoc/>
        public void SubscribeTopic(
            string topicName,
            IMessageListener listener,
            long replayId = -1)
        {
            if (topicName == null || (topicName = topicName.Trim()).Length == 0)
            {
                throw new ArgumentNullException(nameof(topicName));
            }

            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            if (!_options.AutoResubscribe)
            {
                var plain = _bayeuxClient?.GetChannel(topicName, (ReplayToken)replayId);
                plain?.Subscribe(listener);
                return;
            }

            lock (_sync)
            {
                if (_subscribedPairs.Contains((topicName, listener)))
                {
                    _logger.LogDebug("Listener is already subscribed to {topic} on this session.", topicName);
                    return;
                }

                var isNew = !_registry.TryGetValue(topicName, out var entry);
                if (entry == null)
                {
                    entry = new TopicEntry { Token = (ReplayToken)replayId };
                    _registry[topicName] = entry;
                }

                var channel = _bayeuxClient?.GetChannel(topicName, entry.Token);
                try
                {
                    channel?.Subscribe(listener);
                }
                catch
                {
                    if (isNew)
                    {
                        _registry.Remove(topicName);
                    }

                    throw;
                }

                if (!entry.Listeners.Contains(listener))
                {
                    entry.Listeners.Add(listener);
                }

                _subscribedPairs.Add((topicName, listener));
            }
        }

        /// <inheritdoc/>
        public bool UnsubscribeTopic(
            string topicName,
            IMessageListener? listener = null,
            long replayId = -1)
        {
            if (topicName == null || (topicName = topicName.Trim()).Length == 0)
            {
                throw new ArgumentNullException(nameof(topicName));
            }

            if (_options.AutoResubscribe)
            {
                lock (_sync)
                {
                    if (listener == null)
                    {
                        _registry.Remove(topicName);
                        _subscribedPairs.RemoveWhere(p => string.Equals(p.Topic, topicName, StringComparison.Ordinal));
                    }
                    else if (_registry.TryGetValue(topicName, out var entry))
                    {
                        entry.Listeners.Remove(listener);
                        _subscribedPairs.Remove((topicName, listener));
                        if (entry.Listeners.Count == 0)
                        {
                            _registry.Remove(topicName);
                        }
                    }
                }
            }

            var channel = _bayeuxClient?.GetChannel(topicName, (ReplayToken)replayId);
            if (channel != null)
            {
                if (listener != null)
                {
                    channel.Unsubscribe(listener);
                }
                else
                {
                    channel.Unsubscribe();
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Disposing of the resources.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Disposing of the resources.
        /// </summary>
        /// <param name="disposing"></param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing && !_isDisposed)
            {
                Disconnect();
                _isDisposed = true;
                DisposeSession(_bayeuxClient);
                try { _clientTransport?.Dispose(); } catch (Exception ex) { _logger.LogDebug(ex, "Disposing a transport failed."); }
            }
        }

        protected virtual void ErrorExtension_ConnectionError(
            object sender,
            string e)
        {
            try
            {
                HandleConnectionError(e ?? string.Empty);
            }
            catch (Exception ex)
            {
                // never throw back into the transport callback
                _logger.LogError(ex, "Unexpected failure while handling a CometD error.");
                RaiseError(e, ex, false);
            }
        }

        protected virtual void ErrorExtension_ConnectionException(
            object sender,
            Exception ex)
        {
            try
            {
                // ongoing time out issue not to be considered as error in the log.
                if (ex?.Message == "The operation has timed out.")
                {
                    _logger.LogDebug(ex.Message);
                }
                else if (ex != null)
                {
                    _logger.LogError(ex.ToString());
                    RaiseError(null, ex, false);
                }
            }
            catch (Exception inner)
            {
                _logger.LogError(inner, "Unexpected failure while handling a CometD exception.");
            }
        }

        protected virtual void ErrorExtension_ConnectionMessage(
            object sender,
            string message)
        {
            _logger.LogDebug(message);
        }

        // A reconnect that failed after tearing the session down leaves a detached session. Replace it.
        private void EnsureFreshSession()
        {
            if (!_stale || Interlocked.CompareExchange(ref _reconnecting, 1, 0) != 0)
            {
                return;
            }

            try
            {
                if (_stale)
                {
                    CreateBayeuxClient();
                    if (_options.AutoResubscribe)
                    {
                        ResubscribeAll(_bayeuxClient!);
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _reconnecting, 0);
            }
        }

        private void DisconnectSession(int timeout)
        {
            _bayeuxClient?.ResetSubscriptions();

            _logger.LogDebug("Disconnecting...");
            _bayeuxClient?.Disconnect();
            _bayeuxClient?.WaitFor(timeout, new[] { BayeuxClient.State.DISCONNECTED });

            if (_errorExtension != null)
            {
                _errorExtension.ConnectionError -= ErrorExtension_ConnectionError;
                _errorExtension.ConnectionException -= ErrorExtension_ConnectionException;
                _errorExtension.ConnectionMessage -= ErrorExtension_ConnectionMessage;
            }

            _logger.LogDebug("Disconnected...");
        }

        private void HandleConnectionError(string e)
        {
            // authentication failure
            if (string.Equals(e, "403::Handshake denied", StringComparison.OrdinalIgnoreCase)
                || string.Equals(e, "403:denied_by_security_policy:create_denied", StringComparison.OrdinalIgnoreCase)
                || string.Equals(e, "403::unknown client", StringComparison.OrdinalIgnoreCase)
                || string.Equals(e, "401::Authentication invalid", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Handled CometD Exception: {message}", e);

                RunReconnect(e, ReconnectKind.AuthError, null);
            }
            else if (e.Contains("you provided was invalid"))
            {
                HandleInvalidReplayId(e);
            }
            else
            {
                _logger.LogError("{name} failed with the following message: {message}", nameof(ResilientStreamingClient), e);
                RaiseError(e, null, false);
            }
        }

        private void HandleInvalidReplayId(string e)
        {
            long? parsed = null;
            var start = e.IndexOf('{');
            var end = e.IndexOf('}');

            if (start < 0 || end <= start
                || !long.TryParse(e.Substring(start + 1, end - (start + 1)), out var replayId))
            {
                _logger.LogWarning("Unable to parse replay id from message: {message}", e);
            }
            else if (replayId < int.MinValue || replayId > int.MaxValue)
            {
                _logger.LogWarning("Replay id {ReplayId} is outside the int range and was not passed to the strategy.", replayId);
            }
            else
            {
                parsed = replayId;
                try
                {
                    InvalidReplayIdStrategy?.Invoke((int)replayId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "The invalid replay id strategy threw an exception.");
                    RaiseError(e, ex, false);
                }
            }

            if (!_options.AutoResubscribe)
            {
                RaiseError(e, null, false);
                return;
            }

            RunReconnect(e, ReconnectKind.InvalidReplayId, parsed);
        }

        // Single flight, bounded. Never throws.
        private void RunReconnect(string message, ReconnectKind kind, long? invalidReplayId)
        {
            if (Interlocked.CompareExchange(ref _reconnecting, 1, 0) != 0)
            {
                _logger.LogDebug("A reconnect is already running; ignoring the trigger: {message}", message);
                return;
            }

            try
            {
                if (_isDisposed)
                {
                    return;
                }

                var max = Math.Max(_options.Retry, 3);
                var giveUp = false;
                var alreadyExhausted = false;
                lock (_sync)
                {
                    if (_exhausted)
                    {
                        alreadyExhausted = true;
                    }
                    else if (_attempts >= max)
                    {
                        _exhausted = true;
                        giveUp = true;
                    }
                    else
                    {
                        _attempts++;
                    }
                }

                if (alreadyExhausted)
                {
                    _logger.LogDebug("Reconnect attempts are exhausted; ignoring the trigger: {message}", message);
                    return;
                }

                if (giveUp)
                {
                    _logger.LogError("Reconnect attempts exhausted after {count} tries. Call Handshake() to start again.", max);
                    RaiseError("reconnect attempts exhausted", null, false);
                    return;
                }

                var reached = true;
                try
                {
                    // 1. copy the live replay tokens into the registry
                    if (_options.AutoResubscribe)
                    {
                        // decide on the affected topics before the live tokens overwrite the registry ones
                        var affected = kind == ReconnectKind.InvalidReplayId ? FindAffectedTopics(invalidReplayId) : null;

                        CaptureLiveTokens();

                        if (affected != null)
                        {
                            ResetTokens(affected);
                        }
                    }

                    // 2. disconnect the old session; the registry is kept.
                    // A stale session was already disconnected by a reconnect that failed after this step.
                    if (!_stale)
                    {
                        DisconnectSession(1000);
                        _stale = true;
                    }

                    // 3. invalidate the access token
                    if (kind == ReconnectKind.AuthError)
                    {
                        _tokenResponse.Invalidate();
                        _logger.LogDebug("Invalidate token for {name} ...", nameof(BayeuxClient));
                    }

                    // 4. recreate the session with a new transport and new security headers
                    CreateBayeuxClient();

                    if (_options.AutoResubscribe)
                    {
                        var session = _bayeuxClient!;

                        // 5. handshake and wait for CONNECTED
                        session.Handshake();
                        var state = session.WaitFor(ReconnectHandshakeTimeoutMs, new[] { BayeuxClient.State.CONNECTED });
                        if (state != BayeuxClient.State.CONNECTED)
                        {
                            reached = false;
                            _logger.LogWarning("The handshake did not reach CONNECTED within the timeout; state is {state}.", state);
                            RaiseError("handshake did not reach CONNECTED within the timeout", null, false);
                        }

                        // 6. resubscribe every tracked pair from its registry token
                        ResubscribeAll(session);
                    }

                    if (reached)
                    {
                        lock (_sync)
                        {
                            _attempts = 0;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Reconnect failed.");
                    RaiseError("reconnect failed", ex, false);
                    return;
                }

                // 7. tell the app, 8. report the recovery
                RaiseReconnect(true);
                RaiseError(message, null, true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected failure in the reconnect routine.");
            }
            finally
            {
                Interlocked.Exchange(ref _reconnecting, 0);
            }
        }

        private void CaptureLiveTokens()
        {
            lock (_sync)
            {
                var session = _bayeuxClient;
                if (session == null)
                {
                    return;
                }

                foreach (var pair in _registry)
                {
                    var live = session.GetReplayToken(pair.Key);
                    if (live.HasValue && live.Value.Value != null)
                    {
                        pair.Value.Token = live.Value;
                    }
                }
            }
        }

        private List<string> FindAffectedTopics(long? invalidReplayId)
        {
            lock (_sync)
            {
                var affected = new List<string>();
                if (invalidReplayId.HasValue)
                {
                    foreach (var pair in _registry)
                    {
                        var live = _bayeuxClient?.GetReplayToken(pair.Key);
                        if ((pair.Value.Token.TryGetInt64(out var id) && id == invalidReplayId.Value)
                            || (live.HasValue && live.Value.TryGetInt64(out var liveId) && liveId == invalidReplayId.Value))
                        {
                            affected.Add(pair.Key);
                        }
                    }
                }

                if (affected.Count == 0)
                {
                    affected.AddRange(_registry.Keys);
                }

                return affected;
            }
        }

        private void ResetTokens(List<string> topics)
        {
            lock (_sync)
            {
                foreach (var topic in topics)
                {
                    if (_registry.TryGetValue(topic, out var entry))
                    {
                        entry.Token = ReplayToken.NewEvents;
                    }
                }
            }
        }

        private void DisposeSession(IBayeuxSession? session)
        {
            if (session == null)
            {
                return;
            }

            try
            {
                session.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Disposing a {name} failed.", nameof(BayeuxClient));
            }
        }

        private void ResubscribeAll(IBayeuxSession session)
        {
            lock (_sync)
            {
                foreach (var pair in _registry)
                {
                    foreach (var listener in pair.Value.Listeners.ToArray())
                    {
                        if (_subscribedPairs.Contains((pair.Key, listener)))
                        {
                            continue;
                        }

                        session.GetChannel(pair.Key, pair.Value.Token).Subscribe(listener);
                        _subscribedPairs.Add((pair.Key, listener));
                    }
                }
            }
        }

        private void RaiseReconnect(bool value)
        {
            var handler = Reconnect;
            if (handler == null)
            {
                return;
            }

            _handlerDepth++;
            try
            {
                foreach (var d in handler.GetInvocationList())
                {
                    try
                    {
                        ((EventHandler<bool>)d)(this, value);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "A Reconnect handler threw an exception.");
                    }
                }
            }
            finally
            {
                _handlerDepth--;
            }
        }

        private void RaiseError(string? message, Exception? exception, bool handled)
        {
            var handler = Error;
            if (handler == null)
            {
                return;
            }

            var args = new StreamingClientErrorEventArgs(message, exception, handled);
            _handlerDepth++;
            try
            {
                foreach (var d in handler.GetInvocationList())
                {
                    try
                    {
                        ((EventHandler<StreamingClientErrorEventArgs>)d)(this, args);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "An Error handler threw an exception.");
                    }
                }
            }
            finally
            {
                _handlerDepth--;
            }
        }

        private void CreateBayeuxClient()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException("Cannot create connection when disposed");
            }

            _logger.LogDebug("Creating {name} ...", nameof(BayeuxClient));

            var accessToken = _tokenResponse.Value().GetAwaiter().GetResult();

            // only need the scheme and host, strip out the rest
            var serverUri = new Uri(accessToken.InstanceUrl);
            var endpoint = $"{serverUri.Scheme}://{serverUri.Host}{_options.CometDUri}";

            var headers = new NameValueCollection { { nameof(HttpRequestHeader.Authorization), $"{_options.TokenType} {accessToken.AccessToken}" } };

            // Salesforce socket timeout during connection(CometD session) = 110 seconds
            var options = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                { ClientTransport.TIMEOUT_OPTION, _options.ReadTimeOut ?? _readTimeOut },
                { ClientTransport.MAX_NETWORK_DELAY_OPTION, _options.ReadTimeOut ?? _readTimeOut }
            };

            var oldTransport = _clientTransport;
            _clientTransport = new LongPollingTransport(options, headers);

            var session = _sessionFactory(endpoint, _clientTransport);
            session.ResubscribeOnRehandshake = _options.AutoResubscribe;

            IBayeuxSession? old;
            lock (_sync)
            {
                // a new session holds no subscriptions
                _subscribedPairs.Clear();
                old = _bayeuxClient;
                _bayeuxClient = session;
                _stale = false;
            }

            // adds logging and also raises an event to process reconnection to the server.
            _errorExtension = new ErrorExtension();
            _errorExtension.ConnectionError += ErrorExtension_ConnectionError;
            _errorExtension.ConnectionException += ErrorExtension_ConnectionException;
            _errorExtension.ConnectionMessage += ErrorExtension_ConnectionMessage;
            _bayeuxClient.AddExtension(_errorExtension);

            _replayIdExtension = new ReplayExtension();
            _bayeuxClient.AddExtension(_replayIdExtension);

            // only after the swap, so no handler can be using the old session
            if (!ReferenceEquals(old, session))
            {
                DisposeSession(old);
                try { oldTransport?.Dispose(); } catch (Exception ex) { _logger.LogDebug(ex, "Disposing a transport failed."); }
            }

            _logger.LogDebug("{name} was created...", nameof(BayeuxClient));
        }
    }
}
