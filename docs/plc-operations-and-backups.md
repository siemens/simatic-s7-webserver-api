# PLC operations and backups

`IApiRequestHandler` exposes PLC operating-mode, clock, runtime, memory, and project-information
calls. The service factory also provides `IApiBackupHandler` to manage backup files and their
ticket transfers.

The PLC model, firmware, configuration, and account permissions determine which calls are
available. Check the matching Webserver manual and the methods returned by `ApiBrowseAsync()`
before relying on an operation.

## Read and change operating mode

Read the current mode with `PlcReadOperatingModeAsync()`. `PlcRequestChangeOperatingModeAsync()`
requests RUN or STOP; changing mode can interrupt production and should only be done when
authorized and planned.

```csharp
var currentMode = await requestHandler.PlcReadOperatingModeAsync(
    ApiPlcRedundancyId.StandardPLC, cancellationToken);

await requestHandler.PlcRequestChangeOperatingModeAsync(
    ApiPlcOperatingMode.Stop,
    ApiPlcRedundancyId.StandardPLC,
    cancellationToken);
```

For an S7-1500 R/H system, supply the redundancy ID for the CPU being addressed
(`ApiPlcRedundancyId.RedundancyId_1` or `RedundancyId_2`). `StandardPLC` is the default for
standard CPUs. The accepted mode-change requests are RUN and STOP; the other values in
`ApiPlcOperatingMode` describe reported states and are not requests to set those states.

## Clock and time settings

`PlcReadSystemTimeAsync()` returns the PLC's UTC system time.
`PlcSetSystemTimeAsync(DateTime)` sets it; use a UTC `DateTime`, for example `DateTime.UtcNow`.
`PlcReadTimeSettingsAsync()` reads the local-time configuration, and
`PlcSetTimeSettingsAsync(TimeSpan utcOffset, DaylightSavingsRule daylightSavings = null)` sets
the UTC offset and optional daylight-saving rule. The offset is relative to UTC; omitting the
rule means the offset alone is used to calculate local time.

## Runtime, memory, and project information

Use the following calls for read-only information:

* `PlcReadRuntimeInformationAsync()` for PLC runtime information.
* `PlcReadMemoryInformationAsync()` for memory information.
* `PlcReadLoadMemoryInformationAsync()` for load-memory information.
* `ProjectReadInformationAsync()` for project information.

For an R/H CPU, pass `ApiPlcRedundancyId.RedundancyId_1` or
`ApiPlcRedundancyId.RedundancyId_2` to `PlcReadLoadMemoryInformationAsync`. Omit the
redundancy ID for a standard CPU.

## Create and download a backup

The convenience handler creates the backup, downloads its ticket, and returns the local file:

```csharp
var backupHandler = serviceFactory.GetApiBackupHandler(requestHandler);
var backupFile = await backupHandler.DownloadBackupAsync(
    pathToDownloadDirectory: @"C:\PLCBackups",
    overwriteExistingFile: false,
    cancellationToken: cancellationToken);
```

The download directory must already exist. If no directory or backup name is supplied, the
handler uses its default download location and the name suggested by the PLC. Set
`overwriteExistingFile` only when replacing an existing local file is intended.

At the lower level, `PlcCreateBackupAsync()` returns a ticket ID. Use the ticket APIs to download
the backup and close the ticket when finished; see the
[ticket guide](connection-authentication-and-tickets.md).

## Restore a backup

Restore is disruptive: the PLC must be in STOP, and the restore workflow can reboot it twice.
The handler waits for the PLC to return, reauthenticates with the supplied credentials, and
continues the restore. Make sure the file exists, the credentials remain available for those
relogins, and the timeout is appropriate for the device and network.

```csharp
await backupHandler.RestoreBackupAsync(
    restoreFilePath: backupFile.FullName,
    userName: username,
    password: password,
    timeOut: TimeSpan.FromMinutes(5),
    externalCancellationToken: cancellationToken);
```

The default reboot timeout is three minutes. Cancellation stops the client-side operation; it
does not guarantee that an operation already accepted by the PLC is rolled back. Plan and
supervise restores accordingly.
