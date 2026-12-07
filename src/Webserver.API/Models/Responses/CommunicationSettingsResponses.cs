// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
namespace Siemens.Simatic.S7.Webserver.API.Models.Responses
{
    /// <summary>Response to Communication.ReadDnsClientSettings.</summary>
    public class CommunicationDnsClientSettingsResponse : ApiResultResponse<CommunicationDnsClientSettings> { }
    /// <summary>Response to Communication.ReadInterfaceSettings.</summary>
    public class CommunicationInterfaceSettingsResponse : ApiResultResponse<CommunicationInterfaceSettings> { }
    /// <summary>Response to Communication.ReadConnectionResources.</summary>
    public class CommunicationConnectionResourcesResponse : ApiResultResponse<CommunicationConnectionResources> { }
    /// <summary>Response to Communication.ReadActiveConnections.</summary>
    public class CommunicationActiveConnectionsResponse : ApiResultResponse<CommunicationActiveConnections> { }
}
