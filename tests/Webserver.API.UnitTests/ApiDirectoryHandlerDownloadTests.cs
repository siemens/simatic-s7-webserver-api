// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.FileHandling;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Ticketing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    [TestFixture]
    public class ApiDirectoryHandlerDownloadTests : Base
    {
        private string directory;
        private readonly List<string> downloads = new List<string>();
        private int closedTickets;
        private string childName;
        private byte[] content;
        private HttpStatusCode ticketStatus;
        private CancellationTokenSource cancelDuringTicket;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "s7-directory-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            downloads.Clear();
            closedTickets = 0;
            childName = "data.txt";
            content = new byte[0];
            ticketStatus = HttpStatusCode.OK;
            cancelDuringTicket = null;
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }

        private IApiDirectoryHandler CreateHandler()
        {
            const string ticket = "dlBvEAfpgSVBfwlU7Py5TsVbmRTq";
            var mock = new MockHttpMessageHandler();
            mock.When(HttpMethod.Post, $"https://{Ip}/api/ticket?id={ticket}")
                .Respond(_ =>
                {
                    cancelDuringTicket?.Cancel();
                    return new HttpResponseMessage(ticketStatus) { Content = new ByteArrayContent(content) };
                });
            mock.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc").Respond(request =>
            {
                var body = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                string method = (string)body["method"];
                string path = (string)body["params"]?["resource"];
                string response;
                switch (method)
                {
                    case "Files.Browse":
                        var resources = path == "/"
                            ? "[{\"name\":\"root\",\"type\":\"dir\"}]"
                            : path == "/root"
                                ? "[{\"name\":\"nested\",\"type\":\"dir\"},{\"name\":\"empty\",\"type\":\"dir\"}]"
                                : path == "/root/nested"
                                    ? new JArray(new JObject { ["name"] = childName, ["type"] = "file", ["size"] = 0 }).ToString()
                                    : "[]";
                        response = "{\"jsonrpc\":\"2.0\",\"id\":\"test\",\"result\":{\"resources\":" + resources + "}}";
                        break;
                    case "Files.Download":
                        downloads.Add(path);
                        response = ResponseStrings.TicketResponse;
                        break;
                    case "Api.CloseTicket":
                        closedTickets++;
                        response = ResponseStrings.TrueOnSuccess;
                        break;
                    case "Files.CreateDirectory":
                        response = ResponseStrings.TrueOnSuccess;
                        break;
                    default:
                        throw new InvalidOperationException("Unexpected API method: " + method);
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
            });
            var requestHandler = new ApiHttpClientRequestHandler(
                new HttpClient(mock) { BaseAddress = new Uri($"https://{Ip}") },
                ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var ticketHandler = new ApiTicketHandler(requestHandler) { CheckAfterDownload = false };
            return new ApiDirectoryHandler(requestHandler, new ApiFileHandler(requestHandler, ticketHandler));
        }

        [Test]
        public async Task DownloadAsync_Root_DownloadsChildrenIntoDestination()
        {
            content = Encoding.UTF8.GetBytes("payload");
            var handler = CreateHandler();
            await handler.DownloadAsync(new ApiFileResource { Name = "/", Type = ApiFileResourceType.Dir }, directory);

            Assert.That(File.ReadAllText(Path.Combine(directory, "root", "nested", "data.txt")), Is.EqualTo("payload"));
            Assert.That(downloads, Is.EqualTo(new[] { "/root/nested/data.txt" }));
        }

        [Test]
        public async Task DownloadAsync_Directory_BrowsesRecursivelyAndDownloadsEmptyFile()
        {
            var handler = CreateHandler();
            await handler.DownloadAsync(new ApiFileResource { Name = "root", Type = ApiFileResourceType.Dir }, directory);

            Assert.That(downloads, Is.EqualTo(new[] { "/root/nested/data.txt" }));
            Assert.That(File.ReadAllBytes(Path.Combine(directory, "root", "nested", "data.txt")), Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(directory, "root", "empty")), Is.True);
            Assert.That(closedTickets, Is.EqualTo(1));
        }

        [Test]
        public async Task DownloadAsync_ExistingFile_RequiresExplicitOverwrite()
        {
            var handler = CreateHandler();
            var file = Path.Combine(directory, "data.txt");
            File.WriteAllText(file, "local");
            var resource = new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File };

            Assert.ThrowsAsync<IOException>(() => handler.DownloadAsync(resource, directory));
            Assert.That(File.ReadAllText(file), Is.EqualTo("local"));
            await handler.DownloadAsync(resource, directory, overwriteExistingFiles: true);
            Assert.That(File.ReadAllBytes(file), Is.Empty);
            Assert.That(closedTickets, Is.EqualTo(1));
        }

#if NET6_0_OR_GREATER
        [TestCase(false)]
        [TestCase(true)]
        public async Task DownloadAsync_DanglingFileSymlink_DoesNotWriteOutsideDestination(bool overwriteExistingFiles)
        {
            var linkPath = Path.Combine(directory, "data.txt");
            var outsidePath = Path.Combine(Path.GetDirectoryName(directory), Guid.NewGuid().ToString("N") + ".txt");

            try
            {
                try
                {
                    File.CreateSymbolicLink(linkPath, outsidePath);
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException ||
                    exception is IOException || exception is PlatformNotSupportedException)
                {
                    Assert.Ignore("The test environment does not permit creating symbolic links.");
                }

                var handler = CreateHandler();
                if (overwriteExistingFiles)
                {
                    await handler.DownloadAsync(
                        new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File },
                        directory, overwriteExistingFiles: true);
                    Assert.That(File.ReadAllText(linkPath), Is.Empty);
                }
                else
                {
                    Assert.ThrowsAsync<IOException>(() => handler.DownloadAsync(
                        new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, directory));
                }

                Assert.That(File.Exists(outsidePath), Is.False, "A dangling symlink must not cause a write outside the destination.");
            }
            finally
            {
                File.Delete(linkPath);
                File.Delete(outsidePath);
            }
        }
#endif

        [Test]
        public void Download_File_WritesContentSynchronously()
        {
            content = Encoding.UTF8.GetBytes("payload");
            var handler = CreateHandler();
            handler.Download(new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, directory);
            Assert.That(File.ReadAllText(Path.Combine(directory, "data.txt")), Is.EqualTo("payload"));
        }

        [Test]
        public void DownloadAsync_TicketRequestFails_ClosesTicket()
        {
            ticketStatus = HttpStatusCode.InternalServerError;
            var handler = CreateHandler();
            Assert.ThrowsAsync<HttpRequestException>(() => handler.DownloadAsync(
                new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, directory));
            Assert.That(closedTickets, Is.EqualTo(1));
        }

        [Test]
        public void DownloadAsync_CancelledDuringTicket_ClosesTicketWithoutWriting()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                cancelDuringTicket = cancellation;
                var handler = CreateHandler();
                Assert.CatchAsync<OperationCanceledException>(() => handler.DownloadAsync(
                    new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, directory,
                    cancellationToken: cancellation.Token));
                Assert.That(closedTickets, Is.EqualTo(1));
                Assert.That(File.Exists(Path.Combine(directory, "data.txt")), Is.False);
            }
        }

        [Test]
        public async Task DeployAsync_ExistingDirectoryHandlerInterface_RemainsUsable()
        {
            var handler = CreateHandler();
            await handler.DeployAsync(new ApiFileResource { Name = "root", Type = ApiFileResourceType.Dir });
        }

        [Test]
        public void DownloadAsync_TraversalName_RejectsBeforeDownloading()
        {
            childName = "../escape.txt";
            var handler = CreateHandler();
            Assert.ThrowsAsync<IOException>(() => handler.DownloadAsync(
                new ApiFileResource { Name = "root", Type = ApiFileResourceType.Dir }, directory));
            Assert.That(downloads, Is.Empty);
        }

        [Test]
        public void DownloadAsync_Cancelled_DoesNotStartDownload()
        {
            var handler = CreateHandler();
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.ThrowsAsync<OperationCanceledException>(() => handler.DownloadAsync(
                    new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, directory,
                    cancellationToken: cancellation.Token));
            }
            Assert.That(downloads, Is.Empty);
        }
    }
}
