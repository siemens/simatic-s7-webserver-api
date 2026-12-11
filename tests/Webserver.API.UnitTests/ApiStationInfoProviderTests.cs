// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Services.Modules;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    [TestFixture]
    public class ApiStationInfoProviderTests : Base
    {
        private List<string> _methods;

        [SetUp]
        public void ResetMethods()
        {
            _methods = new List<string>();
        }

        private ApiStationInfoProvider CreateProvider(string browseRootResponse = ResponseStrings.ModulesBrowseFirmwareUpdateRootResponse,
            string interfaceSettingsResponse = ResponseStrings.CommunicationReadInterfaceSettingsSystemIp,
            string activeConnectionsResponse = ResponseStrings.CommunicationReadActiveConnectionsRemote)
        {
            var im0ResponsesByHwid = new Dictionary<uint, string>
            {
                { 49, ResponseStrings.ModulesReadIdentificationMaintenanceIm0ResponseActualResponse },
                { 50, ResponseStrings.ModulesReadIdentificationMaintenanceIm0DiModuleActualResponse },
            };
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc").Respond(request =>
            {
                var body = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                var method = (string)body["method"];
                _methods.Add(method);
                string response;
                switch (method)
                {
                    case "Modules.Browse":
                        response = body["params"]?["hwid"] == null ? browseRootResponse : ResponseStrings.ModulesBrowseStationInfoCpuChildrenResponse;
                        break;
                    case "Modules.ReadIdentificationMaintenance":
                        response = im0ResponsesByHwid.TryGetValue((uint)body["params"]["hwid"], out var im0Response)
                            ? im0Response
                            : ResponseStrings.ModulesUpdateFirmwareModuleNotAccessible;
                        break;
                    case "Communication.ReadInterfaceSettings":
                        response = interfaceSettingsResponse;
                        break;
                    case "Communication.ReadActiveConnections":
                        response = activeConnectionsResponse;
                        break;
                    default:
                        throw new InvalidOperationException($"Unexpected method {method}");
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
            });
            var requestHandler = new ApiHttpClientRequestHandler(new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") },
                ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            return new ApiStationInfoProvider(requestHandler);
        }

        [Test]
        public async Task GetModulesAsync_ReadsIdentificationAndInterfaceSettings()
        {
            var provider = CreateProvider();

            var modules = await provider.GetModulesAsync();

            var device = modules.Single();
            var cpu = device.Children.Single();
            var profinetInterface = cpu.Children[0];
            var di = cpu.Children[1];
            Assert.Multiple(() =>
            {
                Assert.That(device.Module.Hwid, Is.EqualTo(32u));
                Assert.That(device.Identification, Is.Null);
                Assert.That(device.IdentificationException, Is.InstanceOf<ApiException>());
                Assert.That(cpu.Identification.OrderNumber, Is.EqualTo("6ES7 518-3AT10-0AB0 "));
                Assert.That(cpu.Interface, Is.Null);
                Assert.That(profinetInterface.Module.Hwid, Is.EqualTo(52u));
                Assert.That(profinetInterface.Interface.Settings.Name, Is.EqualTo("X1"));
                Assert.That(profinetInterface.Interface.Succeeded, Is.True);
                Assert.That(di.Identification.SoftwareRevision.Major, Is.EqualTo(2u));
                Assert.That(di.Interface, Is.Null);
                Assert.That(device.GetSelfAndDescendants().Select(module => module.Module.Hwid), Is.EqualTo(new uint[] { 32, 49, 52, 50 }));
            });
        }

        [Test]
        public async Task GetModulesAsync_InterfaceSettingsFail_StoresExceptionOnInterface()
        {
            var provider = CreateProvider(interfaceSettingsResponse: ResponseStrings.PermissionDenied);

            var modules = await provider.GetModulesAsync();

            var interfaceInfo = modules.Single().Children.Single().Children[0].Interface;
            Assert.Multiple(() =>
            {
                Assert.That(interfaceInfo.Settings, Is.Null);
                Assert.That(interfaceInfo.Exception, Is.InstanceOf<UnauthorizedAccessException>().And.InnerException.InstanceOf<ApiException>());
                Assert.That(interfaceInfo.Succeeded, Is.False);
            });
        }

        [Test]
        public async Task GetInterfacesAsync_ReturnsOnlyInterfacesWithoutReadingIdentification()
        {
            var provider = CreateProvider();

            var interfaces = await provider.GetInterfacesAsync();

            Assert.Multiple(() =>
            {
                Assert.That(interfaces.Select(info => info.Module.Hwid), Is.EqualTo(new uint[] { 52 }));
                Assert.That(interfaces[0].Settings.Ethernet.Addresses[0].GetIPAddress().ToString(), Is.EqualTo("192.168.0.2"));
                Assert.That(_methods, Does.Not.Contain("Modules.ReadIdentificationMaintenance"));
            });
        }

        [Test]
        public async Task GetStationInfoAsync_ReadsModulesAndActiveConnections()
        {
            var provider = CreateProvider();

            var stationInfo = await provider.GetStationInfoAsync(new CultureInfo("en-US"));

            Assert.Multiple(() =>
            {
                Assert.That(stationInfo.GetAllModules().Select(module => module.Module.Hwid), Is.EqualTo(new uint[] { 32, 49, 52, 50 }));
                Assert.That(stationInfo.GetInterfaces().Single().Module.Hwid, Is.EqualTo(52u));
                Assert.That(stationInfo.ModulesException, Is.Null);
                Assert.That(stationInfo.ActiveConnections.Entries.Single().Protocol, Is.EqualTo("s7"));
                Assert.That(stationInfo.ActiveConnectionsException, Is.Null);
                Assert.That(stationInfo.ToString(), Does.Contain("6ES7 518-3AT10-0AB0, firmware V4.1.0").And.Contain("IP 192.168.0.2").And.Contain("Active connections: 1"));
            });
        }

        [Test]
        public async Task GetStationInfoAsync_ActiveConnectionsFail_StoresExceptionAndKeepsModules()
        {
            var provider = CreateProvider(activeConnectionsResponse: ResponseStrings.PermissionDenied);

            var stationInfo = await provider.GetStationInfoAsync(new CultureInfo("en-US"));

            Assert.Multiple(() =>
            {
                Assert.That(stationInfo.ActiveConnections, Is.Null);
                Assert.That(stationInfo.ActiveConnectionsException, Is.InstanceOf<UnauthorizedAccessException>());
                Assert.That(stationInfo.GetAllModules().Count(), Is.EqualTo(4));
            });
        }

        [Test]
        public async Task GetStationInfoAsync_BrowseFails_StoresExceptionAndReadsActiveConnections()
        {
            var provider = CreateProvider(browseRootResponse: ResponseStrings.PermissionDenied);

            var stationInfo = await provider.GetStationInfoAsync(new CultureInfo("en-US"));

            Assert.Multiple(() =>
            {
                Assert.That(stationInfo.Modules, Is.Empty);
                Assert.That(stationInfo.ModulesException, Is.InstanceOf<UnauthorizedAccessException>());
                Assert.That(stationInfo.ActiveConnections.Entries, Has.Length.EqualTo(1));
            });
        }

        [Test]
        public void GetModulesAsync_BrowseFails_Throws()
        {
            var provider = CreateProvider(browseRootResponse: ResponseStrings.PermissionDenied);

            Assert.ThrowsAsync<UnauthorizedAccessException>(() => provider.GetModulesAsync());
        }

        [Test]
        public void GetStationInfoAsync_NullLanguage_Throws()
        {
            var provider = CreateProvider();

            Assert.ThrowsAsync<ArgumentNullException>(() => provider.GetStationInfoAsync(null));
            Assert.That(_methods, Is.Empty);
        }
    }
}
