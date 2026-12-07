// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Models.Requests;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    [TestFixture]
    public class CommunicationMethodsTests : Base
    {
        private JObject _request;

        private IApiRequestHandler Handler(string response, IApiRequestFactory factory = null)
        {
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc").Respond(request =>
            {
                _request = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(response)
                };
            });
            return new ApiHttpClientRequestHandler(new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") },
                factory ?? ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
        }

        private class CustomFactory : ApiRequestFactory
        {
            public CustomFactory(Base test) : base(test.ReqIdGenerator, test.RequestParameterChecker) { }

            public override IApiRequest GetCommunicationReadDnsClientSettingsRequest(string jsonRpc = null, string id = null)
                => GetIApiRequest("Communication.ReadDnsClientSettings", id: "custom");
        }

        [Test]
        public void ReadDnsClientSettings_SynchronousCall_UsesFactoryOverride()
        {
            var handler = Handler(ResponseStrings.CommunicationReadDnsClientSettingsDisabled, new CustomFactory(this));
            var response = handler.CommunicationReadDnsClientSettings();
            Assert.Multiple(() =>
            {
                Assert.That((string)_request["id"], Is.EqualTo("custom"));
                Assert.That(response.Result.Host.Configuration, Is.EqualTo("disabled"));
                Assert.That(response.Result.Servers.Addresses, Is.Null);
            });
        }

        [Test]
        public async Task ReadDnsClientSettings_OptionalNamesAndIpv6_ArePreserved()
        {
            var handler = Handler(ResponseStrings.CommunicationReadDnsClientSettingsIpv6);
            var response = await handler.CommunicationReadDnsClientSettingsAsync();
            var expected = new CommunicationDnsClientSettings
            {
                Host = new CommunicationDnsName { Configuration = "disabled" },
                Domain = new CommunicationDnsName { Configuration = "project", Name = "example" },
                Servers = new CommunicationDnsServers
                {
                    Configuration = "remote",
                    Addresses = new[] { new CommunicationDnsAddress { Type = "ipv6", Address = new uint[] { 32, 1, 13, 184, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 } } }
                }
            };
            Assert.Multiple(() =>
            {
                Assert.That((string)_request["method"], Is.EqualTo("Communication.ReadDnsClientSettings"));
                Assert.That(_request["params"], Is.Null);
                Assert.That(response.Id, Is.EqualTo("test"));
                Assert.That(response.JsonRpc, Is.EqualTo("2.0"));
                Assert.That(response.Result, Is.EqualTo(expected));
            });
        }

        [Test]
        public async Task ReadInterfaceSettings_WithSystemIp_DeserializesAllSettings()
        {
            var handler = Handler(ResponseStrings.CommunicationReadInterfaceSettingsSystemIp);
            var response = await handler.CommunicationReadInterfaceSettingsAsync(49);
            var expected = new CommunicationInterfaceSettings
            {
                Name = "X1",
                Type = "ethernet",
                Ethernet = new CommunicationEthernetSettings
                {
                    IsVirtual = false,
                    MacAddress = new uint[] { 1, 2, 3, 4, 5, 6 },
                    StationName = new CommunicationStationName { Encoded = "a", Decoded = "b" },
                    Dhcp = new CommunicationDhcpSettings { Mode = "client_id", ClientId = "client" },
                    Dhcpv6 = new CommunicationDhcpV6Settings { Duid = new uint[] { 1, 2, 3 } },
                    Ports = new[] { new CommunicationEthernetPort { Name = "X1 P1", LinkState = "up", Mode = "100basetxfd", Medium = "copper" } },
                    Addresses = new[] { new CommunicationInterfaceAddress
                    {
                        Type = "ipv4", Configuration = "dhcp", IpAddress = new uint[] { 192, 168, 0, 2 },
                        SubnetMask = new uint[] { 255, 255, 255, 0 }, RouterAddress = new uint[] { 192, 168, 0, 1 }
                    } }
                },
                EthernetSystem = new CommunicationEthernetSystemSettings
                {
                    MacAddress = new uint[] { 0, 0, 94, 0, 1, 0 },
                    Addresses = new[] { new CommunicationSystemAddress
                    {
                        Type = "ipv4", IpAddress = new uint[] { 192, 168, 0, 3 }, SubnetMask = new uint[] { 255, 255, 255, 0 }
                    } }
                }
            };
            Assert.Multiple(() =>
            {
                Assert.That((string)_request["method"], Is.EqualTo("Communication.ReadInterfaceSettings"));
                Assert.That((uint)_request["params"]["hwid"], Is.EqualTo(49));
                Assert.That(response.Result, Is.EqualTo(expected));
            });
        }

        [Test]
        public async Task ReadConnectionResources_OptionalReservationAndProtocol_ArePreserved()
        {
            var handler = Handler(ResponseStrings.CommunicationReadConnectionResources);
            var response = await handler.CommunicationReadConnectionResourcesAsync();
            var expected = new CommunicationConnectionResources
            {
                Maximum = 96,
                Protocols = new[]
                {
                    new CommunicationConnectionProtocol { Type = "opcua_server", Reserved = 0, Used = 5 },
                    new CommunicationConnectionProtocol { Type = "other", Used = 0 }
                }
            };
            Assert.Multiple(() =>
            {
                Assert.That((string)_request["method"], Is.EqualTo("Communication.ReadConnectionResources"));
                Assert.That(_request["params"], Is.Null);
                Assert.That(response.Result, Is.EqualTo(expected));
            });
        }

        [Test]
        public async Task ReadActiveConnections_GatewayWithoutRemote_AndLargeCountersArePreserved()
        {
            var handler = Handler(ResponseStrings.CommunicationReadActiveConnectionsGateway);
            var response = await handler.CommunicationReadActiveConnectionsAsync(new CultureInfo("de-DE"));
            var expected = new CommunicationActiveConnections
            {
                Language = "invalid",
                Entries = new[] { new CommunicationActiveConnection
                {
                    Status = "connected", Type = "adhoc", Protocol = "gateway", LocalId = 1,
                    Gateway = new CommunicationConnectionGateway { Hwid = 49 },
                    Addresses = new CommunicationConnectionAddresses { Local = new CommunicationLocalAddress { Address = new uint[] { 192, 168, 0, 10 }, Port = 80 } },
                    Error = new CommunicationConnectionError { Text = "" },
                    Statistics = new CommunicationConnectionStatistics { ConnectionAttemptsCurrent = 1, ConnectionAttemptsSuccessful = 2, BytesSent = 4294967296, BytesReceived = 3 }
                } }
            };
            Assert.Multiple(() =>
            {
                Assert.That((string)_request["method"], Is.EqualTo("Communication.ReadActiveConnections"));
                Assert.That((string)_request["params"]["language"], Is.EqualTo("de-DE"));
                Assert.That(response.Result, Is.EqualTo(expected));
            });
        }

        [Test]
        public async Task ReadActiveConnections_WithRemoteAddress_DeserializesEndpoint()
        {
            var handler = Handler(ResponseStrings.CommunicationReadActiveConnectionsRemote);
            var response = await handler.CommunicationReadActiveConnectionsAsync(new CultureInfo("en-US"));
            var expected = new CommunicationActiveConnections
            {
                Language = "en-US",
                Entries = new[] { new CommunicationActiveConnection
                {
                    Status = "connected", Type = "configured", Protocol = "s7", LocalId = 1,
                    Addresses = new CommunicationConnectionAddresses
                    {
                        Remote = new CommunicationRemoteAddress { Type = "ipv4", Address = new uint[] { 192, 168, 0, 20 }, Tsap = new uint[] { 83, 55 }, Port = 102 },
                        Local = new CommunicationLocalAddress { Tsap = new uint[] { 1, 2 } }
                    },
                    Error = new CommunicationConnectionError { Text = "Remote network error" },
                    Statistics = new CommunicationConnectionStatistics { ConnectionAttemptsCurrent = 147 }
                } }
            };
            Assert.That(response.Result, Is.EqualTo(expected));
        }

        [Test]
        public void UpdateFirmware_PermissionDenied_PropagatesError()
        {
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.PermissionDenied);
            var handler = new ApiHttpClientRequestHandler(new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") },
                ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await handler.ModulesUpdateFirmwareAsync(49));
        }

        [TestCase(701, ResponseStrings.ModulesUpdateFirmwareNotSupported)]
        [TestCase(702, ResponseStrings.ModulesUpdateFirmwareWrongOperatingMode)]
        [TestCase(703, ResponseStrings.ModulesUpdateFirmwareLimitReached)]
        [TestCase(704, ResponseStrings.ModulesUpdateFirmwareModuleNotAccessible)]
        public void UpdateFirmware_MethodSpecificError_PropagatesCode(int code, string response)
        {
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", response);
            var handler = new ApiHttpClientRequestHandler(new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") },
                ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var exception = Assert.ThrowsAsync<ApiException>(async () => await handler.ModulesUpdateFirmwareAsync(49));
            Assert.That(exception.Message, Does.Contain(code.ToString(CultureInfo.InvariantCulture)));
        }

        [Test]
        public async Task UpdateFirmware_ReturnsTicketAndSendsHwid()
        {
            const string ticket = "NDU2Nzg5MDEyMzQ1Njc4OTAxMjM0";
            var handler = Handler(ResponseStrings.ModulesUpdateFirmwareTicket);
            var response = await handler.ModulesUpdateFirmwareAsync(49);
            Assert.Multiple(() =>
            {
                Assert.That((string)_request["method"], Is.EqualTo("Modules.UpdateFirmware"));
                Assert.That((uint)_request["params"]["hwid"], Is.EqualTo(49));
                Assert.That(response.Result, Is.EqualTo(ticket));
            });
        }

        [TestCase(null, null)]
        [TestCase(ApiPlcRedundancyId.StandardPLC, null)]
        [TestCase(ApiPlcRedundancyId.RedundancyId_1, 1)]
        [TestCase(ApiPlcRedundancyId.RedundancyId_2, 2)]
        public async Task ReadLoadMemoryInformation_Redundancy_SendsOnlyValidParameter(ApiPlcRedundancyId? redundancyId, int? expected)
        {
            var handler = Handler(ResponseStrings.PlcReadLoadMemoryInformationResponse);
            await handler.PlcReadLoadMemoryInformationAsync(redundancyId);
            Assert.That((int?)_request["params"]?["redundancy_id"], Is.EqualTo(expected));
        }

        [Test]
        public void RequestFactory_Methods_CreateExpectedRequests()
        {
            IApiRequestFactory factory = ApiRequestFactory;
            Assert.Multiple(() =>
            {
                Assert.That(factory.GetCommunicationReadDnsClientSettingsRequest(id: "a").Method, Is.EqualTo("Communication.ReadDnsClientSettings"));
                Assert.That(factory.GetCommunicationReadInterfaceSettingsRequest(49).Params["hwid"], Is.EqualTo(49u));
                Assert.That(factory.GetCommunicationReadConnectionResourcesRequest().Method, Is.EqualTo("Communication.ReadConnectionResources"));
                Assert.That(factory.GetCommunicationReadActiveConnectionsRequest(new CultureInfo("en-US")).Params["language"], Is.EqualTo("en-US"));
                Assert.That(factory.GetModulesUpdateFirmwareRequest(50).Params["hwid"], Is.EqualTo(50u));
                Assert.That(factory.GetCommunicationReadDnsClientSettingsRequest(id: "a").Id, Is.EqualTo("a"));
                Assert.Throws<ArgumentNullException>(() => factory.GetCommunicationReadActiveConnectionsRequest(null));
            });
        }
    }
}
