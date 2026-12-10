// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models.ApiSyslog;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.Syslog
{
    /// <summary>
    /// Handler to gather all currently available syslog events from the PLC by repeatedly browsing the ring buffer.
    /// </summary>
    public class SyslogHandler : ISyslogHandler
    {
        // The Syslog.Browse request table specifies a maximum of 20 entries.
        private const uint ChunkSize = 20;
        private readonly IApiRequestHandler _apiRequestHandler;
        private readonly ILogger _logger;

        /// <summary>
        /// Creates a new <see cref="SyslogHandler"/>.
        /// </summary>
        /// <param name="apiRequestHandler">API request handler used for Syslog.Browse requests.</param>
        /// <param name="logger">Optional logger.</param>
        public SyslogHandler(IApiRequestHandler apiRequestHandler, ILogger logger = null)
        {
            _apiRequestHandler = apiRequestHandler ?? throw new ArgumentNullException(nameof(apiRequestHandler));
            _logger = logger;
        }

        /// <summary>
        /// Retrieves the syslog entries retained in the PLC's ring buffer.
        /// </summary>
        /// <remarks>
        /// Entries are returned newest first. Each continuation includes the previous page's
        /// last entry. Short pages with additional entries are followed until ID 1 is reached
        /// or the entries actually received exhaust the upper bound Count_Total - Count_Lost.
        /// An empty initial response succeeds only when that upper bound is zero.
        /// A matching anchor-only continuation establishes the oldest retained boundary.
        /// Count_Total and Count_Lost are cumulative counters, not the current buffer size.
        /// Count_Total can exceed the number of entries still retained; for example, a total
        /// of 14,000 does not mean 14,000 entries can be retrieved.
        /// Appends during traversal are followed by one refresh of the newer prefix. The merge
        /// uses entry IDs and validates the overlapping entry using Equals, without deduplicating messages.
        /// A missing or mismatching anchor, rollover, or a counter reset that prevents
        /// a safe merge causes one full restart, even if reported counters have not changed.
        /// If recovery fails again, an InvalidOperationException is thrown; no partial result is returned.
        /// The returned counters describe the initial page of the completed traversal or refresh,
        /// not events arriving after that page.
        /// </remarks>
        /// <param name="redundancyId">(optional) If the target is an S7-1500 R/H system, you can choose if you want to request the syslog of the primary or backup PLC</param>
        /// <param name="cancellationToken">Cancellation token for the operation.</param>
        /// <returns>The aggregated <see cref="ApiPlcSyslog"/> containing all currently available entries.</returns>
        /// <exception cref="InvalidOperationException">The buffer changed or a response is inconsistent.</exception>
        /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
        public async Task<ApiPlcSyslog> RetrieveAllAsync(ApiPlcRedundancyId redundancyId = ApiPlcRedundancyId.StandardPLC, CancellationToken cancellationToken = default)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await RetrieveSnapshotAsync(redundancyId, cancellationToken).ConfigureAwait(false);
                }
                catch (BufferChangedException ex)
                {
                    if (attempt == 1)
                    {
                        throw new InvalidOperationException(
                            "The syslog buffer changed while it was being retrieved; bounded recovery could not complete. " +
                            ex.Message, ex);
                    }

                    _logger?.LogWarning(ex, "The syslog buffer changed during retrieval. Restarting once.");
                }
            }
        }

        private async Task<ApiPlcSyslog> RetrieveSnapshotAsync(
            ApiPlcRedundancyId redundancyId, CancellationToken cancellationToken)
        {
            ApiPlcSyslog result = null;
            uint? first = null;
            uint latestTotal = 0;
            bool completed = false;

            while(!completed)
            {
                cancellationToken.ThrowIfCancellationRequested();

                uint requestedCount = Math.Min(ChunkSize, first ?? ChunkSize);

                var current = await BrowseAsync(redundancyId, requestedCount, first, cancellationToken).ConfigureAwait(false);
                var entries = current.Entries;
                uint pageFirst = first ?? current.Count_Total;

                if (result == null)
                {
                    result = new ApiPlcSyslog
                    {
                        Count_Total = current.Count_Total,
                        Count_Lost = current.Count_Lost,
                        Entries = new List<ApiPlcSyslog_Entry>()
                    };
                }
                else if (current.Count_Total < latestTotal || current.Count_Lost != result.Count_Lost)
                {
                    throw new BufferChangedException("Syslog counters reset or retained entries were lost.");
                }
                latestTotal = current.Count_Total;

                int skip = first.HasValue ? 1 : 0;
                if (first.HasValue && (entries.Count == 0 ||
                    !entries[0].Equals(result.Entries[result.Entries.Count - 1])))
                {
                    var expectedAnchor = result.Entries[result.Entries.Count - 1].Raw;
                    var returnedAnchor = entries.Count == 0 ? "<empty page>" : entries[0].Raw;
                    throw new BufferChangedException(
                        $"Syslog.Browse did not return the continuation entry at ID {first.Value}. " +
                        $"Initial counters: total={result.Count_Total}, lost={result.Count_Lost}; " +
                        $"current counters: total={current.Count_Total}, lost={current.Count_Lost}. " +
                        $"Expected anchor: {expectedAnchor}; returned anchor: {returnedAnchor}");
                }

                // Lost counts only overwritten entries that were NOT saved to a syslog
                // server. Total - lost is an upper bound, not the current buffer size.
                ulong maximumRetainedCount = (ulong)result.Count_Total - result.Count_Lost;
                if ((ulong)result.Entries.Count + (uint)(entries.Count - skip) > maximumRetainedCount)
                {
                    throw new InvalidOperationException("Syslog.Browse returned more entries than its counters allow.");
                }

                if (entries.Count == skip)
                {
                    if (!first.HasValue && maximumRetainedCount == 0)
                    {
                        completed = true;
                    }
                    else if (entries.Count == 1 && requestedCount > 1)
                    {
                        _logger?.LogInformation(
                            "Syslog.Browse returned only the continuation entry at ID {First}; treating it as the oldest retained entry.", first);
                        completed = true;
                    }
                    else
                    {
                        throw new InvalidOperationException("Syslog.Browse made no progress; completion of the retained buffer could not be established.");
                    }
                }
                else
                {
                    result.Entries.AddRange(entries.Skip(skip));
                    // Re-read the last known entry, not an ID older than the retained buffer.
                    // Only page-sized values are converted; cumulative counters remain uint.
                    first = pageFirst - (uint)(entries.Count - 1);
                    // Reaching the upper bound proves no retained entries can remain;
                    // stopping below it does not prove the oldest boundary was reached.
                    completed = first == 1 || (ulong)result.Entries.Count == maximumRetainedCount;
                }
            }

            return await RefreshAsync(result, latestTotal, redundancyId, cancellationToken).ConfigureAwait(false);
        }

        private async Task<ApiPlcSyslog> RefreshAsync(ApiPlcSyslog original, uint latestTotal,
            ApiPlcRedundancyId redundancyId, CancellationToken cancellationToken)
        {
            if (latestTotal == original.Count_Total)
            {
                return original;
            }

            var current = await BrowseAsync(redundancyId, ChunkSize, null, cancellationToken).ConfigureAwait(false);
            var refreshed = new ApiPlcSyslog
            {
                Count_Total = current.Count_Total,
                Count_Lost = current.Count_Lost,
                Entries = new List<ApiPlcSyslog_Entry>()
            };
            uint pageFirst = current.Count_Total;
            var skip = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (current.Count_Total < latestTotal || current.Count_Lost != original.Count_Lost ||
                    pageFirst < original.Count_Total)
                {
                    throw new BufferChangedException("Syslog counters changed before the prefix could be merged.");
                }
                latestTotal = current.Count_Total;

                if (current.Entries.Count <= skip ||
                    (skip == 1 && !current.Entries[0].Equals(refreshed.Entries[refreshed.Entries.Count - 1])))
                {
                    throw new BufferChangedException("Syslog.Browse did not return the prefix continuation entry.");
                }

                for (var index = skip; index < current.Entries.Count; index++)
                {
                    uint entryId = pageFirst - (uint)index;
                    if (entryId == original.Count_Total)
                    {
                        if (!current.Entries[index].Equals(original.Entries[0]))
                        {
                            throw new BufferChangedException("The syslog prefix overlap no longer matches.");
                        }

                        // Lost does not count overwritten events already forwarded to a server.
                        // Verify the oldest collected ID is still retained before returning a merge.
                        uint oldestId = original.Count_Total - (uint)original.Entries.Count + 1;
                        var oldest = await BrowseAsync(redundancyId, 1, oldestId, cancellationToken).ConfigureAwait(false);
                        if (oldest.Count_Total < latestTotal || oldest.Count_Lost != original.Count_Lost ||
                            oldest.Entries.Count != 1 ||
                            !oldest.Entries[0].Equals(original.Entries[original.Entries.Count - 1]))
                        {
                            throw new BufferChangedException("The oldest syslog entry was overwritten during the refresh.");
                        }

                        refreshed.Entries.AddRange(original.Entries);
                        if ((ulong)refreshed.Entries.Count > (ulong)refreshed.Count_Total - refreshed.Count_Lost)
                        {
                            throw new InvalidOperationException("Syslog.Browse returned more entries than its counters allow.");
                        }
                        return refreshed;
                    }
                    refreshed.Entries.Add(current.Entries[index]);
                }

                pageFirst -= (uint)(current.Entries.Count - 1);
                uint count = Math.Min(ChunkSize, pageFirst - original.Count_Total + 1);
                current = await BrowseAsync(redundancyId, count, pageFirst, cancellationToken).ConfigureAwait(false);
                skip = 1;
            }
        }

        private async Task<ApiPlcSyslog> BrowseAsync(ApiPlcRedundancyId redundancyId,
            uint count, uint? first, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _logger?.LogTrace($"Requesting syslog browse: redundancyId={redundancyId}, count={count}, first={first}");
            ApiPlcSyslog current;
            try
            {
                var response = await _apiRequestHandler.ApiSyslogBrowseAsync(
                    redundancyId, count, first, cancellationToken).ConfigureAwait(false);
                current = response?.Result ?? throw new InvalidOperationException("Syslog.Browse returned no result.");
            }
            catch (ApiInvalidParametersException ex) when (first.HasValue)
            {
                throw new BufferChangedException("The requested syslog continuation ID is no longer available.", ex);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (current.Count_Total < current.Count_Lost || current.Entries == null ||
                current.Entries.Count > count || (uint)current.Entries.Count > (first ?? current.Count_Total) ||
                current.Entries.Any(entry => entry == null || entry.Raw == null))
            {
                throw new InvalidOperationException("Syslog.Browse returned an inconsistent response.");
            }
            return current;
        }

        private sealed class BufferChangedException : InvalidOperationException
        {
            public BufferChangedException(string message, Exception innerException = null)
                : base(message, innerException) { }
        }

        /// <summary>
        /// Retrieves the syslog entries retained in the PLC's ring buffer.
        /// </summary>
        /// <param name="redundancyId">(optional) If the target is an S7-1500 R/H system, you can choose if you want to request the syslog of the primary or backup PLC</param>
        /// <returns>The aggregated <see cref="ApiPlcSyslog"/> containing all currently available entries.</returns>
        /// <remarks>
        /// Uses the same ordering and buffer-change policy as <see cref="RetrieveAllAsync"/>.
        /// Runs the asynchronous call chain on the thread pool to avoid blocking a captured caller context.
        /// </remarks>
        public ApiPlcSyslog RetrieveAll(ApiPlcRedundancyId redundancyId = ApiPlcRedundancyId.StandardPLC)
            => Task.Run(() => RetrieveAllAsync(redundancyId)).GetAwaiter().GetResult();
    }
}
