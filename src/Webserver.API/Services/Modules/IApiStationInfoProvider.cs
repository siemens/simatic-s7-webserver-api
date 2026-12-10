// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.Modules
{
    /// <summary>
    /// Read-only provider for an overview of the station of the PLC: the configured modules with their identification (IM0),
    /// the settings of the PROFINET interfaces and the active connections of the CPU.
    /// </summary>
    /// <remarks>
    /// The provider only reports what the PLC knows about its own station - devices of the network that are not part of the station are not included.
    /// Errors reported by the PLC for a single read (e.g. a module without IM0 support or a missing permission) are stored on the affected entry
    /// instead of being thrown: the stored exception is the one thrown by the request handler, i.e. an <see cref="Exceptions.ApiException"/>
    /// or a dedicated exception wrapping it as InnerException (e.g. <see cref="System.UnauthorizedAccessException"/> for "Permission denied").
    /// Other exceptions (e.g. connection errors, cancellation) are thrown.
    /// </remarks>
    public interface IApiStationInfoProvider
    {
        /// <summary>
        /// Browses all modules and reads the actual identification data (IM0) of every module
        /// as well as the settings of every PROFINET interface.
        /// </summary>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The module tree of the station</returns>
        /// <exception cref="Exceptions.ApiException">The PLC responded to browsing the modules with an error (dedicated error codes are thrown as exceptions wrapping the ApiException, e.g. UnauthorizedAccessException)</exception>
        Task<List<ApiStationModuleInfo>> GetModulesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Browses all modules and reads the actual identification data (IM0) of every module
        /// as well as the settings of every PROFINET interface.
        /// </summary>
        /// <returns>The module tree of the station</returns>
        /// <exception cref="Exceptions.ApiException">The PLC responded to browsing the modules with an error (dedicated error codes are thrown as exceptions wrapping the ApiException, e.g. UnauthorizedAccessException)</exception>
        List<ApiStationModuleInfo> GetModules();

        /// <summary>
        /// Browses all modules and reads the settings of every PROFINET interface (without reading identification data).
        /// </summary>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The PROFINET interfaces of the station in browse order</returns>
        /// <exception cref="Exceptions.ApiException">The PLC responded to browsing the modules with an error (dedicated error codes are thrown as exceptions wrapping the ApiException, e.g. UnauthorizedAccessException)</exception>
        Task<List<ApiStationInterfaceInfo>> GetInterfacesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Browses all modules and reads the settings of every PROFINET interface (without reading identification data).
        /// </summary>
        /// <returns>The PROFINET interfaces of the station in browse order</returns>
        /// <exception cref="Exceptions.ApiException">The PLC responded to browsing the modules with an error (dedicated error codes are thrown as exceptions wrapping the ApiException, e.g. UnauthorizedAccessException)</exception>
        List<ApiStationInterfaceInfo> GetInterfaces();

        /// <summary>
        /// Reads the modules (see <see cref="GetModulesAsync"/>) and the active connections of the CPU.
        /// Errors reported by the PLC for browsing the modules or reading the active connections are stored on the result as well.
        /// </summary>
        /// <param name="language">Language of the error texts of the active connections</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The snapshot of the station</returns>
        /// <exception cref="System.ArgumentNullException">language is null</exception>
        Task<ApiStationInfo> GetStationInfoAsync(CultureInfo language, CancellationToken cancellationToken = default);

        /// <summary>
        /// Reads the modules (see <see cref="GetModules"/>) and the active connections of the CPU.
        /// Errors reported by the PLC for browsing the modules or reading the active connections are stored on the result as well.
        /// </summary>
        /// <param name="language">Language of the error texts of the active connections</param>
        /// <returns>The snapshot of the station</returns>
        /// <exception cref="System.ArgumentNullException">language is null</exception>
        ApiStationInfo GetStationInfo(CultureInfo language);
    }
}
