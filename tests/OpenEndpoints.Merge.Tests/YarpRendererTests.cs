// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Tests.Fixtures;
using OpenEndpoints.Merge.Yarp;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class YarpRendererTests
{
    [Test]
    public async Task Renderer_WritesReverseProxyJsonWithoutLeakingIntoRouteTable()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.OpenApi("orders", "/items", operationId: "GetItem"),
            SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot"),
        ]);
        await Assert.That(result.Succeeded).IsTrue();
        var tableJson = Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(tableJson.Contains("ReverseProxy", StringComparison.Ordinal)).IsFalse();
        await Assert.That(tableJson.Contains("Yarp", StringComparison.OrdinalIgnoreCase)).IsFalse();

        var yarp = Encoding.UTF8.GetString(YarpConfigRenderer.WriteUtf8(result.RouteTable!));
        await Assert.That(yarp).Contains("\"ReverseProxy\"", StringComparison.Ordinal);
        await Assert.That(yarp).Contains("\"ClusterId\": \"orders\"", StringComparison.Ordinal);
        await Assert.That(yarp).Contains("\"Address\": \"http://notes\"", StringComparison.Ordinal);
    }

    [Test]
    public async Task Renderer_DoesNotBakeLoopbackDestinationAddress()
    {
        var table = new RouteTable
        {
            Services =
            [
                new RouteServiceEntry
                {
                    Service = "orders",
                    Prefix = "/orders",
                    StripPrefix = true,
                    Destination = "127.0.0.1:8080",
                },
            ],
            Routes = [],
        };
        var yarp = Encoding.UTF8.GetString(YarpConfigRenderer.WriteUtf8(table));
        await Assert
            .That(yarp.Contains("http://127.0.0.1:8080", StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(yarp.Contains("\"Address\"", StringComparison.Ordinal)).IsFalse();
    }
}
