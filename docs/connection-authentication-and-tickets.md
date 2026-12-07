# Connection, authentication, and tickets

## Create an authenticated request handler

`ApiStandardServiceFactory` creates the HTTPS client, logs in, and initializes an
`IApiRequestHandler`. Pass the PLC host name or IP address without an `https://` prefix; the
factory builds the HTTPS endpoint.

```csharp
var serviceFactory = new ApiStandardServiceFactory();
var requestHandler = await serviceFactory.GetApiHttpClientRequestHandlerAsync(
    "192.168.1.1",
    username,
    password,
    cancellationToken);
```

Use a configured account with only the permissions the application needs. The default
connection configuration uses a ten-minute timeout and discards its stored password after
connecting. When supplying your own `HttpClientConnectionConfiguration`, review its timeout,
redirect, connection-close, and `DiscardPasswordAfterConnect` settings. Never log or serialize
credentials.

The factory's asynchronous methods accept a `CancellationToken`; prefer them in asynchronous
applications. Synchronous convenience methods block while the async operation runs and should
not be used on UI threads.

## TLS certificate trust

Keep the platform's normal TLS certificate validation enabled. If the PLC certificate is not
trusted, install the PLC certificate or its issuing CA in the appropriate operating-system
trust store. Do not use a certificate callback that unconditionally returns `true`.

The library exposes `ServerCertificateCallback.CertificateCallback` on .NET 6 and later. It is
a static callback used when the factory creates an `HttpClient`, so changing it affects client
creation process-wide. Set it before creating clients and only use a custom validator when it
checks the expected PLC identity and an approved certificate. On .NET Framework, the
certificate-validation hook is provided by the platform; prefer configuring trust rather than
disabling validation.

## Authentication modes and WebApp cookies

The factory accepts an optional `ApiAuthenticationMode` when creating a handler or client.
Modes include `Local`, `Static`, `Disabled`, and `Umc`; which modes are valid depends on the
PLC's configured user management. Use the mode configured for the target PLC rather than
assuming every mode is supported.

To request a cookie for protected user-defined WebApp pages, use the `GetHttpClientAsync`
overload with `include_web_application_cookie: true`. It returns an
`HttpClientAndWebAppCookie`, containing the authenticated `HttpClient` and
`WebApplicationCookie`. Treat the cookie as a credential. It is for accessing protected
WebApp pages; it is distinct from the `X-Auth-Token` used by the API client.

The request handler also exposes `ApiLoginAsync`, `ApiLogoutAsync`, `ApiChangePasswordAsync`,
`ApiGetPermissionsAsync`, and `ReLoginAsync` for workflows that need explicit control. Call
`ApiLogoutAsync()` when the session is no longer needed.

Session keep-alive is opt-in. Start `AutoExtendSessionAsync` to send `Api.Ping` every 30 seconds,
or pass a custom interval. The returned task runs until its cancellation token is cancelled; await
it so ping failures are observed. Stop it before logging out. Confirm that `Api.Ping` extends the
session on the target PLC and firmware, and choose an interval shorter than the PLC's idle timeout.

```csharp
using var keepAliveCancellation = new CancellationTokenSource();
var keepAliveTask = requestHandler.AutoExtendSessionAsync(keepAliveCancellation.Token);

try
{
    // Keep using the request handler while the keep-alive task runs.
}
finally
{
    keepAliveCancellation.Cancel();
    try
    {
        await keepAliveTask;
    }
    catch (OperationCanceledException) when (keepAliveCancellation.IsCancellationRequested)
    {
    }
    finally
    {
        await requestHandler.ApiLogoutAsync(CancellationToken.None);
    }
}
```

## Ticket uploads and downloads

Several PLC operations return a ticket ID for a file transfer. The low-level
`UploadTicketAsync`, `DownloadTicketAsync`, `ApiBrowseTicketsAsync`, and `ApiCloseTicketAsync`
methods let you manage the transfer directly. Close tickets when finished; PLCs may limit the
number of active tickets.

For a managed file transfer, use `IApiTicketHandler` from the service factory:

```csharp
var ticketHandler = serviceFactory.GetApiTicketHandler(requestHandler);
var completedTicket = await ticketHandler.HandleUploadAsync(
    ticketId,
    filePath,
    cancellationToken);
```

`HandleUploadAsync` and `HandleDownloadAsync` check the ticket state by default and manage
ticket closure as part of the transfer. The upload helper closes in a `finally` block. If a
download fails before its response is written and checked, close or inspect the ticket
explicitly. An incomplete ticket is reported rather than treating its ID as proof of success.
`CheckAfterUpload` and `CheckAfterDownload` can disable the state check, but should only be
changed when the caller has another way to verify completion.

When using low-level transfer methods, manage the ticket explicitly and close it even when
handling an error:

```csharp
try
{
    await requestHandler.UploadTicketAsync(ticketId, filePath, cancellationToken);
    var status = await requestHandler.ApiBrowseTicketsAsync(ticketId, cancellationToken);
    // Inspect the ticket state before treating the transfer as complete.
}
finally
{
    await requestHandler.ApiCloseTicketAsync(ticketId, CancellationToken.None);
}
```

Use the task-specific helpers where possible. For example, `ApiBackupHandler`,
`ApiFileHandler`, `ApiResourceHandler`, and `ApiFirmwareUpdater` build on ticket transfers to
provide higher-level workflows.
