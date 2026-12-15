// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Models.Requests;
using Siemens.Simatic.S7.Webserver.API.Models.Responses;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.PlcProgram
{
    /// <summary>
    /// Api PlcProgram Handler
    /// </summary>
    public class ApiPlcProgramHandler : IApiPlcProgramHandler
    {
        private readonly IApiRequestHandler _apiRequestHandler;
        private readonly IApiRequestFactory _requestFactory;
        private readonly ILogger _logger;

        /// <summary>
        /// Api PlcProgram Handler
        /// </summary>
        /// <param name="asyncRequestHandler">Request Handler to send the Requests to the plc</param>
        /// <param name="requestFactory">Request Factory for request generation</param>
        /// <param name="logger">Logger to be used.</param>
        public ApiPlcProgramHandler(IApiRequestHandler asyncRequestHandler, IApiRequestFactory requestFactory, ILogger logger = null)
        {
            this._apiRequestHandler = asyncRequestHandler ?? throw new ArgumentNullException(nameof(asyncRequestHandler));
            this._requestFactory = requestFactory ?? throw new ArgumentNullException(nameof(requestFactory));
            this._logger = logger;
        }

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Names of the variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <param name="cancellationToken">Token used to cancel the operation.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        public async Task<ApiBulkResponse> PlcProgramBulkReadAsync(IEnumerable<string> vars, ApiPlcDataRepresentation? plcProgramReadMode = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (vars == null)
            {
                throw new ArgumentNullException(nameof(vars));
            }
            var requests = vars
                .Select(var => _requestFactory.GetApiPlcProgramReadRequest(var, plcProgramReadMode))
                .ToList();
            if (requests.Count == 0)
            {
                return new ApiBulkResponse();
            }
            requests = _requestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            return await _apiRequestHandler.ApiBulkAsync(requests, cancellationToken);
        }

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <param name="cancellationToken">Token used to cancel the operation.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        public async Task<ApiBulkResponse> PlcProgramBulkReadAsync(IEnumerable<ApiPlcProgramData> vars, ApiPlcDataRepresentation? plcProgramReadMode = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (vars == null)
            {
                throw new ArgumentNullException(nameof(vars));
            }
            return await PlcProgramBulkReadAsync(vars.Select(var => var.GetVarNameForMethods()), plcProgramReadMode, cancellationToken);
        }

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Names of the variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        public ApiBulkResponse PlcProgramBulkRead(IEnumerable<string> vars, ApiPlcDataRepresentation? plcProgramReadMode = null) =>
            PlcProgramBulkReadAsync(vars, plcProgramReadMode).GetAwaiter().GetResult();

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        public ApiBulkResponse PlcProgramBulkRead(IEnumerable<ApiPlcProgramData> vars, ApiPlcDataRepresentation? plcProgramReadMode = null) =>
            PlcProgramBulkReadAsync(vars, plcProgramReadMode).GetAwaiter().GetResult();

        /// <summary>
        /// If plcProgramBrowseMode == ApiPlcProgramBrowseMode.Children: ELSE "normal PlcProgramBrowse implementation"
        /// PlcProgramBrowse that will add the Elements from the response to the children of given var, also adds the parents of var to the list of parents of the children and also var as parent
        /// </summary>
        /// <param name="plcProgramBrowseMode">Mode for PlcProgramBrowse function</param>
        /// <param name="var">the db/structure of which the children should be browsed</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>ApiResultResponse of List of ApiPlcProgramData containing the children of the given var</returns>
        public async Task<ApiPlcProgramBrowseResponse> PlcProgramBrowseSetChildrenAndParentsAsync(ApiPlcProgramBrowseMode plcProgramBrowseMode, ApiPlcProgramData var, CancellationToken cancellationToken = default)
        {
            var response = await _apiRequestHandler.PlcProgramBrowseAsync(plcProgramBrowseMode, var, cancellationToken).ConfigureAwait(false);
            if (plcProgramBrowseMode == ApiPlcProgramBrowseMode.Children)
            {
                response.Result.ForEach(el =>
                {
                    el.Parents = new List<ApiPlcProgramData>(var.Parents);
                    el.Parents.Add(var);
                    _logger?.LogTrace($"add parent '{var.Name}' to '{el.Name}'");
                    if (var.Children == null)
                    {
                        var.Children = new List<ApiPlcProgramData>();
                    }
                    if (el.ArrayElements != null && el.ArrayElements.Count != 0)
                    {
                        foreach (var arrayEl in el.ArrayElements)
                        {
                            arrayEl.Parents = el.Parents;
                            _logger?.LogTrace($"add parent '{el.Name}' to '{arrayEl.Name}'");
                        }
                    }
                    if (!var.Children.Any(child => child.Equals(el)))
                    {
                        var.Children.Add(el);
                        _logger?.LogTrace($"add child '{el.Name}' to '{var.Name}'");
                    }
                });
            }
            return response;
        }

        /// <summary>
        /// If plcProgramBrowseMode == ApiPlcProgramBrowseMode.Children: ELSE "normal PlcProgramBrowse implementation"
        /// PlcProgramBrowse that will add the Elements from the response to the children of given var, also adds the parents of var to the list of parents of the children and also var as parent
        /// </summary>
        /// <param name="plcProgramBrowseMode">Mode for PlcProgramBrowse function</param>
        /// <param name="var">the db/structure of which the children should be browsed</param>
        /// <returns>ApiResultResponse of List of ApiPlcProgramData containing the children of the given var</returns>
        public ApiPlcProgramBrowseResponse PlcProgramBrowseSetChildrenAndParents(ApiPlcProgramBrowseMode plcProgramBrowseMode, ApiPlcProgramData var)
        => Task.Run(() => PlcProgramBrowseSetChildrenAndParentsAsync(plcProgramBrowseMode, var)).GetAwaiter().GetResult();

        /// <summary>
        /// Method to comfortably read all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToRead">Struct of which the Children should be Read by Bulk Request</param>
        /// <param name="childrenReadMode">Mode in which the child values should be read - defaults to simple (easy user handling)</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        public async Task<ApiPlcProgramData> PlcProgramReadStructByChildValuesAsync(ApiPlcProgramData structToRead, ApiPlcDataRepresentation childrenReadMode = ApiPlcDataRepresentation.Simple
            , CancellationToken cancellationToken = default)
        {
            var toReturn = structToRead.ShallowCopy();
            toReturn.Children = new List<ApiPlcProgramData>(structToRead.Children);
            toReturn.ArrayElements = new List<ApiPlcProgramData>(structToRead.ArrayElements);
            toReturn.Parents = new List<ApiPlcProgramData>(structToRead.Parents);
            if (toReturn.Children == null || toReturn.Children.Count == 0)
            {
                await PlcProgramBrowseSetChildrenAndParentsAsync(ApiPlcProgramBrowseMode.Children, toReturn, cancellationToken).ConfigureAwait(false);
            }
            List<IApiRequest> requests = new List<IApiRequest>();
            foreach (var child in toReturn.Children)
            {
                if (!child.Datatype.IsSupportedByPlcProgramReadOrWrite())
                {
                    await PlcProgramReadStructByChildValuesAsync(child, childrenReadMode, cancellationToken).ConfigureAwait(false);
                }
                else if (child.ArrayElements != null && child.ArrayElements.Count != 0)
                {
                    foreach (var arrayElement in child.ArrayElements)
                    {
                        if (!child.Datatype.IsSupportedByPlcProgramReadOrWrite())
                        {
                            await PlcProgramReadStructByChildValuesAsync(arrayElement, childrenReadMode, cancellationToken).ConfigureAwait(false);
                        }
                        else
                        {
                            var requestToAdd = _requestFactory.GetApiPlcProgramReadRequest(arrayElement.GetVarNameForMethods(), childrenReadMode);
                            _logger?.LogTrace($"Add PlcProgram Read request for '{arrayElement.GetVarNameForMethods()}' -> mode '{childrenReadMode}'");
                            requests.Add(requestToAdd);
                        }
                    }
                }
                else if (child.Children?.Count == 0)
                {
                    var requestToAdd = _requestFactory.GetApiPlcProgramReadRequest(child.GetVarNameForMethods(), childrenReadMode);
                    _logger?.LogTrace($"Add PlcProgram Read request for '{child.GetVarNameForMethods()}' -> mode '{childrenReadMode}'");
                    requests.Add(requestToAdd);
                }
                else
                {
                    throw new Exception("The current PlcProgramData Element does not have children, " +
                        "neither it has ArrayElements but still it is not supported by plcprogram " +
                        "read or write! should not be the case... please open an issue on https://github.com/siemens/simatic-s7-webserver-api/issues.");
                }
            }
            requests = _requestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            if (requests.Count > 0)
            {
                var childvalues = await _apiRequestHandler.ApiBulkAsync(requests, cancellationToken).ConfigureAwait(false);
                foreach (var childval in childvalues.SuccessfulResponses)
                {
                    var accordingRequest = requests.First(el => el.Id == childval.Id);
                    var requestedVarString = accordingRequest.Params["var"];
                    var childOrArrayElementWithVarString = toReturn.Children.FirstOrDefault(el => el.GetVarNameForMethods() == (string)requestedVarString) ??
                        (toReturn.Children.First(el => el.ArrayElements.Any(arrEl => arrEl.GetVarNameForMethods() == (string)requestedVarString))
                            .ArrayElements.First(arrEl => arrEl.GetVarNameForMethods() == (string)requestedVarString));
                    _logger?.LogDebug($"Apply value '{childval.Result}' to '{childOrArrayElementWithVarString.GetVarNameForMethods()}'");
                    childOrArrayElementWithVarString.Value = childval.Result;
                }
            }
            return toReturn;
        }

        /// <summary>
        /// Method to comfortably read all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToRead">Struct of which the Children should be Read by Bulk Request</param>
        /// <param name="childrenReadMode">Mode in which the child values should be read - defaults to simple (easy user handling)</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        public ApiPlcProgramData PlcProgramReadStructByChildValues(ApiPlcProgramData structToRead, ApiPlcDataRepresentation childrenReadMode = ApiPlcDataRepresentation.Simple)
            => Task.Run(() => PlcProgramReadStructByChildValuesAsync(structToRead, childrenReadMode)).GetAwaiter().GetResult();

        /// <summary>
        /// Method to comfortably write all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToWrite">Struct of which the Children should be written by Bulk Request</param>
        /// <param name="childrenWriteMode">Mode in which the child values should be written - defaults to simple (easy user handling)</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        public async Task<ApiBulkResponse> PlcProgramWriteStructByChildValuesAsync(ApiPlcProgramData structToWrite, ApiPlcDataRepresentation childrenWriteMode = ApiPlcDataRepresentation.Simple, CancellationToken cancellationToken = default)
        {
            var toReturn = structToWrite.ShallowCopy();
            if (toReturn.Children == null || toReturn.Children.Count == 0)
            {
                throw new Exception($"No child elements present on var {toReturn.GetVarNameForMethods()}!");
            }
            List<IApiRequest> requests = new List<IApiRequest>();
            foreach (var child in toReturn.Children)
            {
                requests.Add(_requestFactory.GetApiPlcProgramWriteRequest(child.GetVarNameForMethods(), child.Value, childrenWriteMode));
            }
            requests = _requestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            return await _apiRequestHandler.ApiBulkAsync(requests, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Method to comfortably write all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToWrite">Struct of which the Children should be written by Bulk Request</param>
        /// <param name="childrenWriteMode">Mode in which the child values should be written - defaults to simple (easy user handling)</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        public ApiBulkResponse PlcProgramWriteStructByChildValues(ApiPlcProgramData structToWrite, ApiPlcDataRepresentation childrenWriteMode = ApiPlcDataRepresentation.Simple)
            => Task.Run(() => PlcProgramWriteStructByChildValuesAsync(structToWrite, childrenWriteMode)).GetAwaiter().GetResult();

        /// <summary>
        /// Browses every prefix of a fully qualified PLC symbolic path using a bulk request and connects the returned data.
        /// </summary>
        /// <param name="path">Fully qualified PLC symbolic path.</param>
        /// <param name="cancellationToken">Token used to cancel the browse operation.</param>
        /// <returns>The final path item with its parent and child links populated.</returns>
        public async Task<ApiPlcProgramData> PlcProgramBrowseByPathAsync(string path, CancellationToken cancellationToken = default)
        {
            var pathSegments = SplitPath(path);
            var prefixes = new List<string>();
            var requests = new List<IApiRequest>();
            var requestsByPrefix = new Dictionary<string, IApiRequest>();
            var currentPrefix = string.Empty;

            foreach (var pathSegment in pathSegments)
            {
                currentPrefix = currentPrefix.Length == 0 ? pathSegment : currentPrefix + "." + pathSegment;
                prefixes.Add(currentPrefix);

                var request = _requestFactory.GetApiPlcProgramBrowseRequest(ApiPlcProgramBrowseMode.Var, currentPrefix);
                requests.Add(request);
                requestsByPrefix.Add(currentPrefix, request);
            }

            requests = _requestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            var bulkResponse = await _apiRequestHandler.ApiBulkAsync(requests, cancellationToken).ConfigureAwait(false);
            var responsesById = bulkResponse.SuccessfulResponses.ToDictionary(response => response.Id);
            var parents = new List<ApiPlcProgramData>();

            foreach (var prefix in prefixes)
            {
                var request = requestsByPrefix[prefix];
                if (!responsesById.TryGetValue(request.Id, out var browseResponse))
                {
                    throw new ApiInvalidResponseException($"PlcProgram.Browse did not return a response for path '{prefix}'.");
                }

                var resultToken = browseResponse.Result as JToken ?? JToken.FromObject(browseResponse.Result);
                if (resultToken.Type != JTokenType.Array)
                {
                    throw new ApiInvalidResponseException($"PlcProgram.Browse returned an invalid result for path '{prefix}'.");
                }

                var result = resultToken.ToObject<List<ApiPlcProgramData>>();
                if (result == null || result.Count != 1 || string.IsNullOrEmpty(result[0].Name))
                {
                    throw new ApiInvalidResponseException($"PlcProgram.Browse returned an unexpected number of items for path '{prefix}'.");
                }

                var currentNode = SelectArrayElement(result[0], pathSegments[parents.Count]);
                currentNode.Parents = new List<ApiPlcProgramData>(parents);
                currentNode.Children = currentNode.Children ?? new List<ApiPlcProgramData>();

                if (parents.Count != 0)
                {
                    var parent = parents[parents.Count - 1];
                    parent.Children = parent.Children ?? new List<ApiPlcProgramData>();
                    parent.Children.Add(currentNode);
                }

                parents.Add(currentNode);
            }

            return parents[parents.Count - 1];
        }

        /// <summary>
        /// Synchronously browses every prefix of a fully qualified PLC symbolic path.
        /// </summary>
        /// <param name="path">Fully qualified PLC symbolic path.</param>
        /// <returns>The final path item with its parent and child links populated.</returns>
        public ApiPlcProgramData PlcProgramBrowseByPath(string path)
            => Task.Run(() => PlcProgramBrowseByPathAsync(path)).GetAwaiter().GetResult();

        private static List<string> SplitPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A PLC symbolic path is required.", nameof(path));
            }

            var segments = new List<string>();
            var inQuotedName = false;
            var bracketDepth = 0;
            var segmentStart = 0;

            for (var index = 0; index < path.Length; index++)
            {
                var character = path[index];
                if (character == '"')
                {
                    if (inQuotedName && index + 1 < path.Length && path[index + 1] == '"')
                    {
                        index++;
                        continue;
                    }

                    inQuotedName = !inQuotedName;
                    continue;
                }

                if (inQuotedName)
                {
                    continue;
                }

                if (character == '[')
                {
                    bracketDepth++;
                }
                else if (character == ']')
                {
                    if (bracketDepth == 0)
                    {
                        throw new ArgumentException("The PLC symbolic path contains an unmatched array index.", nameof(path));
                    }
                    bracketDepth--;
                }
                else if (character == '.' && bracketDepth == 0)
                {
                    AddPathSegment(path, segmentStart, index, segments);
                    segmentStart = index + 1;
                }
            }

            if (inQuotedName || bracketDepth != 0)
            {
                throw new ArgumentException("The PLC symbolic path contains an unterminated quoted name or array index.", nameof(path));
            }

            AddPathSegment(path, segmentStart, path.Length, segments);
            return segments;
        }

        private static void AddPathSegment(string path, int start, int end, List<string> segments)
        {
            var segment = path.Substring(start, end - start);
            if (string.IsNullOrWhiteSpace(segment))
            {
                throw new ArgumentException("The PLC symbolic path contains an empty segment.", nameof(path));
            }

            segments.Add(segment);
        }

        private static ApiPlcProgramData SelectArrayElement(ApiPlcProgramData data, string pathSegment)
        {
            var arrayIndexSuffix = GetArrayIndexSuffix(pathSegment);
            if (arrayIndexSuffix == null)
            {
                return data;
            }

            var arrayElementName = data.Name + arrayIndexSuffix;
            var arrayElement = data.ArrayElements?.FirstOrDefault(element => element.Name == arrayElementName);
            if (arrayElement != null)
            {
                return arrayElement;
            }

            if (data.Name.EndsWith(arrayIndexSuffix, StringComparison.Ordinal))
            {
                data.IsArrayElement = true;
                return data;
            }

            if (data.Array_dimensions != null && data.Array_dimensions.Count != 0)
            {
                throw new ApiInvalidResponseException($"PlcProgram.Browse did not return array element '{arrayElementName}'.");
            }

            data.Name += arrayIndexSuffix;
            data.IsArrayElement = true;
            return data;
        }

        private static string GetArrayIndexSuffix(string pathSegment)
        {
            var inQuotedName = false;
            var bracketStart = -1;

            for (var index = 0; index < pathSegment.Length; index++)
            {
                var character = pathSegment[index];
                if (character == '"')
                {
                    if (inQuotedName && index + 1 < pathSegment.Length && pathSegment[index + 1] == '"')
                    {
                        index++;
                        continue;
                    }

                    inQuotedName = !inQuotedName;
                    continue;
                }

                if (inQuotedName)
                {
                    continue;
                }

                if (character == '[' && bracketStart == -1)
                {
                    bracketStart = index;
                }
            }

            return bracketStart >= 0 && pathSegment[pathSegment.Length - 1] == ']'
                ? pathSegment.Substring(bracketStart)
                : null;
        }

        /// <summary>
        /// Recursively Browse through everything 'underneath' the given block / Structure / block element
        /// </summary>
        /// <param name="rootNodeForRecursiveBrowse">The </param>
        /// <param name="cancellationToken">Cancellation token for the operation</param>
        public async Task RecursivePlcProgramBrowseAsync(ApiPlcProgramData rootNodeForRecursiveBrowse, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            if (rootNodeForRecursiveBrowse.Has_children ?? false)
            {
                var response = await PlcProgramBrowseSetChildrenAndParentsAsync(
                    ApiPlcProgramBrowseMode.Children, rootNodeForRecursiveBrowse).ConfigureAwait(false);
                var items = response.Result;
                foreach (var item in items)
                {
                    switch (item.Datatype)
                    {
                        case ApiPlcProgramDataType.Struct:
                        case ApiPlcProgramDataType.DataBlock:
                            if (item.ArrayElements.Any())
                            {
                                var requests = new List<IApiRequest>();
                                foreach (var varNameForMethods in item.ArrayElements.Select(el => el.GetVarNameForMethods()))
                                {
                                    var requestToAdd = _requestFactory.GetApiPlcProgramBrowseRequest(ApiPlcProgramBrowseMode.Children, varNameForMethods);
                                    _logger?.LogTrace($"Add PlcProgram Browse request for '{varNameForMethods}' -> mode '{ApiPlcProgramBrowseMode.Children}'");
                                    requests.Add(requestToAdd);
                                }
                                requests = _requestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
                                if (requests.Count > 0)
                                {
                                    var childvalues = await _apiRequestHandler.ApiBulkAsync(requests, cancellationToken).ConfigureAwait(false);
                                    foreach (var childval in childvalues.SuccessfulResponses) // as IEnumerable<ApiPlcProgramBrowseResponse>
                                    {
                                        var accordingObjects = (childval.Result as JArray).ToObject<List<ApiPlcProgramData>>();
                                        accordingObjects.ForEach(el =>
                                        {
                                            el.Parents = new List<ApiPlcProgramData>(item.Parents);
                                            el.Parents.Add(item);
                                            _logger?.LogTrace($"add parent '{item.Name}' to '{el.Name}'");
                                            if (item.Children == null)
                                            {
                                                item.Children = new List<ApiPlcProgramData>();
                                            }
                                            if (el.ArrayElements != null && el.ArrayElements.Count != 0)
                                            {
                                                foreach (var arrayEl in el.ArrayElements)
                                                {
                                                    arrayEl.Parents = el.Parents;
                                                    _logger?.LogTrace($"add parent '{el.Name}' to '{arrayEl.Name}'");
                                                }
                                            }
                                            if (!item.Children.Any(child => child.Equals(el)))
                                            {
                                                item.Children.Add(el);
                                                _logger?.LogTrace($"add child '{el.Name}' to '{item.Name}'");
                                            }
                                        });
                                    }
                                }
                            }
                            else
                            {
                                await RecursivePlcProgramBrowseAsync(item).ConfigureAwait(false);
                            }
                            break;
                        default:
                            // end element, no need to 'further browse'
                            break;
                    }
                }
            }
        }

        /// <summary>
        /// Recursively Browse through everything 'underneath' the given block / Structure / block element
        /// </summary>
        /// <param name="rootNodeForRecursiveBrowse">The </param>
        public void RecursivePlcProgramBrowse(ApiPlcProgramData rootNodeForRecursiveBrowse)
            => Task.Run(() => RecursivePlcProgramBrowseAsync(rootNodeForRecursiveBrowse)).GetAwaiter().GetResult();
    }
}
