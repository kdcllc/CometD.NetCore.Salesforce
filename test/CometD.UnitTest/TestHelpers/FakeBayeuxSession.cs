using System;
using System.Collections.Generic;

using CometD.NetCore.Bayeux;
using CometD.NetCore.Bayeux.Client;
using CometD.NetCore.Client;
using CometD.NetCore.Salesforce.Internal;

namespace CometD.UnitTest.TestHelpers
{
    /// <summary>An in-memory <see cref="IBayeuxSession"/>: no network, records every call.</summary>
    internal sealed class FakeBayeuxSession : IBayeuxSession
    {
        private readonly Dictionary<string, FakeChannel> _channels = new Dictionary<string, FakeChannel>(StringComparer.Ordinal);

        public bool Connected { get; set; }

        public bool Disconnected { get; set; } = true;

        public bool ResubscribeOnRehandshake { get; set; }

        public bool HandshakeReachesConnected { get; set; } = true;

        public Exception? ThrowOnHandshake { get; set; }

        public Exception? ThrowOnSubscribe { get; set; }

        public List<string> Calls { get; } = new List<string>();

        public List<IExtension> Extensions { get; } = new List<IExtension>();

        public bool IsDisposed { get; private set; }

        public IReadOnlyDictionary<string, FakeChannel> Channels => _channels;

        public void Handshake()
        {
            Calls.Add("Handshake");
            if (ThrowOnHandshake != null)
            {
                throw ThrowOnHandshake;
            }

            Connected = HandshakeReachesConnected;
            Disconnected = false;
        }

        public void Disconnect()
        {
            Calls.Add("Disconnect");
            Connected = false;
            Disconnected = true;
        }

        public BayeuxClient.State WaitFor(int waitMs, ICollection<BayeuxClient.State> states)
        {
            Calls.Add("WaitFor");
            if (Connected)
            {
                return BayeuxClient.State.CONNECTED;
            }

            return Disconnected ? BayeuxClient.State.DISCONNECTED : BayeuxClient.State.UNCONNECTED;
        }

        public void ResetSubscriptions()
        {
            Calls.Add("ResetSubscriptions");
            foreach (var c in _channels.Values)
            {
                c.Subscribers.Clear();
            }
        }

        public IClientSessionChannel GetChannel(string channel, ReplayToken token)
        {
            Calls.Add("GetChannel:" + channel);
            if (!_channels.TryGetValue(channel, out var existing))
            {
                existing = new FakeChannel(channel, token, () => ThrowOnSubscribe);
                _channels[channel] = existing;
            }

            return existing;
        }

        public void AddExtension(IExtension extension)
        {
            Calls.Add("AddExtension");
            Extensions.Add(extension);
        }

        public ReplayToken? GetReplayToken(string channel)
            => _channels.TryGetValue(channel, out var c) ? c.Token : (ReplayToken?)null;

        public void Dispose() => IsDisposed = true;

        internal sealed class FakeChannel : IClientSessionChannel
        {
            private readonly Func<Exception?> _failure;

            public FakeChannel(string id, ReplayToken token, Func<Exception?>? failure = null)
            {
                _failure = failure ?? (() => null);
                Id = id;
                Token = token;
                ChannelId = new ChannelId(id);
            }

            public ReplayToken Token { get; set; }

            public List<IMessageListener> Subscribers { get; } = new List<IMessageListener>();

            public List<IClientSessionChannelListener> Listeners { get; } = new List<IClientSessionChannelListener>();

            public int UnsubscribeAllCount { get; private set; }

            public IClientSession Session => throw new NotSupportedException();

            public ICollection<string> AttributeNames => new List<string>();

            public ChannelId ChannelId { get; }

            [Obsolete("Replay IDs are opaque.")]
            public long ReplayId => Token.TryGetInt64(out var v) ? v : -1;

            public bool DeepWild => ChannelId.DeepWild;

            public string Id { get; }

            public bool Meta => ChannelId.IsMeta();

            public bool Service => ChannelId.IsService();

            public bool Wild => ChannelId.Wild;

            public void AddListener(IClientSessionChannelListener listener) => Listeners.Add(listener);

            public void RemoveListener(IClientSessionChannelListener listener) => Listeners.Remove(listener);

            public void Publish(object data) => throw new NotSupportedException();

            public void Publish(object data, string messageId) => throw new NotSupportedException();

            public void Subscribe(IMessageListener listener)
            {
                var failure = _failure();
                if (failure != null)
                {
                    throw failure;
                }

                Subscribers.Add(listener);
            }

            public void Unsubscribe(IMessageListener listener) => Subscribers.Remove(listener);

            public void Unsubscribe()
            {
                UnsubscribeAllCount++;
                Subscribers.Clear();
            }

            public object GetAttribute(string name) => throw new NotSupportedException();

            public object RemoveAttribute(string name) => throw new NotSupportedException();

            public void SetAttribute(string name, object value) => throw new NotSupportedException();
        }
    }
}
