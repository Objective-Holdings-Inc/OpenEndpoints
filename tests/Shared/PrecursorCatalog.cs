// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.TestSupport;

/// <summary>
/// A catalog in the precursor dialect of a consuming application, reduced to one type and one
/// hub operation under invented names. The dialect names its version <c>version</c>, lists its
/// serializers, types its members with <c>kind</c> objects and its operations with a bare
/// <c>pattern</c>: none of that is catalog format 1.0, and no reader of this repository accepts it.
/// </summary>
internal static class PrecursorCatalog
{
    internal const string Json = """
        {
          "version": "1.0",
          "info": { "title": "Example API" },
          "serializers": [
            { "id": "msgpack", "contentType": "application/msgpack" },
            { "id": "json", "contentType": "application/json" }
          ],
          "defaultSerializer": "msgpack",
          "types": [
            {
              "id": "PingDto",
              "kind": "object",
              "obsolete": false,
              "description": "PingDto",
              "properties": [
                {
                  "name": "id",
                  "type": { "kind": "uuid", "nullable": false },
                  "nullable": false,
                  "obsolete": false,
                  "description": "Id"
                }
              ]
            }
          ],
          "services": [
            {
              "id": "example",
              "pattern": null,
              "hubs": [
                {
                  "id": "ping",
                  "pattern": "ping",
                  "displayName": "Ping",
                  "security": { "roles": ["User"] },
                  "operations": [
                    {
                      "pattern": "ping",
                      "shape": "unary",
                      "method": "POST",
                      "initiator": "client",
                      "parameters": [],
                      "request": { "kind": "ref", "nullable": false, "id": "PingDto" },
                      "response": { "kind": "ref", "nullable": false, "id": "PingDto" },
                      "serializers": ["msgpack", "json"],
                      "transports": ["websocket", "webtransport"],
                      "problems": [401],
                      "obsolete": false
                    }
                  ]
                }
              ]
            }
          ]
        }
        """;
}
