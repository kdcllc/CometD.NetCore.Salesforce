using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

using CometD.NetCore.Bayeux;
using CometD.NetCore.Bayeux.Client;
using CometD.NetCore.Client;
using CometD.NetCore.Common;

namespace CometD.NetCore.Salesforce.Internal
{
    /// <summary>
    /// Wraps a <see cref="BayeuxClient"/> one-to-one.
    /// </summary>
    internal sealed class BayeuxSessionAdapter : IBayeuxSession
    {
        private readonly BayeuxClient _client;
        private readonly ConcurrentDictionary<string, byte> _created = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

        public BayeuxSessionAdapter(BayeuxClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public bool Connected => _client.Connected;

        public bool Disconnected => _client.Disconnected;

        public bool ResubscribeOnRehandshake
        {
            get => _client.ResubscribeOnRehandshake;
            set => _client.ResubscribeOnRehandshake = value;
        }

        public void Handshake() => _client.Handshake();

        public void Disconnect() => _client.Disconnect();

        public BayeuxClient.State WaitFor(int waitMs, ICollection<BayeuxClient.State> states)
            => _client.WaitFor(waitMs, states);

        public void ResetSubscriptions() => _client.ResetSubscriptions();

        public IClientSessionChannel GetChannel(string channel, ReplayToken token)
        {
            var result = _client.GetChannel(channel, token);
            _created.TryAdd(channel, 0);
            return result;
        }

        public void AddExtension(IExtension extension) => _client.AddExtension(extension);

        public ReplayToken? GetReplayToken(string channel)
        {
            if (channel == null || !_created.ContainsKey(channel))
            {
                return null;
            }

            return (_client.GetChannel(channel) as AbstractSessionChannel)?.ReplayToken;
        }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}
