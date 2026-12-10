![1518F](./docs/screens/1518F.png)
# WebserverApi Client Library for .NET
This package targets .NET Framework 4.8, .NET Standard 2.0, and .NET 10.0 and 11.0. NuGet may select a compatible package asset for other frameworks; those are not additional target-specific builds. The library provides methods for calling the PLC Webserver API using HttpClient.

* Package name: **Siemens.Simatic.S7.Webserver.API**

The assemblies are strong-named using a publicly available key for assembly identity, not publisher authentication. Switching from an unsigned version changes the assembly identity; .NET Framework consumers may need to rebuild and update their binding configuration.

# Table of contents
- [WebserverApi Client Library for .NET](#webserverapi-client-library-for-net)
- [Table of contents](#table-of-contents)
- [License](#license)
- [Introduction](#introduction)
  - [Overview](#overview)
  - [Functionality](#functionality)
    - [Feature guides](#feature-guides)
  - [Dependencies](#dependencies)
- [Engineering](#engineering)
  - [Hardware setup](#hardware-setup)
  - [Configuration](#configuration)
  - [Operation](#operation)
  - [Error handling](#error-handling)
- [Topics (Web API methods)](#topics-web-api-methods)
  - [ApiHttpClientRequestHandler](#apihttpclientrequesthandler)
  - [WebApps](#webapps)
    - [AsyncWebAppDeployer, ApiWebAppConfigParser](#asyncwebappdeployer-apiwebappconfigparser)
  - [PlcProgram Browse Read and Write](#plcprogram-browse-read-and-write)
  - [Modules](#modules)
    - [ModulesBrowser](#modulesbrowser)
    - [Modules.ReadIdentificationMaintenance](#modulesreadidentificationmaintenance)
- [Compatibility](#compatibility)
  - [SIMATIC S7-1500:](#simatic-s7-1500)
- [Limitations](#limitations)
- [OPC UA or Web API?](#opc-ua-or-web-api)
- [Further Information about PLC (Webserver)](#further-information-about-plc-webserver)
  - [SIMATIC S7-1500:](#simatic-s7-1500-1)
  - [SIMATIC S7-1200 G2:](#simatic-s7-1200-g2)
  - [SIMATIC S7-1200:](#simatic-s7-1200)

# [License](LICENSE.md)

# Introduction

## Overview
This package provides an easy way to use the functionalities of the S7 Webserver API without taking care of the HTTP requests.

In the area of the requesthandling following comfort is in place:
* GUIDGenerator: Create IDs (with a parameterizable length) for the requests 
* ApiRequestFactory: Create ApiRequests comfortably by providing the parameters for the according request
* ApiRequestParameterChecker: Check the parameters on their validity before sending them to the plc (reduce traffic, enhance testability)
* ApiResponseChecker: Pre-checking of Responses by the plc, throw exceptions that tell the user about the origin of an issue.
* ApiHttpClientRequestHandler: Send the requests provided by an ApiRequestFactory to the plc and return the result inside a class

So generally all available methods of the S7 Web API can be called easily without taking care of RequestHandling, Id generation, result parsing, etc. Furthermore some comfort functionality is implemented:
* WebApps 
    * ApiResourceHandler: Upload/Download of Web-resources (html files, js files,...)
    * ApiWebAppDataSaver: Saving the configuration of an ApiWebAppData comfortably in a json file that can be parsed by the ApiWebAppConfigParser
    * ApiWebAppDeployer: Deploy/Update of an ApiWebAppData to the plc
    * ApiWebAppResourceBuilder: Create an ApiWebAppResource from a file (html, js, ...)
* PlcProgram
    * ApiPlcProgramHandler: Read and write all children of a struct using bulk requests (some open work)
* Files and Directories
    * ApiFileResourceBuilder: Build an ApiFileResource from the path to a local resource (e.g. windows file)
    * ApiDirectoryBuilder: Build a directory containing multiple files from a given ApiDirectoryBuilderConfiguration
    * ApiFileHandler: Take care of Upload/Download of a file
    * ApiDirectoryHandler: Browse, deploy, update, delete, and download file or directory resources; comparison-based download is not implemented
* Backups
    * ApiBackupHandler: Download/Restore a backup
* Modules
    * ModulesBrowser: Get all available modules.
    * ApiFirmwareUpdater: Update the firmware of one, several or all modules of the station.
    * ApiStationInfoProvider: Read-only overview of the station (modules with IM0, interface settings, active connections).

## Functionality
The Functionalities come together in the [ApiHttpClientRequestHandler](#apihttpclientrequesthandler) that implements the IAsyncApiRequesthandler (and also in any implementation of the IApiRequestHandler - not given by example). 

Further examples of usage are also provided in the UnitTests of the component.

To download a PLC file or directory, use the directory handler returned by the service factory:

```csharp
using Siemens.Simatic.S7.Webserver.API.Services.FileHandling;

var directoryHandler = serviceFactory.GetApiDirectoryHandler(requestHandler);
await directoryHandler.DownloadAsync(resource, @"C:\Downloads");
```

The destination directory is created if it does not exist, unless
`createDirectoryIfNotExists: false` is specified. The destination tree and its path components
must be trusted and protected from untrusted changes
during the download. Directories are browsed recursively and created
under the destination, including empty directories. Existing files cause an exception unless
`overwriteExistingFiles: true` is specified; unrelated local files are not deleted. A failure or
cancellation can leave previously downloaded files in place. For the PLC root, use a directory
resource named `/` or an empty string. Custom `IApiDirectoryHandler` implementations must
implement the `Download` and `DownloadAsync` methods.

### Feature guides

The request handler exposes more than the examples in this README. Use these guides for
task-oriented workflows and important PLC-side behavior:

* [PLC operations and backups](docs/plc-operations-and-backups.md): operating mode, system
  time, runtime and memory information, and backup/restore.
* [Alarms and diagnostics](docs/alarms-and-diagnostics.md): alarms, diagnostic-buffer entries,
  syslog, and related communication diagnostics.
* [Connection, authentication, and tickets](docs/connection-authentication-and-tickets.md):
  TLS trust, login, WebApp cookies, and ticket transfers.

The available methods and required permissions depend on the PLC model, firmware, and user
configuration. Use `ApiBrowseAsync()` to inspect the methods exposed by the connected PLC and
consult the matching Webserver manual before operating on a live controller.

The request handler supports `Communication.ReadDnsClientSettings`,
`Communication.ReadInterfaceSettings`, `Communication.ReadConnectionResources`, and
`Communication.ReadActiveConnections`. The last method requires a `CultureInfo` for
the requested response language. Interface settings require the interface hardware ID.
These diagnostic methods require the PLC's `read_diagnostics` authorization.
Their data models use value equality, including ordered, null-aware array comparisons.
Because the models are mutable, avoid changing them while they are used as hash keys.
The address models provide methods that convert the returned byte arrays,
e.g. `address.GetIPAddress()`, `GetSubnetMask()`, `GetRouterAddress()` (`System.Net.IPAddress`) and
`ethernet.GetMacAddress()` (`PhysicalAddress`); they return null if the address is not part of the response.

`ModulesUpdateFirmwareAsync(hwid)` initiates an update and returns a ticket ID; upload the
firmware file using `IApiTicketHandler.HandleUploadAsync(ticketId, filePath)`. The PLC
requires `update_firmware` authorization and the documented operating conditions.
PLCSIM Advanced does not actually perform firmware updates.

For convenience, `IApiFirmwareUpdater` (available via `ApiStandardServiceFactory.GetApiFirmwareUpdater`)
does all of this in one call. It checks that the file exists before an update is initiated,
uploads the file, checks that the ticket completed, and always closes the ticket:

```csharp
var firmwareUpdater = serviceFactory.GetApiFirmwareUpdater(requestHandler);
var ticket = await firmwareUpdater.UpdateFirmwareAsync(hwid, @"C:\Firmware\update.upd");
```

To update several modules, `UpdateAllFirmwareAsync` browses all modules and asks a selector
for the firmware file of each module that supports a firmware update (return `null` to skip it).
All selected files are checked before the first update starts. The modules are updated one at a
time, with the CPU last because it restarts. A failed update doesn't stop the others; check
`Succeeded` and `Exception` on each `ApiFirmwareUpdateResult`:

```csharp
var results = await firmwareUpdater.UpdateAllFirmwareAsync(module =>
    module.Name == "DI 32x24VDC HF" ? new FileInfo(@"C:\Firmware\di32.upd") : null);
foreach (var result in results.Where(r => !r.Succeeded))
{
    Console.WriteLine(result);
}
```

`UpdateAllFirmwareFromDirectoryAsync(directory)` (a path or a `DirectoryInfo`) picks the files for you. For each module that supports
a firmware update, it reads the actual order number (IM0) and selects the `*.upd` file in
the directory whose name contains that order number. Only the top level is searched unless you pass
`SearchOption.AllDirectories`. Spaces, dashes and case are ignored, so
`6ES7 518-4AP00-0AB0` matches `6ES7518-4AP00-0AB0_V03.01.00.upd`. Modules without a matching file, or
whose order number can't be read, are skipped. If several files match the same module, an
`InvalidOperationException` is thrown before any update starts, so keep only one version per module in the searched folders:

```csharp
var results = await firmwareUpdater.UpdateAllFirmwareFromDirectoryAsync(@"C:\Firmware");
var resultsIncludingSubfolders = await firmwareUpdater.UpdateAllFirmwareFromDirectoryAsync(@"C:\Firmware", SearchOption.AllDirectories);
```

The updater never changes the PLC operating mode. If the update requires STOP, put the PLC
in STOP yourself first; otherwise the PLC rejects the request (e.g. error 702, wrong operating mode).
`IApiServiceFactory` exposes `GetApiFirmwareUpdater`; third-party implementations must implement this member.

`IApiStationInfoProvider` (available via `ApiStandardServiceFactory.GetApiStationInfoProvider`) gives a
read-only overview of the PLC's own station. It doesn't cover other devices on the network.
`GetModulesAsync` returns the module tree with the actual identification
data (IM0: order number, serial number, firmware version) of every module and the settings of every
PROFINET interface. `GetInterfacesAsync` reads only the interfaces. `GetStationInfoAsync(language)` combines the
module tree with the active connections. Errors the PLC reports for a single read (e.g. a module without IM0
support or a missing permission) don't stop the overview; they are stored on the affected entry
(`IdentificationException`, `Interface.Exception`, `ModulesException`, `ActiveConnectionsException`):

```csharp
var stationInfoProvider = serviceFactory.GetApiStationInfoProvider(requestHandler);
var stationInfo = await stationInfoProvider.GetStationInfoAsync(new CultureInfo("en-US"));
Console.WriteLine(stationInfo); // one line per module, its interface settings and the number of active connections
foreach (var module in stationInfo.GetAllModules().Where(m => m.Identification != null))
{
    Console.WriteLine($"{module.Module.Name}: {module.Identification.OrderNumber} {module.Identification.SoftwareRevision}");
}
```

`IApiServiceFactory` also exposes `GetApiStationInfoProvider`.

The methods are available through `IApiRequestHandler` and `IApiRequestFactory`.
Third-party implementations of these interfaces must implement these methods.
For an R/H CPU, pass
`ApiPlcRedundancyId.RedundancyId_1` or `RedundancyId_2` to
`PlcReadLoadMemoryInformationAsync`; omit it for a non-redundant CPU.

Synchronous convenience methods run their asynchronous operation on the thread pool and block
until it completes. Prefer the async methods in UI and other asynchronous code. Library
continuations and callbacks may run outside the caller's synchronization context; callbacks
that access UI state must marshal to the UI thread (for example, using `Progress<T>` created
on that thread).

## Dependencies
Package Name | Nuget Package URL | Project URL(s)
------------------|------------------|------------------
NETStandard.Library   | https://www.nuget.org/packages/NETStandard.Library/	| https://dot.net/, https://github.com/dotnet/runtime
Microsoft.SourceLink.GitHub   | https://www.nuget.org/packages/Microsoft.SourceLink.GitHub/	| https://github.com/dotnet/sourcelink
System.Net.Http   | https://www.nuget.org/packages/system.net.http/	| https://dot.net/, https://github.com/microsoft/referencesource/tree/master/System/net/System/Net/Http
Microsoft.Extensions.Logging.Abstractions | https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/ |  https://dot.net/, https://github.com/dotnet/runtime
Newtonsoft.Json   | https://www.nuget.org/packages/Newtonsoft.Json/	| https://www.newtonsoft.com/json, https://github.com/JamesNK/Newtonsoft.Json
GitVersioning   | https://www.nuget.org/packages/Nerdbank.GitVersioning/	| https://github.com/dotnet/Nerdbank.GitVersioning
MimeMapping   | https://www.nuget.org/packages/MimeMapping/	| https://github.com/zone117x/MimeMapping

# Engineering

## Hardware setup
Depending on the plc you are having a different number of sessions can co-exist during operation. For details please check the manual.

## Configuration 
See [ApiHttpClientRequestHandler](#apihttpclientrequesthandler).

## Operation
See [ApiHttpClientRequestHandler](#apihttpclientrequesthandler), if you are able to successfully send the ApiBrowse request and log the responses the setup is fine.

## Error handling
Depending on the requests sent and the plc state there might be errors occurring. As an example there can only be 1 ApiTicket which needs to be closed after use. Therefore when calling e.g. WebApp.CreateResource the result might look like the following:<br>{"error":{"code":4,"message":"No Resources"},"id":"81dcdb3c-0704-454f-94a3-364a75b7eb4d","jsonRpc":"2.0"}<br>In this case the ApiHttpClientRequestHandler will throw an ApiNoResourcesException containing different scenarios when this exception might occur.

# Topics (Web API methods)

## ApiHttpClientRequestHandler
In the following example code you'll have to adjust the IpAddress ("192.168.1.1") and the login for your system - the Login "Anonymous"(previously "Everybody") with the password "" is a default user that is downloaded to the plc for the webserver once the webserver is activated in TIA portal. The used functions would fail for the default case that he doesn't have the permissions call the method (that he tried to call). It is not good practice to give a lot of rights to the user "Anonymous" therefore please adjust the connectionconfiguration to your configured user with a safe password that should be able to call the methods.

To use e.g. the Api Method "Api.Browse" to get all the Methods supported by the PLC Api do the following
```cs
var serviceFactory = new ApiStandardServiceFactory();
var reqHandler = await serviceFactory.GetApiHttpClientRequestHandlerAsync("192.168.1.1", "Anonymous", "");
var apiBrowseResponse = await reqHandler.ApiBrowseAsync();
foreach(var method in apiBrowseResponse.Result)
{
    Console.WriteLine(method.Name);
}
```
**TLS certificate validation:** Keep normal certificate validation enabled. If the PLC certificate
is not trusted, install the PLC certificate or its issuing CA in the appropriate trust store.
Do not use a callback that accepts every certificate. If a custom validator is necessary, it must
validate the expected PLC identity and approved certificate; see the
[connection guide](docs/connection-authentication-and-tickets.md) for the callback scope and
authentication details.
## WebApps
![Gif_WebApp](./docs/screens/Gif_WebApp.gif)
For the PLC WebApps Further Comfort can be accomplished by using the ApiWebAppData and ApiWebAppResource implementations:
Generally you are free to configure everything on your own:
```cs
public static DirectoryInfo CurrentExeDir
{
    get
    {
        string dllPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
        return (new FileInfo(dllPath)).Directory;
    }
}
...
var app = new ApiWebAppData() { Name = "customerExample", State = ApiWebAppState.Enabled };
await requestHandler.WebAppCreateAsync(app);
app = (await requestHandler.WebAppBrowseAsync(app)).Result.Applications.First();
var ticketForCreation = await requestHandler.WebAppCreateResourceAsync(app, "index.html", "text/html", "2020-07-29T14:52:22Z");
await requestHandler.UploadTicketAsync(ticketForCreation.Result, Path.Combine(CurrentExeDir.FullName, "_WebApps", "customerExample", "index.html"));
// (optional) check for the Ticket state
var ticket = (await requestHandler.ApiBrowseTicketsAsync(ticketForCreation.Result)).Result.Tickets.First();
// close the ticket again!
await requestHandler.ApiCloseTicketAsync(ticket.Id);
if (ticket.State != ApiTicketState.Completed)
{
    throw new ApiTicketNotInCompletedStateException(ticket);
}
await requestHandler.WebAppSetDefaultPageAsync(app, "index.html");
// do this in a loop for all resources and perform management yourself OR            
```
but further comfort can be accomplished with:
### AsyncWebAppDeployer, ApiWebAppConfigParser
You can use Implementations to comfortably deploy the apps to the plc with a Deployer and FileParser for your WebAppDirectory:
```cs
var parser = new ApiWebAppConfigParser(
    Path.Combine(CurrentExeDir.FullName, "_WebApps", "customerExample"),
    "WebAppConfig.json",
    serviceFactory.GetApiWebAppResourceBuilder());
app = parser.Parse();
var deployer = serviceFactory.GetApiWebAppDeployer(reqHandler);
await deployer.DeployOrUpdateAsync(app);
var apiWebAppBroseResourcesResponse = await requestHandler.WebAppBrowseResourcesAsync("customerExample");
foreach(var resource in apiWebAppBroseResourcesResponse.Result.Resources)
{
    Console.WriteLine(JsonConvert.SerializeObject(resource, new JsonSerializerSettings() { ContractResolver = new CamelCasePropertyNamesContractResolver(), NullValueHandling = NullValueHandling.Ignore }));
}
```
The Parser and Deployer also use a set of comfort functions - in case you want to know or take a look they are using:
```cs
namespace Siemens.Simatic.S7.Webserver.API.Services.WebApp {
public class ApiResourceHandler {}
public class ApiWebAppResourceBuilder {}
}
```
**Hint**: To ignore this BOM difference, pass `ignoreBOMDifference: true` as the fourth argument to `ApiWebAppConfigParser`, after the required resource builder. For example: `new ApiWebAppConfigParser(path, configFileName, serviceFactory.GetApiWebAppResourceBuilder(), ignoreBOMDifference: true)`.
This is the case because uploading files using javascript on a webpage has shown that the BOM (Byte Order Mark) is not transmitted!
Therefor if you upload a file using javascript and then make the deployer do the comparison between the file locally (windows explorer) and the one on the server(plc) the files would be different since the size is different by three bytes. To get rid of this "false positive" on a difference you can set the ignoreBOMDifference to true - but keep in mind that a change of 3 bytes would then also be accepted as no difference. The deployer would still reupload the file since the last_modified dates would not match!

## PlcProgram Browse Read and Write
The PlcProgram Methods can be used to Browse available variables and to read or write their value.
```cs
...
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.RequestHandler;
using Siemens.Simatic.S7.Webserver.API.Responses;
using Siemens.Simatic.S7.Webserver.API.Models.ApiPlcProgramDataTypes;
...
// PlcProgramRead example: object will work for any plcdatatype that is implemented by the api, you could also provide "bool" here
var boolReadResult = await requestHandler.PlcProgramReadAsync<object>("\"DataTypes\".\"Bool\"");
Console.WriteLine(boolReadResult.Result);
// Tia Data Type "Date_And_Time" and "S5Time" are returned as objects - therefore an Implementation is done as the "ApiDateAndTime" and "ApiS5Time"
ApiResultResponse<ApiDateAndTime> dateAndTimeReadResult = 
    await requestHandler.PlcProgramReadAsync<ApiDateAndTime>("\"DataTypes\".\"TIA_Dates\".\"Date_And_Time\"");
DateTime myDt = dateAndTimeReadResult.Result.GetDateTime();
myDt = (new DateTime(2021, 04, 26, 16, 53, 22).AddMilliseconds(13));
await requestHandler.PlcProgramWriteAsync("\"DataTypes\".\"TIA_Dates\".\"Date_And_Time\"", new ApiDateAndTime(myDt));
dateAndTimeReadResult = 
    await requestHandler.PlcProgramReadAsync<ApiDateAndTime>("\"DataTypes\".\"TIA_Dates\".\"Date_And_Time\"");
Console.WriteLine(dateAndTimeReadResult.Result.GetDateTime().ToString("dd/MM/yyyy hh:mm:ss.fff tt"));
ApiResultResponse<ApiS5Time> s5TimeReadResult = 
    await requestHandler.PlcProgramReadAsync<ApiS5Time>("\"DataTypes\".\"TIA_Dates\".\"S5Time\"");
Console.WriteLine(s5TimeReadResult.Result.GetTimeSpan());
// TIA Data types like "Date", "Time", "LTime", "Time_Of_Day", "LTime_Of_Day" are returned as int/uint values when using
// the "simple" mode for PlcProgram.Read => it makes sense to know how to get those into a DateTime/TimeSpan:
// Example for "Date" (you'll have to adjust this for "Time","LTime",...)
var dateReadResult = await requestHandler.PlcProgramReadAsync<uint>("\"DataTypes\".\"TIA_Dates\".\"Date\"");
DateTime date = new DateTime(1990, 1, 1) + TimeSpan.FromDays(dateReadResult.Result);
date = new DateTime(2021, 04, 26);
// for writing: determine the amount of days that is between 1/1/1990 and the time you want to write => write the value as a uint
// or int or long, ... a number that is no double/float => (2 not 2.0) - thats what the plc expects
TimeSpan ts = date - new DateTime(1990, 1, 1);
await requestHandler.PlcProgramWriteAsync("\"DataTypes\".\"TIA_Dates\".\"Date\"", (uint)ts.TotalDays);
```
Also for these PlcProgram methods there is an Implementation for an ApiPlcProgramData object that can be used for the Api methods:
```cs
...
using System.Collections.Generic;
...
// Do not provide any variable when browsing to browse the "root" "directory" of the plc program data:
List<ApiPlcProgramData> allMyPlcProgramBlocks = (await requestHandler.PlcProgramBrowseAsync(ApiPlcProgramBrowseMode.Children)).Result;
// A DB called "DataTypes" has the variables we care about:
var myPlcProgramDataBlock = allMyPlcProgramBlocks.First(el => el.Name == "DataTypes");
var myPlcProgramDataBlockChildren = (await requestHandler.PlcProgramBrowseAsync(ApiPlcProgramBrowseMode.Children, myPlcProgramDataBlock)).Result;
myPlcProgramDataBlock.Children = myPlcProgramDataBlockChildren;
// It is important to set the Parent list correctly so the variable name will be provided correctly to read/write the value of the variable
foreach(var child in myPlcProgramDataBlock.Children)
{
    child.Parents = new List<ApiPlcProgramData>() { myPlcProgramDataBlock };
}
// Read the value of a variable called "Bool":
var myBool = myPlcProgramDataBlock.Children.First(el => el.Name == "Bool");
myBool.Value = (await requestHandler.PlcProgramReadAsync<bool>(myBool)).Result;
Console.WriteLine(myBool.Value);
// write the "Bool" variable
await requestHandler.PlcProgramWriteAsync(myBool, true);
// and read the value again:
myBool.Value = (await requestHandler.PlcProgramReadAsync<bool>(myBool)).Result;
Console.WriteLine(myBool.Value);
```
To browse a full symbolic path and have the library populate the metadata-rich parent chain, use
`PlcProgramBrowseByPathAsync` on `IApiPlcProgramHandler`. It sends one `PlcProgram.Browse` request per path prefix in a bulk
operation and connects each returned item through `Parents` and `Children`. The path parser
respects quoted names and array indices:
```cs
var plcProgramHandler = serviceFactory.GetPlcProgramHandler(requestHandler);
var day = await plcProgramHandler.PlcProgramBrowseByPathAsync("\"DataTypes\".\"DTL\".\"DAY\"");
```

## Modules
The Modules.* methods of the plc provide access to various data.
### ModulesBrowser
The ModulesBrowser can retrieve all stations available at the plc:
```cs
var browser = new ModulesBrowser(requestHandler, Logger);
var browseResult = await browser.BrowseAllModulesAsync();
```
### Modules.ReadIdentificationMaintenance
Modules.ReadIdentificationMaintenance can be used in the library via 2 ways:
1. By passing generic types (for those (as long as you use the ones from the library) no 'number' parameter is needed):
```cs
var hwIds = await requestHandler.ModulesBrowseAsync(mode: ModulesBrowseMode.Children);
var resp = await requestHandler.ModulesReadIdentificationMaintenanceAsync<ModulesIdentificationMaintenance_IM0_Data>(hwIds.Result.Nodes.FirstOrDefault().Children.First().Hwid, ModulesReadIdentificationMaintenanceType.Actual);
```
2. By passing the number and receiving an 'object'
```cs
var hwIds = await requestHandler.ModulesBrowseAsync(mode: ModulesBrowseMode.Children);
var resp = await requestHandler.ModulesReadIdentificationMaintenanceAsync(hwIds.Result.Nodes.FirstOrDefault().Children.First().Hwid, ModulesReadIdentificationMaintenanceNumber.Im0, ModulesReadIdentificationMaintenanceType.Actual);
```


# Compatibility

Use the following table to find the correct client version for each Plc version (server)

## SIMATIC S7-1500:
Plc Version (S7-1500 + RH) | Client Library Version | S7-1200 G2 | S7-1200
---------------------------|------------------------|------------|---------------
2.9.x                      | 1.0.x                  |            | 4.5.x
2.9.x                      | 2.0.x                  |            | 4.5.x
3.0.x                      | 2.1.x                  |            | 4.6.x
3.1.x                      | 2.2.x                  |            | 4.7.x
4.0.x                      | 3.0.x                  | 1.0.x      | 
4.1.x                      | 3.3.x                  | 4.1.x      | 
4.2.x                      | 3.3.110 (+x)           | 4.2.x      | 

**Hint**: API availability can differ between the library and PLC models. The S7-1200 (G2) may support API calls available on S7-1500 CPUs, but support depends on firmware. Consult the manual for the relevant firmware version.

# Limitations

For outstanding limitations and feature requests, see the [issue tracker](https://github.com/siemens/simatic-s7-webserver-api/issues).

# OPC UA or Web API?

To be honest, I'm not sure that a hard comparison between OPC UA and the Web API is that useful. 

Both flavors of open interoperability to other systems are fully supported and continuously developed by Siemens. Some features are supported by either one or the other, and for the features that are supported by both, it's ultimately up to your preferences. 

**OPC UA** is a widely known and supported **industry standard** developed and maintained by the **OPC Foundation** that was created for a variety of **Plug&Play** communication use cases. Quite in the sense of a strategic orientation of a cross vendor **interoperability**. The focus here is set on data exchange in the most interoperable and efficient way (subscriptions, companion specifications, …). This also includes **plc-to-plc-communication** via OPC Client and Server. 

The focus of the **Web API** rather is **maintenance**, **problem finding** and offering the possibility to implement small and medium-sized **Web Applications**. This API is based on standardized **JSON-RPC** via **HTTPS** communication with a Simatic-specific data model.  

Unfortunately a general performance expectation is hard to calculate as this is highly dependent on use cases, requirements, the given environment and the used system.

For feature-specific details and evaluation of what best suits your use case, please also take a look into the manuals of OPC UA or the Webserver.

# Further Information about PLC (Webserver)

See Also:

## SIMATIC S7-1500:
- SIMATIC S7-1500: https://new.siemens.com/global/en/products/automation/systems/industrial/plc/simatic-s7-1500.html
- SIMATIC S7-1500 Webserver Manual: https://support.industry.siemens.com/cs/us/en/view/59193560
- SIMATIC S7-1500 Manual Collection: https://support.industry.siemens.com/cs/us/en/view/86140384

## SIMATIC S7-1200 G2:
- SIMATIC S7-1200 G2 Manual: https://support.industry.siemens.com/cs/de/de/view/109972011
- 
## SIMATIC S7-1200:
- SIMATIC S7-1200: https://new.siemens.com/global/en/products/automation/systems/industrial/plc/s7-1200.html
- SIMATIC S7-1200 Manual: https://support.industry.siemens.com/cs/ch/en/view/109797241
- SIMATIC S7-1200 Manual: https://support.industry.siemens.com/cs/us/en/view/91696622/45063671307