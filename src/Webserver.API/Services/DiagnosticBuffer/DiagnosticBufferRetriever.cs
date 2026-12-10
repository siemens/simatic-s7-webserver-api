// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Siemens.Simatic.S7.Webserver.API.Models.ApiDiagnosticBuffer;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.DiagnosticBuffer
{
    /// <summary>
    /// Retrieves all currently available diagnostic buffer entries.
    /// </summary>
    public class DiagnosticBufferRetriever
    {
        private int? ToBeRequested = null;
        private readonly IApiRequestHandler _apiRequestHandler;
        private readonly ILogger _logger;

        /// <summary>
        /// Creates a diagnostic buffer retriever using the provided request handler and logger.
        /// </summary>
        /// <param name="apiRequestHandler">API request handler used for DiagnosticBuffer.Browse requests.</param>
        /// <param name="logger">Logger used to report incomplete fallback responses.</param>
        public DiagnosticBufferRetriever(IApiRequestHandler apiRequestHandler, ILogger logger = null)
        {
            _apiRequestHandler = apiRequestHandler;
            _logger = logger;
        }

        /// <summary>
        /// Retrieves all currently available diagnostic buffer entries.
        /// </summary>
        /// <remarks>
        /// The first request asks for one entry and caches the reported <c>count_max</c>.
        /// If exactly one entry is available, that response is returned; otherwise, a request
        /// for the cached maximum is made. Later calls request the cached maximum directly.
        /// If a full-size response is incomplete and the buffer is below capacity, a small follow-up request attempts to merge
        /// newly arrived entries by matching the first original entry.
        /// At capacity, rollover can replace old entries without changing the count.
        /// In that case, or if the overlap cannot be matched, one full-size fallback request is returned.
        /// An incomplete fallback is returned with its reported count and logged as a warning
        /// when a logger is provided.
        /// </remarks>
        /// <param name="language">Language in which diagnostic texts shall be returned.</param>
        /// <param name="filters">Optional attributes filter for diagnostic buffer entries.</param>
        /// <param name="cancellationToken">Cancellation token for the operation.</param>
        /// <returns>The diagnostic buffer; compare the entry count with <c>count_current</c> to detect a short fallback response.</returns>
        public async Task<ApiDiagnosticBuffer> RetrieveAllAsync(CultureInfo language,
                                                                 ApiDiagnosticBuffer_RequestFilters filters = null,
                                                                 CancellationToken cancellationToken = default)
        {
            ApiDiagnosticBuffer initial = null;
            if (!ToBeRequested.HasValue)
            {
                initial = await BrowseAsync(language, 1, filters, cancellationToken).ConfigureAwait(false);
                ToBeRequested = initial.Count_Max;
                if (initial.Count_Current == 1 && initial.Entries.Count == 1)
                {
                    return initial;
                }
            }

            var complete = await BrowseAsync(language, (uint)ToBeRequested.Value, filters, cancellationToken).ConfigureAwait(false);
            if (complete.Entries.Count == complete.Count_Current)
            {
                return complete;
            }

            var missingCount = complete.Count_Current - complete.Entries.Count;
            if (complete.Count_Current < complete.Count_Max &&
                complete.Entries.Count > 0 && complete.Entries[0].Timestamp != default)
            {
                var recent = await BrowseAsync(language, (uint)missingCount + 1, filters, cancellationToken).ConfigureAwait(false);
                if (recent.Entries.Count == missingCount + 1 &&
                    recent.Entries[missingCount].Equals(complete.Entries[0]) &&
                    recent.Count_Current == complete.Entries.Count + missingCount)
                {
                    recent.Entries.RemoveAt(missingCount);
                    recent.Entries.AddRange(complete.Entries);
                    return recent;
                }
            }

            var fallback = await BrowseAsync(language, (uint)ToBeRequested.Value, filters, cancellationToken).ConfigureAwait(false);
            if (fallback.Entries.Count != fallback.Count_Current)
            {
                _logger?.LogWarning("DiagnosticBuffer.Browse fallback returned {ReturnedCount} entries out of {CurrentCount}.",
                    fallback.Entries.Count, fallback.Count_Current);
            }
            return fallback;
        }

        private async Task<ApiDiagnosticBuffer> BrowseAsync(CultureInfo language, uint count,
            ApiDiagnosticBuffer_RequestFilters filters, CancellationToken cancellationToken)
        {
            var response = await _apiRequestHandler.ApiDiagnosticBufferBrowseAsync(language, count, filters, cancellationToken).ConfigureAwait(false);
            var result = response?.Result ?? throw new InvalidOperationException("DiagnosticBuffer.Browse returned no result.");
            if (result.Count_Current < 0 || result.Count_Max < result.Count_Current)
            {
                throw new InvalidOperationException("DiagnosticBuffer.Browse returned invalid entry counts.");
            }

            result.Entries = result.Entries ?? new List<ApiDiagnosticBuffer_Entry>();
            if (result.Entries.Count > Math.Min((long)count, result.Count_Current))
            {
                throw new InvalidOperationException("DiagnosticBuffer.Browse returned an unexpected number of entries:" +
                    $"{result.Entries.Count} vs: {result.Count_Current}");
            }

            return result;
        }

        /// <summary>
        /// Retrieves all currently available diagnostic buffer entries.
        /// </summary>
        /// <remarks>
        /// The first request asks for one entry and caches the reported <c>count_max</c>.
        /// If exactly one entry is available, that response is returned; otherwise, a request
        /// for the cached maximum is made. Later calls request the cached maximum directly.
        /// Incomplete responses are handled as described by <see cref="RetrieveAllAsync"/>.
        /// </remarks>
        /// <param name="language">Language in which diagnostic texts shall be returned.</param>
        /// <param name="filters">Optional attributes filter for diagnostic buffer entries.</param>
        /// <returns>The diagnostic buffer; compare the entry count with <c>count_current</c> to detect a short fallback response.</returns>
        public ApiDiagnosticBuffer RetrieveAll(CultureInfo language, ApiDiagnosticBuffer_RequestFilters filters = null)
            => Task.Run(() => RetrieveAllAsync(language, filters)).GetAwaiter().GetResult();
    }
}
