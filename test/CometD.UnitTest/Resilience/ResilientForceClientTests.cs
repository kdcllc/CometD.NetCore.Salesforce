#pragma warning disable SA1202 // test helpers precede tests
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using CometD.NetCore.Salesforce;
using CometD.NetCore.Salesforce.Resilience;
using CometD.UnitTest.TestHelpers;

using Microsoft.Extensions.Logging;

using NetCoreForce.Client;

using Xunit;

namespace CometD.UnitTest.Resilience
{
    public class ResilientForceClientTests
    {
        public class Account
        {
            public string Id { get; set; } = string.Empty;

            public string Name { get; set; } = string.Empty;
        }

        private const string QueryJson = "{\"totalSize\":1,\"done\":true,\"records\":[{\"Id\":\"001\",\"Name\":\"Acme\"}]}";

        private static HttpResponseMessage DefaultRouter(HttpRequestMessage r)
        {
            var path = r.RequestUri!.AbsolutePath;
            var method = r.Method.Method;

            if (path.EndsWith("/query"))
            {
                return r.RequestUri.Query.Contains("COUNT") ? StubHttpMessageHandler.Json("{\"totalSize\":7,\"done\":true,\"records\":[]}") : StubHttpMessageHandler.Json(QueryJson);
            }

            if (path.EndsWith("/search"))
            {
                return StubHttpMessageHandler.Json("{\"searchRecords\":[{\"Id\":\"001\",\"Name\":\"Acme\"}]}");
            }

            if (path.EndsWith("/sobjects/") || path.EndsWith("/sobjects"))
            {
                return StubHttpMessageHandler.Json("{\"encoding\":\"UTF-8\",\"maxBatchSize\":200,\"sobjects\":[{\"name\":\"Account\"}]}");
            }

            if (path.EndsWith("/describe") || path.EndsWith("/describe/"))
            {
                return StubHttpMessageHandler.Json("{\"name\":\"Account\",\"fields\":[]}");
            }

            if (path.EndsWith("/limits") || path.EndsWith("/limits/"))
            {
                return StubHttpMessageHandler.Json("{\"DailyApiRequests\":{\"Max\":100,\"Remaining\":90}}");
            }

            if (path.EndsWith("/sobjects/Account") || path.EndsWith("/sobjects/Account/"))
            {
                return method == "POST"
                    ? StubHttpMessageHandler.Json("{\"id\":\"001NEW\",\"success\":true,\"errors\":[]}", HttpStatusCode.Created)
                    : StubHttpMessageHandler.Json("{\"objectDescribe\":{\"name\":\"Account\"},\"recentItems\":[]}");
            }

            if (path.EndsWith("/sobjects/Account/001"))
            {
                return method == "GET" ? StubHttpMessageHandler.Json("{\"Id\":\"001\",\"Name\":\"Acme\"}") : new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path.Contains("/sobjects/Account/Ext__c/"))
            {
                return StubHttpMessageHandler.Json("{\"id\":\"001UP\",\"success\":true,\"errors\":[]}", HttpStatusCode.Created);
            }

            if (path.EndsWith("/data") || path.EndsWith("/data/"))
            {
                return StubHttpMessageHandler.Json("[{\"label\":\"Winter\",\"url\":\"/services/data/v50.0\",\"version\":\"50.0\"}]");
            }

            if (path.Contains("/id/"))
            {
                return StubHttpMessageHandler.Json("{\"user_id\":\"u-1\",\"organization_id\":\"o-1\"}");
            }

            return StubHttpMessageHandler.Json("[{\"errorCode\":\"NOT_FOUND\",\"message\":\"no route " + path + "\"}]", HttpStatusCode.NotFound);
        }

        private static (ResilientForceClient Client, StubHttpMessageHandler Handler, TestLogger<ResilientForceClient> Logger, Func<int> Created) Build(
            Func<HttpRequestMessage, HttpResponseMessage>? responder = null,
            int retry = 2,
            Action<int>? onMake = null)
        {
            var handler = new StubHttpMessageHandler(responder ?? DefaultRouter);
            var created = 0;
            var logger = new TestLogger<ResilientForceClient>();
            Func<AsyncExpiringLazy<ForceClient>> factory = () => TestData.CountingLazy(
                n =>
                {
                    onMake?.Invoke(n);
                    return new ForceClient("https://test.invalid", "v50.0", "tok" + n, new HttpClient(handler), null);
                },
                _ => Interlocked.Increment(ref created));

            var client = new ResilientForceClient(
                factory,
                TestData.Options(new SalesforceConfiguration { Retry = retry, BackoffPower = 0 }),
                logger);
            return (client, handler, logger, () => created);
        }

        [Fact]
        public void Ctor_NullForceClient_Throws()
        {
            Assert.Throws<ArgumentNullException>("forceClient", () =>
                new ResilientForceClient(null!, TestData.Options(), new TestLogger<ResilientForceClient>()));
        }

        [Fact]
        public void Ctor_NullOptions_Throws()
        {
            Assert.Throws<ArgumentNullException>("options", () =>
                new ResilientForceClient(() => TestData.CountingLazy(_ => (ForceClient)null!), null!, new TestLogger<ResilientForceClient>()));
        }

        [Fact]
        public void Ctor_NullLogger_Throws()
        {
            Assert.Throws<ArgumentNullException>("logger", () =>
                new ResilientForceClient(() => TestData.CountingLazy(_ => (ForceClient)null!), TestData.Options(), null!));
        }

        [Fact]
        public async Task CountQueryAsync_ReturnsTotalSize()
        {
            var (c, _, _, _) = Build();
            Assert.Equal(7, await c.CountQueryAsync("SELECT COUNT() FROM Account"));
        }

        [Fact]
        public async Task QueryAsync_ReturnsRecords()
        {
            var (c, h, _, _) = Build();
            var list = await c.QueryAsync<Account>("SELECT Id, Name FROM Account");
            var a = Assert.Single(list);
            Assert.Equal("Acme", a.Name);
            Assert.Contains("Authorization", h.Requests[0].Headers.Select(x => x.Key));
        }

        [Fact]
        public async Task QuerySingleAsync_ReturnsFirst()
        {
            var (c, _, _, _) = Build();
            var a = await c.QuerySingleAsync<Account>("SELECT Id, Name FROM Account LIMIT 1");
            Assert.Equal("001", a.Id);
        }

        [Fact]
        public async Task CreateRecordAsync_ReturnsCreateResponse()
        {
            var (c, h, _, _) = Build();
            var r = await c.CreateRecordAsync("Account", new Account { Name = "N" });
            Assert.True(r.Success);
            Assert.Equal("001NEW", r.Id);
            Assert.Equal(HttpMethod.Post, h.Requests.Last().Method);
        }

        [Fact]
        public async Task DeleteRecordAsync_SendsDelete()
        {
            var (c, h, _, _) = Build();
            await c.DeleteRecordAsync("Account", "001");
            Assert.Equal(HttpMethod.Delete, h.Requests.Single().Method);
            Assert.EndsWith("/sobjects/Account/001", h.Requests.Single().RequestUri!.AbsolutePath);
        }

        [Fact]
        public async Task UpdateRecordAsync_SendsPatch()
        {
            var (c, h, _, _) = Build();
            await c.UpdateRecordAsync("Account", "001", new Account { Name = "X" });
            Assert.Equal("PATCH", h.Requests.Single().Method.Method);
        }

        [Fact]
        public async Task InsertOrUpdateRecordAsync_ReturnsResponse()
        {
            var (c, h, _, _) = Build();
            var r = await c.InsertOrUpdateRecordAsync("Account", "Ext__c", "v1", new Account { Name = "X" });
            Assert.Equal("001UP", r.Id);
            Assert.Contains("/Ext__c/v1", h.Requests.Single().RequestUri!.AbsolutePath);
        }

        [Fact]
        public async Task GetObjectByIdAsync_ReturnsObject()
        {
            var (c, _, _, _) = Build();
            var a = await c.GetObjectByIdAsync<Account>("Account", "001");
            Assert.Equal("Acme", a.Name);
        }

        [Fact]
        public async Task DescribeGlobalAsync_ReturnsSObjects()
        {
            var (c, _, _, _) = Build();
            var d = await c.DescribeGlobalAsync();
            Assert.Equal("Account", Assert.Single(d.SObjects).Name);
        }

        [Fact]
        public async Task GetObjectBasicInfoAsync_ReturnsInfo()
        {
            var (c, _, _, _) = Build();
            var i = await c.GetObjectBasicInfoAsync("Account");
            Assert.Equal("Account", i.ObjectDescribe.Name);
        }

        [Fact]
        public async Task GetObjectDescribeAsync_ReturnsDescribe()
        {
            var (c, _, _, _) = Build();
            var d = await c.GetObjectDescribeAsync("Account");
            Assert.Equal("Account", d.Name);
        }

        [Fact]
        public async Task GetOrganizationLimitsAsync_ReturnsLimits()
        {
            var (c, _, _, _) = Build();
            var l = await c.GetOrganizationLimitsAsync();
            Assert.Equal(90, l.DailyApiRequests.Remaining);
        }

        [Fact]
        public async Task GetAvailableRestApiVersionsAsync_ReturnsVersions()
        {
            var (c, _, _, _) = Build();
            var v = await c.GetAvailableRestApiVersionsAsync();
            Assert.Equal("50.0", Assert.Single(v).Version);
        }

        [Fact]
        public async Task GetUserInfoAsync_ReturnsUser()
        {
            var (c, _, _, _) = Build();
            var u = await c.GetUserInfoAsync("https://test.invalid/id/o-1/u-1");
            Assert.Equal("u-1", u.UserId);
        }

        [Fact]
        public async Task SearchAsync_ReturnsResults()
        {
            var (c, _, _, _) = Build();
            var r = await c.SearchAsync<Account>("FIND {Acme}");
            Assert.Equal("Acme", Assert.Single(r.SearchRecords).Name);
        }

        [Fact]
        public async Task TestConnectionAsync_ReturnsTrueWhenApiAnswers()
        {
            var (c, _, _, _) = Build();
            Assert.True(await c.TestConnectionAsync());
        }

        [Fact]
        public async Task TransientException_IsRetriedRetryTimes_ThenSucceeds()
        {
            var (c, _, logger, created) = Build(
                onMake: n =>
                {
                    if (n <= 2)
                    {
                        throw new InvalidOperationException("transient");
                    }
                });

            Assert.Equal(7, await c.CountQueryAsync("SELECT COUNT() FROM Account"));
            Assert.Equal(3, created());
            Assert.Equal(2, logger.Entries.Count(e => e.Level == LogLevel.Warning));
        }

        [Fact]
        public async Task ArgumentException_IsNotRetried_AndPropagates()
        {
            var attempts = 0;
            var (c, _, _, _) = Build(onMake: n =>
            {
                Interlocked.Increment(ref attempts);
                throw new ArgumentException("deterministic input failure");
            });

            await Assert.ThrowsAsync<ArgumentException>(() => c.DescribeGlobalAsync());
            Assert.Equal(1, attempts);
        }

        [Fact]
        public async Task TransientException_ExceedingRetry_Propagates()
        {
            var attempts = 0;
            var (c, _, _, _) = Build(onMake: n =>
            {
                Interlocked.Increment(ref attempts);
                throw new InvalidOperationException("transient");
            });

            await Assert.ThrowsAsync<InvalidOperationException>(() => c.DescribeGlobalAsync());
            Assert.Equal(3, attempts); // 1 + Retry(2)
        }

        [Fact]
        public async Task InvalidSession_InvalidatesClientAndRetries()
        {
            var calls = 0;
            var (c, h, _, created) = Build(r =>
            {
                return Interlocked.Increment(ref calls) == 1
                    ? StubHttpMessageHandler.Json("[{\"errorCode\":\"INVALID_SESSION_ID\",\"message\":\"Session expired\"}]", HttpStatusCode.Unauthorized)
                    : DefaultRouter(r);
            });

            Assert.Equal(7, await c.CountQueryAsync("SELECT COUNT() FROM Account"));

            Assert.Equal(2, created());
            Assert.Equal(2, h.Requests.Count);
            Assert.EndsWith("tok2", h.Requests[1].Headers.Authorization!.Parameter);
        }

        [Fact]
        public async Task OtherForceApiException_IsNotRetried()
        {
            var calls = 0;
            var (c, _, _, created) = Build(r =>
            {
                Interlocked.Increment(ref calls);
                return StubHttpMessageHandler.Json("[{\"errorCode\":\"MALFORMED_QUERY\",\"message\":\"bad\"}]", HttpStatusCode.BadRequest);
            });

            await Assert.ThrowsAsync<ForceApiException>(() => c.CountQueryAsync("SELECT COUNT() FROM Account"));
            Assert.Equal(1, calls);
            Assert.Equal(1, created());
        }
    }
}
