// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.StaticHelpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.FileHandling
{
    /// <summary>
    /// Handler for Directory Down/Upload/Update
    /// </summary>
    public class ApiDirectoryHandler : IApiDirectoryHandler
    {
        private readonly IApiRequestHandler ApiRequestHandler;
        private readonly IApiFileHandler ApiFileHandler;
        private readonly ILogger Logger;

        /// <summary>
        /// Handler for Directory Down/Upload/Update
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with</param>
        /// <param name="apiFileHandler">Request handler to take care of file up/download</param>
        /// <param name="logger">Logger for the DirectoryHandler</param>
        public ApiDirectoryHandler(IApiRequestHandler apiRequestHandler, IApiFileHandler apiFileHandler, ILogger logger = null)
        {
            ApiRequestHandler = apiRequestHandler;
            ApiFileHandler = apiFileHandler;
            Logger = logger;
        }

        /// <inheritdoc />
        public void Download(ApiFileResource resource, string pathToDownloadDirectory, bool overwriteExistingFiles = false,
            bool createDirectoryIfNotExists = true)
            => Task.Run(() => DownloadAsync(resource, pathToDownloadDirectory, overwriteExistingFiles, createDirectoryIfNotExists)).GetAwaiter().GetResult();

        /// <inheritdoc />
        public async Task DownloadAsync(ApiFileResource resource, string pathToDownloadDirectory,
            bool overwriteExistingFiles = false, bool createDirectoryIfNotExists = true,
            CancellationToken cancellationToken = default)
        {
            if (resource == null)
                throw new ArgumentNullException(nameof(resource));
            if (string.IsNullOrWhiteSpace(pathToDownloadDirectory))
                throw new ArgumentException("A download directory is required.", nameof(pathToDownloadDirectory));
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(pathToDownloadDirectory))
            {
                if (!createDirectoryIfNotExists)
                    throw new DirectoryNotFoundException($"The download directory '{pathToDownloadDirectory}' does not exist.");
                Directory.CreateDirectory(pathToDownloadDirectory);
            }

            var destination = Path.GetFullPath(pathToDownloadDirectory);
            EnsureDestinationDirectoryIsSafe(destination);
            await DownloadResourceAsync(resource, destination, overwriteExistingFiles, cancellationToken).ConfigureAwait(false);
        }

        private async Task DownloadResourceAsync(ApiFileResource resource, string destination,
            bool overwriteExistingFiles, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isRoot = resource.Type == Enums.ApiFileResourceType.Dir &&
                (resource.Name == "" || resource.Name == "/") &&
                (resource.Parents == null || resource.Parents.Count == 0);
            if (!isRoot && (string.IsNullOrWhiteSpace(resource.Name) || resource.Name == "." || resource.Name == ".." ||
                resource.Name.IndexOfAny(new[] { '/', '\\' }) >= 0))
                throw new IOException($"Invalid resource name '{resource.Name}'.");

            var target = isRoot ? destination : PathSafetyHelper.GetContainedFilePath(destination, resource.Name);
            if (resource.Type == Enums.ApiFileResourceType.File)
            {
                var existingAttributes = GetAttributesIfExists(target);
                if (existingAttributes.HasValue && (existingAttributes.Value & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"File '{target}' is a symbolic link or reparse point.");
                if (existingAttributes.HasValue && (existingAttributes.Value & FileAttributes.Directory) != 0)
                    throw new IOException($"A directory already exists at '{target}'.");
                if (!overwriteExistingFiles && existingAttributes.HasValue)
                    throw new IOException($"File '{target}' already exists.");
                await ApiFileHandler.DownloadFileAsync(resource.GetVarNameForMethods(), destination, overwriteExistingFiles, cancellationToken).ConfigureAwait(false);
            }
            else if (resource.Type == Enums.ApiFileResourceType.Dir)
            {
                var existingAttributes = isRoot ? null : GetAttributesIfExists(target);
                if (existingAttributes.HasValue && (existingAttributes.Value & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Directory '{target}' is a symbolic link or reparse point.");
                if (existingAttributes.HasValue && (existingAttributes.Value & FileAttributes.Directory) == 0)
                    throw new IOException($"A file already exists at '{target}'.");
                Directory.CreateDirectory(target);
                var response = await ApiRequestHandler.FilesBrowseAsync(isRoot ? "/" : resource.GetVarNameForMethods(), cancellationToken).ConfigureAwait(false);
                var parents = resource.Parents == null ? new List<ApiFileResource>() : new List<ApiFileResource>(resource.Parents);
                if (!isRoot)
                    parents.Add(resource);
                foreach (var child in response.Result.Resources)
                {
                    child.Parents = parents;
                    await DownloadResourceAsync(child, target, overwriteExistingFiles, cancellationToken).ConfigureAwait(false);
                }
            }
            else
            {
                throw new ArgumentException($"Unsupported resource type '{resource.Type}'.", nameof(resource));
            }
        }

        private static FileAttributes? GetAttributesIfExists(string path)
        {
            try
            {
                return File.GetAttributes(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        private static void EnsureDestinationDirectoryIsSafe(string path)
        {
            var attributes = GetAttributesIfExists(path);
            if (!attributes.HasValue || (attributes.Value & FileAttributes.Directory) == 0)
                throw new DirectoryNotFoundException($"The download directory '{path}' does not exist.");
            if ((attributes.Value & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"The download directory '{path}' is a symbolic link or reparse point.");
        }

        /// <summary>
        /// make very sure the given resource contains all the data:
        /// Resources
        /// TAKE CARE: 
        /// If you insert a resource which does not contain all the Applicationresources with SubNodes 
        /// the function will only upload the resource and its direct sub-resources
        /// </summary>
        /// <param name="resource"><see cref="ApiFileResource"/> - e.g. from parsed directory</param>
        /// <param name="progress">Progress to report to.</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        public async Task DeployAsync(ApiFileResource resource, CancellationToken cancellationToken = default, IProgress<int> progress = null)
        {
            if (resource.Type == Enums.ApiFileResourceType.File)
            {
                await ApiFileHandler.DeployFileAsync(resource, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var dirName = resource.GetVarNameForMethods();
                await ApiRequestHandler.FilesCreateDirectoryAsync(dirName, cancellationToken).ConfigureAwait(false);
                var progressCounter = 0;
                foreach (var subres in resource.Resources)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await DeployAsync(subres, cancellationToken).ConfigureAwait(false);
                    progressCounter++;
                    progress?.Report(progressCounter * 100 / resource.Resources.Count);
                }
            }
        }
        /// <summary>
        /// make very sure the given resource contains all the data:
        /// Resources
        /// TAKE CARE: 
        /// If you insert a resource which does not contain all the Applicationresources with SubNodes 
        /// the function will only upload the resource and its direct sub-resources
        /// </summary>
        /// <param name="resource"><see cref="ApiFileResource"/> - e.g. from parsed directory</param>
        public void Deploy(ApiFileResource resource) => Task.Run(() => DeployAsync(resource)).GetAwaiter().GetResult();

        /// <summary>
        /// Delete the given resource (and all its sub-resources)
        /// </summary>
        /// <param name="resource">the resource to delete</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <param name="progress">Progress to report to.</param>
        /// <returns>Task for deletion</returns>
        public async Task DeleteAsync(ApiFileResource resource, CancellationToken cancellationToken = default, IProgress<int> progress = null)
        {
            if (resource.Type == Enums.ApiFileResourceType.File)
            {
                var resName = resource.GetVarNameForMethods();
                try
                {
                    await ApiRequestHandler.FilesDeleteAsync(resName, cancellationToken).ConfigureAwait(false);
                }
                catch (ApiEntityDoesNotExistException e)
                {
                    Logger?.LogDebug(e, $"Trying to call {nameof(DeleteAsync)} within {nameof(ApiDirectoryHandler)} -> seems the resource has already been deleted.");
                }
            }
            else
            {
                if (resource.Resources != null)
                {
                    var progressCounter = 0;
                    foreach (var file in resource.Resources)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await DeleteAsync(file, cancellationToken).ConfigureAwait(false);
                        progressCounter++;
                        progress?.Report(progressCounter * 100 / resource.Resources.Count);
                    }
                }
                else
                {
                    Logger?.LogWarning($"Resource {resource.Name} of type {resource.Type} has no sub-resources to delete!");
                }
                var dirName = resource.GetVarNameForMethods();
                try
                {
                    await ApiRequestHandler.FilesDeleteDirectoryAsync(dirName, cancellationToken).ConfigureAwait(false);
                }
                catch (ApiEntityDoesNotExistException e)
                {
                    Logger?.LogDebug(e, $"Trying to call {nameof(DeleteAsync)} within {nameof(ApiDirectoryHandler)} -> seems the directory has already been deleted.");
                }

            }
        }

        /// <summary>
        /// Delete the given resource (and all its sub-resources)
        /// </summary>
        /// <param name="resource">the resource to delete</param>
        public void Delete(ApiFileResource resource)
            => Task.Run(() => DeleteAsync(resource)).GetAwaiter().GetResult();

        /// <summary>
        /// Get all Resources underneath the given resource
        /// </summary>
        /// <param name="resource">resouce to be browsed</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>A resource containing everything that is present underneath</returns>
        public async Task<ApiFileResource> BrowseAndBuildResourceAsync(ApiFileResource resource, CancellationToken cancellationToken = default)
        {
            var res = new ApiFileResource
            {
                Name = resource.Name,
                Size = resource.Size,
                Last_Modified = resource.Last_Modified,
                Type = resource.Type,
                State = resource.State,
                Parents = resource.Parents,
                PathToLocalDirectory = resource.PathToLocalDirectory,
                Resources = new List<ApiFileResource>()
            };
            var browseResponse = await ApiRequestHandler.FilesBrowseAsync(resource.GetVarNameForMethods(), cancellationToken).ConfigureAwait(false);
            if (resource.Type == Enums.ApiFileResourceType.Dir)
            {
                res.Resources = browseResponse.Result.Resources;
                var parentsForChildren = new List<ApiFileResource>();
                foreach (var parent in res.Parents)
                {
                    parentsForChildren.Add(parent);
                }
                parentsForChildren.Add(res);
                var toSet = new List<ApiFileResource>();
                foreach (var subRes in res.Resources)
                {
                    subRes.Parents = parentsForChildren;
                    var toAdd = await BrowseAndBuildResourceAsync(subRes, cancellationToken).ConfigureAwait(false);
                    toAdd.Parents = parentsForChildren;
                    toSet.Add(toAdd);
                }
                res.Resources = toSet;
            }
            res.Resources = res.Resources.OrderBy(el => el.Type).ThenBy(el => el.Size).ToList();
            return res;
        }

        /// <summary>
        /// Get all Resources underneath the given resource
        /// </summary>
        /// <param name="resource">resouce to be browsed</param>
        /// <returns>A resource containing everything that is present underneath</returns>
        public ApiFileResource BrowseAndBuildResource(ApiFileResource resource)
            => Task.Run(() => BrowseAndBuildResourceAsync(resource)).GetAwaiter().GetResult();

        /// <summary>
        /// Update the given Resource - and SubResources, when necessary
        /// </summary>
        /// <param name="resource">the resource to be updated</param>
        /// <param name="browsedResource">the resource returned by browsing the plc - make sure the sub-Nodes are present (!)</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <param name="progress">Progress to report to.</param>
        /// <returns>Task to update the resource</returns>
        public async Task UpdateResourceAsync(ApiFileResource resource, ApiFileResource browsedResource,
            CancellationToken cancellationToken = default, IProgress<int> progress = null)
        {
            if (browsedResource.Type != resource.Type)
            {
                await DeleteAsync(browsedResource, cancellationToken).ConfigureAwait(false);
                await DeployAsync(resource, cancellationToken).ConfigureAwait(false);
            }
            if (resource.Type == Enums.ApiFileResourceType.File)
            {
                await UpdateFileResourceAsync(resource, browsedResource, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var progressCounter = 0;
                foreach (var subResource in resource.Resources)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var match = browsedResource.Resources.FirstOrDefault(el => el.Name == subResource.Name);
                    if (match == null)
                    {
                        await DeployAsync(subResource).ConfigureAwait(false);
                    }
                    else
                    {
                        var browseResult = await ApiRequestHandler.FilesBrowseAsync(subResource.GetVarNameForMethods(), cancellationToken).ConfigureAwait(false);
                        match.Resources = browseResult.Result.Resources;
                        await UpdateResourceAsync(subResource, match, cancellationToken).ConfigureAwait(false);
                    }
                    progressCounter++;
                    progress?.Report(progressCounter * 100 / resource.Resources.Count);
                }
            }
        }

        /// <summary>
        /// Update the given Resource - and SubResources, when necessary
        /// </summary>
        /// <param name="resource">the resource to be updated</param>
        /// <param name="browsedResource">the resource returned by browsing the plc - make sure the sub-Nodes are present (!)</param>
        public void UpdateResource(ApiFileResource resource, ApiFileResource browsedResource)
            => Task.Run(() => UpdateResourceAsync(resource, browsedResource)).GetAwaiter().GetResult();

        /// <summary>
        /// Update the given File Resource when necessary
        /// </summary>
        /// <param name="resource">the file to be updated</param>
        /// <param name="browsedResource">the file returned by browsing the plc</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>Task to update the File</returns>
        public async Task UpdateFileResourceAsync(ApiFileResource resource, ApiFileResource browsedResource, CancellationToken cancellationToken = default)
        {
            if (resource.Type != Enums.ApiFileResourceType.File)
            {
                throw new ArgumentException($"{nameof(resource)} is not of type file! instead: {resource.Type}");
            }
            if (browsedResource.Type != Enums.ApiFileResourceType.File)
            {
                throw new ArgumentException($"{nameof(browsedResource)} is not of type file! instead: {browsedResource.Type}");
            }
            // compare if an update is necessary
            if (!resource.Equals(browsedResource))
            {
                await ApiRequestHandler.FilesDeleteAsync(resource.GetVarNameForMethods(), cancellationToken).ConfigureAwait(false);
                await ApiFileHandler.DeployFileAsync(resource, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Update the given File Resource when necessary
        /// </summary>
        /// <param name="resource">the file to be updated</param>
        /// <param name="browsedResource">the file returned by browsing the plc</param>
        public void UpdateFileResource(ApiFileResource resource, ApiFileResource browsedResource)
            => Task.Run(() => UpdateFileResourceAsync(resource, browsedResource)).GetAwaiter().GetResult();

        /// <summary>
        /// make very sure the given resource contains all the data:
        /// Resources
        /// TAKE CARE: 
        /// If you insert a resource e.g. that you read from files.browse it will not contain all the Applicationresources with SubNodes - during delta compare
        /// the function will recognise that there are no further resources on the directory that you want to have on the plc 
        /// and therefor delete all the other sub-resources that are
        /// currently on the plc!
        /// </summary>
        /// <param name="resource"><see cref="ApiFileResource"/> - e.g. from parsed webappdirectory</param>
        /// <param name="amountOfTriesForResourceDeployment">optional parameter:
        /// used to determine whether the DirectoryHandler should retry a upload and compare of the resources found or give up right away (default)
        /// </param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <param name="progress">Progress to report to.</param>
        public async Task DeployOrUpdateAsync(ApiFileResource resource, int amountOfTriesForResourceDeployment = 1,
            CancellationToken cancellationToken = default, IProgress<int> progress = null)
        {
            if (amountOfTriesForResourceDeployment < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(amountOfTriesForResourceDeployment));
            }
            try
            {
                var browsedResource = await BrowseAndBuildResourceAsync(resource, cancellationToken).ConfigureAwait(false);
                int tries = 0;
                while (!browsedResource.Equals(resource) && tries < amountOfTriesForResourceDeployment)
                {
                    await UpdateResourceAsync(resource, browsedResource, cancellationToken, progress).ConfigureAwait(false);
                    tries++;
                    // make sure the browsedResource now is Equal to the one we have - for a directory this means all subNodes are also equal, they are not browsed during the "standard" BRowse
                    browsedResource = await BrowseAndBuildResourceAsync(resource, cancellationToken).ConfigureAwait(false);
                    resource.Resources = resource.Resources.OrderBy(el => el.Type).ThenBy(el => el.Size).ToList();
                    browsedResource.Resources = browsedResource.Resources.OrderBy(el => el.Type).ThenBy(el => el.Size).ToList();
                }
                if (!browsedResource.Equals(resource))
                {
                    StringBuilder errorMessage = new StringBuilder($"The browsed resource still does not Equal the given resource! tries: {tries}");
                    try
                    {
                        errorMessage.AppendLine(JsonConvert.SerializeObject(browsedResource));
                    }
                    catch (Exception e)
                    {
                        if (e is OutOfMemoryException || e is StackOverflowException || e is ThreadAbortException)
                            throw;
                        errorMessage.AppendLine(e.ToString());
                    }
                    try
                    {
                        errorMessage.AppendLine(JsonConvert.SerializeObject(resource));
                    }
                    catch (Exception e)
                    {
                        if (e is OutOfMemoryException || e is StackOverflowException || e is ThreadAbortException)
                            throw;
                        errorMessage.AppendLine(e.ToString());
                    }
                    throw new InvalidOperationException(errorMessage.ToString());
                }
            }
            catch (ApiEntityDoesNotExistException)
            {
                await DeployAsync(resource, cancellationToken).ConfigureAwait(false);
            }
        }
        /// <summary>
        /// make very sure the given resource contains all the data:
        /// Resources
        /// TAKE CARE: 
        /// If you insert a resource e.g. that you read from files.browse it will not contain all the Applicationresources with SubNodes - during delta compare
        /// the function will recognise that there are no further resources on the directory that you want to have on the plc 
        /// and therefor delete all the other sub-resources that are
        /// currently on the plc!
        /// </summary>
        /// <param name="resource"><see cref="ApiFileResource"/> - e.g. from parsed webappdirectory</param>
        /// <param name="amountOfTriesForResourceDeployment">optional parameter:
        /// used to determine whether the DirectoryHandler should retry a upload and compare of the resources found or give up right away (default)
        /// </param>
        public void DeployOrUpdate(ApiFileResource resource, int amountOfTriesForResourceDeployment = 1)
         => Task.Run(() => DeployOrUpdateAsync(resource, amountOfTriesForResourceDeployment)).GetAwaiter().GetResult();
    }
}
