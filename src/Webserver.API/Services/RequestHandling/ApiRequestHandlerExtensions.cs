// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.RequestHandling
{
    /// <summary>
    /// Extension methods for <see cref="IApiRequestHandler"/>.
    /// </summary>
    public static class ApiRequestHandlerExtensions
    {
        private static readonly TimeSpan DefaultAutoExtendSessionInterval = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Periodically sends Api.Ping requests every 30 seconds until cancellation is requested.
        /// </summary>
        /// <param name="requestHandler">The authenticated request handler to keep active.</param>
        /// <param name="cancellationToken">Token used to stop sending ping requests.</param>
        /// <returns>A task that completes when cancelled or faults if a ping fails.</returns>
        public static Task AutoExtendSessionAsync(
            this IApiRequestHandler requestHandler,
            CancellationToken cancellationToken = default)
            => AutoExtendSessionAsync(requestHandler, DefaultAutoExtendSessionInterval, cancellationToken);

        /// <summary>
        /// Periodically sends Api.Ping requests until cancellation is requested.
        /// </summary>
        /// <param name="requestHandler">The authenticated request handler to keep active.</param>
        /// <param name="interval">The delay between ping requests.</param>
        /// <param name="cancellationToken">Token used to stop sending ping requests.</param>
        /// <returns>A task that completes when cancelled or faults if a ping fails.</returns>
        public static async Task AutoExtendSessionAsync(
            this IApiRequestHandler requestHandler,
            TimeSpan interval,
            CancellationToken cancellationToken = default)
        {
            if (requestHandler == null)
                throw new ArgumentNullException(nameof(requestHandler));
            if (interval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval), "The interval must be greater than zero.");

            while (true)
            {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
                await requestHandler.ApiPingAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
