// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Syslog;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class SyslogHandlerTests : Base
    {
        [Test]
        public void NullRequestHandler_IsRejected()
            => Assert.Throws<ArgumentNullException>(() => new SyslogHandler(null));

#if NET6_0_OR_GREATER
        [Test]
        [Explicit("Requires access to the PLC at 192.168.2.3.")]
        [NonParallelizable]
        public async Task RetrieveAllAsync_RealPlc_LogsAllSyslogEntries()
        {
            const string plcAddress = "192.168.2.3";
            var previousCertificateCallback = ServerCertificateCallback.CertificateCallback;
            ServerCertificateCallback.CertificateCallback = (request, certificate, chain, errors) => true;

            try
            {
                var serviceFactory = new ApiStandardServiceFactory();
                var connection = new HttpClientConnectionConfiguration(
                    plcAddress, "Anonymous", "", TimeSpan.FromMinutes(3), false, false, false);
                using (var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
                using (var client = await serviceFactory.GetHttpClientAsync(
                connection, ApiAuthenticationMode.Disabled, cancellation.Token))
                {
                    var requestHandler = new ApiHttpClientRequestHandler(
                        client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
                    await requestHandler.InitAsync(cancellation.Token);

                    var syslog = await new SyslogHandler(requestHandler)
                        .RetrieveAllAsync(cancellationToken: cancellation.Token);

                    TestContext.Out.WriteLine("Count_Total: {0}", syslog.Count_Total);
                    TestContext.Out.WriteLine("Count_Lost: {0}", syslog.Count_Lost);
                    TestContext.Out.WriteLine("Retrieved entries: {0}", syslog.Entries.Count);
                    for (var index = 0; index < syslog.Entries.Count; index++)
                    {
                        TestContext.Out.WriteLine("Entry {0}: {1}", index + 1, syslog.Entries[index].Raw);
                    }
                }
            }
            finally
            {
                ServerCertificateCallback.CertificateCallback = previousCertificateCallback;
            }
        }

        [Test]
        [Explicit("Requires the simulated PLC at 192.168.2.3; automatically cycles STOP/RUN while polling.")]
        [NonParallelizable]
        public async Task RetrieveAllAsync_SimulatedPlc_CyclesStopRunWhileReading()
        {
            const string plcAddress = "192.168.2.3";
            var previousCertificateCallback = ServerCertificateCallback.CertificateCallback;
            ServerCertificateCallback.CertificateCallback = (request, certificate, chain, errors) => true;

            try
            {
                var serviceFactory = new ApiStandardServiceFactory();
                var connection = new HttpClientConnectionConfiguration(
                    plcAddress, "Anonymous", "", TimeSpan.FromMinutes(3), false, false, false);
                using (var connectionCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
                using (var client = await serviceFactory.GetHttpClientAsync(
                    connection, ApiAuthenticationMode.Disabled, connectionCancellation.Token))
                {
                    var requestHandler = new ApiHttpClientRequestHandler(
                        client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
                    await requestHandler.InitAsync(connectionCancellation.Token);

                    var syslogHandler = new SyslogHandler(requestHandler);
                    uint? previousCountTotal = null;
                    uint? previousCountLost = null;
                    var observedChange = false;
                    var readNumber = 0;
                    var completedCycles = 0;
                    var baseline = await syslogHandler.RetrieveAllAsync(
                        cancellationToken: connectionCancellation.Token);
                    previousCountTotal = baseline.Count_Total;
                    previousCountLost = baseline.Count_Lost;
                    TestContext.Out.WriteLine(
                        "Baseline: Count_Total={0}, Count_Lost={1}, entries={2}",
                        baseline.Count_Total, baseline.Count_Lost, baseline.Entries.Count);
                    for (var index = 0; index < baseline.Entries.Count; index++)
                    {
                        TestContext.Out.WriteLine(
                            "Baseline entry {0}: {1}", index + 1, baseline.Entries[index].Raw);
                    }

                    TestContext.Out.WriteLine("Cycling PLC STOP/RUN while syslog is polled for 60 seconds.");
                    using (var pollingCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
                    {
                        var stopRunTask = Task.Run(() =>
                            RunStopRunCyclesAsync(requestHandler, pollingCancellation.Token));
                        try
                        {
                            while (!pollingCancellation.IsCancellationRequested)
                            {
                                var currentRead = ++readNumber;
                                try
                                {
                                    var syslog = await syslogHandler.RetrieveAllAsync(
                                        cancellationToken: pollingCancellation.Token);
                                    var countersChanged = previousCountTotal.HasValue &&
                                        (syslog.Count_Total != previousCountTotal.Value ||
                                         syslog.Count_Lost != previousCountLost.Value);
                                    observedChange |= countersChanged;

                                    TestContext.Out.WriteLine(
                                        "Read {0}: Count_Total={1}, Count_Lost={2}, entries={3}",
                                        currentRead, syslog.Count_Total, syslog.Count_Lost, syslog.Entries.Count);
                                    if (countersChanged)
                                    {
                                        for (var index = 0; index < syslog.Entries.Count; index++)
                                        {
                                            TestContext.Out.WriteLine(
                                                "Entry {0}: {1}", index + 1, syslog.Entries[index].Raw);
                                        }
                                    }

                                    previousCountTotal = syslog.Count_Total;
                                    previousCountLost = syslog.Count_Lost;
                                }
                                catch (OperationCanceledException) when (pollingCancellation.IsCancellationRequested)
                                {
                                    break;
                                }

                                if (!pollingCancellation.IsCancellationRequested)
                                {
                                    await Task.Delay(TimeSpan.FromSeconds(1));
                                }
                            }
                        }
                        finally
                        {
                            pollingCancellation.Cancel();
                            completedCycles = await stopRunTask;
                        }
                    }

                    TestContext.Out.WriteLine(
                        "Completed {0} STOP/RUN cycles and {1} reads. Syslog change observed: {2}",
                        completedCycles, readNumber, observedChange);
                    Assert.That(completedCycles, Is.GreaterThan(0),
                        "No complete STOP/RUN cycle was observed.");
                    Assert.That(observedChange, Is.True,
                        "No syslog counter change was observed during STOP/RUN cycling.");
                }
            }
            finally
            {
                ServerCertificateCallback.CertificateCallback = previousCertificateCallback;
            }
        }

        private static async Task<int> RunStopRunCyclesAsync(
            ApiHttpClientRequestHandler requestHandler, CancellationToken cancellationToken)
        {
            var completedCycles = 0;
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await requestHandler.PlcRequestChangeOperatingModeAsync(
                        ApiPlcOperatingMode.Stop, cancellationToken: cancellationToken);
                    await WaitForOperatingModeAsync(
                        requestHandler, ApiPlcOperatingMode.Stop, cancellationToken);
                    await requestHandler.PlcRequestChangeOperatingModeAsync(
                        ApiPlcOperatingMode.Run, cancellationToken: cancellationToken);
                    await WaitForOperatingModeAsync(
                        requestHandler, ApiPlcOperatingMode.Run, cancellationToken);
                    completedCycles++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                TestContext.Out.WriteLine("PLC STOP/RUN cycle cancellation requested.");
            }
            finally
            {
                using (var recoveryCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                {
                    var mode = await requestHandler.PlcReadOperatingModeAsync(
                        cancellationToken: recoveryCancellation.Token);
                    if (mode.Result != ApiPlcOperatingMode.Run)
                    {
                        await requestHandler.PlcRequestChangeOperatingModeAsync(
                            ApiPlcOperatingMode.Run, cancellationToken: recoveryCancellation.Token);
                        await WaitForOperatingModeAsync(
                            requestHandler, ApiPlcOperatingMode.Run, recoveryCancellation.Token);
                    }
                }
            }

            return completedCycles;
        }

        private static async Task WaitForOperatingModeAsync(
            ApiHttpClientRequestHandler requestHandler,
            ApiPlcOperatingMode expectedMode,
            CancellationToken cancellationToken)
        {
            var timeout = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var mode = await requestHandler.PlcReadOperatingModeAsync(
                    cancellationToken: cancellationToken);
                if (mode.Result == expectedMode)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }

            throw new TimeoutException($"PLC did not enter {expectedMode} mode within 30 seconds.");
        }
#endif

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(4)]
        [TestCase(20)]
        [TestCase(21)]
        [TestCase(39)]
        [TestCase(40)]
        [TestCase(123)]
        public async Task RetrieveAllAsync_TraversesUnwrappedBuffer(int size)
        {
            using (var s = new Session(this, Ring((uint)size, size, 0)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw),
                    Is.EqualTo(Enumerable.Range(0, size).Select(i => "entry-" + (size - i))));
                Assert.That(result.Count_Total, Is.EqualTo(size));
                Assert.That(result.Count_Lost, Is.Zero);
                Assert.That(s.Requests[0]["first"], Is.Null);
                Assert.That(s.Requests.All(p => p["first"] == null || (uint)p["first"] > 0), Is.True);
            }
        }

        [Test]
        public async Task RetrieveAllAsync_AnchorOnlyContinuation_ReturnsEntriesWithoutDuplicatingAnchor()
        {
            int calls = 0;
            var ring = Ring(100, 20, 0);
            using (var s = new Session(this, async (p, ct) =>
            {
                Assert.That(++calls, Is.LessThanOrEqualTo(2), "A no-progress response must not be retried.");
                var r = await ring(p, ct);
                return r;
            }))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(81, 20).Reverse().Select(id => "entry-" + id)));
                Assert.That(result.Count_Total, Is.EqualTo(100));
                Assert.That(result.Count_Lost, Is.Zero);
                Assert.That(calls, Is.EqualTo(2));
                Assert.That((uint)s.Requests[1]["first"], Is.EqualTo(81));
            }
        }

        [Test]
        public async Task RetrieveAllAsync_AnchorOnlyContinuationAfterAppend_RefreshesNewerEntries()
        {
            var initial = Ring(40, 20, 0);
            var updated = Ring(42, 22, 0);
            var calls = 0;
            using (var s = new Session(this, (p, ct) =>
                (++calls == 1 ? initial : updated)(p, ct)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(21, 22).Reverse().Select(id => "entry-" + id)));
                Assert.That(result.Count_Total, Is.EqualTo(42));
                Assert.That(result.Count_Lost, Is.Zero);
                Assert.That(s.Requests.Count(p => p["first"] == null), Is.EqualTo(2));
            }
        }

        [TestCase(0u)]
        [TestCase(10u)]
        public async Task RetrieveAllAsync_WrappedBuffer_ReturnsAllRetainedEntries(uint lost)
        {
            // Oldest 20 events were overwritten; some/all were already saved to a server.
            using (var s = new Session(this, Ring(123, 103, lost)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(21, 103).Reverse().Select(id => "entry-" + id)));
                Assert.That(result.Count_Total, Is.EqualTo(123));
                Assert.That(result.Count_Lost, Is.EqualTo(lost));
                Assert.That(s.Requests.Select(p => (uint?)p["first"]),
                    Is.EqualTo(new uint?[] { null, 104, 85, 66, 47, 28, 21 }));
            }
        }

        [Test]
        public async Task RetrieveAllAsync_FullyLostPrefix_StopsAtProvenOldestBoundary()
        {
            using (var s = new Session(this, Ring(100, 53, 47)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw),
                    Is.EqualTo(Enumerable.Range(48, 53).Reverse().Select(id => "entry-" + id)));
                Assert.That(result.Count_Total, Is.EqualTo(100));
                Assert.That(result.Count_Lost, Is.EqualTo(47));
                Assert.That(s.Requests.Select(p => (uint?)p["first"]),
                    Is.EqualTo(new uint?[] { null, 81, 62 }));
            }
        }

        [TestCase(2)]
        [TestCase(7)]
        [TestCase(20)]
        public async Task RetrieveAllAsync_ShortPages_ContinueUntilProvenOldestBoundary(int pageLimit)
        {
            using (var s = new Session(this, Ring(53, 53, 0, pageLimit)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw),
                    Is.EqualTo(Enumerable.Range(1, 53).Reverse().Select(id => "entry-" + id)));
                Assert.That(s.Requests.Skip(1).All(p => (uint)p["first"] > 1), Is.True);
            }
        }

        [TestCase(2147483648u, 0u)]
        [TestCase(uint.MaxValue, 0u)]
        [TestCase(uint.MaxValue, 2147483648u)]
        public async Task RetrieveAllAsync_LargeCumulativeCounters_ReturnsAllRetainedEntriesWithoutOverflow(uint total, uint lost)
        {
            using (var s = new Session(this, Ring(total, 53, lost)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(0, 53).Select(index => "entry-" + (total - (uint)index))));
                Assert.That(result.Count_Total, Is.EqualTo(total));
                Assert.That(result.Count_Lost, Is.EqualTo(lost));
                Assert.That(s.Requests.Select(p => (uint?)p["first"]),
                    Is.EqualTo(new uint?[] { null, total - 19, total - 38, total - 52 }));
            }
        }

        [TestCase(2147483648u)]
        [TestCase(uint.MaxValue)]
        public async Task RetrieveAllAsync_LargeCumulativeCounters_CompleteAtProvenBoundary(uint total)
        {
            using (var s = new Session(this, Ring(total, 53, total - 53)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Count, Is.EqualTo(53));
                Assert.That(result.Entries.First().Raw, Is.EqualTo("entry-" + total));
                Assert.That(result.Entries.Last().Raw, Is.EqualTo("entry-" + (total - 52)));
                Assert.That(result.Count_Total, Is.EqualTo(total));
                Assert.That(result.Count_Lost, Is.EqualTo(total - 53));
                Assert.That(s.Requests.Count, Is.EqualTo(3));
            }
        }

        [Test]
        public async Task RetrieveAllAsync_IdenticalRawValues_AreNotDeduplicated()
        {
            using (var s = new Session(this, Ring(100, 43, 57, raw: id => "same event")))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Count, Is.EqualTo(43));
                Assert.That(result.Entries.All(e => e.Raw == "same event"), Is.True);
            }
        }

        [TestCase(0u)]
        [TestCase(10u)]
        [TestCase(uint.MaxValue)]
        public async Task RetrieveAllAsync_EmptyRetainedBuffer_PreservesCounters(uint total)
        {
            using (var s = new Session(this, Ring(total, 0, total)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries, Is.Empty);
                Assert.That(result.Count_Total, Is.EqualTo(total));
                Assert.That(result.Count_Lost, Is.EqualTo(total));
                Assert.That(s.Requests.Count, Is.EqualTo(1));
            }
        }

        [Test]
        public void RetrieveAllAsync_EmptyInitialPageWithoutEmptyBufferProof_FailsClosed()
        {
            using (var s = new Session(this, (p, ct) =>
                Task.FromResult(Response(100, 0, Enumerable.Empty<string>()))))
            {
                var ex = Assert.ThrowsAsync<InvalidOperationException>(() => s.Handler.RetrieveAllAsync());
                Assert.That(ex.Message, Does.Contain("no progress"));
                Assert.That(s.Requests.Count, Is.EqualTo(1));
            }
        }

        [TestCase(1)]
        [TestCase(20)]
        public async Task RetrieveAllAsync_IdOneBoundary_DoesNotRequestFirstZero(int pageLimit)
        {
            using (var s = new Session(this, Ring(1, 1, 0, pageLimit)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(new[] { "entry-1" }));
                Assert.That(s.Requests.Count, Is.EqualTo(1));
                Assert.That(s.Requests[0]["first"], Is.Null);
            }
        }

        [TestCase(ApiPlcRedundancyId.StandardPLC)]
        [TestCase(ApiPlcRedundancyId.RedundancyId_1)]
        [TestCase(ApiPlcRedundancyId.RedundancyId_2)]
        public async Task RetrieveAllAsync_RedundancyId_IsPassedOnEveryPage(ApiPlcRedundancyId redundancyId)
        {
            using (var s = new Session(this, Ring(50, 43, 7)))
            {
                await s.Handler.RetrieveAllAsync(redundancyId);
                foreach (var p in s.Requests)
                {
                    if (redundancyId == ApiPlcRedundancyId.StandardPLC)
                        Assert.That(p["redundancy_id"], Is.Null);
                    else Assert.That((int)p["redundancy_id"], Is.EqualTo((int)redundancyId));
                }
            }
        }

        [TestCase(2, 20, false)]
        [TestCase(25, 20, false)]
        [TestCase(25, 7, true)]
        public async Task RetrieveAllAsync_AppendsDuringTraversal_MergesIdAlignedPrefix(
            int appended, int pageLimit, bool identicalRaw)
        {
            int calls = 0;
            var initial = Ring(40, 40, 0, pageLimit, raw: identicalRaw ? id => "same event" : (Func<uint, string>)null);
            var updated = Ring((uint)(40 + appended), 40 + appended, 0, pageLimit,
                raw: identicalRaw ? id => "same event" : (Func<uint, string>)null);
            using (var s = new Session(this, async (p, ct) =>
                await (++calls == 1 ? initial : updated)(p, ct)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Count_Total, Is.EqualTo(40 + appended));
                Assert.That(result.Count_Lost, Is.Zero);
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(1, 40 + appended).Reverse()
                        .Select(id => identicalRaw ? "same event" : "entry-" + id)));
                Assert.That(s.Requests.Count(p => p["first"] == null), Is.EqualTo(2),
                    "Appends should refresh the prefix, not restart the older traversal.");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task RetrieveAllAsync_RolloverOrReset_RestartsOnce(bool reset)
        {
            int calls = 0;
            var initial = Ring(40, 40, 0);
            var updated = reset ? Ring(30, 30, 0) : Ring(42, 40, 2);
            using (var s = new Session(this, async (p, ct) =>
            {
                if (++calls == 1)
                    return await initial(p, ct);
                return await updated(p, ct);
            }))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Count_Total, Is.EqualTo(reset ? 30 : 42));
                Assert.That(result.Count_Lost, Is.EqualTo(reset ? 0 : 2));
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(reset
                    ? Enumerable.Range(1, 30).Reverse().Select(id => "entry-" + id)
                    : Enumerable.Range(3, 40).Reverse().Select(id => "entry-" + id)));
                Assert.That(s.Requests.Count(p => p["first"] == null), Is.EqualTo(2));
            }
        }

        [Test]
        public async Task RetrieveAllAsync_ForwardedRolloverDuringRefresh_RestartsAndReturnsRetainedBuffer()
        {
            var initial = Ring(40, 40, 0);
            var appended = Ring(41, 41, 0);
            var rolledOver = Ring(42, 40, 0);
            var headReads = 0;
            using (var s = new Session(this, (p, ct) =>
            {
                if (p["first"] == null)
                {
                    headReads++;
                    return (headReads == 1 ? initial : rolledOver)(p, ct);
                }
                if (headReads == 1)
                    return appended(p, ct);
                if ((uint)p["first"] < 3)
                    throw new ApiInvalidParametersException("Requested ID has been overwritten.");
                return rolledOver(p, ct);
            }))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Count_Total, Is.EqualTo(42));
                Assert.That(result.Count_Lost, Is.Zero);
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(3, 40).Reverse().Select(id => "entry-" + id)));
                Assert.That(headReads, Is.EqualTo(3),
                    "After the failed prefix refresh, exactly one complete restart should occur.");
            }
        }

        [Test]
        public async Task RetrieveAllAsync_AppendsDuringPrefixRefresh_ReturnsBoundedRefreshSnapshot()
        {
            var initial = Ring(40, 40, 0);
            var appended = Ring(65, 65, 0);
            var refresh = Ring(70, 70, 0);
            var furtherAppends = Ring(75, 75, 0);
            var headReads = 0;
            using (var s = new Session(this, (p, ct) =>
            {
                if (p["first"] == null)
                {
                    headReads++;
                    return (headReads == 1 ? initial : refresh)(p, ct);
                }
                return (headReads == 1 ? appended : furtherAppends)(p, ct);
            }))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Count_Total, Is.EqualTo(70));
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(1, 70).Reverse().Select(id => "entry-" + id)));
                Assert.That(headReads, Is.EqualTo(2), "A refresh must not chase new events indefinitely.");
            }
        }

        [Test]
        public async Task RetrieveAllAsync_AppendNearMaximumCounter_MergesWithoutOverflow()
        {
            uint initialTotal = uint.MaxValue - 2;
            uint lost = initialTotal - 40;
            var initial = Ring(initialTotal, 40, lost);
            var appended = Ring(uint.MaxValue, 42, lost);
            var calls = 0;
            using (var s = new Session(this, (p, ct) =>
                (++calls == 1 ? initial : appended)(p, ct)))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Count_Total, Is.EqualTo(uint.MaxValue));
                Assert.That(result.Count_Lost, Is.EqualTo(lost));
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(0, 42).Select(index => "entry-" + (uint.MaxValue - (uint)index))));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task RetrieveAllAsync_PrefixOverlapMismatch_RestartsOrThrowsAfterOneRestart(bool repeatedMismatch)
        {
            var initial = Ring(40, 40, 0);
            var appended = Ring(41, 41, 0);
            var furtherAppends = Ring(42, 42, 0);
            var headReads = 0;
            var initialTop = 40u;
            using (var s = new Session(this, async (p, ct) =>
            {
                if (p["first"] == null)
                {
                    headReads++;
                    if (headReads == 1)
                        return await initial(p, ct);
                    var response = await (headReads == 4 ? furtherAppends : appended)(p, ct);
                    if (headReads == 2 || (repeatedMismatch && headReads == 4))
                    {
                        response["result"]["entries"][(int)((uint)response["result"]["count_total"] - initialTop)]["raw"] = "wrong overlap";
                    }
                    else if (headReads == 3)
                    {
                        initialTop = 41;
                    }
                    return response;
                }
                return await (repeatedMismatch && headReads == 3 ? furtherAppends : appended)(p, ct);
            }))
            {
                if (repeatedMismatch)
                {
                    var ex = Assert.ThrowsAsync<InvalidOperationException>(() => s.Handler.RetrieveAllAsync());
                    Assert.That(ex.Message, Does.Contain("bounded recovery"));
                }
                else
                {
                    var result = await s.Handler.RetrieveAllAsync();
                    Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                        Enumerable.Range(1, 41).Reverse().Select(id => "entry-" + id)));
                }
                Assert.That(headReads, Is.EqualTo(repeatedMismatch ? 4 : 3));
            }
        }

        [Test]
        public void RetrieveAllAsync_ChangesPreventBothAttempts_ThrowsWithoutPartialResult()
        {
            int calls = 0;
            using (var s = new Session(this, (p, ct) =>
            {
                Assert.That(++calls, Is.LessThanOrEqualTo(4), "Recovery must be bounded.");
                return Ring((uint)(40 + calls), 40, (uint)calls)(p, ct);
            }))
            {
                var ex = Assert.ThrowsAsync<InvalidOperationException>(() => s.Handler.RetrieveAllAsync());
                Assert.That(ex.Message, Does.Contain("bounded recovery"));
                Assert.That(calls, Is.EqualTo(4));
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task RetrieveAllAsync_MissingOrWrongAnchorOnce_RestartsAndReturnsCompleteBuffer(bool empty)
        {
            int calls = 0;
            var ring = Ring(100, 100, 0);
            using (var s = new Session(this, async (p, ct) =>
            {
                var response = await ring(p, ct);
                if (++calls == 2)
                    response["result"]["entries"] = empty ? new JArray() :
                        new JArray(new JObject { ["raw"] = "wrong entry" });
                return response;
            }))
            {
                var result = await s.Handler.RetrieveAllAsync();
                Assert.That(result.Entries.Select(e => e.Raw), Is.EqualTo(
                    Enumerable.Range(1, 100).Reverse().Select(id => "entry-" + id)));
                Assert.That(result.Count_Total, Is.EqualTo(100));
                Assert.That(result.Count_Lost, Is.Zero);
                Assert.That(s.Requests.Count(p => p["first"] == null), Is.EqualTo(2));
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RetrieveAllAsync_MissingOrWrongAnchor_IsRejected(bool empty)
        {
            int calls = 0;
            var ring = Ring(100, 100, 0);
            using (var s = new Session(this, async (p, ct) =>
            {
                var r = await ring(p, ct);
                Assert.That(++calls, Is.LessThanOrEqualTo(4), "An anchor failure must not cause unlimited retries.");
                if (calls == 2 || calls == 4) r["result"]["entries"] = empty ? new JArray() :
                    new JArray(new JObject { ["raw"] = "wrong entry" });
                return r;
            }))
            {
                var ex = Assert.ThrowsAsync<InvalidOperationException>(() => s.Handler.RetrieveAllAsync());
                Assert.That(ex.Message, Does.Contain("continuation entry"));
                Assert.That(ex.Message, Does.Contain("bounded recovery"));
                Assert.That(ex.Message, Does.Contain("ID 81"));
                Assert.That(ex.Message, Does.Contain("current counters: total=100, lost=0"));
                Assert.That(ex.Message, Does.Contain("Expected anchor: entry-81"));
                Assert.That(ex.Message, Does.Contain(empty ? "<empty page>" : "wrong entry"));
                Assert.That(calls, Is.EqualTo(4));
            }
        }

        [TestCase("missing-total", typeof(JsonSerializationException))]
        [TestCase("missing-lost", typeof(JsonSerializationException))]
        [TestCase("negative-total", typeof(JsonSerializationException))]
        [TestCase("overflow-total", typeof(JsonSerializationException))]
        [TestCase("lost-exceeds-total", typeof(InvalidOperationException))]
        [TestCase("zero-total-with-entries", typeof(InvalidOperationException))]
        [TestCase("all-lost-with-entries", typeof(InvalidOperationException))]
        [TestCase("missing-entries", typeof(InvalidOperationException))]
        [TestCase("null-entries", typeof(InvalidOperationException))]
        [TestCase("null-entry", typeof(InvalidOperationException))]
        [TestCase("null-raw", typeof(InvalidOperationException))]
        [TestCase("too-many-entries", typeof(InvalidOperationException))]
        [TestCase("missing-result", typeof(InvalidOperationException))]
        public void RetrieveAllAsync_MalformedResponse_IsRejected(string defect, Type exception)
        {
            var r = Response(100, 0, new[] { "entry-100" });
            var result = (JObject)r["result"];
            switch (defect)
            {
                case "missing-total": result.Remove("count_total"); break;
                case "missing-lost": result.Remove("count_lost"); break;
                case "negative-total": result["count_total"] = -1; break;
                case "overflow-total": result["count_total"] = 4294967296L; break;
                case "lost-exceeds-total": result["count_lost"] = 101; break;
                case "zero-total-with-entries": result["count_total"] = 0; break;
                case "all-lost-with-entries": result["count_lost"] = 100; break;
                case "missing-entries": result.Remove("entries"); break;
                case "null-entries": result["entries"] = null; break;
                case "null-entry": result["entries"] = new JArray(JValue.CreateNull()); break;
                case "null-raw": result["entries"][0]["raw"] = null; break;
                case "too-many-entries":
                    result["entries"] = new JArray(Enumerable.Range(0, 21).Select(i => new JObject { ["raw"] = "entry-" + i }));
                    break;
                case "missing-result": r.Remove("result"); break;
            }
            using (var s = new Session(this, (p, ct) => Task.FromResult(r)))
                Assert.ThrowsAsync(exception, () => s.Handler.RetrieveAllAsync());
        }

        [Test]
        public void RetrieveAllAsync_PreCanceled_DoesNotSendRequest()
        {
            using (var cts = new CancellationTokenSource())
            using (var s = new Session(this, Ring(100, 100, 0)))
            {
                cts.Cancel();
                Assert.ThrowsAsync<OperationCanceledException>(() => s.Handler.RetrieveAllAsync(cancellationToken: cts.Token));
                Assert.That(s.Requests, Is.Empty);
            }
        }

        [Test]
        public async Task RetrieveAllAsync_InFlightCancellation_StopsRequest()
        {
            var entered = new TaskCompletionSource<bool>();
            using (var cts = new CancellationTokenSource())
            using (var s = new Session(this, async (p, ct) =>
            {
                entered.SetResult(true);
                await Task.Delay(Timeout.Infinite, ct);
                return null;
            }))
            {
                var task = s.Handler.RetrieveAllAsync(cancellationToken: cts.Token);
                await entered.Task;
                cts.Cancel();
                try
                {
                    await task;
                    Assert.Fail("The in-flight request was not canceled.");
                }
                catch (OperationCanceledException)
                {
                    Assert.That(task.IsCanceled, Is.True);
                }
                Assert.That(s.Requests.Count, Is.EqualTo(1));
            }
        }

        [Test]
        public void RetrieveAllAsync_CanceledBetweenPages_DoesNotRequestNextPage()
        {
            using (var cts = new CancellationTokenSource())
            {
                var ring = Ring(100, 100, 0);
                using (var s = new Session(this, async (p, ct) =>
                {
                    var r = await ring(p, ct);
                    cts.Cancel();
                    return r;
                }))
                {
                    Assert.CatchAsync<OperationCanceledException>(() => s.Handler.RetrieveAllAsync(cancellationToken: cts.Token));
                    Assert.That(s.Requests.Count, Is.EqualTo(1));
                }
            }
        }

        [Test]
        public void RetrieveAllAsync_RequestFailure_IsNotWrapped()
        {
            var expected = new HttpRequestException("test failure");
            using (var s = new Session(this, (p, ct) => Task.FromException<JObject>(expected)))
                Assert.That(Assert.ThrowsAsync<HttpRequestException>(() => s.Handler.RetrieveAllAsync()), Is.SameAs(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RetrieveAll_SingleThreadContext_DoesNotDeadlockOrWrapExceptions(bool fail)
        {
            var context = new QueuedContext();
            var expected = new HttpRequestException("test failure");
            var ring = Ring(43, 43, 0);
            using (var s = new Session(this, async (p, ct) =>
            {
                await Task.Yield(); // Force the HTTP/request-handler call chain to suspend.
                if (fail) throw expected;
                return await ring(p, ct);
            }))
            using (var finished = new ManualResetEventSlim())
            {
                Exception actual = null;
                int count = -1;
                var thread = new Thread(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(context);
                    try { count = s.Handler.RetrieveAll().Entries.Count; }
                    catch (Exception ex) { actual = ex; }
                    finally { finished.Set(); }
                }) { IsBackground = true };
                thread.Start();
                bool completedWithoutPumping = finished.Wait(TimeSpan.FromSeconds(5));
                // Recover a regression without leaving a blocked foreground thread.
                if (!completedWithoutPumping)
                    for (int i = 0; i < 100 && !finished.IsSet; i++) { context.Drain(); finished.Wait(10); }
                thread.Join(1000);
                Assert.That(completedWithoutPumping, Is.True, "The call required its blocked caller context.");
                if (fail) Assert.That(actual, Is.SameAs(expected));
                else { Assert.That(actual, Is.Null); Assert.That(count, Is.EqualTo(43)); }
            }
        }

        [Test]
        public void ServiceFactory_ExposesHandler()
        {
            using (var s = new Session(this, Ring(0, 0, 0)))
            {
                IApiServiceFactory factory = new ApiStandardServiceFactory();
                Assert.That(factory.GetSyslogHandler(s.RequestHandler), Is.InstanceOf<SyslogHandler>());
            }
        }

        // Independent ring model: occupancy and lost are separate inputs. Unknown IDs
        // are rejected so retrieval cannot rely on unspecified out-of-range behavior.
        private static Func<JObject, CancellationToken, Task<JObject>> Ring(
            uint total, int retained, uint lost, int pageLimit = 20, Func<uint, string> raw = null)
        {
            var ids = Enumerable.Range(0, retained).Select(i => total - (uint)i).ToList();
            return (p, ct) =>
            {
                uint? first = (uint?)p["first"];
                uint count = (uint)p["count"];
                Assert.That(count, Is.InRange(1u, 20u));
                if (first.HasValue)
                {
                    Assert.That(first.Value, Is.Not.Zero);
                    Assert.That(ids, Does.Contain(first.Value), "Requested an ID outside the retained buffer.");
                }
                var selected = ids.Where(id => id <= (first ?? total)).Take(Math.Min((int)count, pageLimit))
                    .Select(id => raw == null ? "entry-" + id : raw(id));
                return Task.FromResult(Response(total, lost, selected));
            };
        }

        private static JObject Response(uint total, uint lost, IEnumerable<string> raw)
            => new JObject
            {
                ["jsonrpc"] = "2.0", ["id"] = "test",
                ["result"] = new JObject
                {
                    ["count_total"] = total, ["count_lost"] = lost,
                    ["entries"] = new JArray(raw.Select(value => new JObject { ["raw"] = value }))
                }
            };

        private sealed class Session : IDisposable
        {
            private readonly HttpClient client;
            public readonly List<JObject> Requests = new List<JObject>();
            public readonly ApiHttpClientRequestHandler RequestHandler;
            public readonly SyslogHandler Handler;
            public Session(Base owner, Func<JObject, CancellationToken, Task<JObject>> browse)
            {
                client = new HttpClient(new ScriptedHttpHandler(async (request, ct) =>
                {
                    var json = JObject.Parse(await request.Content.ReadAsStringAsync());
                    Assert.That((string)json["method"], Is.EqualTo("Syslog.Browse"));
                    var p = (JObject)json["params"];
                    Requests.Add(p);
                    var response = await browse(p, ct);
                    response["id"] = json["id"];
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(response.ToString(Formatting.None, Array.Empty<JsonConverter>())) };
                })) { BaseAddress = new Uri("https://syslog.invalid") };
                RequestHandler = new ApiHttpClientRequestHandler(client, owner.ApiRequestFactory,
                    owner.ApiResponseChecker, owner.ApiRequestSplitter);
                Handler = new SyslogHandler(RequestHandler);
            }
            public void Dispose() => client.Dispose();
        }

        private sealed class ScriptedHttpHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send;
            public ScriptedHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
                => this.send = send;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
                => send(request, ct);
        }

        private sealed class QueuedContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<Action> callbacks = new ConcurrentQueue<Action>();
            public override void Post(SendOrPostCallback callback, object state) => callbacks.Enqueue(() => callback(state));
            public void Drain() { while (callbacks.TryDequeue(out var callback)) callback(); }
        }
    }
}
