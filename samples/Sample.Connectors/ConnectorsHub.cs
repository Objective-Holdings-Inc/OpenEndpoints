// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using OpenEndpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace Sample.Connectors;

public sealed class ConnectorsHub : Hub<ConnectorsHub>, IHub
{
    public static string Id => "connectors";

    public static string Pattern => "connectors";

    public static IReadOnlyCollection<Enum>? Roles => [AppRoles.User];

    public sealed class StreamOperation : IHubOperation<AccountStreamMessage, AccountStreamMessage>
    {
        public static string Name => "Stream";

        public static string Pattern => "stream";

        public static OperationShapes Shape => OperationShapes.Duplex;

        public static EndpointMethods Method => EndpointMethods.Get;

        public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];

        public static IReadOnlyCollection<HttpStatusCode> Problems =>
            [HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden];
    }
}
