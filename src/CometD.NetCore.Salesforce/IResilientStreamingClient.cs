using System;

namespace CometD.NetCore.Salesforce
{
    /// <summary>
    /// A streaming client that recovers from reconnects and reports unrecoverable errors.
    /// </summary>
    /// <remarks>
    /// By default (<see cref="SalesforceConfiguration.AutoResubscribe"/> is true) the client tracks each subscription
    /// and its replay id. It resubscribes after its own reconnect, after a rehandshake forced by the server,
    /// and after an invalid replay id (it then resumes from -1 on a new session and raises Reconnect).
    /// A listener is never subscribed twice on one session. An explicit Disconnect clears the tracking.
    /// Set <see cref="SalesforceConfiguration.AutoResubscribe"/> to false to get the 4.0.0 behaviour:
    /// no tracking, no automatic handshake or resubscribe. The <see cref="Error"/> event is raised either way.
    /// </remarks>
    public interface IResilientStreamingClient : IStreamingClient
    {
        /// <summary>
        /// Raised when the client sees a Bayeux error or a connection exception.
        /// </summary>
        event EventHandler<StreamingClientErrorEventArgs>? Error;

        /// <summary>
        /// Gets the last replay id seen for a topic.
        /// </summary>
        /// <param name="topicName">The topic (channel) name.</param>
        /// <param name="replayId">The last numeric replay id, when found.</param>
        /// <returns>
        /// False when the topic is not tracked or its token is not numeric.
        /// </returns>
        bool TryGetLastReplayId(string topicName, out long replayId);
    }
}
