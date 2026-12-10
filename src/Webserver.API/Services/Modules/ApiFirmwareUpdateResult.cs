// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Models;
using System;
using System.IO;

namespace Siemens.Simatic.S7.Webserver.API.Services.Modules
{
    /// <summary>
    /// Result of the firmware update of a single module performed by <see cref="IApiFirmwareUpdater.UpdateAllFirmwareAsync"/>
    /// </summary>
    public class ApiFirmwareUpdateResult
    {
        /// <summary>
        /// The module that was updated
        /// </summary>
        public Module Module { get; }

        /// <summary>
        /// The firmware file that was uploaded to the module
        /// </summary>
        public FileInfo FirmwareFile { get; }

        /// <summary>
        /// The ticket of the firmware upload - null if the update failed
        /// </summary>
        public ApiTicket Ticket { get; }

        /// <summary>
        /// The exception that occurred during the update - null if the update succeeded
        /// </summary>
        public Exception Exception { get; }

        /// <summary>
        /// True if the firmware upload has been completed without an exception
        /// </summary>
        public bool Succeeded => Exception == null;

        /// <summary>
        /// Result of the firmware update of a single module
        /// </summary>
        /// <param name="module">The module that was updated</param>
        /// <param name="firmwareFile">The firmware file that was uploaded to the module</param>
        /// <param name="ticket">The ticket of the firmware upload - null if the update failed</param>
        /// <param name="exception">The exception that occurred during the update - null if the update succeeded</param>
        public ApiFirmwareUpdateResult(Module module, FileInfo firmwareFile, ApiTicket ticket, Exception exception)
        {
            Module = module ?? throw new ArgumentNullException(nameof(module));
            FirmwareFile = firmwareFile ?? throw new ArgumentNullException(nameof(firmwareFile));
            Ticket = ticket;
            Exception = exception;
        }

        /// <summary>
        /// Check whether properties match - the firmware file is compared by its full path, the exception by reference
        /// </summary>
        /// <param name="obj"></param>
        /// <returns>Returns true if the results are the same</returns>
        public override bool Equals(object obj)
        {
            return obj is ApiFirmwareUpdateResult result &&
                   Equals(Module, result.Module) &&
                   FirmwareFile.FullName == result.FirmwareFile.FullName &&
                   Equals(Ticket, result.Ticket) &&
                   ReferenceEquals(Exception, result.Exception);
        }

        /// <summary>
        /// GetHashCode for the result
        /// </summary>
        /// <returns>The hash code of the result</returns>
        public override int GetHashCode()
        {
            int hashCode = -1062184343;
            hashCode = hashCode * -1521134295 + Module.Hwid.GetHashCode();
            hashCode = hashCode * -1521134295 + FirmwareFile.FullName.GetHashCode();
            hashCode = hashCode * -1521134295 + (Ticket?.Id?.GetHashCode() ?? 0);
            return hashCode;
        }

        /// <summary>
        /// Human readable summary of the result
        /// </summary>
        /// <returns>Module, firmware file and outcome of the update</returns>
        public override string ToString()
        {
            var outcome = Succeeded ? $"succeeded (ticket {Ticket?.Id})" : $"failed: {Exception.GetType().Name}: {Exception.Message}";
            return $"{Module.Name} (HWID {Module.Hwid}) with '{FirmwareFile.FullName}' {outcome}";
        }
    }
}
