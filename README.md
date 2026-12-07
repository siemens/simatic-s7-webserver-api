![1518F](./docs/screens/1518F.png)
# WebserverApi Client Library for .NET
This package targets .NET Framework 4.8, .NET Standard 2.0, and .NET 10.0 and 11.0. NuGet may select a compatible package asset for other frameworks; those are not additional target-specific builds. The library provides methods for calling the PLC Webserver API using HttpClient.

* Package name: **Siemens.Simatic.S7.Webserver.API**

# Table of contents
- [WebserverApi Client Library for .NET](#webserverapi-client-library-for-net)
- [Table of contents](#table-of-contents)
- [License](#license)
- [Introduction](#introduction)
  - [Overview](#overview)
  - [Functionality](#functionality)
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
    * ApiDirectoryHandler: Browse, deploy, update, and delete directory resources on the PLC; directory download and delta download are not implemented
* Backups
    * ApiBackupHandler: Download/Restore a backup
* Modules
    * ModulesBrowser: Get all available modules.

## Functionality
The Functionalities come together in the [ApiHttpClientRequestHandler](#apihttpclientrequesthandler) that implements the IAsyncApiRequesthandler (and also in any implementation of the IApiRequestHandler - not given by example). 

Further examples of usage are also provided in the UnitTests of the component.

The request handler supports `Communication.ReadDnsClientSettings`,
`Communication.ReadInterfaceSettings`, `Communication.ReadConnectionResources`, and
`Communication.ReadActiveConnections`. The last method requires a `CultureInfo` for
the requested response language. Interface settings require the interface hardware ID.
These diagnostic methods require the PLC's `read_diagnostics` authorization.
Their data models use value equality, including ordered, null-aware array comparisons.
Because the models are mutable, avoid changing them while they are used as hash keys.

`ModulesUpdateFirmwareAsync(hwid)` initiates an update and returns a ticket ID; upload the
firmware file using `IApiTicketHandler.HandleUploadAsync(ticketId, filePath)`. The PLC
requires `update_firmware` authorization and the documented operating conditions.
PLCSIM Advanced does not actually perform firmware updates.

The methods are available through `IApiRequestHandler` and `IApiRequestFactory`.
Third-party implementations of these interfaces must implement the new members.
For an R/H CPU, pass
`ApiPlcRedundancyId.RedundancyId_1` or `RedundancyId_2` to
`PlcReadLoadMemoryInformationAsync`; omit it for a non-redundant CPU.

The explicit `PlcCommunicationIntegrationTests` exercise these methods against a
simulator at `192.168.2.3`, using the `Anonymous` account and an empty password.
They temporarily bypass certificate validation for that address; use only on a trusted
test network. The account needs `read_diagnostics` permission. To run them with .NET 10:

```powershell
dotnet test tests\Webserver.API.UnitTests\Webserver.Api.UnitTests.csproj --framework net10.0 --filter "FullyQualifiedName~PlcCommunicationIntegrationTests" --logger "console;verbosity=detailed"
```

The firmware test is additionally skipped unless `S7_INTEGRATION_FIRMWARE_UPDATE=1`.
It initiates an update request, then closes the ticket without uploading a file; it requires
`update_firmware` permission and STOP mode and can affect a real PLC. Set the environment
variable only after verifying the target is the intended simulator:

```powershell
$env:S7_INTEGRATION_FIRMWARE_UPDATE = "1"
dotnet test tests\Webserver.API.UnitTests\Webserver.Api.UnitTests.csproj --framework net10.0 --filter "FullyQualifiedName=Webserver.API.UnitTests.PlcCommunicationIntegrationTests.UpdateFirmware_RequestTicketOnly" --logger "console;verbosity=detailed"
Remove-Item Env:\S7_INTEGRATION_FIRMWARE_UPDATE
```

The load-memory test omits the
redundancy ID and is intended for a non-R/H CPU.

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
**Hint**: The PLC Certificate is by default not accepted by your PC - therefor you have to either download and store the certificate in the trusted root ca certificates (preferably!) or implement the validation callback for your system - a "plain" check for => true is not good practice but it will get you started in case you dont want to download and install the certificate.
```cs
...
using System.Net;
...
// For .net48
ServicePointManager.ServerCertificateValidationCallback += (sender, certificate, chain, sslPolicyErrors) => true;
// For .NET 10.0 and greater (the package's net10.0+ targets)
Siemens.Simatic.S7.Webserver.API.Services.ServerCertificateCallback.CertificateCallback = (sender, cert, chain, sslPolicyErrors) => true;
```
Of course you can also implement a check for the sender and so on.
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
// now we want to read the value of a variable called "Bool":
var myBool = myPlcProgramDataBlock.Children.First(el => el.Name == "Bool");
myBool.Value = (await requestHandler.PlcProgramReadAsync<bool>(myBool)).Result;
Console.WriteLine(myBool.Value);
// write the "Bool" variable
await requestHandler.PlcProgramWriteAsync(myBool, true);
// and read the value again:
myBool.Value = (await requestHandler.PlcProgramReadAsync<bool>(myBool)).Result;
Console.WriteLine(myBool.Value);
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

**Hint**: This Library supports more API calls than the current S7-1200 (G2) does - the S7-1200 (G2) will likely(!) support the API calls of last version of the s7-1500 but this does NOT necessarily have to be the case - for details please always check the manual for the according version.

# Limitations

Currently some Features are not implemented yet. Check out the [Issues](https://github.com/siemens/simatic-s7-webserver-api/issues) to get further information about open issues.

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