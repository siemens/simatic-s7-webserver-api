// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Models.Responses;
using Siemens.Simatic.S7.Webserver.API.Models.Responses.ResponseResults;
using Siemens.Simatic.S7.Webserver.API.Services.Backup;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Ticketing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

#if NETCOREAPP
namespace Webserver.API.UnitTests
{
    [TestFixture]
    public class ApiBackupHandlerRestorePollingTests
    {
        private const string UploadTicket = "0123456789012345678901234567";

        [Test]
        public async Task RestoreBackupAsync_RestoreFormattingDoesNotBegin_StopsPollingAndCancelsUpload()
        {
            var backupPath = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"restore-{Guid.NewGuid():N}.bak");
            File.WriteAllBytes(backupPath, new byte[] { 1 });
            var uploadCanceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pollingCanceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var browseTicketCalls = 0;
            try
            {
                var requestHandler = CreateRequestHandler((method, args) =>
                {
                    if (method.Name == nameof(IApiRequestHandler.ApiBrowseAsync))
                    {
                        return new ApiArrayOfApiClassResponse
                        {
                            Result = new List<ApiClass> { new ApiClass { Name = "Plc.CreateBackup" } }
                        };
                    }

                    if (method.Name == nameof(IApiRequestHandler.PlcRestoreBackupAsync))
                    {
                        return new ApiTicketIdResponse { Result = UploadTicket };
                    }

                    if (method.Name == nameof(IApiRequestHandler.ApiBrowseTicketsAsync))
                    {
                        var callNumber = Interlocked.Increment(ref browseTicketCalls);
                        if (callNumber > 1)
                        {
                            return BrowseUntilCancelledAsync((CancellationToken)args[1], pollingCanceled);
                        }

                        return new ApiBrowseTicketsResponse
                        {
                            Result = new ApiBrowseTicketsResult
                            {
                                Tickets = new List<ApiTicket>
                                {
                                    new ApiTicket
                                    {
                                        Id = UploadTicket,
                                        Data = new JObject { ["restore_state"] = "uploading" }
                                    }
                                }
                            }
                        };
                    }
                    throw new NotSupportedException(method.Name);
                });
                var ticketHandler = CreateTicketHandler((method, args) =>
                {
                    if (method.Name == nameof(IApiTicketHandler.HandleUploadAsync) &&
                        args[0] is string &&
                        args[1] is string &&
                        args[2] is CancellationToken token)
                    {
                        return UploadUntilCancelledAsync(token, uploadCanceled);
                    }

                    throw new NotSupportedException(method.Name);
                });
                var backupHandler = new ApiBackupHandler(requestHandler, ticketHandler);

                Assert.ThrowsAsync<TimeoutException>(async () =>
                    await backupHandler.RestoreBackupAsync(backupPath, "user", string.Empty, TimeSpan.FromSeconds(1)));

                Assert.That(browseTicketCalls, Is.GreaterThan(0));
                var cancellationObserved = await Task.WhenAny(uploadCanceled.Task, Task.Delay(TimeSpan.FromSeconds(1)));
                Assert.That(cancellationObserved, Is.SameAs(uploadCanceled.Task),
                    "The pending upload must be cancelled when restore polling times out.");
                var pollingCancellationObserved = await Task.WhenAny(pollingCanceled.Task, Task.Delay(TimeSpan.FromSeconds(1)));
                Assert.That(pollingCancellationObserved, Is.SameAs(pollingCanceled.Task),
                    "A pending ticket poll must be cancelled when restore polling times out.");
            }
            finally
            {
                File.Delete(backupPath);
            }
        }

        [Test]
        public async Task RestoreBackupAsync_FormatStarted_CleanupDoesNotComplete_StopsBeforeReboot()
        {
            var pendingUpload = new TaskCompletionSource<ApiTicket>(TaskCreationOptions.RunContinuationsAsynchronously);
            var script = new RestoreScript { FirstUpload = _ => pendingUpload.Task };
            await WithBackupAsync(async path =>
            {
                var ex = Assert.ThrowsAsync<TimeoutException>(async () =>
                    await script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromMilliseconds(150)));
                Assert.That(ex.Message, Does.Contain("cleanup").And.Contain("still be running"));
                Assert.That(script.PingCalls, Is.Zero);
                Assert.That(script.RestoreCalls, Is.EqualTo(1));
            });
            pendingUpload.TrySetResult(new ApiTicket());
        }

        [Test]
        public async Task RestoreBackupAsync_TicketPollIgnoresCancellation_TimesOutWithoutContinuing()
        {
            var pendingPoll = new TaskCompletionSource<ApiBrowseTicketsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var uploadCanceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var script = new RestoreScript
            {
                FirstUpload = token => UploadUntilCancelledAsync(token, uploadCanceled),
                BrowseTicket = _ => pendingPoll.Task
            };
            await WithBackupAsync(async path =>
            {
                Assert.ThrowsAsync<TimeoutException>(async () =>
                    await script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromMilliseconds(250)));
                Assert.That(uploadCanceled.Task.IsCompleted, Is.True);
                Assert.That(script.PingCalls, Is.Zero);
                Assert.That(script.RestoreCalls, Is.EqualTo(1));
            });
            pendingPoll.TrySetResult(new ApiBrowseTicketsResponse());
        }

        [Test]
        public async Task RestoreBackupAsync_FormatStarted_CleanupFails_SurfacesFailure()
        {
            var script = new RestoreScript
            {
                FirstUpload = token => FailAfterCancellationAsync(token)
            };
            await WithBackupAsync(async path =>
            {
                var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
                    await script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromSeconds(1)));
                Assert.That(ex.Message, Does.Contain("cleanup failed"));
                Assert.That(ex.InnerException, Is.TypeOf<IOException>());
                Assert.That(script.PingCalls, Is.Zero);
                Assert.That(script.RestoreCalls, Is.EqualTo(1));
            });
        }

        [Test]
        public async Task RestoreBackupAsync_ExternalCancellationWhilePolling_CleansUploadAndStops()
        {
            var enteredPoll = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var uploadCanceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var script = new RestoreScript
            {
                FirstUpload = token => UploadUntilCancelledAsync(token, uploadCanceled),
                BrowseTicket = token => BlockBrowseAsync(token, enteredPoll)
            };
            await WithBackupAsync(async path =>
            {
                using (var cancellation = new CancellationTokenSource())
                {
                    var restore = script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromSeconds(2), cancellation.Token);
                    await enteredPoll.Task;
                    cancellation.Cancel();
                    Assert.CatchAsync<OperationCanceledException>(async () => await restore);
                    Assert.That(uploadCanceled.Task.IsCompleted, Is.True);
                    Assert.That(script.PingCalls, Is.Zero);
                    Assert.That(script.RestoreCalls, Is.EqualTo(1));
                }
            });
        }

        [Test]
        public async Task RestoreBackupAsync_ExternalCancellationWithStuckCleanup_ReportsBothFailures()
        {
            var enteredPoll = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pendingUpload = new TaskCompletionSource<ApiTicket>(TaskCreationOptions.RunContinuationsAsynchronously);
            var script = new RestoreScript
            {
                FirstUpload = _ => pendingUpload.Task,
                BrowseTicket = token => BlockBrowseAsync(token, enteredPoll)
            };
            await WithBackupAsync(async path =>
            {
                using (var cancellation = new CancellationTokenSource())
                {
                    var restore = script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromMilliseconds(250), cancellation.Token);
                    await enteredPoll.Task;
                    cancellation.Cancel();
                    var ex = Assert.ThrowsAsync<AggregateException>(async () => await restore);
                    Assert.That(ex.InnerExceptions.Any(e => e is OperationCanceledException), Is.True);
                    Assert.That(ex.InnerExceptions.Any(e => e is TimeoutException && e.Message.Contains("cleanup")), Is.True);
                    Assert.That(script.PingCalls, Is.Zero);
                    Assert.That(script.RestoreCalls, Is.EqualTo(1));
                }
            });
            pendingUpload.TrySetResult(new ApiTicket());
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task RestoreBackupAsync_UploadFinishesBeforeFormat_DoesNotContinue(bool fault)
        {
            var script = new RestoreScript
            {
                FirstUpload = _ => fault
                    ? Task.FromException<ApiTicket>(new IOException("upload failed"))
                    : Task.FromResult(new ApiTicket())
            };
            await WithBackupAsync(async path =>
            {
                var ex = Assert.ThrowsAsync(fault ? typeof(IOException) : typeof(InvalidOperationException),
                    async () => await script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromSeconds(1)));
                Assert.That(ex.Message, Does.Contain(fault ? "upload failed" : "before the PLC reported"));
                Assert.That(script.PingCalls, Is.Zero);
                Assert.That(script.RestoreCalls, Is.EqualTo(1));
            });
        }

        [Test]
        public async Task RestoreBackupAsync_FormatStartedAndCleanupCompletes_TransitionsThroughBothReboots()
        {
            var script = new RestoreScript
            {
                FirstUpload = token => WrappedCancellationAsync(token),
                Ping = call => call % 2 == 1
                    ? Task.FromException<ApiSingleStringResponse>(new IOException("rebooting"))
                    : Task.FromResult(new ApiSingleStringResponse { Result = "pong" })
            };
            await WithBackupAsync(async path =>
            {
                await script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromSeconds(1));
                Assert.That(script.RestoreCalls, Is.EqualTo(2));
                Assert.That(script.PingCalls, Is.EqualTo(4));
                Assert.That(script.ReloginCalls, Is.EqualTo(2));
            });
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public async Task RestoreBackupAsync_PingDoesNotComplete_StopsOnTimeoutOrExternalCancellation(bool cancel, bool onlinePhase)
        {
            var enteredPing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pendingPing = new TaskCompletionSource<ApiSingleStringResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var script = new RestoreScript
            {
                RestoreMode = true,
                Ping = call =>
                {
                    if (onlinePhase && call == 1)
                        return Task.FromException<ApiSingleStringResponse>(new IOException("rebooting"));
                    enteredPing.TrySetResult(true);
                    return pendingPing.Task;
                }
            };
            await WithBackupAsync(async path =>
            {
                using (var cancellation = new CancellationTokenSource())
                {
                    var restore = script.Handler.RestoreBackupAsync(path, "user", "", TimeSpan.FromMilliseconds(300), cancellation.Token);
                    await enteredPing.Task;
                    if (cancel)
                        cancellation.Cancel();
                    if (cancel)
                        Assert.CatchAsync<OperationCanceledException>(async () => await restore);
                    else
                        Assert.ThrowsAsync<TimeoutException>(async () => await restore);
                    Assert.That(script.PingCalls, Is.EqualTo(onlinePhase ? 2 : 1));
                    Assert.That(script.ReloginCalls, Is.Zero);
                }
            });
            pendingPing.TrySetResult(new ApiSingleStringResponse { Result = "late" });
        }

        private static async Task WithBackupAsync(Func<string, Task> test)
        {
            var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"restore-{Guid.NewGuid():N}.bak");
            File.WriteAllBytes(path, new byte[] { 1 });
            try { await test(path); }
            finally { File.Delete(path); }
        }

        private static async Task<ApiTicket> FailAfterCancellationAsync(CancellationToken token)
        {
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { throw new IOException("ticket close failed"); }
            return null;
        }

        private static async Task<ApiTicket> WrappedCancellationAsync(CancellationToken token)
        {
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException ex) { throw new ApiTicketingEndpointUploadException(ex); }
            return null;
        }

        private static async Task<ApiBrowseTicketsResponse> BlockBrowseAsync(CancellationToken token, TaskCompletionSource<bool> entered)
        {
            entered.TrySetResult(true);
            await Task.Delay(Timeout.Infinite, token);
            return null;
        }

        private sealed class RestoreScript
        {
            public bool RestoreMode;
            public int RestoreCalls;
            public int PingCalls;
            public int ReloginCalls;
            public Func<CancellationToken, Task<ApiTicket>> FirstUpload;
            public Func<CancellationToken, Task<ApiBrowseTicketsResponse>> BrowseTicket;
            public Func<int, Task<ApiSingleStringResponse>> Ping;

            public ApiBackupHandler Handler => new ApiBackupHandler(
                CreateRequestHandler((method, args) =>
                {
                    switch (method.Name)
                    {
                        case nameof(IApiRequestHandler.ApiBrowseAsync):
                            return new ApiArrayOfApiClassResponse
                            {
                                Result = RestoreMode ? new List<ApiClass>() : new List<ApiClass> { new ApiClass { Name = "Plc.CreateBackup" } }
                            };
                        case nameof(IApiRequestHandler.PlcRestoreBackupAsync):
                            RestoreCalls++;
                            return new ApiTicketIdResponse { Result = UploadTicket };
                        case nameof(IApiRequestHandler.ApiBrowseTicketsAsync):
                            return BrowseTicket != null ? BrowseTicket((CancellationToken)args[1]) :
                                Task.FromResult(new ApiBrowseTicketsResponse
                                {
                                    Result = new ApiBrowseTicketsResult
                                    {
                                        Tickets = new List<ApiTicket>
                                        {
                                            new ApiTicket { Id = UploadTicket, Data = new JObject { ["restore_state"] = "rebooting_format" } }
                                        }
                                    }
                                });
                        case nameof(IApiRequestHandler.ApiPingAsync):
                            return Ping(++PingCalls);
                        case nameof(IApiRequestHandler.ReLoginAsync):
                            ReloginCalls++;
                            return new ApiLoginResponse();
                        default:
                            throw new NotSupportedException(method.Name);
                    }
                }),
                CreateTicketHandler((method, args) =>
                {
                    if (method.Name != nameof(IApiTicketHandler.HandleUploadAsync))
                        throw new NotSupportedException(method.Name);
                    return RestoreCalls == 1 && !RestoreMode
                        ? FirstUpload((CancellationToken)args[2])
                        : Task.FromResult(new ApiTicket());
                }));
        }

        private static IApiRequestHandler CreateRequestHandler(Func<MethodInfo, object[], object> response)
        {
            var proxy = DispatchProxy.Create<IApiRequestHandler, ScriptedProxy>();
            ((ScriptedProxy)(object)proxy).Response = response;
            return proxy;
        }

        private static IApiTicketHandler CreateTicketHandler(Func<MethodInfo, object[], object> response)
        {
            var proxy = DispatchProxy.Create<IApiTicketHandler, ScriptedProxy>();
            ((ScriptedProxy)(object)proxy).Response = response;
            return proxy;
        }

        private static async Task<ApiTicket> UploadUntilCancelledAsync(CancellationToken cancellationToken,
            TaskCompletionSource<bool> uploadCanceled)
        {
            using (cancellationToken.Register(() => uploadCanceled.TrySetResult(true)))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return null;
            }
        }

        private static async Task<ApiBrowseTicketsResponse> BrowseUntilCancelledAsync(CancellationToken cancellationToken,
            TaskCompletionSource<bool> pollingCanceled)
        {
            using (cancellationToken.Register(() => pollingCanceled.TrySetResult(true)))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return null;
            }
        }

        public class ScriptedProxy : DispatchProxy
        {
            public Func<MethodInfo, object[], object> Response { get; set; }

            protected override object Invoke(MethodInfo targetMethod, object[] args)
            {
                var result = Response(targetMethod, args);
                if (result is Task)
                {
                    return result;
                }

                var resultType = targetMethod.ReturnType.GetGenericArguments().Single();
                return typeof(Task).GetMethod(nameof(Task.FromResult))
                    .MakeGenericMethod(resultType)
                    .Invoke(null, new[] { result });
            }
        }
    }
}
#endif
