// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Models;
using System;
using System.Linq;

namespace Siemens.Simatic.S7.Webserver.API.Services.Modules
{
    /// <summary>
    /// Settings of a PROFINET interface of the station read by <see cref="IApiStationInfoProvider"/>
    /// </summary>
    public class ApiStationInterfaceInfo
    {
        /// <summary>
        /// The interface module
        /// </summary>
        public Module Module { get; }

        /// <summary>
        /// The settings of the interface (Communication.ReadInterfaceSettings) - null if they could not be read
        /// </summary>
        public CommunicationInterfaceSettings Settings { get; }

        /// <summary>
        /// The exception that occurred while reading the settings - null if they have been read
        /// </summary>
        public Exception Exception { get; }

        /// <summary>
        /// True if the settings have been read without an exception
        /// </summary>
        public bool Succeeded => Exception == null;

        /// <summary>
        /// Settings of a PROFINET interface of the station
        /// </summary>
        /// <param name="module">The interface module</param>
        /// <param name="settings">The settings of the interface - null if they could not be read</param>
        /// <param name="exception">The exception that occurred while reading the settings - null if they have been read</param>
        public ApiStationInterfaceInfo(Module module, CommunicationInterfaceSettings settings, Exception exception)
        {
            Module = module ?? throw new ArgumentNullException(nameof(module));
            Settings = settings;
            Exception = exception;
        }

        /// <summary>
        /// Check whether properties match - the exception is compared by reference
        /// </summary>
        /// <param name="obj"></param>
        /// <returns>Returns true if the infos are the same</returns>
        public override bool Equals(object obj)
        {
            return obj is ApiStationInterfaceInfo info &&
                   Equals(Module, info.Module) &&
                   Equals(Settings, info.Settings) &&
                   ReferenceEquals(Exception, info.Exception);
        }

        /// <summary>
        /// GetHashCode for the info
        /// </summary>
        /// <returns>The hash code of the info</returns>
        public override int GetHashCode()
        {
            return (Module.Hwid, Settings).GetHashCode();
        }

        /// <summary>
        /// Human readable summary of the interface
        /// </summary>
        /// <returns>Interface name, hardware identifier and the IP address or the error</returns>
        public override string ToString()
        {
            if (!Succeeded)
            {
                return $"{Module.Name} (HWID {Module.Hwid}): settings could not be read: {Exception.GetType().Name}: {Exception.Message}";
            }
            var ethernet = Settings?.Ethernet;
            var ipAddresses = (ethernet?.Addresses ?? new CommunicationInterfaceAddress[0])
                .Select(address => address.GetIPAddress())
                .Where(address => address != null)
                .ToList();
            var macAddress = ethernet?.GetMacAddress();
            return $"{Module.Name} (HWID {Module.Hwid}): IP {(ipAddresses.Count == 0 ? "-" : string.Join(", ", ipAddresses))}, MAC {(macAddress == null ? "-" : macAddress.ToString())}";
        }
    }
}
