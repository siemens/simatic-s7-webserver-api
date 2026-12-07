// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Services.Modules;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Ticketing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    [TestFixture]
    public class ApiFirmwareUpdaterTests : Base
    {
        private const string TicketId = "NDU2Nzg5MDEyMzQ1Njc4OTAxMjM0";

        private List<string> _methods;
        private List<uint> _updatedHwids;
        private JObject _updateRequest;
        private byte[] _uploadedBytes;
        private string _firmwareFile;

        [SetUp]
        public void SetUpFirmwareFile()
        {
            _methods = new List<string>();
            _updatedHwids = new List<uint>();
            _updateRequest = null;
            _uploadedBytes = null;
            _firmwareFile = Path.GetTempFileName();
            File.WriteAllBytes(_firmwareFile, new byte[] { 1, 2, 3, 4 });
        }

        [TearDown]
        public void DeleteFirmwareFile()
        {
            if (File.Exists(_firmwareFile))
            {
                File.Delete(_firmwareFile);
            }
        }

        private ApiFirmwareUpdater CreateUpdater(string updateFirmwareResponse, string browseTicketsResponse, IDictionary<uint, string> updateFirmwareResponsesByHwid = null,
            IDictionary<uint, string> im0ResponsesByHwid = null)
        {
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/ticket?id={TicketId}").Respond(request =>
            {
                _methods.Add("upload");
                _uploadedBytes = request.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc").Respond(request =>
            {
                var body = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                var method = (string)body["method"];
                _methods.Add(method);
                string response;
                switch (method)
                {
                    case "Modules.UpdateFirmware":
                        _updateRequest = body;
                        var hwid = (uint)body["params"]["hwid"];
                        _updatedHwids.Add(hwid);
                        response = updateFirmwareResponsesByHwid != null && updateFirmwareResponsesByHwid.TryGetValue(hwid, out var hwidResponse)
                            ? hwidResponse
                            : updateFirmwareResponse;
                        break;
                    case "Modules.ReadIdentificationMaintenance":
                        response = im0ResponsesByHwid != null && im0ResponsesByHwid.TryGetValue((uint)body["params"]["hwid"], out var im0Response)
                            ? im0Response
                            : ResponseStrings.ModulesUpdateFirmwareModuleNotAccessible;
                        break;
                    case "Modules.Browse":
                        response = body["params"]?["hwid"] == null
                            ? ResponseStrings.ModulesBrowseFirmwareUpdateRootResponse
                            : ResponseStrings.ModulesBrowseFirmwareUpdateCpuChildrenResponse;
                        break;
                    case "Api.BrowseTickets":
                        response = browseTicketsResponse;
                        break;
                    default:
                        response = ResponseStrings.TrueOnSuccess;
                        break;
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
            });
            var requestHandler = new ApiHttpClientRequestHandler(new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") },
                ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            return new ApiFirmwareUpdater(requestHandler, new ApiTicketHandler(requestHandler));
        }

        [Test]
        public async Task UpdateFirmwareAsync_ValidFile_UploadsFileAndClosesTicket()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);

            var ticket = await updater.UpdateFirmwareAsync(49, _firmwareFile);

            Assert.Multiple(() =>
            {
                Assert.That(_methods, Is.EqualTo(new[] { "Modules.UpdateFirmware", "upload", "Api.BrowseTickets", "Api.CloseTicket" }));
                Assert.That((uint)_updateRequest["params"]["hwid"], Is.EqualTo(49u));
                Assert.That(_uploadedBytes, Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
                Assert.That(ticket.Id, Is.EqualTo(TicketId));
                Assert.That(ticket.State, Is.EqualTo(ApiTicketState.Completed));
                Assert.That(ticket.Provider, Is.EqualTo(ApiTicketProvider.Modules_UpdateFirmware));
            });
        }

        [Test]
        public void UpdateFirmware_SynchronousFileInfo_UploadsFile()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);

            var ticket = updater.UpdateFirmware(49, new FileInfo(_firmwareFile));

            Assert.Multiple(() =>
            {
                Assert.That(_uploadedBytes, Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
                Assert.That(ticket.State, Is.EqualTo(ApiTicketState.Completed));
            });
        }

        [Test]
        public void UpdateFirmwareAsync_TicketFailed_ThrowsAndStillClosesTicket()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketFailed);

            Assert.ThrowsAsync<ApiTicketNotInCompletedStateException>(async () => await updater.UpdateFirmwareAsync(49, _firmwareFile));
            Assert.That(_methods, Does.Contain("Api.CloseTicket"));
        }

        [Test]
        public void UpdateFirmwareAsync_MissingFile_ThrowsWithoutInitiatingUpdate()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);
            File.Delete(_firmwareFile);

            Assert.ThrowsAsync<FileNotFoundException>(async () => await updater.UpdateFirmwareAsync(49, _firmwareFile));
            Assert.That(_methods, Is.Empty);
        }

        [Test]
        public void UpdateFirmwareAsync_WrongOperatingMode_PropagatesPlcErrorWithoutUpload()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareWrongOperatingMode, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);

            var exception = Assert.ThrowsAsync<ApiException>(async () => await updater.UpdateFirmwareAsync(49, _firmwareFile));
            Assert.Multiple(() =>
            {
                Assert.That(exception.Message, Does.Contain("702"));
                Assert.That(_methods, Is.EqualTo(new[] { "Modules.UpdateFirmware" }));
            });
        }

        [Test]
        public async Task UpdateAllFirmwareAsync_SupportedModules_UpdatesCpuLastAndSkipsUnsupported()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);
            var selectedHwids = new List<uint>();

            var results = await updater.UpdateAllFirmwareAsync(module => { selectedHwids.Add(module.Hwid); return new FileInfo(_firmwareFile); });

            Assert.Multiple(() =>
            {
                Assert.That(selectedHwids, Is.EqualTo(new uint[] { 49, 50 }));
                Assert.That(_updatedHwids, Is.EqualTo(new uint[] { 50, 49 }));
                Assert.That(results.ConvertAll(result => result.Module.Hwid), Is.EqualTo(new uint[] { 50, 49 }));
                Assert.That(results.TrueForAll(result => result.Succeeded && result.Ticket.State == ApiTicketState.Completed), Is.True);
            });
        }

        [Test]
        public void UpdateAllFirmware_SelectorReturnsNull_SkipsModule()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);

            var results = updater.UpdateAllFirmware(module => module.Hwid == 50 ? null : new FileInfo(_firmwareFile));

            Assert.Multiple(() =>
            {
                Assert.That(_updatedHwids, Is.EqualTo(new uint[] { 49 }));
                Assert.That(results, Has.Count.EqualTo(1));
            });
        }

        [Test]
        public async Task UpdateAllFirmwareAsync_OneModuleFails_ContinuesWithRemainingModules()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted,
                new Dictionary<uint, string> { { 50, ResponseStrings.ModulesUpdateFirmwareModuleNotAccessible } });

            var results = await updater.UpdateAllFirmwareAsync(module => new FileInfo(_firmwareFile));

            Assert.Multiple(() =>
            {
                Assert.That(_updatedHwids, Is.EqualTo(new uint[] { 50, 49 }));
                Assert.That(results[0].Succeeded, Is.False);
                Assert.That(results[0].Ticket, Is.Null);
                Assert.That(results[0].Exception, Is.InstanceOf<ApiException>());
                Assert.That(results[0].Exception.Message, Does.Contain("704"));
                Assert.That(results[1].Succeeded, Is.True);
            });
        }

        [Test]
        public void UpdateAllFirmwareAsync_MissingSelectedFile_ThrowsWithoutInitiatingAnyUpdate()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);
            var missingFile = new FileInfo(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".upd"));

            Assert.ThrowsAsync<FileNotFoundException>(async () =>
                await updater.UpdateAllFirmwareAsync(module => module.Hwid == 49 ? missingFile : new FileInfo(_firmwareFile)));
            Assert.That(_updatedHwids, Is.Empty);
        }

        [Test]
        public void UpdateAllFirmwareAsync_NullSelector_Throws()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);

            Assert.ThrowsAsync<ArgumentNullException>(async () => await updater.UpdateAllFirmwareAsync(null));
            Assert.That(_methods, Is.Empty);
        }

        private static readonly Dictionary<uint, string> Im0ResponsesByHwid = new Dictionary<uint, string>
        {
            { 49, ResponseStrings.ModulesReadIdentificationMaintenanceIm0ResponseActualResponse },
            { 50, ResponseStrings.ModulesReadIdentificationMaintenanceIm0DiModuleActualResponse },
        };

        private static string CreateFirmwareDirectory(params string[] fileNames)
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(directory);
            foreach (var fileName in fileNames)
            {
                File.WriteAllBytes(Path.Combine(directory, fileName), new byte[] { 1, 2, 3, 4 });
            }
            return directory;
        }

        [Test]
        public async Task UpdateAllFirmwareFromDirectoryAsync_FilesMatchingOrderNumbers_UpdatesMatchedModulesCpuLast()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted, im0ResponsesByHwid: Im0ResponsesByHwid);
            var directory = CreateFirmwareDirectory("6ES7518-3AT10-0AB0_V04.02.00.upd", "6es7 521-1bl00-0ab0 V2.3.upd", "6ES7521-1BL00-0AB0_readme.txt", "6ES7522-1BH01-0AB0.upd");
            try
            {
                var results = await updater.UpdateAllFirmwareFromDirectoryAsync(directory);

                Assert.Multiple(() =>
                {
                    Assert.That(_updatedHwids, Is.EqualTo(new uint[] { 50, 49 }));
                    Assert.That(results.ConvertAll(result => result.FirmwareFile.Name), Is.EqualTo(new[] { "6es7 521-1bl00-0ab0 V2.3.upd", "6ES7518-3AT10-0AB0_V04.02.00.upd" }));
                    Assert.That(results.TrueForAll(result => result.Succeeded), Is.True);
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void UpdateAllFirmwareFromDirectoryAsync_MultipleFilesMatchModule_ThrowsWithoutInitiatingAnyUpdate()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted, im0ResponsesByHwid: Im0ResponsesByHwid);
            var directory = CreateFirmwareDirectory("6ES7521-1BL00-0AB0_V2.2.upd", "6ES7521-1BL00-0AB0_V2.3.upd");
            try
            {
                var exception = Assert.ThrowsAsync<InvalidOperationException>(async () => await updater.UpdateAllFirmwareFromDirectoryAsync(directory));
                Assert.Multiple(() =>
                {
                    Assert.That(exception.Message, Does.Contain("6ES7 521-1BL00-0AB0"));
                    Assert.That(_updatedHwids, Is.Empty);
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [TestCase(ResponseStrings.ModulesUpdateFirmwareModuleNotAccessible)]
        [TestCase(ResponseStrings.PermissionDenied)]
        public void UpdateAllFirmwareFromDirectory_OrderNumberNotReadable_SkipsModule(string im0ErrorResponse)
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted,
                im0ResponsesByHwid: new Dictionary<uint, string>
                {
                    { 49, ResponseStrings.ModulesReadIdentificationMaintenanceIm0ResponseActualResponse },
                    { 50, im0ErrorResponse },
                });
            var directory = CreateFirmwareDirectory("6ES7518-3AT10-0AB0.upd", "6ES7521-1BL00-0AB0.upd");
            try
            {
                var results = updater.UpdateAllFirmwareFromDirectory(directory);

                Assert.Multiple(() =>
                {
                    Assert.That(_updatedHwids, Is.EqualTo(new uint[] { 49 }));
                    Assert.That(results, Has.Count.EqualTo(1));
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public async Task UpdateAllFirmwareFromDirectoryAsync_DirectoryInfo_UpdatesMatchedModules()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted, im0ResponsesByHwid: Im0ResponsesByHwid);
            var directory = CreateFirmwareDirectory("6ES7521-1BL00-0AB0.upd");
            try
            {
                var results = await updater.UpdateAllFirmwareFromDirectoryAsync(new DirectoryInfo(directory));

                Assert.Multiple(() =>
                {
                    Assert.That(_updatedHwids, Is.EqualTo(new uint[] { 50 }));
                    Assert.That(results.TrueForAll(result => result.Succeeded), Is.True);
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void UpdateAllFirmwareFromDirectory_AllDirectories_FindsFilesInSubdirectories()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted, im0ResponsesByHwid: Im0ResponsesByHwid);
            var directory = CreateFirmwareDirectory();
            var subdirectory = Directory.CreateDirectory(Path.Combine(directory, "DI"));
            File.WriteAllBytes(Path.Combine(subdirectory.FullName, "6ES7521-1BL00-0AB0.upd"), new byte[] { 1, 2, 3, 4 });
            try
            {
                var topDirectoryResults = updater.UpdateAllFirmwareFromDirectory(directory);
                var allDirectoriesResults = updater.UpdateAllFirmwareFromDirectory(directory, SearchOption.AllDirectories);

                Assert.Multiple(() =>
                {
                    Assert.That(topDirectoryResults, Is.Empty);
                    Assert.That(allDirectoriesResults.ConvertAll(result => result.Module.Hwid), Is.EqualTo(new uint[] { 50 }));
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void UpdateAllFirmwareFromDirectoryAsync_MissingDirectory_Throws()
        {
            var updater = CreateUpdater(ResponseStrings.ModulesUpdateFirmwareTicket, ResponseStrings.ModulesUpdateFirmwareTicketCompleted);

            Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
                await updater.UpdateAllFirmwareFromDirectoryAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())));
            Assert.That(_methods, Is.Empty);
        }
    }
}
