// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Services.Backup;
using Siemens.Simatic.S7.Webserver.API.Services.DiagnosticBuffer;
using Siemens.Simatic.S7.Webserver.API.Services.FileHandling;
using Siemens.Simatic.S7.Webserver.API.Services.IdGenerator;
using Siemens.Simatic.S7.Webserver.API.Services.Modules;
using Siemens.Simatic.S7.Webserver.API.Services.PlcProgram;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using Siemens.Simatic.S7.Webserver.API.Services.Syslog;
using Siemens.Simatic.S7.Webserver.API.Services.WebApp;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Siemens.Simatic.S7.Webserver.API.Services
{
    /// <summary>
    /// Factory to create services
    /// </summary>
    public interface IApiServiceFactory
    {
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        IApiRequestHandler GetApiHttpClientRequestHandler(HttpClientConnectionConfiguration connectionConfiguration);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        IApiRequestHandler GetApiHttpClientRequestHandler(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode);

        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> 
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        IApiRequestHandler GetApiHttpClientRequestHandler(string baseAddress, string username, string password);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> 
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        IApiRequestHandler GetApiHttpClientRequestHandler(string baseAddress, string username, string password, ApiAuthenticationMode loginMode);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        Task<IApiRequestHandler> GetApiHttpClientRequestHandlerAsync(HttpClientConnectionConfiguration connectionConfiguration);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        Task<IApiRequestHandler> GetApiHttpClientRequestHandlerAsync(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        Task<IApiRequestHandler> GetApiHttpClientRequestHandlerAsync(HttpClientConnectionConfiguration connectionConfiguration, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/> using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        Task<IApiRequestHandler> GetApiHttpClientRequestHandlerAsync(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient using the given <see cref="HttpClientConnectionConfiguration"/>
        /// </summary>
        /// <param name="connectionConfiguration">Connection Configuration which should contains the base address, username, passwort etc.</param>
        /// <param name="cancellationToken">Token used to cancel requests without waiting for the response</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set)</returns>
        Task<HttpClient> GetHttpClientAsync(HttpClientConnectionConfiguration connectionConfiguration, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient using the given <see cref="HttpClientConnectionConfiguration"/>
        /// </summary>
        /// <param name="connectionConfiguration">Connection Configuration which should contains the base address, username, passwort etc.</param>
        /// <param name="cancellationToken">Token used to cancel requests without waiting for the response</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set)</returns>
        Task<HttpClient> GetHttpClientAsync(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/>
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        Task<IApiRequestHandler> GetApiHttpClientRequestHandlerAsync(string baseAddress, string username, string password, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an <see cref="ApiHttpClientRequestHandler"/>
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <param name="cancellationToken">Enables the method to terminate its operation if a cancellation is requested from it's CancellationTokenSource.</param>
        /// <returns>A usable and authenticated <see cref="ApiHttpClientRequestHandler"/></returns>
        Task<IApiRequestHandler> GetApiHttpClientRequestHandlerAsync(string baseAddress, string username, string password, ApiAuthenticationMode loginMode, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get A resourceHandler with the given requestHandler and the set resourcebuilder
        /// </summary>
        /// <param name="requestHandler">Request Handler the Resource Handler shall use</param>
        /// <returns>a resourcehandler</returns>
        IApiResourceHandler GetApiResourceHandler(IApiRequestHandler requestHandler);
        /// <summary>
        /// Get A apiWebAppDeployer with the given requestHandler and an apiResourceHandler <see cref="GetApiResourceHandler(IApiRequestHandler)"/>
        /// </summary>
        /// <param name="requestHandler">Request Handler the Resource Handler shall use</param>
        /// <returns>an <see cref="ApiWebAppDeployer"/></returns>
        IApiWebAppDeployer GetApiWebAppDeployer(IApiRequestHandler requestHandler);
        /// <summary>
        /// Get a <see cref="HttpClientConnectionConfiguration"/>
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <returns>A HttpClientConnectionConfiguration with standard values</returns>
        HttpClientConnectionConfiguration GetConnectionConfiguration(string baseAddress, string username, string password);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        HttpClient GetHttpClient(HttpClientConnectionConfiguration connectionConfiguration);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        HttpClient GetHttpClient(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        HttpClientAndWebAppCookie GetHttpClient(HttpClientConnectionConfiguration connectionConfiguration, bool include_web_application_cookie);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection configuration to use</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        HttpClientAndWebAppCookie GetHttpClient(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode, bool include_web_application_cookie);
        /// <summary>
        /// Get an httpclient
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set)</returns>
        HttpClient GetHttpClient(string baseAddress, string username, string password);
        /// <summary>
        /// Get an httpclient
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set)</returns>
        HttpClient GetHttpClient(string baseAddress, string username, string password, ApiAuthenticationMode loginMode);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) 
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        HttpClientAndWebAppCookie GetHttpClient(string baseAddress, string username, string password, bool include_web_application_cookie);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) 
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        HttpClientAndWebAppCookie GetHttpClient(string baseAddress, string username, string password, ApiAuthenticationMode loginMode, bool include_web_application_cookie);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection Configuration which should contains the base address, username, passwort etc.</param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        Task<HttpClientAndWebAppCookie> GetHttpClientAsync(HttpClientConnectionConfiguration connectionConfiguration, bool include_web_application_cookie, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages) using the given <see cref="HttpClientConnectionConfiguration"/> 
        /// </summary>
        /// <param name="connectionConfiguration">Connection Configuration which should contains the base address, username, passwort etc.</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        Task<HttpClientAndWebAppCookie> GetHttpClientAsync(HttpClientConnectionConfiguration connectionConfiguration, ApiAuthenticationMode loginMode, bool include_web_application_cookie, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set)</returns>
        Task<HttpClient> GetHttpClientAsync(string baseAddress, string username, string password, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set)</returns>
        Task<HttpClient> GetHttpClientAsync(string baseAddress, string username, string password, ApiAuthenticationMode loginMode, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages)
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        Task<HttpClientAndWebAppCookie> GetHttpClientAsync(string baseAddress, string username, string password, bool include_web_application_cookie, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get an httpclient and a webappcookie (for accessing userdefined web pages)
        /// </summary>
        /// <param name="baseAddress">ip address or dns name of your plc</param>
        /// <param name="username">username to login with</param>
        /// <param name="password">password to login with</param>
        /// <param name="loginMode">The mode defines where the login shall be performed. All available modes supported by API method Api.GetAuthenticationMode can be passed. </param>
        /// <param name="include_web_application_cookie">bool used to determine if the response should include a valid application cookie value for protected pages access</param>
        /// <param name="cancellationToken">Cancellation token to cancel pending requests.</param>
        /// <returns>an authorized httpclient (client with header value x-auth-token set) and the according webappcookie</returns>
        Task<HttpClientAndWebAppCookie> GetHttpClientAsync(string baseAddress, string username, string password, ApiAuthenticationMode loginMode, bool include_web_application_cookie, CancellationToken cancellationToken = default);
        /// <summary>
        /// Get A apiPlcProgramHandler with the given requestHandler and the set apiRequestFactory
        /// </summary>
        /// <param name="requestHandler">Request Handler the plcProgramHandler shall use</param>
        /// <returns>an apiPlcProgramHandler/></returns>
        IApiPlcProgramHandler GetPlcProgramHandler(IApiRequestHandler requestHandler);

        /// <summary>
        /// Get A WebAppResourceBuilder
        /// </summary>
        /// <returns>WebAppResourceBuilder</returns>
        IApiWebAppResourceBuilder GetApiWebAppResourceBuilder();

        /// <summary>
        /// Get A RequestFactory
        /// </summary>
        /// <returns>A RequestFactory</returns>
        IApiRequestFactory GetApiRequestFactory();

        /// <summary>
        /// Get A RequestGenerator
        /// </summary>
        /// <returns>A RequestGenerator</returns>
        IIdGenerator GetIdGenerator();

        /// <summary>
        /// Get an ApiFileHandler
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with.</param>
        /// <returns>A ApiFileHandler</returns>
        IApiFileHandler GetApiFileHandler(IApiRequestHandler apiRequestHandler);

        /// <summary>
        /// Get an ApiBackupHandler
        /// </summary>
        /// <param name="apiRequestHandler">Request handler to send the api requests with.</param>
        /// <returns>A ApiBackupHandler</returns>
        IApiBackupHandler GetApiBackupHandler(IApiRequestHandler apiRequestHandler);

        /// <summary>
        /// Get a ApiFileHandler
        /// </summary>
        /// <param name="requestHandler">Request handler to send the api requests with.</param>
        /// <returns>A ApiFileHandler</returns>
        IApiDirectoryHandler GetApiDirectoryHandler(IApiRequestHandler requestHandler);

        /// <summary>
        /// Get an ApiFileResourceBuilder
        /// </summary>
        /// <returns>an ApiFileResourceBuilder</returns>
        IApiFileResourceBuilder GetApiFileResourceBuilder();

        /// <summary>
        /// Get an ApiDirectoryBuilder
        /// </summary>
        /// <param name="pathToLocalDirectory">path to the local directory</param>
        /// <returns>an ApiDirectoryBuilder</returns>
        IApiDirectoryBuilder GetApiDirectoryBuilder(string pathToLocalDirectory);

        /// <summary>
        /// Get A ModulesBrowser with the given requestHandler
        /// </summary>
        /// <param name="requestHandler">Request Handler the Modules Browser shall use</param>
        /// <returns>an <see cref="ModulesBrowser"/></returns>
        ModulesBrowser GetModulesBrowser(IApiRequestHandler requestHandler);

        /// <summary>
        /// Get a FirmwareUpdater with the given requestHandler
        /// </summary>
        /// <param name="requestHandler">Request Handler the firmware updater shall use</param>
        /// <returns>an <see cref="IApiFirmwareUpdater"/></returns>
        IApiFirmwareUpdater GetApiFirmwareUpdater(IApiRequestHandler requestHandler);

        /// <summary>
        /// Get a StationInfoProvider with the given requestHandler
        /// </summary>
        /// <param name="requestHandler">Request Handler the station info provider shall use</param>
        /// <returns>an <see cref="IApiStationInfoProvider"/></returns>
        IApiStationInfoProvider GetApiStationInfoProvider(IApiRequestHandler requestHandler);

        /// <summary>
        /// Get a SyslogHandler with the given requestHandler
        /// </summary>
        /// <param name="requestHandler">Request Handler the syslog handler shall use</param>
        /// <returns>an <see cref="ISyslogHandler"/></returns>
        ISyslogHandler GetSyslogHandler(IApiRequestHandler requestHandler);

        /// <summary>
        /// Get a DiagnosticBufferRetriever with the given requestHandler
        /// </summary>
        /// <param name="requestHandler">Request Handler the diagnostic buffer retriever shall use</param>
        /// <returns>a <see cref="DiagnosticBufferRetriever"/></returns>
        DiagnosticBufferRetriever GetDiagnosticBufferRetriever(IApiRequestHandler requestHandler);
    }
}