// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Models.Responses;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services.PlcProgram
{
    /// <summary>
    /// Api PlcProgram Handler
    /// </summary>
    public interface IApiPlcProgramHandler
    {
        /// <summary>
        /// If plcProgramBrowseMode == ApiPlcProgramBrowseMode.Children: ELSE "normal PlcProgramBrowse implementation"
        /// PlcProgramBrowse that will add the Elements from the response to the children of given var, also adds the parents of var to the list of parents of the children and also var as parent
        /// </summary>
        /// <param name="plcProgramBrowseMode">Mode for PlcProgramBrowse function</param>
        /// <param name="var">the db/structure of which the children should be browsed</param>
        /// <returns>ApiResultResponse of List of ApiPlcProgramData containing the children of the given var</returns>
        ApiPlcProgramBrowseResponse PlcProgramBrowseSetChildrenAndParents(ApiPlcProgramBrowseMode plcProgramBrowseMode, ApiPlcProgramData var);
        /// <summary>
        /// If plcProgramBrowseMode == ApiPlcProgramBrowseMode.Children: ELSE "normal PlcProgramBrowse implementation"
        /// PlcProgramBrowse that will add the Elements from the response to the children of given var, also adds the parents of var to the list of parents of the children and also var as parent
        /// </summary>
        /// <param name="plcProgramBrowseMode">Mode for PlcProgramBrowse function</param>
        /// <param name="var">the db/structure of which the children should be browsed</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>ApiResultResponse of List of ApiPlcProgramData containing the children of the given var</returns>
        Task<ApiPlcProgramBrowseResponse> PlcProgramBrowseSetChildrenAndParentsAsync(ApiPlcProgramBrowseMode plcProgramBrowseMode, ApiPlcProgramData var, CancellationToken cancellationToken = default);
        /// <summary>
        /// Method to comfortably read all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToRead">Struct of which the Children should be Read by Bulk Request</param>
        /// <param name="childrenReadMode">Mode in which the child values should be read - defaults to simple (easy user handling)</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        ApiPlcProgramData PlcProgramReadStructByChildValues(ApiPlcProgramData structToRead, ApiPlcDataRepresentation childrenReadMode = ApiPlcDataRepresentation.Simple);
        /// <summary>
        /// Method to comfortably read all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToRead">Struct of which the Children should be Read by Bulk Request</param>
        /// <param name="childrenReadMode">Mode in which the child values should be read - defaults to simple (easy user handling)</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        Task<ApiPlcProgramData> PlcProgramReadStructByChildValuesAsync(ApiPlcProgramData structToRead, ApiPlcDataRepresentation childrenReadMode = ApiPlcDataRepresentation.Simple, CancellationToken cancellationToken = default);
        /// <summary>
        /// Method to comfortably write all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToWrite">Struct of which the Children should be written by Bulk Request</param>
        /// <param name="childrenWriteMode">Mode in which the child values should be written - defaults to simple (easy user handling)</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        ApiBulkResponse PlcProgramWriteStructByChildValues(ApiPlcProgramData structToWrite, ApiPlcDataRepresentation childrenWriteMode = ApiPlcDataRepresentation.Simple);
        /// <summary>
        /// Method to comfortably write all Children of a struct using a Bulk Request
        /// </summary>
        /// <param name="structToWrite">Struct of which the Children should be written by Bulk Request</param>
        /// <param name="childrenWriteMode">Mode in which the child values should be written - defaults to simple (easy user handling)</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>The Struct containing the Children with their according Values</returns>
        Task<ApiBulkResponse> PlcProgramWriteStructByChildValuesAsync(ApiPlcProgramData structToWrite, ApiPlcDataRepresentation childrenWriteMode = ApiPlcDataRepresentation.Simple, CancellationToken cancellationToken = default);
        /// <summary>
        /// Recursively Browse through everything 'underneath' the given block / Structure / block element
        /// </summary>
        /// <param name="rootNodeForRecursiveBrowse">The </param>
        /// <param name="cancellationToken">Cancellation token for the operation</param>
        Task RecursivePlcProgramBrowseAsync(ApiPlcProgramData rootNodeForRecursiveBrowse, CancellationToken cancellationToken = default);

        /// <summary>
        /// Recursively Browse through everything 'underneath' the given block / Structure / block element
        /// </summary>
        /// <param name="rootNodeForRecursiveBrowse">The </param>
        void RecursivePlcProgramBrowse(ApiPlcProgramData rootNodeForRecursiveBrowse);

        /// <summary>
        /// Browses each prefix of the path and returns the final item with its metadata-rich ancestors.
        /// </summary>
        /// <param name="path">Fully qualified PLC symbolic path, such as <c>"DataTypes"."DTL"."DAY"</c>.</param>
        /// <param name="cancellationToken">Token used to cancel the browse operation.</param>
        /// <returns>The final path item with its parent and child links populated.</returns>
        Task<ApiPlcProgramData> PlcProgramBrowseByPathAsync(string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Synchronously browses each prefix of the path and returns the final item with its metadata-rich ancestors.
        /// </summary>
        /// <param name="path">Fully qualified PLC symbolic path, such as <c>"DataTypes"."DTL"."DAY"</c>.</param>
        /// <returns>The final path item with its parent and child links populated.</returns>
        ApiPlcProgramData PlcProgramBrowseByPath(string path);

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Names of the variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <param name="cancellationToken">Token used to cancel the operation.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        Task<ApiBulkResponse> PlcProgramBulkReadAsync(IEnumerable<string> vars, ApiPlcDataRepresentation? plcProgramReadMode = null, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <param name="cancellationToken">Token used to cancel the operation.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        Task<ApiBulkResponse> PlcProgramBulkReadAsync(IEnumerable<ApiPlcProgramData> vars, ApiPlcDataRepresentation? plcProgramReadMode = null, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Names of the variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        ApiBulkResponse PlcProgramBulkRead(IEnumerable<string> vars, ApiPlcDataRepresentation? plcProgramReadMode = null);

        /// <summary>
        /// Send a PlcProgram.Read request for multiple variables using a bulk request.
        /// </summary>
        /// <param name="vars">Variables to be read.</param>
        /// <param name="plcProgramReadMode">Optional representation mode; defaults to simple.</param>
        /// <returns>The bulk response containing the read responses.</returns>
        ApiBulkResponse PlcProgramBulkRead(IEnumerable<ApiPlcProgramData> vars, ApiPlcDataRepresentation? plcProgramReadMode = null);

    }
}