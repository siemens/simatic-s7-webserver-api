// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.PlcProgram;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class AsyncContextTests : Base
    {
        [TestCase(false)]
        [TestCase(true)]
        public void SyslogBrowse_SingleThreadContext_DoesNotDeadlockOrWrapExceptions(bool fail)
        {
            var expected = new HttpRequestException("test failure");
            using (var client = CreateClient(async () =>
            {
                await Task.Yield();
                if (fail) throw expected;
                return JsonResponse("{\"jsonrpc\":\"2.0\",\"id\":\"test\",\"result\":{\"count_total\":0,\"count_lost\":0,\"entries\":[]}}");
            }))
            {
                var handler = CreateHandler(client);
                var context = new QueuedContext();
                using (var finished = new ManualResetEventSlim())
                {
                    Exception actual = null;
                    var thread = new Thread(() =>
                    {
                        SynchronizationContext.SetSynchronizationContext(context);
                        try { handler.ApiSyslogBrowse(); }
                        catch (HttpRequestException ex) { actual = ex; }
                        finally { finished.Set(); }
                    }) { IsBackground = true };
                    thread.Start();
                    bool completed = finished.Wait(TimeSpan.FromSeconds(5));
                    if (!completed)
                        for (int i = 0; i < 100 && !finished.IsSet; i++) { context.Drain(); finished.Wait(10); }
                    thread.Join(1000);
                    Assert.That(completed, Is.True, "The synchronous request required its blocked caller context.");
                    if (fail) Assert.That(actual, Is.SameAs(expected));
                    else Assert.That(actual, Is.Null);
                }
            }
        }

        [Test]
        public async Task SyslogBrowseAsync_IncompleteRequest_DoesNotCaptureCallerContext()
        {
            var response = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var client = CreateClient(() => response.Task))
            {
                var handler = CreateHandler(client);
                var previous = SynchronizationContext.Current;
                Task operation;
                try
                {
                    SynchronizationContext.SetSynchronizationContext(new QueuedContext());
                    operation = handler.ApiSyslogBrowseAsync();
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(previous);
                }
                response.SetResult(JsonResponse("{\"jsonrpc\":\"2.0\",\"id\":\"test\",\"result\":{\"count_total\":0,\"count_lost\":0,\"entries\":[]}}"));
                Assert.That(await Task.WhenAny(operation, Task.Delay(TimeSpan.FromSeconds(5))), Is.SameAs(operation));
                await operation;
            }
        }

        [Test]
        public async Task RecursiveBrowseAsync_IncompleteRequest_ReturnsWithoutBlocking()
        {
            var response = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var client = CreateClient(() => response.Task))
            {
                var handler = new ApiPlcProgramHandler(CreateHandler(client), ApiRequestFactory);
                var root = new ApiPlcProgramData { Name = "DB", Has_children = true };
                var invocation = Task.Factory.StartNew(() => handler.RecursivePlcProgramBrowseAsync(root));
                bool returned;
                try
                {
                    returned = await Task.WhenAny(invocation, Task.Delay(TimeSpan.FromSeconds(5))) == invocation;
                }
                finally
                {
                    response.TrySetResult(JsonResponse("{\"jsonrpc\":\"2.0\",\"id\":\"test\",\"result\":[]}"));
                }
                await invocation.Unwrap();
                Assert.That(returned, Is.True, "The async method blocked before returning its task.");
            }
        }

        private ApiHttpClientRequestHandler CreateHandler(HttpClient client)
            => new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);

        private static HttpClient CreateClient(Func<Task<HttpResponseMessage>> send)
            => new HttpClient(new ScriptedHandler(send)) { BaseAddress = new Uri("https://context.invalid") };

        private static HttpResponseMessage JsonResponse(string json)
            => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };

        private sealed class ScriptedHandler : HttpMessageHandler
        {
            private readonly Func<Task<HttpResponseMessage>> send;
            public ScriptedHandler(Func<Task<HttpResponseMessage>> send) => this.send = send;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => send();
        }

        private sealed class QueuedContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<Action> callbacks = new ConcurrentQueue<Action>();
            public override void Post(SendOrPostCallback callback, object state) => callbacks.Enqueue(() => callback(state));
            public void Drain() { while (callbacks.TryDequeue(out var callback)) callback(); }
        }
    }
}
