// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.StaticHelpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    /// Errors reported by the PLC for a single read are stored on the affected entry instead of being thrown (see <see cref="IApiStationInfoProvider"/>).
    /// </remarks>
    public class ApiStationInfoProvider : IApiStationInfoProvider
    {
        private readonly IApiRequestHandler _apiRequestHandler;
        private readonly ILogger _logger;

        /// <summary>
        /// Read-only provider for an overview of the station of the PLC
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with</param>
        /// <param name="logger">Logger for the ApiStationInfoProvider</param>
        public ApiStationInfoProvider(IApiRequestHandler apiRequestHandler, ILogger logger = null)
        {
            _apiRequestHandler = apiRequestHandler ?? throw new ArgumentNullException(nameof(apiRequestHandler));
            _logger = logger;
        }

        /// <inheritdoc/>
        public async Task<List<ApiStationModuleInfo>> GetModulesAsync(CancellationToken cancellationToken = default)
        {
            var roots = await BrowseModulesAsync(cancellationToken).ConfigureAwait(false);
            var result = new List<ApiStationModuleInfo>();
            foreach (var root in roots)
            {
                result.Add(await ReadModuleAsync(root, cancellationToken).ConfigureAwait(false));
            }
            return result;
        }

        /// <inheritdoc/>
        public List<ApiStationModuleInfo> GetModules()
            => Task.Run(() => GetModulesAsync()).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public async Task<List<ApiStationInterfaceInfo>> GetInterfacesAsync(CancellationToken cancellationToken = default)
        {
            var roots = await BrowseModulesAsync(cancellationToken).ConfigureAwait(false);
            var result = new List<ApiStationInterfaceInfo>();
            foreach (var module in Flatten(roots).Where(IsProfinetInterface))
            {
                result.Add(await ReadInterfaceAsync(module, cancellationToken).ConfigureAwait(false));
            }
            return result;
        }

        /// <inheritdoc/>
        public List<ApiStationInterfaceInfo> GetInterfaces()
            => Task.Run(() => GetInterfacesAsync()).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public async Task<ApiStationInfo> GetStationInfoAsync(CultureInfo language, CancellationToken cancellationToken = default)
        {
            if (language == null)
            {
                throw new ArgumentNullException(nameof(language));
            }
            List<ApiStationModuleInfo> modules = null;
            Exception modulesException = null;
            try
            {
                modules = await GetModulesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (ApiErrorDetector.IsApiError(e))
            {
                _logger?.LogWarning(e, "The modules of the station could not be browsed.");
                modulesException = e;
            }
            CommunicationActiveConnections activeConnections = null;
            Exception activeConnectionsException = null;
            try
            {
                activeConnections = (await _apiRequestHandler.CommunicationReadActiveConnectionsAsync(language, cancellationToken).ConfigureAwait(false)).Result;
            }
            catch (Exception e) when (ApiErrorDetector.IsApiError(e))
            {
                _logger?.LogWarning(e, "The active connections could not be read.");
                activeConnectionsException = e;
            }
            return new ApiStationInfo(modules, modulesException, activeConnections, activeConnectionsException);
        }

        /// <inheritdoc/>
        public ApiStationInfo GetStationInfo(CultureInfo language)
            => Task.Run(() => GetStationInfoAsync(language)).GetAwaiter().GetResult();

        private Task<List<Module>> BrowseModulesAsync(CancellationToken cancellationToken)
            => new ModulesBrowser(_apiRequestHandler, _logger).BrowseAllModulesAsync(cancellationToken);

        private async Task<ApiStationModuleInfo> ReadModuleAsync(Module module, CancellationToken cancellationToken)
        {
            ModulesIdentificationMaintenance_IM0_Data identification = null;
            Exception identificationException = null;
            try
            {
                var im0 = await _apiRequestHandler.ModulesReadIdentificationMaintenanceAsync<ModulesIdentificationMaintenance_IM0_Data>(
                    module.Hwid, ModulesReadIdentificationMaintenanceType.Actual, cancellationToken).ConfigureAwait(false);
                identification = im0.Result?.Data;
            }
            catch (Exception e) when (ApiErrorDetector.IsApiError(e))
            {
                _logger?.LogDebug(e, $"The identification data of module {module.Name} with hwid {module.Hwid} could not be read.");
                identificationException = e;
            }
            var interfaceInfo = IsProfinetInterface(module) ? await ReadInterfaceAsync(module, cancellationToken).ConfigureAwait(false) : null;
            var children = new List<ApiStationModuleInfo>();
            foreach (var child in module.Children ?? Enumerable.Empty<Module>())
            {
                children.Add(await ReadModuleAsync(child, cancellationToken).ConfigureAwait(false));
            }
            return new ApiStationModuleInfo(module, identification, identificationException, interfaceInfo, children);
        }

        private async Task<ApiStationInterfaceInfo> ReadInterfaceAsync(Module module, CancellationToken cancellationToken)
        {
            try
            {
                var settings = (await _apiRequestHandler.CommunicationReadInterfaceSettingsAsync(module.Hwid, cancellationToken).ConfigureAwait(false)).Result;
                return new ApiStationInterfaceInfo(module, settings, null);
            }
            catch (Exception e) when (ApiErrorDetector.IsApiError(e))
            {
                _logger?.LogWarning(e, $"The settings of interface {module.Name} with hwid {module.Hwid} could not be read.");
                return new ApiStationInterfaceInfo(module, null, e);
            }
        }

        private static bool IsProfinetInterface(Module module)
            => module.SubType == ApiModulesNodeSubType.ProfinetInterface || module.SubType == ApiModulesNodeSubType.ProfinetInterfaceVirtual;

        private static IEnumerable<Module> Flatten(IEnumerable<Module> modules)
        {
            foreach (var module in modules ?? Enumerable.Empty<Module>())
            {
                yield return module;
                foreach (var child in Flatten(module.Children))
                {
                    yield return child;
                }
            }
        }
    }
}
