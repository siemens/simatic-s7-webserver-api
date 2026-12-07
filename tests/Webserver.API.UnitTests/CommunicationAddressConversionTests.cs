// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json;
using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Models.Responses;
using System;
using System.Net;
using System.Net.NetworkInformation;

namespace Webserver.API.UnitTests
{
    [TestFixture]
    public class CommunicationAddressConversionTests
    {
        [Test]
        public void InterfaceSettings_AddressesAndMacs_AreConverted()
        {
            var settings = JsonConvert.DeserializeObject<CommunicationInterfaceSettingsResponse>(ResponseStrings.CommunicationReadInterfaceSettingsSystemIp).Result;
            var address = settings.Ethernet.Addresses[0];
            var systemAddress = settings.EthernetSystem.Addresses[0];

            Assert.Multiple(() =>
            {
                Assert.That(address.GetIPAddress(), Is.EqualTo(IPAddress.Parse("192.168.0.2")));
                Assert.That(address.GetSubnetMask(), Is.EqualTo(IPAddress.Parse("255.255.255.0")));
                Assert.That(address.GetRouterAddress(), Is.EqualTo(IPAddress.Parse("192.168.0.1")));
                Assert.That(systemAddress.GetIPAddress(), Is.EqualTo(IPAddress.Parse("192.168.0.3")));
                Assert.That(systemAddress.GetSubnetMask(), Is.EqualTo(IPAddress.Parse("255.255.255.0")));
                Assert.That(settings.Ethernet.GetMacAddress(), Is.EqualTo(PhysicalAddress.Parse("01-02-03-04-05-06")));
                Assert.That(settings.EthernetSystem.GetMacAddress(), Is.EqualTo(PhysicalAddress.Parse("00-00-5E-00-01-00")));
            });
        }

        [Test]
        public void DnsAddress_Ipv6_IsConverted()
        {
            var settings = JsonConvert.DeserializeObject<CommunicationDnsClientSettingsResponse>(ResponseStrings.CommunicationReadDnsClientSettingsIpv6).Result;

            Assert.That(settings.Servers.Addresses[0].GetIPAddress(), Is.EqualTo(IPAddress.Parse("2001:db8::1")));
        }

        [Test]
        public void ConnectionAddresses_RemoteAndLocal_AreConverted()
        {
            var remote = JsonConvert.DeserializeObject<CommunicationActiveConnectionsResponse>(ResponseStrings.CommunicationReadActiveConnectionsRemote).Result.Entries[0].Addresses;
            var gateway = JsonConvert.DeserializeObject<CommunicationActiveConnectionsResponse>(ResponseStrings.CommunicationReadActiveConnectionsGateway).Result.Entries[0].Addresses;

            Assert.Multiple(() =>
            {
                Assert.That(remote.Remote.GetIPAddress(), Is.EqualTo(IPAddress.Parse("192.168.0.20")));
                Assert.That(remote.Local.GetIPAddress(), Is.Null);
                Assert.That(gateway.Local.GetIPAddress(), Is.EqualTo(IPAddress.Parse("192.168.0.10")));
            });
        }

        [Test]
        public void MissingAddress_ReturnsNull()
        {
            Assert.Multiple(() =>
            {
                Assert.That(new CommunicationInterfaceAddress().GetRouterAddress(), Is.Null);
                Assert.That(new CommunicationEthernetSettings().GetMacAddress(), Is.Null);
            });
        }

        [TestCase(new uint[] { 192, 168, 0 })]
        [TestCase(new uint[] { 192, 168, 0, 256 })]
        public void InvalidAddress_Throws(uint[] address)
        {
            Assert.Throws<ArgumentException>(() => new CommunicationDnsAddress { Address = address }.GetIPAddress());
        }
    }
}
