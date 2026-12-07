// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class ApiRequestHandlerExtensionsTests : Base
    {
        [Test]
        public async Task AutoExtendSessionAsync_SendsPingsUntilCancelled()
        {
            int pingCount = 0;
            var firstPingSent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var client = CreateClient(cancellationToken =>
            {
                Interlocked.Increment(ref pingCount);
                firstPingSent.TrySetResult(true);
                return Task.FromResult(JsonResponse("{\"jsonrpc\":\"2.0\",\"id\":\"test\",\"result\":\"session\"}"));
            }))
            using (var cancellation = new CancellationTokenSource())
            {
                var requestHandler = new ApiHttpClientRequestHandler(
                    client,
                    ApiRequestFactory,
                    ApiResponseChecker,
                    ApiRequestSplitter);
                var keepAliveTask = requestHandler.AutoExtendSessionAsync(TimeSpan.FromMilliseconds(20), cancellation.Token);

                var completed = await Task.WhenAny(firstPingSent.Task, Task.Delay(TimeSpan.FromSeconds(5)));
                Assert.That(completed, Is.SameAs(firstPingSent.Task), "The first ping was not sent.");

                cancellation.Cancel();
                Assert.That(async () => await keepAliveTask, Throws.InstanceOf<OperationCanceledException>());
                Assert.That(Volatile.Read(ref pingCount), Is.GreaterThanOrEqualTo(1));
            }
        }

        [Test]
        public void AutoExtendSessionAsync_PingFailureIsPropagated()
        {
            var expected = new HttpRequestException("test failure");
            using (var client = CreateClient(cancellationToken => Task.FromException<HttpResponseMessage>(expected)))
            {
                var requestHandler = new ApiHttpClientRequestHandler(
                    client,
                    ApiRequestFactory,
                    ApiResponseChecker,
                    ApiRequestSplitter);

                var actual = Assert.ThrowsAsync<HttpRequestException>(async () =>
                    await requestHandler.AutoExtendSessionAsync(TimeSpan.FromMilliseconds(1)));

                Assert.That(actual, Is.SameAs(expected));
            }
        }

        [Test]
        public void AutoExtendSessionAsync_RejectsNonPositiveInterval()
        {
            using (var client = CreateClient(cancellationToken => Task.FromResult(JsonResponse("{}"))))
            {
                var requestHandler = new ApiHttpClientRequestHandler(
                    client,
                    ApiRequestFactory,
                    ApiResponseChecker,
                    ApiRequestSplitter);

                Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
                    await requestHandler.AutoExtendSessionAsync(TimeSpan.Zero));
            }
        }

        private HttpClient CreateClient(Func<CancellationToken, Task<HttpResponseMessage>> send)
            => new HttpClient(new ScriptedHandler(send)) { BaseAddress = new Uri("https://keep-alive.invalid") };

        private static HttpResponseMessage JsonResponse(string json)
            => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };

        private sealed class ScriptedHandler : HttpMessageHandler
        {
            private readonly Func<CancellationToken, Task<HttpResponseMessage>> _send;

            public ScriptedHandler(Func<CancellationToken, Task<HttpResponseMessage>> send)
            {
                _send = send;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => _send(cancellationToken);
        }
    }
}
