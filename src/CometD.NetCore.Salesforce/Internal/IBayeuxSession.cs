using System;
using System.Collections.Generic;

using CometD.NetCore.Bayeux;
using CometD.NetCore.Bayeux.Client;
using CometD.NetCore.Client;

namespace CometD.NetCore.Salesforce.Internal
{
    /// <summary>
    /// The part of <see cref="BayeuxClient"/> that <see cref="ResilientStreamingClient"/> uses.
    /// It exists so tests can run without a network.
    /// </summary>
    internal interface IBayeuxSession : IDisposable
    {
        bool Connected { get; }

        bool Disconnected { get; }

        bool ResubscribeOnRehandshake { get; set; }

        void Handshake();

        void Disconnect();

        BayeuxClient.State WaitFor(int waitMs, ICollection<BayeuxClient.State> states);

        void ResetSubscriptions();

        IClientSessionChannel GetChannel(string channel, ReplayToken token);

        void AddExtension(IExtension extension);

        /// <summary>
        /// Gets the live token of a channel created through <see cref="GetChannel"/>, or null for any other name.
        /// </summary>
        ReplayToken? GetReplayToken(string channel);
    }
}
