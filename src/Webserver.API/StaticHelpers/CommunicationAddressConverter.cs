// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using System;
using System.Net;
using System.Net.NetworkInformation;

namespace Siemens.Simatic.S7.Webserver.API.StaticHelpers
{
    /// <summary>
    /// Converts the address arrays (one array element per byte) returned by the Communication.* methods
    /// into <see cref="IPAddress"/> and <see cref="PhysicalAddress"/>.
    /// </summary>
    internal static class CommunicationAddressConverter
    {
        internal static IPAddress ToIPAddress(uint[] address)
        {
            if (address == null)
            {
                return null;
            }
            if (address.Length != 4 && address.Length != 16)
            {
                throw new ArgumentException($"An IP address must have 4 (IPv4) or 16 (IPv6) bytes but had {address.Length}!", nameof(address));
            }
            return new IPAddress(ToBytes(address));
        }

        internal static PhysicalAddress ToPhysicalAddress(uint[] address)
            => address == null ? null : new PhysicalAddress(ToBytes(address));

        private static byte[] ToBytes(uint[] values)
        {
            var bytes = new byte[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] > byte.MaxValue)
                {
                    throw new ArgumentException($"Address byte at index {i} has value {values[i]} which exceeds {byte.MaxValue}!", nameof(values));
                }
                bytes[i] = (byte)values[i];
            }
            return bytes;
        }
    }
}
