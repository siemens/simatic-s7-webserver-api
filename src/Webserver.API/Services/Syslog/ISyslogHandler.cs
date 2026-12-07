// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Models.ApiSyslog;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.Syslog
{
    /// <summary>
    /// Handler to gather all currently available syslog events from the PLC.
    /// </summary>
    public interface ISyslogHandler
    {
        /// <summary>
        /// Retrieves all currently available syslog events from the PLC-internal ring buffer.
        /// </summary>
        /// <remarks>
        /// Returns entries newest first. Appends during traversal are followed by one ID-aligned
        /// prefix refresh, validating the overlap using Equals. A missing or mismatching anchor,
        /// rollover, or a counter reset that prevents a safe merge causes one full restart,
        /// even if reported counters have not changed. If recovery fails again,
        /// an InvalidOperationException is thrown without returning a partial result.
        /// Completion is established by reaching ID 1 or the cumulative counter upper bound.
        /// An anchor-only continuation fails when the oldest boundary cannot be established.
        /// Counters describe the initial page of the completed traversal or refresh;
        /// events arriving after that page need not be included.
        /// </remarks>
        /// <param name="redundancyId">(optional) If the target is an S7-1500 R/H system, you can choose if you want to request the syslog of the primary or backup PLC</param>
        /// <param name="cancellationToken">Cancellation token for the operation.</param>
        /// <returns>The aggregated <see cref="ApiPlcSyslog"/> containing all currently available entries.</returns>
        Task<ApiPlcSyslog> RetrieveAllAvailableAsync(ApiPlcRedundancyId redundancyId = ApiPlcRedundancyId.StandardPLC, CancellationToken cancellationToken = default);

        /// <summary>
        /// Retrieves all currently available syslog events from the PLC-internal ring buffer.
        /// </summary>
        /// <remarks>Uses the same ordering and buffer-change policy as RetrieveAllAsync.</remarks>
        /// <param name="redundancyId">(optional) If the target is an S7-1500 R/H system, you can choose if you want to request the syslog of the primary or backup PLC</param>
        /// <returns>The aggregated <see cref="ApiPlcSyslog"/> containing all currently available entries.</returns>
        ApiPlcSyslog RetrieveAllAvailable(ApiPlcRedundancyId redundancyId = ApiPlcRedundancyId.StandardPLC);
    }
}
