// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class RouteHintConflictTests
{
    [Test]
    public async Task DifferentHostsInDocumentAndConfig_AreOem1116()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "orders", "version": "1.0.0" },
              "x-openendpoints-route": { "hosts": ["doc.example.test"] },
              "paths": {
                "/items": {
                  "get": {
                    "operationId": "GetItem",
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """;
        var input = SampleDocuments.FromJson("orders", "openapi", json);
        input = new MergeInput
        {
            ServiceId = input.ServiceId,
            Kind = input.Kind,
            Document = input.Document,
            RouteHints = new RouteHints { Hosts = ["api.example.test"] },
        };
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.RouteHintConflict))
            .IsTrue();
    }

    [Test]
    public async Task IdenticalHostsInDocumentAndConfig_Succeed()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "orders", "version": "1.0.0" },
              "x-openendpoints-route": { "hosts": ["api.example.test"] },
              "paths": {
                "/items": {
                  "get": {
                    "operationId": "GetItem",
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """;
        var input = SampleDocuments.FromJson("orders", "openapi", json);
        input = new MergeInput
        {
            ServiceId = input.ServiceId,
            Kind = input.Kind,
            Document = input.Document,
            RouteHints = new RouteHints { Hosts = ["api.example.test"] },
        };
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.RouteTable!.Services[0].Hosts[0]).IsEqualTo("api.example.test");
    }
}
