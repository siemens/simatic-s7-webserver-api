// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT

using Microsoft.Extensions.Logging;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.StaticHelpers;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.Ticketing
{
    /// <summary>
    /// Handler class for the Ticketing download mechanism
    /// </summary>
    public class ApiTicketHandler : IApiTicketHandler
    {
        private readonly IApiRequestHandler ApiRequestHandler;
        private readonly ILogger Logger;

        /// <summary>
        /// Control whether or not to call BrowseTickets for the provided ticket and check for the state to be completed after 
        /// downloading data
        /// </summary>
        public bool CheckAfterDownload { get; set; } = true;

        /// <summary>
        /// Control whether or not to call BrowseTickets for the provided ticket and check for the state to be completed after 
        /// uploading data
        /// </summary>
        public bool CheckAfterUpload { get; set; } = true;

        /// <summary>
        /// Handler class for the Ticketing download mechanism
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with</param>
        /// <param name="logger">Logger for the ApiTicketHandler</param>
        public ApiTicketHandler(IApiRequestHandler apiRequestHandler, ILogger logger = null)
        {
            ApiRequestHandler = apiRequestHandler;
            Logger = logger;
        }

        private async Task<ApiTicket> CheckTicketAsync(string ticketId, bool performCheck, CancellationToken cancellationToken = default)
        {
            if (performCheck)
            {
                var brTicketsResp = await ApiRequestHandler.ApiBrowseTicketsAsync(ticketId, cancellationToken).ConfigureAwait(false);
                var ticket = brTicketsResp.Result.Tickets.First();
                if (ticket.State != Enums.ApiTicketState.Completed)
                {
                    var exc = new ApiTicketNotInCompletedStateException(ticket);
                    Logger?.LogError(exc, $"In CheckTicket -> {ticketId} was not completed!");
                    throw exc;
                }
                return ticket;
            }
            else
            {
                return new ApiTicket() { Id = ticketId, };
            }
        }

        private static string GetSafeSuggestedFileName(HttpResponseMessage response)
        {
            var contentDisposition = response?.Content?.Headers?.ContentDisposition;
            var rawName = contentDisposition?.FileNameStar ?? contentDisposition?.FileName;

            if (string.IsNullOrWhiteSpace(rawName))
            {
                return "download";
            }

            var normalizedName = rawName.Trim().Trim('"').Replace('\\', '/');
            var leafName = normalizedName.Split('/').LastOrDefault();

            if (string.IsNullOrWhiteSpace(leafName))
            {
                leafName = "download";
            }

            if (leafName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                leafName = new string(leafName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            }

            return leafName.Replace("-", "_").Replace(":", "_").Replace(" ", "_");
        }

        private static string BuildContainedFilePath(string baseDirectory, string fileName, string fileExtension)
        {
            var relativePath = (fileName ?? string.Empty) + (fileExtension ?? string.Empty);

            if (Path.IsPathRooted(relativePath))
            {
                throw new IOException($"The resolved download target '{relativePath}' must not be an absolute path.");
            }

            var normalizedBaseDirectory = PathSafetyHelper.GetNormalizedDirectoryRoot(baseDirectory);
            var combinedPath = Path.GetFullPath(Path.Combine(normalizedBaseDirectory, relativePath));

            if (!PathSafetyHelper.IsPathContainedInRoot(normalizedBaseDirectory, combinedPath))
            {
                throw new IOException($"The resolved download target '{combinedPath}' escapes the selected download directory '{normalizedBaseDirectory}'.");
            }

            return combinedPath;
        }

        private async Task<ApiTicket> HandleWriteFileAndCheckAsync(string ticketId, byte[] content, string filePath, bool overwriteExistingFile)
        {
            try
            {
                if (content.Count() > 0)
                {
                    if (File.Exists(filePath))
                    {
                        if (overwriteExistingFile)
                        {
                            File.Delete(filePath);
                        }
                        else
                        {
                            var exc = new IOException($"File at {filePath} already exists and {nameof(overwriteExistingFile)} was {overwriteExistingFile}!");
                            Logger?.LogError(exc, $"In {nameof(HandleWriteFileAndCheckAsync)} -> ticket: {ticketId}!");
                            throw exc;
                        }
                    }
                    using (FileStream fs = File.Create(filePath))
                    {
                        fs.Write(content, 0, content.Length);
                    }
                }
                else
                {
                    var exc = new InvalidOperationException($"The downloaded file has no content!");
                    Logger?.LogError(exc, $"In {nameof(HandleWriteFileAndCheckAsync)} -> ticket: {ticketId}!");
                    throw exc;
                }
                var ticket = await CheckTicketAsync(ticketId, CheckAfterDownload).ConfigureAwait(false);
                ticket.File_Downloaded = new FileInfo(filePath);
                return ticket;
            }
            finally
            {
                await ApiRequestHandler.ApiCloseTicketAsync(ticketId).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(string ticketId, string filePath, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                var exc = new ArgumentException("The file path must not be null or empty!", nameof(filePath));
                Logger?.LogError(exc, $"In {nameof(HandleDownloadAsync)} -> ticket: {ticketId}!");
                throw exc;
            }
            var dirPath = filePath.Substring(0, filePath.LastIndexOf(@"\") + 1);
            if (!Directory.Exists(dirPath))
            {
                var exc = new DirectoryNotFoundException($"the given directory at {Environment.NewLine}{dirPath}{Environment.NewLine} has not been found!");
                Logger?.LogError(exc, $"In {nameof(HandleDownloadAsync)} -> ticket: {ticketId}!"); // we could maybe also just (try to) create the dir
                throw exc;
            }
            var content = await ApiRequestHandler.DownloadTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
            return await HandleWriteFileAndCheckAsync(ticketId, content, filePath, overwriteExistingFile).ConfigureAwait(false);
        }

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(string ticketId, string filePath, bool overwriteExistingFile)
            => Task.Run(() => HandleDownloadAsync(ticketId, filePath, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(string ticketId, string pathToDownloadDirectory, CancellationToken cancellationToken = default)
            => await HandleDownloadAsync(ticketId, pathToDownloadDirectory, null, null, false, cancellationToken).ConfigureAwait(false);
        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(string ticketId, string pathToDownloadDirectory)
         => Task.Run(() => HandleDownloadAsync(ticketId, pathToDownloadDirectory, default(CancellationToken))).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">The ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, string pathToDownloadDirectory, CancellationToken cancellationToken = default)
            => await HandleDownloadAsync(ticket.Id, pathToDownloadDirectory, cancellationToken).ConfigureAwait(false);
        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">The ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(ApiTicket ticket, string pathToDownloadDirectory)
            => Task.Run(() => HandleDownloadAsync(ticket, pathToDownloadDirectory, default(CancellationToken))).GetAwaiter().GetResult();
        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(string ticketId, DirectoryInfo pathToDownloadDirectory, CancellationToken cancellationToken = default)
            => await HandleDownloadAsync(ticketId, pathToDownloadDirectory?.FullName, cancellationToken).ConfigureAwait(false);
        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(string ticketId, DirectoryInfo pathToDownloadDirectory)

            /* Unmerged change from project 'Webserver.API (netstandard2.0)'
            Before:
                        => HandleDownloadAsync(ticketId, pathToDownloadDirectory).GetAwaiter().GetResult();

                    /// <summary>
            After:
                        => HandleDownloadAsync(ticketId, pathToDownloadDirectory).GetAwaiter().GetResult();

                    /// <summary>
            */

            /* Unmerged change from project 'Webserver.API (net6.0)'
            Before:
                        => HandleDownloadAsync(ticketId, pathToDownloadDirectory).GetAwaiter().GetResult();

                    /// <summary>
            After:
                        => HandleDownloadAsync(ticketId, pathToDownloadDirectory).GetAwaiter().GetResult();

                    /// <summary>
            */
            => Task.Run(() => HandleDownloadAsync(ticketId, pathToDownloadDirectory, default(CancellationToken))).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">The ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory, CancellationToken cancellationToken = default)
            => await HandleDownloadAsync(ticket.Id, pathToDownloadDirectory, cancellationToken).ConfigureAwait(false);
        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">The ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory)
         => Task.Run(() => HandleDownloadAsync(ticket, pathToDownloadDirectory, default(CancellationToken))).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(string ticketId, FileInfo filePath, bool overwriteExistingFile, CancellationToken cancellationToken = default)
            => await HandleDownloadAsync(ticketId, filePath?.FullName, overwriteExistingFile, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(string ticketId, FileInfo filePath, bool overwriteExistingFile)
            => Task.Run(() => HandleDownloadAsync(ticketId, filePath, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, string filePath, bool overwriteExistingFile, CancellationToken cancellationToken = default)
         => await HandleDownloadAsync(ticket.Id, filePath, overwriteExistingFile, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(ApiTicket ticket, string filePath, bool overwriteExistingFile)
         => Task.Run(() => HandleDownloadAsync(ticket, filePath, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, FileInfo filePath, bool overwriteExistingFile, CancellationToken cancellationToken = default)
         => await HandleDownloadAsync(ticket.Id, filePath, overwriteExistingFile, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="filePath">Path for the file to be downloaded</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(ApiTicket ticket, FileInfo filePath, bool overwriteExistingFile)
         => Task.Run(() => HandleDownloadAsync(ticket, filePath, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(string ticketId, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
        {
            var success = false;
            try
            {
                if (pathToDownloadDirectory != null && !Directory.Exists(pathToDownloadDirectory))
                {
                    var exc = new DirectoryNotFoundException($"the given directory at {Environment.NewLine}{pathToDownloadDirectory}{Environment.NewLine} has not been found!");
                    Logger?.LogError(exc, $"In {nameof(HandleDownloadAsync)} -> ticket: {ticketId}!"); // we could maybe also just (try to) create the dir
                    throw exc;
                }
                var response = await ApiRequestHandler.DownloadTicketAndGetResponseAsync(ticketId).ConfigureAwait(false);
                //Downloads: 374DE290-123F-4565-9164-39C4925E467B
                string usedPathToDownloadDirectory = pathToDownloadDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop).Replace("Desktop", "Downloads");
                var suggestedFileName = GetSafeSuggestedFileName(response);
                string usedFilename = fileName ?? suggestedFileName;
                string usedFileExtension = fileExtension ?? (Path.HasExtension(usedFilename) ? "" : Path.GetExtension(suggestedFileName));
#if NET6_0_OR_GREATER
                var content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
#else
                var content = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
#endif
                string path = BuildContainedFilePath(usedPathToDownloadDirectory, usedFilename, usedFileExtension);
                uint counter = 0;
                var firstPath = path;
                while (File.Exists(path) && !overwriteExistingFile)
                {
                    FileInfo fileInfo = new FileInfo(path);
                    DirectoryInfo dir = fileInfo.Directory;
                    var determinedFileName = $"{Path.GetFileNameWithoutExtension(firstPath)}({counter}){fileInfo.Extension}";
                    path = Path.Combine(dir.FullName, determinedFileName);
                    counter++;
                }
                var targetDirectory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(targetDirectory))
                {
                    Directory.CreateDirectory(targetDirectory);
                }
                success = true;
                return await HandleWriteFileAndCheckAsync(ticketId, content, path, overwriteExistingFile).ConfigureAwait(false);
            }
            finally
            {
                if (!success)
                {
                    await ApiRequestHandler.ApiCloseTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(string ticketId, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false)
         => Task.Run(() => HandleDownloadAsync(ticketId, pathToDownloadDirectory, fileName, fileExtension, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
            => await HandleDownloadAsync(ticket.Id, pathToDownloadDirectory, fileName, fileExtension, overwriteExistingFile, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(ApiTicket ticket, string pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false)
         => Task.Run(() => HandleDownloadAsync(ticket, pathToDownloadDirectory, fileName, fileExtension, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(string ticketId, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
         => await HandleDownloadAsync(ticketId, pathToDownloadDirectory?.FullName, fileName, fileExtension, overwriteExistingFile, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(string ticketId, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false)
         => Task.Run(() => HandleDownloadAsync(ticketId, pathToDownloadDirectory, fileName, fileExtension, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public async Task<ApiTicket> HandleDownloadAsync(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
         => await HandleDownloadAsync(ticket.Id, pathToDownloadDirectory?.FullName, fileName, fileExtension, overwriteExistingFile, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handler method to get the fileinfo and download the content into a file.
        /// </summary>
        /// <param name="ticket">Ticket to perform the download for</param>
        /// <param name="pathToDownloadDirectory">Path to the download directory</param>
        /// <param name="overwriteExistingFile">whether or not to overwrite an existing file</param>
        /// <param name="fileName">file name for the file to be downloaded</param>
        /// <param name="fileExtension">file extension for the file to be downloaded</param>
        /// <returns>The Ticket for that the Download has been performed</returns>
        /// <exception cref="DirectoryNotFoundException">Given Download Directory does not exist</exception>
        /// <exception cref="Exception">File has no content</exception>
        public ApiTicket HandleDownload(ApiTicket ticket, DirectoryInfo pathToDownloadDirectory = null, string fileName = null, string fileExtension = null, bool overwriteExistingFile = false)
         => Task.Run(() => HandleDownloadAsync(ticket, pathToDownloadDirectory, fileName, fileExtension, overwriteExistingFile)).GetAwaiter().GetResult();

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public async Task<ApiTicket> HandleUploadAsync(string ticketId, string filePath, CancellationToken cancellationToken = default)
        {
            try
            {
                await ApiRequestHandler.UploadTicketAsync(ticketId, filePath, cancellationToken).ConfigureAwait(false);
                return await CheckTicketAsync(ticketId, CheckAfterUpload, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await ApiRequestHandler.ApiCloseTicketAsync(ticketId).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public ApiTicket HandleUpload(string ticketId, string filePath)
            => Task.Run(() => HandleUploadAsync(ticketId, filePath)).GetAwaiter().GetResult();

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticket">The ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public async Task<ApiTicket> HandleUploadAsync(ApiTicket ticket, string filePath, CancellationToken cancellationToken = default)
            => await HandleUploadAsync(ticket.Id, filePath, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticket">The ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public ApiTicket HandleUpload(ApiTicket ticket, string filePath)
            => Task.Run(() => HandleUploadAsync(ticket, filePath)).GetAwaiter().GetResult();

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public async Task<ApiTicket> HandleUploadAsync(string ticketId, FileInfo filePath, CancellationToken cancellationToken = default)
            => await HandleUploadAsync(ticketId, filePath?.FullName, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticketId">ID of the ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public ApiTicket HandleUpload(string ticketId, FileInfo filePath)
            => Task.Run(() => HandleUploadAsync(ticketId, filePath)).GetAwaiter().GetResult();

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticket">The ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public async Task<ApiTicket> HandleUploadAsync(ApiTicket ticket, FileInfo filePath, CancellationToken cancellationToken = default)
            => await HandleUploadAsync(ticket.Id, filePath, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Handle the Ticket Upload
        /// </summary>
        /// <param name="ticket">The ticket to perform the upload for</param>
        /// <param name="filePath">Path for the file to be uploaded</param>
        /// <returns>The Ticket for that the Upload has been performed</returns>
        public ApiTicket HandleUpload(ApiTicket ticket, FileInfo filePath)
            => Task.Run(() => HandleUploadAsync(ticket, filePath)).GetAwaiter().GetResult();


    }
}
