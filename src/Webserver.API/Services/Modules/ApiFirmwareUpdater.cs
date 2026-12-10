// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.StaticHelpers;
using Siemens.Simatic.S7.Webserver.API.Services.Ticketing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.Modules
{
    /// <summary>
    /// Handler for updating the firmware of a module via Modules.UpdateFirmware and the ticketing endpoint.
    /// </summary>
    /// <remarks>
    /// The updater never changes the operating mode of the PLC. If the module requires e.g. STOP for the update,
    /// bring the PLC into that state yourself before calling the updater - the PLC will otherwise reject the update
    /// (e.g. with error 702 "Wrong operating mode").
    /// </remarks>
    public class ApiFirmwareUpdater : IApiFirmwareUpdater
    {
        private readonly IApiRequestHandler _apiRequestHandler;
        private readonly IApiTicketHandler _apiTicketHandler;
        private readonly ILogger _logger;

        /// <summary>
        /// Handler for updating the firmware of a module via Modules.UpdateFirmware and the ticketing endpoint.
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with</param>
        /// <param name="apiTicketHandler">Handler for the Ticketing Endpoint of the PLC (uploads the file and closes the ticket)</param>
        /// <param name="logger">Logger for the ApiFirmwareUpdater</param>
        public ApiFirmwareUpdater(IApiRequestHandler apiRequestHandler, IApiTicketHandler apiTicketHandler, ILogger logger = null)
        {
            _apiRequestHandler = apiRequestHandler ?? throw new ArgumentNullException(nameof(apiRequestHandler));
            _apiTicketHandler = apiTicketHandler ?? throw new ArgumentNullException(nameof(apiTicketHandler));
            _logger = logger;
        }

        /// <inheritdoc/>
        public async Task<ApiTicket> UpdateFirmwareAsync(uint hwid, string firmwareFilePath, CancellationToken cancellationToken = default)
        {
            if (firmwareFilePath == null)
            {
                throw new ArgumentNullException(nameof(firmwareFilePath));
            }
            // Checked before Modules.UpdateFirmware so that no update ticket is opened for a missing file.
            if (!File.Exists(firmwareFilePath))
            {
                throw new FileNotFoundException($"the given firmware file at {Environment.NewLine}{firmwareFilePath}{Environment.NewLine} has not been found!", firmwareFilePath);
            }
            _logger?.LogDebug($"Initiating firmware update of module with hwid {hwid} using '{firmwareFilePath}'.");
            var ticketId = (await _apiRequestHandler.ModulesUpdateFirmwareAsync(hwid, cancellationToken).ConfigureAwait(false)).Result;
            var ticket = await _apiTicketHandler.HandleUploadAsync(ticketId, firmwareFilePath, cancellationToken).ConfigureAwait(false);
            _logger?.LogDebug($"Firmware upload for module with hwid {hwid} finished with ticket {ticketId}.");
            return ticket;
        }

        /// <inheritdoc/>
        public ApiTicket UpdateFirmware(uint hwid, string firmwareFilePath)
            => Task.Run(() => UpdateFirmwareAsync(hwid, firmwareFilePath)).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public async Task<ApiTicket> UpdateFirmwareAsync(uint hwid, FileInfo firmwareFile, CancellationToken cancellationToken = default)
        {
            if (firmwareFile == null)
            {
                throw new ArgumentNullException(nameof(firmwareFile));
            }
            return await UpdateFirmwareAsync(hwid, firmwareFile.FullName, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public ApiTicket UpdateFirmware(uint hwid, FileInfo firmwareFile)
            => Task.Run(() => UpdateFirmwareAsync(hwid, firmwareFile)).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareAsync(Func<Module, FileInfo> firmwareSelector, CancellationToken cancellationToken = default)
        {
            if (firmwareSelector == null)
            {
                throw new ArgumentNullException(nameof(firmwareSelector));
            }
            return UpdateAllFirmwareCoreAsync((module, ct) => Task.FromResult(firmwareSelector(module)), cancellationToken);
        }

        /// <inheritdoc/>
        public List<ApiFirmwareUpdateResult> UpdateAllFirmware(Func<Module, FileInfo> firmwareSelector)
            => Task.Run(() => UpdateAllFirmwareAsync(firmwareSelector)).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareFromDirectoryAsync(string firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly, CancellationToken cancellationToken = default)
        {
            if (firmwareDirectory == null)
            {
                throw new ArgumentNullException(nameof(firmwareDirectory));
            }
            return UpdateAllFirmwareFromDirectoryAsync(new DirectoryInfo(firmwareDirectory), searchOption, cancellationToken);
        }

        /// <inheritdoc/>
        public List<ApiFirmwareUpdateResult> UpdateAllFirmwareFromDirectory(string firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly)
            => Task.Run(() => UpdateAllFirmwareFromDirectoryAsync(firmwareDirectory, searchOption)).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareFromDirectoryAsync(DirectoryInfo firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly, CancellationToken cancellationToken = default)
        {
            if (firmwareDirectory == null)
            {
                throw new ArgumentNullException(nameof(firmwareDirectory));
            }
            firmwareDirectory.Refresh();
            if (!firmwareDirectory.Exists)
            {
                throw new DirectoryNotFoundException($"The firmware directory '{firmwareDirectory.FullName}' has not been found!");
            }
            var firmwareFiles = firmwareDirectory.GetFiles("*.upd", searchOption);
            return UpdateAllFirmwareCoreAsync((module, ct) => SelectFirmwareFileByOrderNumberAsync(module, firmwareFiles, ct), cancellationToken);
        }

        /// <inheritdoc/>
        public List<ApiFirmwareUpdateResult> UpdateAllFirmwareFromDirectory(DirectoryInfo firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly)
            => Task.Run(() => UpdateAllFirmwareFromDirectoryAsync(firmwareDirectory, searchOption)).GetAwaiter().GetResult();

        private async Task<FileInfo> SelectFirmwareFileByOrderNumberAsync(Module module, FileInfo[] firmwareFiles, CancellationToken cancellationToken)
        {
            string orderNumber;
            try
            {
                var im0 = await _apiRequestHandler.ModulesReadIdentificationMaintenanceAsync<ModulesIdentificationMaintenance_IM0_Data>(
                    module.Hwid, ModulesReadIdentificationMaintenanceType.Actual, cancellationToken).ConfigureAwait(false);
                orderNumber = im0.Result?.Data?.OrderNumber;
            }
            catch (Exception e) when (ApiErrorDetector.IsApiError(e))
            {
                _logger?.LogWarning(e, $"Module {module.Name} with hwid {module.Hwid} is skipped: its order number could not be read.");
                return null;
            }
            var normalizedOrderNumber = NormalizeForMatching(orderNumber);
            if (normalizedOrderNumber.Length == 0)
            {
                _logger?.LogWarning($"Module {module.Name} with hwid {module.Hwid} is skipped: it has no order number.");
                return null;
            }
            var matches = firmwareFiles.Where(file => NormalizeForMatching(file.Name).Contains(normalizedOrderNumber)).ToList();
            if (matches.Count > 1)
            {
                throw new InvalidOperationException($"No firmware update has been initiated since multiple firmware files match the order number '{orderNumber.Trim()}' of module {module.Name} with hwid {module.Hwid}:{Environment.NewLine}{string.Join(Environment.NewLine, matches.Select(file => file.FullName))}");
            }
            if (matches.Count == 0)
            {
                _logger?.LogDebug($"Module {module.Name} with hwid {module.Hwid} is skipped: no firmware file matches order number '{orderNumber.Trim()}'.");
                return null;
            }
            return matches[0];
        }

        private static string NormalizeForMatching(string value)
            => new string((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToUpperInvariant).ToArray());

        private async Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareCoreAsync(Func<Module, CancellationToken, Task<FileInfo>> firmwareSelector, CancellationToken cancellationToken)
        {
            var roots = await new ModulesBrowser(_apiRequestHandler, _logger).BrowseAllModulesAsync(cancellationToken).ConfigureAwait(false);
            var updates = new List<(Module Module, FileInfo File)>();
            foreach (var module in Flatten(roots).Where(module => module.Attributes != null && module.Attributes.Contains(ApiModulesNodeAttribute.FirmwareUpdate)))
            {
                var file = await firmwareSelector(module, cancellationToken).ConfigureAwait(false);
                if (file != null)
                {
                    updates.Add((module, file));
                }
            }
            // OrderBy is stable: browse order is kept, CPUs are moved to the end because they restart after their update.
            updates = updates.OrderBy(update => update.Module.SubType == ApiModulesNodeSubType.Cpu).ToList();
            var missingFiles = updates.Where(update => !File.Exists(update.File.FullName)).Select(update => update.File.FullName).ToList();
            if (missingFiles.Count > 0)
            {
                throw new FileNotFoundException($"No firmware update has been initiated since the following firmware files have not been found:{Environment.NewLine}{string.Join(Environment.NewLine, missingFiles)}", missingFiles[0]);
            }
            var results = new List<ApiFirmwareUpdateResult>();
            foreach (var update in updates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var ticket = await UpdateFirmwareAsync(update.Module.Hwid, update.File, cancellationToken).ConfigureAwait(false);
                    results.Add(new ApiFirmwareUpdateResult(update.Module, update.File, ticket, null));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception e) when (!(e is OutOfMemoryException || e is StackOverflowException || e is ThreadAbortException))
                {
                    _logger?.LogError(e, $"Firmware update of module {update.Module.Name} with hwid {update.Module.Hwid} failed.");
                    results.Add(new ApiFirmwareUpdateResult(update.Module, update.File, null, e));
                }
            }
            return results;
        }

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
