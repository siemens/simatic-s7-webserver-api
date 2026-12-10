// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Siemens.Simatic.S7.Webserver.API.Services.Modules
{
    /// <summary>
    /// A module of the station with its identification (IM0) and - for PROFINET interfaces - its interface settings,
    /// read by <see cref="IApiStationInfoProvider"/>
    /// </summary>
    public class ApiStationModuleInfo
    {
        /// <summary>
        /// The browsed module
        /// </summary>
        public Module Module { get; }

        /// <summary>
        /// The actual identification data (IM0) of the module, e.g. order number, serial number and firmware version - null if it could not be read
        /// </summary>
        public ModulesIdentificationMaintenance_IM0_Data Identification { get; }

        /// <summary>
        /// The exception that occurred while reading the identification data - null if it has been read
        /// </summary>
        public Exception IdentificationException { get; }

        /// <summary>
        /// The interface settings - null if the module is not a PROFINET interface
        /// </summary>
        public ApiStationInterfaceInfo Interface { get; }

        /// <summary>
        /// The child modules
        /// </summary>
        public List<ApiStationModuleInfo> Children { get; }

        /// <summary>
        /// A module of the station with its identification and interface settings
        /// </summary>
        /// <param name="module">The browsed module</param>
        /// <param name="identification">The actual identification data (IM0) - null if it could not be read</param>
        /// <param name="identificationException">The exception that occurred while reading the identification data - null if it has been read</param>
        /// <param name="interfaceInfo">The interface settings - null if the module is not a PROFINET interface</param>
        /// <param name="children">The child modules</param>
        public ApiStationModuleInfo(Module module, ModulesIdentificationMaintenance_IM0_Data identification, Exception identificationException,
            ApiStationInterfaceInfo interfaceInfo, List<ApiStationModuleInfo> children)
        {
            Module = module ?? throw new ArgumentNullException(nameof(module));
            Identification = identification;
            IdentificationException = identificationException;
            Interface = interfaceInfo;
            Children = children ?? new List<ApiStationModuleInfo>();
        }

        /// <summary>
        /// This module followed by all of its descendants (depth first)
        /// </summary>
        /// <returns>The flattened module tree starting with this module</returns>
        public IEnumerable<ApiStationModuleInfo> GetSelfAndDescendants()
        {
            yield return this;
            foreach (var descendant in Children.SelectMany(child => child.GetSelfAndDescendants()))
            {
                yield return descendant;
            }
        }

        /// <summary>
        /// Check whether properties match - the exception is compared by reference
        /// </summary>
        /// <param name="obj"></param>
        /// <returns>Returns true if the infos are the same</returns>
        public override bool Equals(object obj)
        {
            return obj is ApiStationModuleInfo info &&
                   Equals(Module, info.Module) &&
                   Equals(Identification, info.Identification) &&
                   ReferenceEquals(IdentificationException, info.IdentificationException) &&
                   Equals(Interface, info.Interface) &&
                   Children.SequenceEqual(info.Children);
        }

        /// <summary>
        /// GetHashCode for the info
        /// </summary>
        /// <returns>The hash code of the info</returns>
        public override int GetHashCode()
        {
            return (Module.Hwid, Identification, Interface, Children.Count).GetHashCode();
        }

        /// <summary>
        /// Human readable summary of the module
        /// </summary>
        /// <returns>Module name, hardware identifier, order number and firmware version</returns>
        public override string ToString()
        {
            if (Identification == null)
            {
                return $"{Module.Name} (HWID {Module.Hwid})";
            }
            var firmware = Identification.SoftwareRevision;
            var firmwareText = firmware == null ? "-" : $"{firmware.Type}{firmware.Major}.{firmware.Minor}.{firmware.Patch}";
            return $"{Module.Name} (HWID {Module.Hwid}): {Identification.OrderNumber?.Trim()}, firmware {firmwareText}, serial number {Identification.SerialNumber?.Trim()}";
        }
    }
}
