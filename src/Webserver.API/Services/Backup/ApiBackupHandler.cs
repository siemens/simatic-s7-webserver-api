// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Ticketing;
using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.Backup
{
    /// <summary>
    /// Handler for the plcs backup and restore functionality
    /// </summary>
    public class ApiBackupHandler : IApiBackupHandler
    {
        private static readonly TimeSpan RestorePollingInterval = TimeSpan.FromMilliseconds(250);
        private readonly IApiRequestHandler ApiRequestHandler;
        private readonly IApiTicketHandler ApiTicketHandler;
        private readonly ILogger Logger;

        /// <summary>
        /// Handler for the plcs backup and restore functionality
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with</param>
        /// <param name="apiTicketHandler">Handler for the Ticketing Endpoint of the PLC</param>
        /// <param name="logger">Logger for the ApiBackupHandler</param>
        public ApiBackupHandler(IApiRequestHandler apiRequestHandler, IApiTicketHandler apiTicketHandler, ILogger logger = null)
        {
            ApiRequestHandler = apiRequestHandler;
            ApiTicketHandler = apiTicketHandler;
            Logger = logger;
        }

        /// <summary>
        /// Will send a DownloadbackupName, Downloadticket and Closeticket request to the API
        /// </summary>
        /// <param name="pathToDownloadDirectory">will default to Downloads but will determine path from -DESKTOP-, replaced "Desktop" by "Downloads"</param>
        /// <param name="backupName">will default to the backup name suggested by the plc</param> 
        /// <param name="overwriteExistingFile">choose whether you want to replace an existing file or add another file with that name to you download directory in case one already exists</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>FileInfo</returns>
        /// <exception cref="DirectoryNotFoundException"></exception>
        public async Task<FileInfo> DownloadBackupAsync(string pathToDownloadDirectory = null, string backupName = null, bool overwriteExistingFile = false, CancellationToken cancellationToken = default)
        {
            if (pathToDownloadDirectory != null && !Directory.Exists(pathToDownloadDirectory))
            {
                throw new DirectoryNotFoundException($"the given directory at {Environment.NewLine}{pathToDownloadDirectory}{Environment.NewLine} has not been found!");
            }
            var ticket = (await ApiRequestHandler.PlcCreateBackupAsync(cancellationToken).ConfigureAwait(false)).Result;
            return (await ApiTicketHandler.HandleDownloadAsync(ticket, pathToDownloadDirectory, backupName, null, overwriteExistingFile, cancellationToken).ConfigureAwait(false)).File_Downloaded;
        }

        /// <summary>
        /// Will send a DownloadbackupName, Downloadticket and Closeticket request to the API
        /// </summary>
        /// <param name="pathToDownloadDirectory">will default to Downloads but will determine path from -DESKTOP-, replaced "Desktop" by "Downloads"</param>
        /// <param name="backupName">will default to the backup name suggested by the plc</param>
        /// <param name="overwriteExistingFile">choose whether you want to replace an existing file or add another file with that name to you download directory in case one already exists</param>
        /// <returns>FileInfo</returns>
        /// <exception cref="DirectoryNotFoundException"></exception>
        public FileInfo DownloadBackup(string pathToDownloadDirectory = null, string backupName = null, bool overwriteExistingFile = false)
            => Task.Run(() => DownloadBackupAsync(pathToDownloadDirectory, backupName)).GetAwaiter().GetResult();

        /// <summary>
        /// Restores the PLC from a backup file
        /// </summary>
        /// <remarks>
        /// Works only if the PLC is in STOP! <br/>
        /// Checks if the restore file can be found at the restoreFilePath. <br/>
        /// Sends a PlcRestoreBackup then starts to upload the backup file with the response ticket. <br/>
        /// If the PLC validated the restorebackup file header, the upload is cancelled and the PLC will reboot in 3 seconds. <br/>
        /// After the reboot completed, sends a Login, then a PlcRestoreBackup request. <br/>
        /// Uploads again the backup file with the response ticket. <br/> 
        /// When the upload finished, the PLC will reboot again. After that sends a final login request.
        /// Cancelling the operation cannot roll back a restore already accepted by the PLC.
        /// </remarks>
        /// <param name="userName">Username for re-login</param>
        /// <param name="password">Password for re-login</param>
        /// <param name="restoreFilePath">path to the file to be restored</param>
        /// <param name="timeOut">Maximum wait for formatting, upload cleanup, and each reboot phase; defaults to 3 minutes per phase.</param>
        /// <param name="externalCancellationToken">Optional token to cancel the async method. Cancellation cannot undo a restore already accepted by the PLC.</param>
        /// <returns>Task</returns>
        /// <exception cref="FileNotFoundException">File at restorefilepath has not been found</exception>
        /// <exception cref="InvalidOperationException">Restore is not possible</exception>
        /// <exception cref="TimeoutException">The PLC did not begin restore formatting within the configured timeout.</exception>
        public async Task RestoreBackupAsync(string restoreFilePath, string userName, string password, TimeSpan? timeOut = null, CancellationToken externalCancellationToken = default)
        {
            var timeToWait = timeOut ?? TimeSpan.FromMinutes(3);
            if (restoreFilePath == null)
            {
                throw new ArgumentNullException(nameof(restoreFilePath));
            }
            if (!File.Exists(restoreFilePath))
            {
                throw new FileNotFoundException($"the given file at {Environment.NewLine}{restoreFilePath}{Environment.NewLine} has not been found!");
            }

            var browseResult = (await ApiRequestHandler.ApiBrowseAsync(externalCancellationToken).ConfigureAwait(false)).Result;
            bool restoreMode = !browseResult.Any(x => x.Name == "Plc.CreateBackup");
            string uploadTicket;
            if (!restoreMode)
            {
                uploadTicket = (await ApiRequestHandler.PlcRestoreBackupAsync(password, externalCancellationToken).ConfigureAwait(false)).Result;
                await UploadRestoreHeaderAsync(uploadTicket, restoreFilePath, timeToWait, externalCancellationToken).ConfigureAwait(false);
                await WaitForPlcRebootAsync(timeToWait, externalCancellationToken).ConfigureAwait(false);
                await ApiRequestHandler.ReLoginAsync(userName, password, cancellationToken: externalCancellationToken).ConfigureAwait(false);
            }

            uploadTicket = (await ApiRequestHandler.PlcRestoreBackupAsync(password, externalCancellationToken).ConfigureAwait(false)).Result;
            await ApiTicketHandler.HandleUploadAsync(uploadTicket, restoreFilePath, externalCancellationToken).ConfigureAwait(false);
            await WaitForPlcRebootAsync(timeToWait, externalCancellationToken).ConfigureAwait(false);
            await ApiRequestHandler.ReLoginAsync(userName, password, cancellationToken: externalCancellationToken).ConfigureAwait(false);
        }

        private async Task UploadRestoreHeaderAsync(string ticketId, string path, TimeSpan timeout, CancellationToken cancellationToken)
        {
            using (var uploadCancellation = new CancellationTokenSource())
            using (var timeoutSource = new CancellationTokenSource(timeout))
            using (var pollingCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token))
            {
                var uploadTask = ApiTicketHandler.HandleUploadAsync(ticketId, path, uploadCancellation.Token);
                Exception primaryFailure = null;
                bool formatStarted = false;
                try
                {
                    while (!uploadTask.IsCompleted)
                    {
                        pollingCancellation.Token.ThrowIfCancellationRequested();
                        var response = await AwaitUntilCancelledAsync(
                            ApiRequestHandler.ApiBrowseTicketsAsync(ticketId, pollingCancellation.Token),
                            pollingCancellation.Token).ConfigureAwait(false);
                        var ticket = response.Result?.Tickets?.FirstOrDefault(x => x.Id == ticketId);
                        var data = ticket?.Data?.ToString() ?? string.Empty;
                        if (string.Concat(data.Where(c => !char.IsWhiteSpace(c))).Contains("\"restore_state\":\"rebooting_format\""))
                        {
                            formatStarted = true;
                            break;
                        }
                        await AwaitUntilCancelledAsync(Task.WhenAny(uploadTask, Task.Delay(RestorePollingInterval, pollingCancellation.Token)),
                            pollingCancellation.Token).ConfigureAwait(false);
                    }

                    if (!formatStarted)
                    {
                        await uploadTask.ConfigureAwait(false);
                        throw new InvalidOperationException("Restore header upload completed before the PLC reported rebooting_format.");
                    }
                }
                catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    primaryFailure = new TimeoutException($"PLC did not begin restore formatting within {timeout}.");
                }
                catch (Exception ex)
                {
                    primaryFailure = ex;
                }

                uploadCancellation.Cancel();
                Exception cleanupFailure = null;
                using (var cleanupTimeout = new CancellationTokenSource(timeout))
                {
                    try
                    {
                        await AwaitUntilCancelledAsync(uploadTask, cleanupTimeout.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!uploadTask.IsCompleted)
                    {
                        cleanupFailure = new TimeoutException($"Restore header upload cleanup did not complete within {timeout}; it may still be running.");
                    }
                    catch (ApiTicketingEndpointUploadException ex) when (ex.InnerException is OperationCanceledException && uploadCancellation.IsCancellationRequested)
                    {
                    }
                    catch (OperationCanceledException) when (uploadTask.IsCanceled && uploadCancellation.IsCancellationRequested)
                    {
                    }
                    catch (Exception ex)
                    {
                        if (!ReferenceEquals(ex, primaryFailure))
                            cleanupFailure = new InvalidOperationException("Restore header upload or ticket cleanup failed.", ex);
                    }
                }

                if (primaryFailure != null && cleanupFailure != null)
                    throw new AggregateException("Restore failed and upload cleanup was incomplete or failed.", primaryFailure, cleanupFailure);
                if (cleanupFailure != null)
                    ExceptionDispatchInfo.Capture(cleanupFailure).Throw();
                if (primaryFailure != null)
                    ExceptionDispatchInfo.Capture(primaryFailure).Throw();
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        private static async Task<T> AwaitUntilCancelledAsync<T>(Task<T> task, CancellationToken cancellationToken)
        {
            var cancellation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(() => cancellation.TrySetResult(true)))
            {
                var completed = await Task.WhenAny(task, cancellation.Task).ConfigureAwait(false);
                if (completed != task)
                {
                    ObserveTaskFault(task);
                    cancellationToken.ThrowIfCancellationRequested();
                }
                return await task.ConfigureAwait(false);
            }
        }

        private static void ObserveTaskFault(Task task)
        {
            _ = task.ContinueWith(
                completedTask => _ = completedTask.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        /// <summary>
        /// Restores the PLC from a backup file
        /// </summary>
        /// <remarks>
        /// Works only if the PLC is in STOP! <br/>
        /// Checks if the restore file can be found at the restoreFilePath. <br/>
        /// Sends a PlcRestoreBackup then starts to upload the backup file with the response ticket. <br/>
        /// If the PLC validated the restorebackup file header, the upload is cancelled and the PLC will reboot in 3 seconds. <br/>
        /// After the reboot completed, sends a Login, then a PlcRestoreBackup request. <br/>
        /// Uploads again the backup file with the response ticket. <br/> 
        /// When the upload finished, the PLC will reboot again. After that sends a final login request.
        /// Cancelling the operation cannot roll back a restore already accepted by the PLC.
        /// </remarks>
        /// <param name="userName">Username for re-login</param>
        /// <param name="password">Password for re-login</param>
        /// <param name="restoreFilePath">path to the file to be restored</param>
        /// <param name="timeOut">Maximum wait for formatting, upload cleanup, and each reboot phase; defaults to 3 minutes per phase.</param>
        /// <returns>Task</returns>
        /// <exception cref="FileNotFoundException">File at restorefilepath has not been found</exception>
        public void RestoreBackup(string restoreFilePath, string userName, string password, TimeSpan? timeOut = null)
            => Task.Run(() => RestoreBackupAsync(restoreFilePath, userName, password, timeOut)).GetAwaiter().GetResult();

        /// <summary>
        /// Wait for the PLC to finish the reboot
        /// </summary>
        private async Task WaitForPlcRebootAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            await WaitForPingStateAsync(false, timeout, cancellationToken).ConfigureAwait(false);
            await WaitForPingStateAsync(true, timeout, cancellationToken).ConfigureAwait(false);
        }

        private async Task WaitForPingStateAsync(bool expectedOnline, TimeSpan timeout, CancellationToken cancellationToken)
        {
            using (var timeoutSource = new CancellationTokenSource(timeout))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token))
            {
                try
                {
                    while (true)
                    {
                        linked.Token.ThrowIfCancellationRequested();
                        bool online;
                        try
                        {
                            await AwaitUntilCancelledAsync(ApiRequestHandler.ApiPingAsync(linked.Token), linked.Token).ConfigureAwait(false);
                            online = true;
                        }
                        catch (Exception ex) when (!(ex is OutOfMemoryException) && !(ex is StackOverflowException) &&
                            !(ex is ThreadAbortException) && !linked.IsCancellationRequested)
                        {
                            Logger?.LogDebug(ex, "PLC did not respond to ping during restore.");
                            online = false;
                        }
                        if (online == expectedOnline)
                            return;
                        await Task.Delay(TimeSpan.FromMilliseconds(50), linked.Token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"PLC did not become {(expectedOnline ? "online" : "offline")} within {timeout}; an unresponsive ping may still be running.");
                }
            }
        }
    }
}