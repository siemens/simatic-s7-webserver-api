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
        private Action<string> beforeBrowseResponse;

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
            beforeBrowseResponse = null;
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
                        beforeBrowseResponse?.Invoke(path);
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
        public async Task DownloadAsync_Directory_CreatesDestinationBeforeBrowsing()
        {
            var destinationExistsDuringBrowse = false;
            beforeBrowseResponse = path =>
            {
                if (path == "/root")
                    destinationExistsDuringBrowse = Directory.Exists(Path.Combine(directory, "root"));
            };

            var handler = CreateHandler();
            await handler.DownloadAsync(new ApiFileResource { Name = "root", Type = ApiFileResourceType.Dir }, directory);

            Assert.That(destinationExistsDuringBrowse, Is.True);
        }

        [Test]
        public async Task DownloadAsync_ExistingDirectory_MergesDownloadedChildren()
        {
            var existingDirectory = Path.Combine(directory, "root");
            Directory.CreateDirectory(existingDirectory);
            File.WriteAllText(Path.Combine(existingDirectory, "existing.txt"), "keep");

            var handler = CreateHandler();
            await handler.DownloadAsync(new ApiFileResource { Name = "root", Type = ApiFileResourceType.Dir }, directory);

            Assert.That(File.ReadAllText(Path.Combine(existingDirectory, "existing.txt")), Is.EqualTo("keep"));
            Assert.That(File.Exists(Path.Combine(existingDirectory, "nested", "data.txt")), Is.True);
        }

        [Test]
        public async Task DownloadAsync_Default_CreatesMissingDirectories()
        {
            var destination = Path.Combine(directory, "new", "destination");
            var handler = CreateHandler();
            await handler.DownloadAsync(new ApiFileResource { Name = "/", Type = ApiFileResourceType.Dir },
                destination);

            Assert.That(File.Exists(Path.Combine(destination, "root", "nested", "data.txt")), Is.True);
        }

        [Test]
        public void Download_Default_CreatesMissingDirectory()
        {
            var destination = Path.Combine(directory, "new");
            var handler = CreateHandler();
            handler.Download(new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File },
                destination);

            Assert.That(File.Exists(Path.Combine(destination, "data.txt")), Is.True);
        }

        [Test]
        public void DownloadAsync_MissingDestination_ThrowsWhenCreationDisabled()
        {
            var destination = Path.Combine(directory, "missing");
            var resource = new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File };
            var handler = CreateHandler();

            Assert.ThrowsAsync<DirectoryNotFoundException>(() => handler.DownloadAsync(
                resource, destination, createDirectoryIfNotExists: false));
            Assert.That(Directory.Exists(destination), Is.False);
            Assert.That(downloads, Is.Empty);
        }

        [Test]
        public void Download_MissingDestination_ThrowsWhenCreationDisabled()
        {
            var destination = Path.Combine(directory, "missing");
            var handler = CreateHandler();
            Assert.Throws<DirectoryNotFoundException>(() => handler.Download(
                new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File },
                destination, createDirectoryIfNotExists: false));
            Assert.That(Directory.Exists(destination), Is.False);
        }

        [Test]
        public void DownloadAsync_DestinationIsFile_DoesNotOverwriteIt()
        {
            var destination = Path.Combine(directory, "existing.txt");
            File.WriteAllText(destination, "local");
            var handler = CreateHandler();
            Assert.CatchAsync<IOException>(() => handler.DownloadAsync(
                new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, destination));
            Assert.That(File.ReadAllText(destination), Is.EqualTo("local"));
            Assert.That(downloads, Is.Empty);
        }

        [Test]
        public void DownloadAsync_CreateDestination_WhenCancelled_DoesNotCreateDirectory()
        {
            var destination = Path.Combine(directory, "missing");
            var handler = CreateHandler();
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.ThrowsAsync<OperationCanceledException>(() => handler.DownloadAsync(
                    new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File }, destination,
                    createDirectoryIfNotExists: true, cancellationToken: cancellation.Token));
            }
            Assert.That(Directory.Exists(destination), Is.False);
        }

        [Test]
        public async Task DownloadAsync_CreateDestination_ForwardsOverwriteOption()
        {
            var file = Path.Combine(directory, "data.txt");
            File.WriteAllText(file, "local");
            content = Encoding.UTF8.GetBytes("updated");
            var handler = CreateHandler();

            await handler.DownloadAsync(new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File },
                directory, createDirectoryIfNotExists: true, overwriteExistingFiles: true);

            Assert.That(File.ReadAllText(file), Is.EqualTo("updated"));
        }

        [Test]
        public void DownloadAsync_CreateDestination_NullResourceDoesNotCreateDirectory()
        {
            var destination = Path.Combine(directory, "missing");
            var handler = CreateHandler();
            Assert.ThrowsAsync<ArgumentNullException>(() => handler.DownloadAsync(
                null, destination, createDirectoryIfNotExists: true));
            Assert.That(Directory.Exists(destination), Is.False);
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
        public void DownloadAsync_DanglingFileSymlink_DoesNotWriteOutsideDestination(bool overwriteExistingFiles)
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
                Assert.ThrowsAsync<IOException>(() => handler.DownloadAsync(
                    new ApiFileResource { Name = "data.txt", Type = ApiFileResourceType.File },
                    directory, overwriteExistingFiles));

                Assert.That(File.Exists(outsidePath), Is.False, "A dangling symlink must not cause a write outside the destination.");
                Assert.That((File.GetAttributes(linkPath) & FileAttributes.ReparsePoint) != 0, Is.True);
                Assert.That(downloads, Is.Empty);
            }
            finally
            {
                File.Delete(linkPath);
                File.Delete(outsidePath);
            }
        }

        [Test]
        public void DownloadAsync_ExistingDirectorySymlink_IsRejected()
        {
            var linkedDirectory = Path.Combine(directory, "root");
            var outsideDirectory = Path.Combine(Path.GetDirectoryName(directory), Guid.NewGuid().ToString("N"));
            var linkCreated = false;
            Directory.CreateDirectory(outsideDirectory);

            try
            {
                try
                {
                    Directory.CreateSymbolicLink(linkedDirectory, outsideDirectory);
                    linkCreated = true;
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException ||
                    exception is IOException || exception is PlatformNotSupportedException)
                {
                    Assert.Ignore($"The test environment does not permit creating symbolic links: {exception.Message}");
                }

                var handler = CreateHandler();
                Assert.ThrowsAsync<IOException>(() => handler.DownloadAsync(
                    new ApiFileResource { Name = "/", Type = ApiFileResourceType.Dir }, directory));
                Assert.That(File.Exists(Path.Combine(outsideDirectory, "nested", "data.txt")), Is.False);
                Assert.That(downloads, Is.Empty);
            }
            finally
            {
                if (linkCreated)
                    Directory.Delete(linkedDirectory, false);
                Directory.Delete(outsideDirectory, true);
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
