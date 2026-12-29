// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.FileHandling;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Ticketing;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class ApiFileHandlerTests : Base
    {
        private const string TicketId = "dlBvEAfpgSVBfwlU7Py5TsVbmRTq";

        [TestCase("../outside.txt")]
        [TestCase("..\\outside.txt")]
        [TestCase("nested\\../../outside.txt")]
        [TestCase("/outside.txt")]
        [TestCase("\\outside.txt")]
        public void DeployFileAsync_PathOutsideLocalDirectory_ThrowsBeforeCreatingTicket(string resourceName)
        {
            var resource = new ApiFileResource
            {
                PathToLocalDirectory = Path.Combine(Path.GetTempPath(), "upload"),
                Name = resourceName
            };
            var handler = new ApiFileHandler(null, null);

            Assert.ThrowsAsync<IOException>(() => handler.DeployFileAsync(resource));
        }

        [Test]
        public void DeployFileAsync_AbsoluteResourcePath_ThrowsBeforeCreatingTicket()
        {
            var rootDirectory = Path.Combine(Path.GetTempPath(), "upload");
            var resource = new ApiFileResource
            {
                PathToLocalDirectory = rootDirectory,
                Name = Path.Combine(rootDirectory, "file.txt")
            };
            var handler = new ApiFileHandler(null, null);

            Assert.ThrowsAsync<IOException>(() => handler.DeployFileAsync(resource));
        }

        [Test]
        public async Task DataLogs_DownloadAndClearAsync_DownloadsIntoDirectoryAndClosesTicket()
        {
            const string payload = "ts,value\n1,42";
            var tempDir = Path.Combine(Path.GetTempPath(), "s7-datalogs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var closedTickets = 0;

            try
            {
                var requestHandler = CreateDataLogsRequestHandler(payload, () => closedTickets++);
                var ticketHandler = new ApiTicketHandler(requestHandler) { CheckAfterDownload = false };
                var handler = new ApiFileHandler(requestHandler, ticketHandler);

                var downloaded = await handler.DataLogs_DownloadAndClearAsync("DataLogs/MyLog.csv", tempDir);
                var expectedPath = Path.Combine(tempDir, "MyLog.csv");

                Assert.That(downloaded.FullName, Is.EqualTo(expectedPath));
                Assert.That(File.Exists(expectedPath), Is.True);
                Assert.That(File.ReadAllText(expectedPath), Is.EqualTo(payload));
                Assert.That(closedTickets, Is.EqualTo(1));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public async Task DataLogs_DownloadAndClearAsync_OverwriteExistingFile_ReplacesExistingFile()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "s7-datalogs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var expectedPath = Path.Combine(tempDir, "MyLog.csv");
            File.WriteAllText(expectedPath, "old");
            var closedTickets = 0;

            try
            {
                var requestHandler = CreateDataLogsRequestHandler("new", () => closedTickets++);
                var ticketHandler = new ApiTicketHandler(requestHandler) { CheckAfterDownload = false };
                var handler = new ApiFileHandler(requestHandler, ticketHandler);

                var downloaded = await handler.DataLogs_DownloadAndClearAsync("DataLogs/MyLog.csv", tempDir, overwriteExistingFile: true);

                Assert.That(downloaded.FullName, Is.EqualTo(expectedPath));
                Assert.That(File.ReadAllText(expectedPath), Is.EqualTo("new"));
                Assert.That(closedTickets, Is.EqualTo(1));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public async Task DataLogs_DownloadAndClearAsync_NullDownloadDirectory_UsesDirectoryOverloadWithExtractedFileName()
        {
            var requestHandler = CreateDataLogsRequestHandler("ignored", () => { });
            var recordingTicketHandler = new RecordingTicketHandler();
            var handler = new ApiFileHandler(requestHandler, recordingTicketHandler);
            using (var cts = new CancellationTokenSource())
            {
                await handler.DataLogs_DownloadAndClearAsync("DataLogs/MyLog.csv", null, false, cts.Token);

                Assert.That(recordingTicketHandler.FilePathOverloadCalled, Is.False);
                Assert.That(recordingTicketHandler.DirectoryOverloadCalled, Is.True);
                Assert.That(recordingTicketHandler.RecordedTicketId, Is.EqualTo(TicketId));
                Assert.That(recordingTicketHandler.RecordedDirectory, Is.Null);
                Assert.That(recordingTicketHandler.RecordedFileName, Is.EqualTo("MyLog.csv"));
                Assert.That(recordingTicketHandler.RecordedFileExtension, Is.EqualTo(""));
                Assert.That(recordingTicketHandler.RecordedOverwrite, Is.False);
                Assert.That(recordingTicketHandler.RecordedCancellationToken, Is.EqualTo(cts.Token));
            }
        }

        [Test]
        public void DataLogs_DownloadAndClearAsync_NonExistentDirectory_ThrowsBeforeCreatingTicket()
        {
            var nonExistentDir = Path.Combine(Path.GetTempPath(), "s7-datalogs-missing-" + Guid.NewGuid().ToString("N"));
            var handler = new ApiFileHandler(null, null);

            Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
                handler.DataLogs_DownloadAndClearAsync("DataLogs/MyLog.csv", nonExistentDir));
        }

        private ApiHttpClientRequestHandler CreateDataLogsRequestHandler(string payload, Action onCloseTicket)
        {
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/ticket?id={TicketId}")
                .Respond(_ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes(payload))
                });
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc").Respond(request =>
            {
                var body = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                var method = (string)body["method"];
                string response;
                switch (method)
                {
                    case "DataLogs.DownloadAndClear":
                        response = ResponseStrings.TicketResponse;
                        break;
                    case "Api.CloseTicket":
                        onCloseTicket();
                        response = ResponseStrings.TrueOnSuccess;
                        break;
                    default:
                        throw new InvalidOperationException("Unexpected API method: " + method);
                }
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(response, Encoding.UTF8, "application/json")
                };
            });

            var client = new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") };
            return new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
        }

        private sealed class RecordingTicketHandler : IApiTicketHandler
        {
            public bool CheckAfterDownload { get; set; }
            public bool CheckAfterUpload { get; set; }

            public bool FilePathOverloadCalled { get; private set; }
            public bool DirectoryOverloadCalled { get; private set; }
            public string RecordedTicketId { get; private set; }
            public string RecordedDirectory { get; private set; }
            public string RecordedFileName { get; private set; }
            public string RecordedFileExtension { get; private set; }
            public bool RecordedOverwrite { get; private set; }
            public CancellationToken RecordedCancellationToken { get; private set; }

            public Task<ApiTicket> HandleDownloadAsync(string ticketId, string filePath, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
            {
                FilePathOverloadCalled = true;
                throw new InvalidOperationException("Unexpected call to filePath overload of HandleDownloadAsync.");
            }

            public Task<ApiTicket> HandleDownloadAsync(string ticketId, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
            {
                DirectoryOverloadCalled = true;
                RecordedTicketId = ticketId;
                RecordedDirectory = pathToDownloadDirectory;
                RecordedFileName = fileName;
                RecordedFileExtension = fileExtension;
                RecordedOverwrite = overwriteExistingFile;
                RecordedCancellationToken = cancellationToken;
                return Task.FromResult(new ApiTicket { Id = ticketId, File_Downloaded = new FileInfo(fileName ?? "download") });
            }

            public Task<ApiTicket> HandleDownloadAsync(string ticketId, string pathToDownloadDirectory, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, string pathToDownloadDirectory, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(string ticketId, DirectoryInfo pathToDownloadDirectory, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(string ticketId, string filePath, bool overwriteExistingFile) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(string ticketId, FileInfo filePath, bool overwriteExistingFile, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(string ticketId, FileInfo filePath, bool overwriteExistingFile) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, string filePath, bool overwriteExistingFile, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(ApiTicket ticket, string filePath, bool overwriteExistingFile) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, FileInfo filePath, bool overwriteExistingFile, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(ApiTicket ticket, FileInfo filePath, bool overwriteExistingFile) => throw new NotImplementedException();
            public ApiTicket HandleDownload(string ticketId, string pathToDownloadDirectory) => throw new NotImplementedException();
            public ApiTicket HandleDownload(ApiTicket ticket, string pathToDownloadDirectory) => throw new NotImplementedException();
            public ApiTicket HandleDownload(string ticketId, DirectoryInfo pathToDownloadDirectory) => throw new NotImplementedException();
            public ApiTicket HandleDownload(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory) => throw new NotImplementedException();
            public ApiTicket HandleDownload(string ticketId, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(ApiTicket ticket, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(string ticketId, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(string ticketId, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false) => throw new NotImplementedException();
            public Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleDownload(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false) => throw new NotImplementedException();
            public Task<ApiTicket> HandleUploadAsync(string ticketId, string filePath, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleUpload(string ticketId, string filePath) => throw new NotImplementedException();
            public Task<ApiTicket> HandleUploadAsync(ApiTicket ticket, string filePath, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleUpload(ApiTicket ticket, string filePath) => throw new NotImplementedException();
            public Task<ApiTicket> HandleUploadAsync(string ticketId, FileInfo filePath, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleUpload(string ticketId, FileInfo filePath) => throw new NotImplementedException();
            public Task<ApiTicket> HandleUploadAsync(ApiTicket ticket, FileInfo filePath, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public ApiTicket HandleUpload(ApiTicket ticket, FileInfo filePath) => throw new NotImplementedException();
        }
    }
}