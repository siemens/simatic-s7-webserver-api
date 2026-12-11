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
        /// Retrieves the syslog entries retained in the PLC's ring buffer.
        /// </summary>
        /// <remarks>
        /// Returns entries newest first. Appends during traversal are followed by one ID-aligned
        /// prefix refresh, validating the overlap using Equals. A missing or mismatching anchor,
        /// rollover, or a counter reset that prevents a safe merge causes one full restart,
        /// even if reported counters have not changed. If recovery fails again,
        /// an InvalidOperationException is thrown without returning a partial result.
        /// Completion is established by reaching ID 1, the cumulative counter upper bound,
        /// or a matching anchor-only continuation.
        /// Count_Total is cumulative since startup and can exceed the number of entries
        /// still retained; for example, a total of 14,000 does not mean 14,000 entries
        /// can be retrieved.
        /// Counters describe the initial page of the completed traversal or refresh;
        /// events arriving after that page need not be included.
        /// </remarks>
        /// <param name="redundancyId">(optional) If the target is an S7-1500 R/H system, you can choose if you want to request the syslog of the primary or backup PLC</param>
        /// <param name="cancellationToken">Cancellation token for the operation.</param>
        /// <returns>The aggregated <see cref="ApiPlcSyslog"/> containing all currently available entries.</returns>
        Task<ApiPlcSyslog> RetrieveAllAsync(ApiPlcRedundancyId redundancyId = ApiPlcRedundancyId.StandardPLC, CancellationToken cancellationToken = default);

        /// <summary>
        /// Retrieves the syslog entries retained in the PLC's ring buffer.
        /// </summary>
        /// <remarks>Uses the same ordering and buffer-change policy as <see cref="RetrieveAllAsync"/>.</remarks>
        /// <param name="redundancyId">(optional) If the target is an S7-1500 R/H system, you can choose if you want to request the syslog of the primary or backup PLC</param>
        /// <returns>The aggregated <see cref="ApiPlcSyslog"/> containing all currently available entries.</returns>
        ApiPlcSyslog RetrieveAll(ApiPlcRedundancyId redundancyId = ApiPlcRedundancyId.StandardPLC);
    }
}
