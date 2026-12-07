# Alarms and diagnostics

The request handler provides alarm, diagnostic-buffer, syslog, and communication-diagnostic
calls. The PLC's configured permissions and firmware determine which methods are available.
In particular, the communication diagnostic methods documented in the README require the
PLC's `read_diagnostics` authorization.

## Alarms

`ApiAlarmsBrowseAsync(CultureInfo language, ...)` retrieves alarm entries in the requested
language. The default page size is 50 and the documented maximum is 5,000. Use `count: 0` to
request the metadata without entries. You can request a specific alarm ID or supply filters;
the PLC does not allow the `alarm_id` and `count` filters together. `Alarms.Browse` requires
`read_diagnostics` authorization.

To acknowledge an alarm, pass the alarm's **acknowledgement ID** from the browse response to
`AlarmsAcknowledgeAsync(id)`. The method returns `true` even if no alarm was acknowledged, so
do not treat that response alone as confirmation that a particular alarm changed state.

To request up to 5,000 active alarms, specify `count: 5000` and compare the number returned
with `Count_Current`:

```csharp
var response = await requestHandler.ApiAlarmsBrowseAsync(
    CultureInfo.GetCultureInfo("en-US"),
    count: 5000,
    cancellationToken: cancellationToken);
var alarms = response.Result;
if (alarms == null || (alarms.Entries?.Count ?? 0) != alarms.Count_Current)
    throw new InvalidOperationException("The alarm response is incomplete.");
```

The count comparison detects a short response; it does not guarantee a transactional snapshot
if alarms change during the read. `Last_Modified` can help detect changes between requests,
but its .NET `DateTime` representation has 100-nanosecond precision.

## Diagnostic buffer

`ApiDiagnosticBufferBrowseAsync(language, count, filters, cancellationToken)` exposes a
single PLC browse request. Use `DiagnosticBufferRetriever.RetrieveAllAsync(...)` to request
all entries and handle a buffer that changes during retrieval:

```csharp
var diagnosticBufferRetriever = serviceFactory.GetDiagnosticBufferRetriever(requestHandler);
var buffer = await diagnosticBufferRetriever.RetrieveAllAsync(
    CultureInfo.GetCultureInfo("en-US"),
    cancellationToken: cancellationToken);
```

The retriever caches the reported buffer capacity (`Count_Max`) after its first request and
uses it for later calls. If the buffer changes while pages are being read, it attempts to
merge entries; when it cannot establish a complete result, it can return a short fallback
response. Compare `Entries.Count` with `Count_Current` when completeness matters. A retrieved
buffer is not a transactional snapshot.

## Syslog

Use `ApiSyslogBrowseAsync(...)` for a single page, or the factory-provided
`ISyslogHandler.RetrieveAllAsync(...)` to traverse entries retained in the PLC's ring buffer:

```csharp
var syslogHandler = serviceFactory.GetSyslogHandler(requestHandler);
var syslog = await syslogHandler.RetrieveAllAsync(
    ApiPlcRedundancyId.StandardPLC,
    cancellationToken);
```

Entries are returned newest first. `Count_Total` is cumulative since startup and can exceed
the number still retained in the ring buffer; it is not a promise that all historical events
are available. Events arriving during traversal may not be included. On an R/H system, select
the relevant redundancy ID to read the primary or backup PLC.

The lower-level `ApiSyslogBrowseAsync` supports `count` and `first` for paging. A count of zero
returns metadata without entries. On R/H systems, provide the required redundancy ID.

## Other communication diagnostics

The handler also supports:

* `CommunicationReadDnsClientSettingsAsync()`
* `CommunicationReadInterfaceSettingsAsync(hwid)`; pass the interface hardware ID.
* `CommunicationReadConnectionResourcesAsync()`
* `CommunicationReadActiveConnectionsAsync(language)`; pass the requested response language.
* `CommunicationReadProtocolResourcesAsync()`

The DNS, interface, connection-resource, and active-connection methods require the PLC's
`read_diagnostics` authorization. `CommunicationReadProtocolResourcesAsync()` is also
available; check the PLC's permissions and manual for its requirements. The communication
response models expose address data and conversion helpers; see the examples in the
[README](../README.md#functionality).
