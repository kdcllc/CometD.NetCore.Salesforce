using System;

using CometD.NetCore.Salesforce.Messaging;

using Newtonsoft.Json;

using Xunit;

namespace CometD.UnitTest.Messaging
{
    public class MessagingTests
    {
        private class OrderPayload : MessagePayload
        {
            public string OrderNumber { get; set; } = string.Empty;
        }

        private const string Json = @"{
  ""data"": {
    ""schema"": ""abc123"",
    ""payload"": { ""CreatedDate"": ""2020-01-02T03:04:05Z"", ""CreatedById"": ""005xx"", ""OrderNumber"": ""42"" },
    ""event"": { ""replayId"": 17, ""EventUuid"": ""uuid-1"" }
  },
  ""channel"": ""/event/Order__e""
}";

        [Fact]
        public void Envelope_Deserializes_SalesforceEvent()
        {
            var env = JsonConvert.DeserializeObject<MessageEnvelope<OrderPayload>>(Json)!;

            Assert.Equal("/event/Order__e", env.Channel);
            Assert.Equal("abc123", env.Data!.Schema);
            Assert.Equal(17, env.Data.Event!.ReplayId);
            Assert.Equal("uuid-1", env.Data.Event.EventUuid);
            Assert.Equal("005xx", env.Data.Payload!.CreatedById);
            Assert.Equal("42", env.Data.Payload.OrderNumber);
            Assert.Equal(new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero), env.Data.Payload.CreatedDate);
        }

        [Fact]
        public void Envelope_RoundTrips()
        {
            var original = JsonConvert.DeserializeObject<MessageEnvelope<OrderPayload>>(Json)!;

            var again = JsonConvert.DeserializeObject<MessageEnvelope<OrderPayload>>(JsonConvert.SerializeObject(original))!;

            Assert.Equal(original.Channel, again.Channel);
            Assert.Equal(original.Data!.Event!.ReplayId, again.Data!.Event!.ReplayId);
            Assert.Equal(original.Data.Payload!.OrderNumber, again.Data.Payload!.OrderNumber);
            Assert.Equal(original.Data.Payload.CreatedDate, again.Data.Payload.CreatedDate);
        }

        [Fact]
        public void Defaults_AreEmptyOrNull()
        {
            var env = new MessageEnvelope<MessagePayload>();
            var data = new MessageData<MessagePayload>();

            Assert.Equal(string.Empty, env.Channel);
            Assert.Null(env.Data);
            Assert.Equal(string.Empty, data.Schema);
            Assert.Null(data.Payload);
            Assert.Null(data.Event);
            Assert.Equal(string.Empty, new MessagePayload().CreatedById);
            Assert.Equal(0, new MessageEvent().ReplayId);
        }
    }
}
