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
    /// Snapshot of the station of the PLC read by <see cref="IApiStationInfoProvider.GetStationInfoAsync"/>:
    /// the configured modules (with identification and interface settings) and the active connections of the CPU.
    /// </summary>
    /// <remarks>
    /// Only contains what the PLC knows about its own station - not other devices of the network.
    /// </remarks>
    public class ApiStationInfo
    {
        /// <summary>
        /// The module tree of the station - empty if the modules could not be browsed
        /// </summary>
        public List<ApiStationModuleInfo> Modules { get; }

        /// <summary>
        /// The exception that occurred while browsing the modules - null if they have been browsed
        /// </summary>
        public Exception ModulesException { get; }

        /// <summary>
        /// The active connections of the CPU - null if they could not be read
        /// </summary>
        public CommunicationActiveConnections ActiveConnections { get; }

        /// <summary>
        /// The exception that occurred while reading the active connections - null if they have been read
        /// </summary>
        public Exception ActiveConnectionsException { get; }

        /// <summary>
        /// Snapshot of the station of the PLC
        /// </summary>
        /// <param name="modules">The module tree of the station</param>
        /// <param name="modulesException">The exception that occurred while browsing the modules - null if they have been browsed</param>
        /// <param name="activeConnections">The active connections of the CPU - null if they could not be read</param>
        /// <param name="activeConnectionsException">The exception that occurred while reading the active connections - null if they have been read</param>
        public ApiStationInfo(List<ApiStationModuleInfo> modules, Exception modulesException,
            CommunicationActiveConnections activeConnections, Exception activeConnectionsException)
        {
            Modules = modules ?? new List<ApiStationModuleInfo>();
            ModulesException = modulesException;
            ActiveConnections = activeConnections;
            ActiveConnectionsException = activeConnectionsException;
        }

        /// <summary>
        /// All modules of the station (depth first)
        /// </summary>
        /// <returns>The flattened module tree</returns>
        public IEnumerable<ApiStationModuleInfo> GetAllModules()
            => Modules.SelectMany(module => module.GetSelfAndDescendants());

        /// <summary>
        /// The PROFINET interfaces of the station with their settings
        /// </summary>
        /// <returns>The interface infos of all modules that are PROFINET interfaces</returns>
        public IEnumerable<ApiStationInterfaceInfo> GetInterfaces()
            => GetAllModules().Where(module => module.Interface != null).Select(module => module.Interface);

        /// <summary>
        /// Check whether properties match - the exceptions are compared by reference
        /// </summary>
        /// <param name="obj"></param>
        /// <returns>Returns true if the snapshots are the same</returns>
        public override bool Equals(object obj)
        {
            return obj is ApiStationInfo info &&
                   Modules.SequenceEqual(info.Modules) &&
                   ReferenceEquals(ModulesException, info.ModulesException) &&
                   Equals(ActiveConnections, info.ActiveConnections) &&
                   ReferenceEquals(ActiveConnectionsException, info.ActiveConnectionsException);
        }

        /// <summary>
        /// GetHashCode for the snapshot
        /// </summary>
        /// <returns>The hash code of the snapshot</returns>
        public override int GetHashCode()
        {
            return (Modules.Count, ActiveConnections).GetHashCode();
        }

        /// <summary>
        /// Human readable summary of the station: one line per module (indented by depth) followed by the number of active connections
        /// </summary>
        /// <returns>Summary of the station</returns>
        public override string ToString()
        {
            var lines = new List<string>();
            if (ModulesException != null)
            {
                lines.Add($"Modules could not be browsed: {ModulesException.GetType().Name}: {ModulesException.Message}");
            }
            foreach (var module in Modules)
            {
                AppendModule(lines, module, 0);
            }
            lines.Add(ActiveConnectionsException != null
                ? $"Active connections could not be read: {ActiveConnectionsException.GetType().Name}: {ActiveConnectionsException.Message}"
                : $"Active connections: {ActiveConnections?.Entries?.Length ?? 0}");
            return string.Join(Environment.NewLine, lines);
        }

        private static void AppendModule(List<string> lines, ApiStationModuleInfo module, int depth)
        {
            var indentation = new string(' ', depth * 2);
            lines.Add(indentation + module);
            if (module.Interface != null)
            {
                lines.Add(indentation + "  " + module.Interface);
            }
            foreach (var child in module.Children)
            {
                AppendModule(lines, child, depth + 1);
            }
        }
    }
}
