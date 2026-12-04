// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Models.ApiDiagnosticBuffer;
using Siemens.Simatic.S7.Webserver.API.Services;
using Siemens.Simatic.S7.Webserver.API.Services.DiagnosticBuffer;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class DiagnosticBufferRetrieverTests : Base
    {
        private const string LastModified = "2026-09-27T00:00:00Z";
        private MockHttpMessageHandler _mockHttp;
        private HttpClient _client;
        private DiagnosticBufferRetriever _retriever;

        [SetUp]
        public void SetUp()
        {
            _mockHttp = new MockHttpMessageHandler();
            _client = new HttpClient(_mockHttp) { BaseAddress = new Uri($"https://{Ip}") };
            var handler = new ApiHttpClientRequestHandler(_client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            _retriever = new DiagnosticBufferRetriever(handler);
        }

        [TearDown]
        public void TearDown() => _client.Dispose();

        [TestCase(LastModified)]
        [TestCase("2026-09-27T00:01:00Z")]
        public async Task RetrieveAllAsync_CompleteResponseBelowCapacity_ReturnsEntries(string lastModified)
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 2));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 2, lastModified));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 2, lastModified));

            var first = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));
            var second = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(first.Entries.Select(entry => entry.Short_Text), Is.EqualTo(new[] { "entry-0", "entry-1" }));
            Assert.That(second.Entries.Select(entry => entry.Short_Text), Is.EqualTo(new[] { "entry-0", "entry-1" }));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public async Task RetrieveAllAsync_FullBufferRollsOverWithEqualTimestamps_ReturnsLatestRead()
        {
            // Entry 4 rolls out when entry 0 arrives. Entries 2 and 3 have the same timestamp.
            var partial = JObject.Parse(BuildResponse(2, 4, firstEntry: 3, maximumCount: 4));
            var recent = JObject.Parse(BuildResponse(3, 4, maximumCount: 4));
            var latest = JObject.Parse(BuildResponse(4, 4, maximumCount: 4));
            var timestamp = partial["result"]["entries"][0]["timestamp"];
            recent["result"]["entries"][2]["timestamp"] = timestamp.DeepClone();
            latest["result"]["entries"][2]["timestamp"] = timestamp.DeepClone();
            var fullReads = 0;
            _mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .WithPartialContent("\"count\":1").Respond("application/json", BuildResponse(1, 4, maximumCount: 4));
            _mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .WithPartialContent("\"count\":3").Respond("application/json", recent.ToString(Formatting.None, Array.Empty<JsonConverter>()));
            // A fresh response per call: the request handler disposes each response after reading it.
            _mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .WithPartialContent("\"count\":4").Respond(() => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent((++fullReads == 1 ? partial : latest).ToString(Formatting.None, Array.Empty<JsonConverter>()),
                        System.Text.Encoding.UTF8, "application/json")
                }));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text),
                Is.EqualTo(new[] { "entry-0", "entry-1", "entry-2", "entry-3" }));
            Assert.That(fullReads, Is.EqualTo(2));
        }

        [Test]
        public async Task RetrieveAllAsync_IncompleteMaximumResponse_MergesMatchingOverlap()
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 4));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 4, firstEntry: 3));
            ExpectBrowse(3).Respond("application/json", BuildResponse(3, 4, firstEntry: 1));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text), Is.EqualTo(new[] { "entry-1", "entry-2", "entry-3", "entry-4" }));
            Assert.That(result.Count_Current, Is.EqualTo(4));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase("short_text")]
        [TestCase("event")]
        public async Task RetrieveAllAsync_SameTimestampButDifferentEntry_UsesFullFallback(string changedAttribute)
        {
            var recent = JObject.Parse(BuildResponse(3, 4, firstEntry: 1));
            var overlap = (JObject)recent["result"]["entries"][2];
            if (changedAttribute == "event")
            {
                overlap["event"]["text_id"] = 999;
            }
            else
            {
                overlap["short_text"] = "different";
            }
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 4));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 4, firstEntry: 3));
            ExpectBrowse(3).Respond("application/json", recent.ToString(Formatting.None, Array.Empty<JsonConverter>()));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(4, 4, firstEntry: 10));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text), Is.EqualTo(new[] { "entry-10", "entry-11", "entry-12", "entry-13" }));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task RetrieveAllAsync_OverlapWithoutEvent_HandlesBothNullAndMismatch(bool bothMissing)
        {
            var original = JObject.Parse(BuildResponse(2, 4, firstEntry: 3));
            var recent = JObject.Parse(BuildResponse(3, 4, firstEntry: 1));
            ((JObject)original["result"]["entries"][0]).Remove("event");
            if (bothMissing)
            {
                ((JObject)recent["result"]["entries"][2]).Remove("event");
            }
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 4));
            ExpectBrowse(3200).Respond("application/json", original.ToString(Formatting.None, Array.Empty<JsonConverter>()));
            ExpectBrowse(3).Respond("application/json", recent.ToString(Formatting.None, Array.Empty<JsonConverter>()));
            if (!bothMissing)
            {
                ExpectBrowse(3200).Respond("application/json", BuildResponse(4, 4, firstEntry: 10));
            }

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries[0].Short_Text, Is.EqualTo(bothMissing ? "entry-1" : "entry-10"));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(2, 4)]
        [TestCase(4, 4)]
        public async Task RetrieveAllAsync_OverlapMismatch_ReturnsFallbackAndWarnsIfIncomplete(int returnedCount, int currentCount)
        {
            var logger = new RecordingLogger();
            var handler = new ApiHttpClientRequestHandler(_client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var retriever = new ApiStandardServiceFactory(logger).GetDiagnosticBufferRetriever(handler);
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 4));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 4, firstEntry: 3));
            ExpectBrowse(3).Respond("application/json", BuildResponse(3, 4, firstEntry: 8));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(returnedCount, currentCount, firstEntry: 10));

            var result = await retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text),
                Is.EqualTo(Enumerable.Range(10, returnedCount).Select(index => $"entry-{index}")));
            Assert.That(result.Count_Current, Is.EqualTo(currentCount));
            Assert.That(logger.Warnings.Count, Is.EqualTo(returnedCount < currentCount ? 1 : 0));
            if (returnedCount < currentCount)
            {
                Assert.That(logger.Warnings[0], Does.Contain("2").And.Contain("4"));
            }
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public async Task RetrieveAllAsync_IncompleteResponseWithoutEntries_UsesFullFallback()
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 2));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(0, 2));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 2));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Count, Is.EqualTo(2));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public async Task RetrieveAllAsync_CountChangesDuringOverlapRequest_UsesFullFallback()
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 4));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 4, firstEntry: 3));
            ExpectBrowse(3).Respond("application/json", BuildResponse(3, 5, firstEntry: 1));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(5, 5));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Count, Is.EqualTo(5));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public async Task RetrieveAllAsync_IncompleteResponseWithoutTimestamps_UsesFullFallback()
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 4));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(2, 4, omitTimestamp: true));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(4, 4, omitTimestamp: true));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Count, Is.EqualTo(4));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(0)]
        [TestCase(50)]
        [TestCase(75)]
        [TestCase(1000)]
        [TestCase(1050)]
        [TestCase(1051)]
        [TestCase(3200)]
        [TestCase(10000)]
        public void RetrieveAll_ReturnsEveryEntryInResponseOrder(int totalCount)
        {
            var maximumCount = Math.Max(3200, totalCount);
            ExpectBrowse(1).Respond("application/json", BuildResponse(Math.Min(1, totalCount), totalCount, maximumCount: maximumCount));
            if (totalCount != 1)
            {
                ExpectBrowse(maximumCount).Respond("application/json", BuildResponse(totalCount, totalCount, maximumCount: maximumCount));
            }

            var result = _retriever.RetrieveAll(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text),
                Is.EqualTo(Enumerable.Range(0, totalCount).Select(index => $"entry-{index}")));
            Assert.That(result.Count_Current, Is.EqualTo(totalCount));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public void RetrieveAll_PropagatesRequestFailureWithoutWrappingIt()
        {
            var failure = new HttpRequestException("diagnostic buffer request failed");
            ExpectBrowse(1).Throw(failure);

            var exception = Assert.Throws<HttpRequestException>(() =>
                _retriever.RetrieveAll(new CultureInfo("en-US")));

            Assert.That(exception, Is.SameAs(failure));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public void ServiceFactory_CreatesRetrieverUsingProvidedRequestHandler()
        {
            IApiServiceFactory factory = new ApiStandardServiceFactory();
            var handler = new ApiHttpClientRequestHandler(_client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var retriever = factory.GetDiagnosticBufferRetriever(handler);
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 1));

            var result = retriever.RetrieveAll(new CultureInfo("en-US"));

            Assert.That(result.Entries.Single().Short_Text, Is.EqualTo("entry-0"));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(49)]
        [TestCase(50)]
        [TestCase(51)]
        [TestCase(100)]
        [TestCase(123)]
        [TestCase(1000)]
        [TestCase(1050)]
        [TestCase(1051)]
        [TestCase(3200)]
        [TestCase(10000)]
        public async Task RetrieveAllAsync_ReturnsEveryEntryInResponseOrder(int totalCount)
        {
            var maximumCount = Math.Max(3200, totalCount);
            ExpectBrowse(1).Respond("application/json", BuildResponse(Math.Min(1, totalCount), totalCount, maximumCount: maximumCount));
            if (totalCount != 1)
            {
                ExpectBrowse(maximumCount).Respond("application/json", BuildResponse(totalCount, totalCount, maximumCount: maximumCount));
            }

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text),
                Is.EqualTo(Enumerable.Range(0, totalCount).Select(index => $"entry-{index}")));
            Assert.That(result.Count_Current, Is.EqualTo(totalCount));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public async Task RetrieveAllAsync_DoesNotSpliceResponsesWhenTimestampPrecisionIsLost()
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 75, "2026-09-27T00:00:00.514678521Z"));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(75, 75, "2026-09-27T00:00:00.514678531Z", 1));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Select(entry => entry.Short_Text),
                Is.EqualTo(Enumerable.Range(1, 75).Select(index => $"entry-{index}")));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(74, LastModified)]
        [TestCase(76, LastModified)]
        [TestCase(75, "2026-09-27T00:01:00Z")]
        public async Task RetrieveAllAsync_CompleteResponseAfterBufferChange_ReturnsLatestResponse(int changedCount, string lastModified)
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 75));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(changedCount, changedCount, lastModified));

            var result = await _retriever.RetrieveAllAsync(new CultureInfo("en-US"));

            Assert.That(result.Entries.Count, Is.EqualTo(changedCount));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(76)]
        public void RetrieveAllAsync_RejectsOversizedFinalResponse(int returnedCount)
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(1, 75));
            ExpectBrowse(3200).Respond("application/json", BuildResponse(returnedCount, 75));

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await _retriever.RetrieveAllAsync(new CultureInfo("en-US")));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [TestCase(0, -1)]
        [TestCase(1, 3201)]
        [TestCase(2, 75)]
        [TestCase(1, 0)]
        public void RetrieveAllAsync_RejectsInvalidInitialResponse(int returnedCount, int totalCount)
        {
            ExpectBrowse(1).Respond("application/json", BuildResponse(returnedCount, totalCount));

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await _retriever.RetrieveAllAsync(new CultureInfo("en-US")));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public void RetrieveAllAsync_PropagatesRequestFailure()
        {
            ExpectBrowse(1).Throw(new HttpRequestException("diagnostic buffer request failed"));

            Assert.ThrowsAsync<HttpRequestException>(async () =>
                await _retriever.RetrieveAllAsync(new CultureInfo("en-US")));
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        [Test]
        public void RetrieveAllAsync_PropagatesCancellationBetweenRequests()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                ExpectBrowse(1).Respond(() =>
                {
                    cancellation.Cancel();
                    return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    {
                        Content = new StringContent(BuildResponse(1, 75))
                    });
                });

                Assert.CatchAsync<OperationCanceledException>(async () =>
                    await _retriever.RetrieveAllAsync(new CultureInfo("en-US"), cancellationToken: cancellation.Token));
                _mockHttp.VerifyNoOutstandingExpectation();
            }
        }

        [Test]
        public async Task RetrieveAllAsync_ForwardsLanguageAndAttributeFiltersOnBothRequests()
        {
            var filters = new ApiDiagnosticBuffer_RequestFilters
            {
                Mode = ApiBrowseFilterMode.Include,
                Attributes = new List<ApiDiagnosticBufferBrowseFilterAttributes> { ApiDiagnosticBufferBrowseFilterAttributes.ShortText }
            };
            foreach (var count in new[] { 1, 3200 })
            {
                ExpectBrowse(count)
                    .WithPartialContent("\"language\":\"de-DE\"")
                    .WithPartialContent("\"filters\":{\"mode\":\"include\",\"attributes\":[\"short_text\"]}")
                    .Respond("application/json", BuildResponse(Math.Min(count, 75), 75));
            }

            await _retriever.RetrieveAllAsync(new CultureInfo("de-DE"), filters);
            _mockHttp.VerifyNoOutstandingExpectation();
        }

        private MockedRequest ExpectBrowse(int count) => _mockHttp.Expect(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
            .WithPartialContent($"\"count\":{count}");

        private sealed class DiagnosticBufferTracingHandler : DelegatingHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var requestBody = await request.Content.ReadAsStringAsync();
                var response = await base.SendAsync(request, cancellationToken);
                var rpc = JObject.Parse(requestBody);
                if ((string)rpc["method"] == "DiagnosticBuffer.Browse")
                {
                    var body = JObject.Parse(await response.Content.ReadAsStringAsync());
                    var result = body["result"];
                    if (result != null)
                    {
                        TestContext.Progress.WriteLine($"Browse requested {(int?)rpc["params"]?["count"]}, " +
                            $"returned {(result["entries"] as JArray)?.Count ?? 0}/{(int?)result["count_current"]}, max {(int?)result["count_max"]}.");
                    }
                }
                return response;
            }
        }

        private sealed class RecordingLogger : ILogger
        {
            public List<string> Warnings { get; } = new List<string>();
            public IDisposable BeginScope<TState>(TState state) => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (logLevel == LogLevel.Warning)
                {
                    Warnings.Add(formatter(state, exception));
                }
            }
        }

        private static string BuildResponse(int returnedCount, int totalCount, string lastModified = LastModified,
            int firstEntry = 0, int maximumCount = 3200, bool omitTimestamp = false)
        {
            var entries = new JArray(Enumerable.Range(firstEntry, returnedCount).Select(index =>
                new JObject
                {
                    ["timestamp"] = new DateTime(2026, 9, 27, 0, 0, 0, DateTimeKind.Utc)
                        .AddSeconds(index).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                    ["status"] = "incoming",
                    ["long_text"] = $"entry-{index}",
                    ["short_text"] = $"entry-{index}",
                    ["help_text"] = string.Empty,
                    ["event"] = new JObject { ["textlist_id"] = 1, ["text_id"] = index }
                }));
            if (omitTimestamp)
            {
                foreach (JObject entry in entries)
                {
                    entry.Remove("timestamp");
                }
            }
            return new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = "test",
                ["result"] = new JObject
                {
                    ["entries"] = entries,
                    ["last_modified"] = lastModified,
                    ["count_current"] = totalCount,
                    ["count_max"] = maximumCount,
                    ["language"] = "en-US"
                }
            }.ToString(Formatting.None, Array.Empty<JsonConverter>());
        }
    }
}
