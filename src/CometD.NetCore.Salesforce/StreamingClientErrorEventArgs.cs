using System;

namespace CometD.NetCore.Salesforce
{
    /// <summary>
    /// The data for <see cref="IResilientStreamingClient.Error"/>.
    /// </summary>
    public sealed class StreamingClientErrorEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="StreamingClientErrorEventArgs"/> class.
        /// </summary>
        /// <param name="message">The Bayeux error text.</param>
        /// <param name="exception">The exception, when there is one.</param>
        /// <param name="handled">True when the client recovered by itself.</param>
        public StreamingClientErrorEventArgs(string? message, Exception? exception, bool handled)
        {
            Message = message;
            Exception = exception;
            Handled = handled;
        }

        /// <summary>
        /// Gets the Bayeux error text.
        /// </summary>
        public string? Message { get; }

        /// <summary>
        /// Gets the exception, when there is one.
        /// </summary>
        public Exception? Exception { get; }

        /// <summary>
        /// Gets a value indicating whether the client recovered by itself, for example by reconnect or resubscribe.
        /// </summary>
        public bool Handled { get; }
    }
}
