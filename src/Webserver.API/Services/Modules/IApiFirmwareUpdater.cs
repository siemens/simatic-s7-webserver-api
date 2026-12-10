// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Models;
using System;
using System.Collections.Generic;
using System.IO;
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
    public interface IApiFirmwareUpdater
    {
        /// <summary>
        /// Checks that the firmware file exists, sends Modules.UpdateFirmware for the given module,
        /// uploads the firmware file with the returned ticket and closes the ticket afterwards (also on failure).
        /// </summary>
        /// <param name="hwid">Hardware identifier of the module to update</param>
        /// <param name="firmwareFilePath">Path to the firmware file to upload</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The ticket of the firmware upload (state completed if the ticket check after the upload is enabled)</returns>
        /// <exception cref="System.ArgumentNullException">firmwareFilePath is null</exception>
        /// <exception cref="FileNotFoundException">No file exists at firmwareFilePath - no update has been initiated</exception>
        Task<ApiTicket> UpdateFirmwareAsync(uint hwid, string firmwareFilePath, CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks that the firmware file exists, sends Modules.UpdateFirmware for the given module,
        /// uploads the firmware file with the returned ticket and closes the ticket afterwards (also on failure).
        /// </summary>
        /// <param name="hwid">Hardware identifier of the module to update</param>
        /// <param name="firmwareFilePath">Path to the firmware file to upload</param>
        /// <returns>The ticket of the firmware upload (state completed if the ticket check after the upload is enabled)</returns>
        /// <exception cref="System.ArgumentNullException">firmwareFilePath is null</exception>
        /// <exception cref="FileNotFoundException">No file exists at firmwareFilePath - no update has been initiated</exception>
        ApiTicket UpdateFirmware(uint hwid, string firmwareFilePath);

        /// <summary>
        /// Checks that the firmware file exists, sends Modules.UpdateFirmware for the given module,
        /// uploads the firmware file with the returned ticket and closes the ticket afterwards (also on failure).
        /// </summary>
        /// <param name="hwid">Hardware identifier of the module to update</param>
        /// <param name="firmwareFile">Firmware file to upload</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The ticket of the firmware upload (state completed if the ticket check after the upload is enabled)</returns>
        /// <exception cref="System.ArgumentNullException">firmwareFile is null</exception>
        /// <exception cref="FileNotFoundException">The firmware file does not exist - no update has been initiated</exception>
        Task<ApiTicket> UpdateFirmwareAsync(uint hwid, FileInfo firmwareFile, CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks that the firmware file exists, sends Modules.UpdateFirmware for the given module,
        /// uploads the firmware file with the returned ticket and closes the ticket afterwards (also on failure).
        /// </summary>
        /// <param name="hwid">Hardware identifier of the module to update</param>
        /// <param name="firmwareFile">Firmware file to upload</param>
        /// <returns>The ticket of the firmware upload (state completed if the ticket check after the upload is enabled)</returns>
        /// <exception cref="System.ArgumentNullException">firmwareFile is null</exception>
        /// <exception cref="FileNotFoundException">The firmware file does not exist - no update has been initiated</exception>
        ApiTicket UpdateFirmware(uint hwid, FileInfo firmwareFile);

        /// <summary>
        /// Browses all modules and updates the firmware of every module for which the <paramref name="firmwareSelector"/> returns a file.
        /// </summary>
        /// <remarks>
        /// The selector is only called for modules that support the firmware update (attribute <see cref="Enums.ApiModulesNodeAttribute.FirmwareUpdate"/>);
        /// return null to skip a module. <br/>
        /// All selected files are checked for existence before the first update is initiated. <br/>
        /// The modules are updated one after another, the CPU(s) last since they restart after their update. <br/>
        /// A failing update does not stop the updates of the remaining modules - check <see cref="ApiFirmwareUpdateResult.Succeeded"/>. <br/>
        /// The operating mode of the PLC is not changed.
        /// </remarks>
        /// <param name="firmwareSelector">Returns the firmware file for a module or null to skip it</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>One result per module that the selector returned a file for, in update order</returns>
        /// <exception cref="System.ArgumentNullException">firmwareSelector is null</exception>
        /// <exception cref="FileNotFoundException">At least one selected firmware file does not exist - no update has been initiated</exception>
        Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareAsync(Func<Module, FileInfo> firmwareSelector, CancellationToken cancellationToken = default);

        /// <summary>
        /// Browses all modules and updates the firmware of every module for which the <paramref name="firmwareSelector"/> returns a file.
        /// </summary>
        /// <remarks>
        /// The selector is only called for modules that support the firmware update (attribute <see cref="Enums.ApiModulesNodeAttribute.FirmwareUpdate"/>);
        /// return null to skip a module. <br/>
        /// All selected files are checked for existence before the first update is initiated. <br/>
        /// The modules are updated one after another, the CPU(s) last since they restart after their update. <br/>
        /// A failing update does not stop the updates of the remaining modules - check <see cref="ApiFirmwareUpdateResult.Succeeded"/>. <br/>
        /// The operating mode of the PLC is not changed.
        /// </remarks>
        /// <param name="firmwareSelector">Returns the firmware file for a module or null to skip it</param>
        /// <returns>One result per module that the selector returned a file for, in update order</returns>
        /// <exception cref="System.ArgumentNullException">firmwareSelector is null</exception>
        /// <exception cref="FileNotFoundException">At least one selected firmware file does not exist - no update has been initiated</exception>
        List<ApiFirmwareUpdateResult> UpdateAllFirmware(Func<Module, FileInfo> firmwareSelector);

        /// <summary>
        /// Browses all modules and updates the firmware of every module for which exactly one firmware file (*.upd) in <paramref name="firmwareDirectory"/>
        /// contains the module's actual order number (read via Modules.ReadIdentificationMaintenance IM0) in its file name.
        /// </summary>
        /// <remarks>
        /// By default only the top level of the directory is searched (see <paramref name="searchOption"/>); matches across all searched directories count. Spaces, dashes and casing are ignored when matching, so "6ES7 518-4AP00-0AB0"
        /// matches e.g. "6ES7518-4AP00-0AB0_V03.01.00.upd". <br/>
        /// Modules without a matching file or whose order number cannot be read are skipped. <br/>
        /// Otherwise behaves like <see cref="UpdateAllFirmwareAsync"/>: files are checked first, CPU(s) are updated last,
        /// a failing update does not stop the remaining ones and the operating mode of the PLC is not changed.
        /// </remarks>
        /// <param name="firmwareDirectory">Directory containing the firmware files</param>
        /// <param name="searchOption">Whether only the top level or also the subdirectories are searched for firmware files</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>One result per module that a firmware file has been found for, in update order</returns>
        /// <exception cref="System.ArgumentNullException">firmwareDirectory is null</exception>
        /// <exception cref="DirectoryNotFoundException">firmwareDirectory does not exist</exception>
        /// <exception cref="InvalidOperationException">Multiple firmware files match the order number of a module - no update has been initiated</exception>
        Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareFromDirectoryAsync(string firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly, CancellationToken cancellationToken = default);

        /// <summary>
        /// Browses all modules and updates the firmware of every module for which exactly one firmware file (*.upd) in <paramref name="firmwareDirectory"/>
        /// contains the module's actual order number (read via Modules.ReadIdentificationMaintenance IM0) in its file name.
        /// </summary>
        /// <remarks>
        /// By default only the top level of the directory is searched (see <paramref name="searchOption"/>); matches across all searched directories count. Spaces, dashes and casing are ignored when matching, so "6ES7 518-4AP00-0AB0"
        /// matches e.g. "6ES7518-4AP00-0AB0_V03.01.00.upd". <br/>
        /// Modules without a matching file or whose order number cannot be read are skipped. <br/>
        /// Otherwise behaves like <see cref="UpdateAllFirmware"/>: files are checked first, CPU(s) are updated last,
        /// a failing update does not stop the remaining ones and the operating mode of the PLC is not changed.
        /// </remarks>
        /// <param name="firmwareDirectory">Directory containing the firmware files</param>
        /// <param name="searchOption">Whether only the top level or also the subdirectories are searched for firmware files</param>
        /// <returns>One result per module that a firmware file has been found for, in update order</returns>
        /// <exception cref="System.ArgumentNullException">firmwareDirectory is null</exception>
        /// <exception cref="DirectoryNotFoundException">firmwareDirectory does not exist</exception>
        /// <exception cref="InvalidOperationException">Multiple firmware files match the order number of a module - no update has been initiated</exception>
        List<ApiFirmwareUpdateResult> UpdateAllFirmwareFromDirectory(string firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly);

        /// <summary>
        /// Browses all modules and updates the firmware of every module for which exactly one firmware file (*.upd) in <paramref name="firmwareDirectory"/>
        /// contains the module's actual order number (read via Modules.ReadIdentificationMaintenance IM0) in its file name.
        /// </summary>
        /// <remarks>
        /// By default only the top level of the directory is searched (see <paramref name="searchOption"/>); matches across all searched directories count. Spaces, dashes and casing are ignored when matching, so "6ES7 518-4AP00-0AB0"
        /// matches e.g. "6ES7518-4AP00-0AB0_V03.01.00.upd". <br/>
        /// Modules without a matching file or whose order number cannot be read are skipped. <br/>
        /// Otherwise behaves like <see cref="UpdateAllFirmwareAsync"/>: files are checked first, CPU(s) are updated last,
        /// a failing update does not stop the remaining ones and the operating mode of the PLC is not changed.
        /// </remarks>
        /// <param name="firmwareDirectory">Directory containing the firmware files</param>
        /// <param name="searchOption">Whether only the top level or also the subdirectories are searched for firmware files</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>One result per module that a firmware file has been found for, in update order</returns>
        /// <exception cref="System.ArgumentNullException">firmwareDirectory is null</exception>
        /// <exception cref="DirectoryNotFoundException">firmwareDirectory does not exist</exception>
        /// <exception cref="InvalidOperationException">Multiple firmware files match the order number of a module - no update has been initiated</exception>
        Task<List<ApiFirmwareUpdateResult>> UpdateAllFirmwareFromDirectoryAsync(DirectoryInfo firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly, CancellationToken cancellationToken = default);

        /// <summary>
        /// Browses all modules and updates the firmware of every module for which exactly one firmware file (*.upd) in <paramref name="firmwareDirectory"/>
        /// contains the module's actual order number (read via Modules.ReadIdentificationMaintenance IM0) in its file name.
        /// </summary>
        /// <remarks>
        /// By default only the top level of the directory is searched (see <paramref name="searchOption"/>); matches across all searched directories count. Spaces, dashes and casing are ignored when matching, so "6ES7 518-4AP00-0AB0"
        /// matches e.g. "6ES7518-4AP00-0AB0_V03.01.00.upd". <br/>
        /// Modules without a matching file or whose order number cannot be read are skipped. <br/>
        /// Otherwise behaves like <see cref="UpdateAllFirmware"/>: files are checked first, CPU(s) are updated last,
        /// a failing update does not stop the remaining ones and the operating mode of the PLC is not changed.
        /// </remarks>
        /// <param name="firmwareDirectory">Directory containing the firmware files</param>
        /// <param name="searchOption">Whether only the top level or also the subdirectories are searched for firmware files</param>
        /// <returns>One result per module that a firmware file has been found for, in update order</returns>
        /// <exception cref="System.ArgumentNullException">firmwareDirectory is null</exception>
        /// <exception cref="DirectoryNotFoundException">firmwareDirectory does not exist</exception>
        /// <exception cref="InvalidOperationException">Multiple firmware files match the order number of a module - no update has been initiated</exception>
        List<ApiFirmwareUpdateResult> UpdateAllFirmwareFromDirectory(DirectoryInfo firmwareDirectory, SearchOption searchOption = SearchOption.TopDirectoryOnly);
    }
}
