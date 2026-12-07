// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json;
using Siemens.Simatic.S7.Webserver.API.StaticHelpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;

namespace Siemens.Simatic.S7.Webserver.API.Models
{
    internal static class CommunicationModelEquality
    {
        internal static bool SequenceEqual<T>(IEnumerable<T> left, IEnumerable<T> right)
            => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right));
    }

    /// <summary>DNS client settings.</summary>
    public class CommunicationDnsClientSettings
    {
        /// <summary>Host name configuration.</summary>
        public CommunicationDnsName Host { get; set; }
        /// <summary>Domain name configuration.</summary>
        public CommunicationDnsName Domain { get; set; }
        /// <summary>DNS server configuration.</summary>
        public CommunicationDnsServers Servers { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationDnsClientSettings other &&
            Equals(Host, other.Host) && Equals(Domain, other.Domain) && Equals(Servers, other.Servers);
        /// <inheritdoc />
        public override int GetHashCode() => (Host, Domain, Servers).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>A DNS host or domain name and its configuration source.</summary>
    public class CommunicationDnsName
    {
        /// <summary>Configured name, when available.</summary>
        public string Name { get; set; }
        /// <summary>Configuration source.</summary>
        public string Configuration { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationDnsName other &&
            Name == other.Name && Configuration == other.Configuration;
        /// <inheritdoc />
        public override int GetHashCode() => (Name, Configuration).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>DNS server addresses and their configuration source.</summary>
    public class CommunicationDnsServers
    {
        /// <summary>Configured server addresses, when available.</summary>
        public CommunicationDnsAddress[] Addresses { get; set; }
        /// <summary>Configuration source.</summary>
        public string Configuration { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationDnsServers other &&
            CommunicationModelEquality.SequenceEqual(Addresses, other.Addresses) && Configuration == other.Configuration;
        /// <inheritdoc />
        public override int GetHashCode() => (SequenceHashCode.GetSequenceHashCode(Addresses), Configuration).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>An IPv4 or IPv6 DNS server address.</summary>
    public class CommunicationDnsAddress
    {
        /// <summary>Address protocol.</summary>
        public string Type { get; set; }
        /// <summary>Address bytes.</summary>
        public uint[] Address { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationDnsAddress other &&
            Type == other.Type && CommunicationModelEquality.SequenceEqual(Address, other.Address);
        /// <inheritdoc />
        public override int GetHashCode() => (Type, SequenceHashCode.GetSequenceHashCode(Address)).GetHashCode();

        /// <summary>Gets the DNS server address.</summary>
        /// <returns>The address or null if not present</returns>
        /// <exception cref="ArgumentException">The address has neither 4 (IPv4) nor 16 (IPv6) bytes or contains values above 255</exception>
        public IPAddress GetIPAddress() => CommunicationAddressConverter.ToIPAddress(Address);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Settings of a communication interface.</summary>
    public class CommunicationInterfaceSettings
    {
        /// <summary>Interface name.</summary>
        public string Name { get; set; }
        /// <summary>Interface type.</summary>
        public string Type { get; set; }
        /// <summary>Ethernet settings, when available.</summary>
        public CommunicationEthernetSettings Ethernet { get; set; }
        /// <summary>System IP settings, when available.</summary>
        [JsonProperty("ethernet_system")]
        public CommunicationEthernetSystemSettings EthernetSystem { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationInterfaceSettings other &&
            Name == other.Name && Type == other.Type && Equals(Ethernet, other.Ethernet) && Equals(EthernetSystem, other.EthernetSystem);
        /// <inheritdoc />
        public override int GetHashCode() => (Name, Type, Ethernet, EthernetSystem).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Ethernet interface settings.</summary>
    public class CommunicationEthernetSettings
    {
        /// <summary>Whether this is a virtual interface.</summary>
        [JsonProperty("is_virtual")]
        public bool IsVirtual { get; set; }
        /// <summary>MAC address bytes.</summary>
        [JsonProperty("mac_address")]
        public uint[] MacAddress { get; set; }
        /// <summary>PROFINET station name.</summary>
        [JsonProperty("station_name")]
        public CommunicationStationName StationName { get; set; }
        /// <summary>IPv4 DHCP settings, when available.</summary>
        public CommunicationDhcpSettings Dhcp { get; set; }
        /// <summary>IPv6 DHCP settings, when available.</summary>
        public CommunicationDhcpV6Settings Dhcpv6 { get; set; }
        /// <summary>Port information, when available.</summary>
        public CommunicationEthernetPort[] Ports { get; set; }
        /// <summary>Interface addresses.</summary>
        public CommunicationInterfaceAddress[] Addresses { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationEthernetSettings other &&
            IsVirtual == other.IsVirtual && CommunicationModelEquality.SequenceEqual(MacAddress, other.MacAddress) &&
            Equals(StationName, other.StationName) && Equals(Dhcp, other.Dhcp) && Equals(Dhcpv6, other.Dhcpv6) &&
            CommunicationModelEquality.SequenceEqual(Ports, other.Ports) && CommunicationModelEquality.SequenceEqual(Addresses, other.Addresses);
        /// <inheritdoc />
        public override int GetHashCode() => (IsVirtual, SequenceHashCode.GetSequenceHashCode(MacAddress), StationName, Dhcp, Dhcpv6,
            SequenceHashCode.GetSequenceHashCode(Ports), SequenceHashCode.GetSequenceHashCode(Addresses)).GetHashCode();

        /// <summary>Gets the MAC address of the interface.</summary>
        /// <returns>The MAC address or null if not present</returns>
        /// <exception cref="ArgumentException">The MAC address contains values above 255</exception>
        public PhysicalAddress GetMacAddress() => CommunicationAddressConverter.ToPhysicalAddress(MacAddress);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Encoded and decoded PROFINET station name.</summary>
    public class CommunicationStationName
    {
        /// <summary>Encoded station name.</summary>
        public string Encoded { get; set; }
        /// <summary>Decoded station name.</summary>
        public string Decoded { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationStationName other &&
            Encoded == other.Encoded && Decoded == other.Decoded;
        /// <inheritdoc />
        public override int GetHashCode() => (Encoded, Decoded).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>IPv4 DHCP configuration.</summary>
    public class CommunicationDhcpSettings
    {
        /// <summary>DHCP client identification mode.</summary>
        public string Mode { get; set; }
        /// <summary>DHCP client identifier, when available.</summary>
        [JsonProperty("client_id")]
        public string ClientId { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationDhcpSettings other &&
            Mode == other.Mode && ClientId == other.ClientId;
        /// <inheritdoc />
        public override int GetHashCode() => (Mode, ClientId).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>IPv6 DHCP configuration.</summary>
    public class CommunicationDhcpV6Settings
    {
        /// <summary>DHCP unique identifier bytes.</summary>
        public uint[] Duid { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationDhcpV6Settings other &&
            CommunicationModelEquality.SequenceEqual(Duid, other.Duid);
        /// <inheritdoc />
        public override int GetHashCode() => SequenceHashCode.GetSequenceHashCode(Duid);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>PROFINET port information.</summary>
    public class CommunicationEthernetPort
    {
        /// <summary>Port name.</summary>
        public string Name { get; set; }
        /// <summary>Link state.</summary>
        [JsonProperty("link_state")]
        public string LinkState { get; set; }
        /// <summary>Port mode.</summary>
        public string Mode { get; set; }
        /// <summary>Connection medium.</summary>
        public string Medium { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationEthernetPort other &&
            Name == other.Name && LinkState == other.LinkState && Mode == other.Mode && Medium == other.Medium;
        /// <inheritdoc />
        public override int GetHashCode() => (Name, LinkState, Mode, Medium).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>An interface address.</summary>
    public class CommunicationInterfaceAddress
    {
        /// <summary>Address protocol.</summary>
        public string Type { get; set; }
        /// <summary>Configuration source.</summary>
        public string Configuration { get; set; }
        /// <summary>IP address bytes.</summary>
        [JsonProperty("ip_address")]
        public uint[] IpAddress { get; set; }
        /// <summary>Subnet mask bytes, when available.</summary>
        [JsonProperty("subnet_mask")]
        public uint[] SubnetMask { get; set; }
        /// <summary>Default router address bytes, when available.</summary>
        [JsonProperty("router_address")]
        public uint[] RouterAddress { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationInterfaceAddress other &&
            Type == other.Type && Configuration == other.Configuration &&
            CommunicationModelEquality.SequenceEqual(IpAddress, other.IpAddress) &&
            CommunicationModelEquality.SequenceEqual(SubnetMask, other.SubnetMask) &&
            CommunicationModelEquality.SequenceEqual(RouterAddress, other.RouterAddress);
        /// <inheritdoc />
        public override int GetHashCode() => (Type, Configuration, SequenceHashCode.GetSequenceHashCode(IpAddress),
            SequenceHashCode.GetSequenceHashCode(SubnetMask), SequenceHashCode.GetSequenceHashCode(RouterAddress)).GetHashCode();

        /// <summary>Gets the IP address.</summary>
        /// <returns>The address or null if not present</returns>
        /// <exception cref="ArgumentException">The address has neither 4 (IPv4) nor 16 (IPv6) bytes or contains values above 255</exception>
        public IPAddress GetIPAddress() => CommunicationAddressConverter.ToIPAddress(IpAddress);

        /// <summary>Gets the subnet mask.</summary>
        /// <returns>The subnet mask or null if not present</returns>
        /// <exception cref="ArgumentException">The subnet mask has neither 4 nor 16 bytes or contains values above 255</exception>
        public IPAddress GetSubnetMask() => CommunicationAddressConverter.ToIPAddress(SubnetMask);

        /// <summary>Gets the default router address.</summary>
        /// <returns>The router address or null if not present</returns>
        /// <exception cref="ArgumentException">The router address has neither 4 nor 16 bytes or contains values above 255</exception>
        public IPAddress GetRouterAddress() => CommunicationAddressConverter.ToIPAddress(RouterAddress);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>System IP settings for a redundant system.</summary>
    public class CommunicationEthernetSystemSettings
    {
        /// <summary>MAC address bytes.</summary>
        [JsonProperty("mac_address")]
        public uint[] MacAddress { get; set; }
        /// <summary>System IP addresses.</summary>
        public CommunicationSystemAddress[] Addresses { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationEthernetSystemSettings other &&
            CommunicationModelEquality.SequenceEqual(MacAddress, other.MacAddress) &&
            CommunicationModelEquality.SequenceEqual(Addresses, other.Addresses);
        /// <inheritdoc />
        public override int GetHashCode() => (SequenceHashCode.GetSequenceHashCode(MacAddress),
            SequenceHashCode.GetSequenceHashCode(Addresses)).GetHashCode();

        /// <summary>Gets the system MAC address.</summary>
        /// <returns>The MAC address or null if not present</returns>
        /// <exception cref="ArgumentException">The MAC address contains values above 255</exception>
        public PhysicalAddress GetMacAddress() => CommunicationAddressConverter.ToPhysicalAddress(MacAddress);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>A system IP address.</summary>
    public class CommunicationSystemAddress
    {
        /// <summary>Address protocol.</summary>
        public string Type { get; set; }
        /// <summary>IP address bytes.</summary>
        [JsonProperty("ip_address")]
        public uint[] IpAddress { get; set; }
        /// <summary>Subnet mask bytes, when available.</summary>
        [JsonProperty("subnet_mask")]
        public uint[] SubnetMask { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationSystemAddress other &&
            Type == other.Type && CommunicationModelEquality.SequenceEqual(IpAddress, other.IpAddress) &&
            CommunicationModelEquality.SequenceEqual(SubnetMask, other.SubnetMask);
        /// <inheritdoc />
        public override int GetHashCode() => (Type, SequenceHashCode.GetSequenceHashCode(IpAddress),
            SequenceHashCode.GetSequenceHashCode(SubnetMask)).GetHashCode();

        /// <summary>Gets the system IP address.</summary>
        /// <returns>The address or null if not present</returns>
        /// <exception cref="ArgumentException">The address has neither 4 (IPv4) nor 16 (IPv6) bytes or contains values above 255</exception>
        public IPAddress GetIPAddress() => CommunicationAddressConverter.ToIPAddress(IpAddress);

        /// <summary>Gets the system subnet mask.</summary>
        /// <returns>The subnet mask or null if not present</returns>
        /// <exception cref="ArgumentException">The subnet mask has neither 4 nor 16 bytes or contains values above 255</exception>
        public IPAddress GetSubnetMask() => CommunicationAddressConverter.ToIPAddress(SubnetMask);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>CPU connection resource usage.</summary>
    public class CommunicationConnectionResources
    {
        /// <summary>Maximum number of connection resources.</summary>
        public uint Maximum { get; set; }
        /// <summary>Resource usage per protocol.</summary>
        public CommunicationConnectionProtocol[] Protocols { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationConnectionResources other &&
            Maximum == other.Maximum && CommunicationModelEquality.SequenceEqual(Protocols, other.Protocols);
        /// <inheritdoc />
        public override int GetHashCode() => (Maximum, SequenceHashCode.GetSequenceHashCode(Protocols)).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Connection resource usage for a protocol.</summary>
    public class CommunicationConnectionProtocol
    {
        /// <summary>Protocol type.</summary>
        public string Type { get; set; }
        /// <summary>Reserved resources, when available.</summary>
        public uint? Reserved { get; set; }
        /// <summary>Used resources.</summary>
        public uint Used { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationConnectionProtocol other &&
            Type == other.Type && Reserved == other.Reserved && Used == other.Used;
        /// <inheritdoc />
        public override int GetHashCode() => (Type, Reserved, Used).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Active connections and the language used for their error texts.</summary>
    public class CommunicationActiveConnections
    {
        /// <summary>Connection entries.</summary>
        public CommunicationActiveConnection[] Entries { get; set; }
        /// <summary>Response language, or "invalid".</summary>
        public string Language { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationActiveConnections other &&
            CommunicationModelEquality.SequenceEqual(Entries, other.Entries) && Language == other.Language;
        /// <inheritdoc />
        public override int GetHashCode() => (SequenceHashCode.GetSequenceHashCode(Entries), Language).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Information about an active connection.</summary>
    public class CommunicationActiveConnection
    {
        /// <summary>Connection status.</summary>
        public string Status { get; set; }
        /// <summary>Connection type.</summary>
        public string Type { get; set; }
        /// <summary>Connection protocol.</summary>
        public string Protocol { get; set; }
        /// <summary>Local connection identifier.</summary>
        [JsonProperty("local_id")]
        public uint LocalId { get; set; }
        /// <summary>Gateway, when available.</summary>
        public CommunicationConnectionGateway Gateway { get; set; }
        /// <summary>Connection endpoints.</summary>
        public CommunicationConnectionAddresses Addresses { get; set; }
        /// <summary>Connection error information.</summary>
        public CommunicationConnectionError Error { get; set; }
        /// <summary>Connection statistics.</summary>
        public CommunicationConnectionStatistics Statistics { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationActiveConnection other &&
            Status == other.Status && Type == other.Type && Protocol == other.Protocol && LocalId == other.LocalId &&
            Equals(Gateway, other.Gateway) && Equals(Addresses, other.Addresses) &&
            Equals(Error, other.Error) && Equals(Statistics, other.Statistics);
        /// <inheritdoc />
        public override int GetHashCode() => (Status, Type, Protocol, LocalId, Gateway, Addresses, Error, Statistics).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Connection gateway information.</summary>
    public class CommunicationConnectionGateway
    {
        /// <summary>Gateway hardware identifier.</summary>
        public uint Hwid { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationConnectionGateway other && Hwid == other.Hwid;
        /// <inheritdoc />
        public override int GetHashCode() => Hwid.GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Local and remote connection endpoints.</summary>
    public class CommunicationConnectionAddresses
    {
        /// <summary>Remote endpoint, when available.</summary>
        public CommunicationRemoteAddress Remote { get; set; }
        /// <summary>Local endpoint.</summary>
        public CommunicationLocalAddress Local { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationConnectionAddresses other &&
            Equals(Remote, other.Remote) && Equals(Local, other.Local);
        /// <inheritdoc />
        public override int GetHashCode() => (Remote, Local).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Local endpoint address.</summary>
    public class CommunicationLocalAddress
    {
        /// <summary>TSAP address bytes, when available.</summary>
        public uint[] Tsap { get; set; }
        /// <summary>Address bytes, when available.</summary>
        public uint[] Address { get; set; }
        /// <summary>Port number, when available.</summary>
        public uint? Port { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationLocalAddress other && GetType() == other.GetType() &&
            CommunicationModelEquality.SequenceEqual(Tsap, other.Tsap) &&
            CommunicationModelEquality.SequenceEqual(Address, other.Address) && Port == other.Port;
        /// <inheritdoc />
        public override int GetHashCode() => (SequenceHashCode.GetSequenceHashCode(Tsap),
            SequenceHashCode.GetSequenceHashCode(Address), Port).GetHashCode();

        /// <summary>Gets the IP address of the connection endpoint.</summary>
        /// <returns>The address or null if not present</returns>
        /// <exception cref="ArgumentException">The address has neither 4 (IPv4) nor 16 (IPv6) bytes or contains values above 255</exception>
        public IPAddress GetIPAddress() => CommunicationAddressConverter.ToIPAddress(Address);
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Remote endpoint address.</summary>
    public class CommunicationRemoteAddress : CommunicationLocalAddress
    {
        /// <summary>Remote address type.</summary>
        public string Type { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationRemoteAddress other &&
            base.Equals(other) && Type == other.Type;
        /// <inheritdoc />
        public override int GetHashCode() => (base.GetHashCode(), Type).GetHashCode();
    }

    /// <summary>Connection error information.</summary>
    public class CommunicationConnectionError
    {
        /// <summary>Localized error text.</summary>
        public string Text { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationConnectionError other && Text == other.Text;
        /// <inheritdoc />
        public override int GetHashCode() => Text?.GetHashCode() ?? 0;
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }

    /// <summary>Connection statistics.</summary>
    public class CommunicationConnectionStatistics
    {
        /// <summary>Current connection attempts.</summary>
        [JsonProperty("connection_attempts_current")]
        public ulong ConnectionAttemptsCurrent { get; set; }
        /// <summary>Successful connection attempts.</summary>
        [JsonProperty("connection_attempts_successful")]
        public ulong ConnectionAttemptsSuccessful { get; set; }
        /// <summary>Bytes sent.</summary>
        [JsonProperty("bytes_sent")]
        public ulong BytesSent { get; set; }
        /// <summary>Bytes received.</summary>
        [JsonProperty("bytes_received")]
        public ulong BytesReceived { get; set; }

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is CommunicationConnectionStatistics other &&
            ConnectionAttemptsCurrent == other.ConnectionAttemptsCurrent &&
            ConnectionAttemptsSuccessful == other.ConnectionAttemptsSuccessful &&
            BytesSent == other.BytesSent && BytesReceived == other.BytesReceived;
        /// <inheritdoc />
        public override int GetHashCode() => (ConnectionAttemptsCurrent, ConnectionAttemptsSuccessful, BytesSent, BytesReceived).GetHashCode();
        /// <inheritdoc />
        public override string ToString() => JsonConvert.SerializeObject(this);
    }
}
