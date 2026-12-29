// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Tests.Fixtures;

internal static class SampleDocuments
{
    public static MergeOptions Options(string title = "Platform API", string version = "1.0.0") =>
        new()
        {
            Title = title,
            Version = version,
            Servers = ["https://api.example.test"],
        };

    public static MergeInput OpenApi(
        string service,
        string path,
        string method = "get",
        string? operationId = null,
        string? schemaName = null,
        string? schemaBody = null,
        string? mountPrefix = null,
        string? extraComponents = null,
        int order = 0
    )
    {
        operationId ??= "Op" + service;
        schemaName ??= service + "Dto";
        schemaBody ??=
            """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}}}""";
        var json = $$"""
            {
              "openapi": "3.2.0",
              "info": { "title": "{{service}}", "version": "1.0.0" },
              "paths": {
                "{{path}}": {
                  "{{method}}": {
                    "operationId": "{{operationId}}",
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "$ref": "#/components/schemas/{{schemaName}}" }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "{{schemaName}}": {{schemaBody}}
                }
              }
            }
            """;
        if (extraComponents is not null)
        {
            json = extraComponents;
        }

        return new MergeInput
        {
            ServiceId = service,
            Kind = DocumentKindNames.OpenApi,
            Document = StrictJsonParser.Parse(json, MergeOptions.Default, service),
            MountPrefix = mountPrefix,
            Order = order,
        };
    }

    public static MergeInput Catalog(
        string service,
        string typeName,
        string memberName = "id",
        string memberType = "uuid",
        string? mount = null
    )
    {
        var mountJson = mount is null ? "" : $""", "mount": "{mount}" """;
        var json = $$"""
            {
              "format": "1.0",
              "info": { "title": "{{service}}", "version": "1.0" },
              "types": [
                {
                  "name": "{{typeName}}",
                  "entry": "object",
                  "members": [
                    { "name": "{{memberName}}", "type": "{{memberType}}", "position": 0 }
                  ]
                }
              ],
              "services": [
                {
                  "id": "{{service}}",
                  "pattern": "{{service}}",
                  "hubs": [],
                  "operations": []
                  {{mountJson}}
                }
              ]
            }
            """;
        return new MergeInput
        {
            ServiceId = service,
            Kind = DocumentKindNames.OpenTransport,
            Document = StrictJsonParser.Parse(json, MergeOptions.Default, service),
        };
    }

    public static MergeInput FromJson(
        string service,
        string kind,
        string json,
        string? mount = null,
        int order = 0
    ) =>
        new()
        {
            ServiceId = service,
            Kind = kind,
            Document = StrictJsonParser.Parse(json, MergeOptions.Default, service),
            MountPrefix = mount,
            Order = order,
        };

    public static JsonObject RequireOpenApi(MergeResult result)
    {
        if (result.OpenApi is null)
        {
            throw new InvalidOperationException(
                "Merge failed: "
                    + string.Join(
                        "; ",
                        result.Report.Diagnostics.Select(static d => d.Code + " " + d.Message)
                    )
            );
        }

        return result.OpenApi;
    }
}
