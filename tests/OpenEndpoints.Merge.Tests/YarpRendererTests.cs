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

    // Finding 10: ToTimeout rejects non-positive and overflowing microsecond counts.
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    [Arguments(long.MaxValue)]
    public async Task Renderer_RejectsOutOfRangeTimeoutMicroseconds(long microseconds)
    {
        var table = new RouteTable
        {
            Services = [],
            Routes =
            [
                new RouteEntry
                {
                    Service = "orders",
                    Path = "/orders/items",
                    Methods = ["GET"],
                    Shape = "rest",
                    Destination = "orders",
                    RequestMicroseconds = microseconds,
                },
            ],
        };

        await Assert
            .That(() => YarpConfigRenderer.Render(table))
            .Throws<ArgumentOutOfRangeException>();
    }

    // R17 Security Nit N3: Whitespace Destination does not throw ArgumentException in YarpConfigRenderer.
    [Test]
    public async Task Round17_Renderer_HandlesWhitespaceDestinationWithoutThrowing()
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
                    Destination = "   ",
                },
            ],
            Routes = [],
        };
        var yarp = Encoding.UTF8.GetString(YarpConfigRenderer.WriteUtf8(table));
        await Assert.That(yarp.Contains("\"Address\"", StringComparison.Ordinal)).IsFalse();
    }

    // R18 Security Should S4: YarpConfigRenderer omits Address for Destination containing whitespace,
    // control characters, or URI delimiters without throwing.
    [Test]
    [Arguments("a/b")]
    [Arguments("a\\b")]
    [Arguments("a@b")]
    [Arguments("a?b")]
    [Arguments("a#b")]
    [Arguments("a\nb")]
    [Arguments("a b")]
    public async Task Round18_Renderer_RejectsDelimiterAndControlDestination(string destination)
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
                    Destination = destination,
                },
            ],
            Routes = [],
        };
        var yarp = Encoding.UTF8.GetString(YarpConfigRenderer.WriteUtf8(table));
        await Assert.That(yarp.Contains("\"Address\"", StringComparison.Ordinal)).IsFalse();
    }
}
