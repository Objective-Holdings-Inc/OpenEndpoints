using System.Text;
using System.Text.Json;
using Json.Schema;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class RouteTableGoldenTests
{
    [Test]
    public async Task RestAndCatalog_MatchesGoldenAndSchema()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.OpenApi(
                "orders",
                "/items",
                operationId: "GetItem",
                schemaName: "Item",
                schemaBody: """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}}}"""
            ),
            SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot"),
        ]);
        await AssertGolden(result, "rest-and-catalog.openendpoints.routes.json");
    }

    [Test]
    public async Task HostRouted_MatchesGoldenAndSchema()
    {
        var input = SampleDocuments.OpenApi("billing", "/invoices", operationId: "GetInvoice");
        input = new MergeInput
        {
            ServiceId = input.ServiceId,
            Kind = input.Kind,
            Document = input.Document,
            MountPrefix = input.MountPrefix,
            Order = input.Order,
            RouteHints = new RouteHints
            {
                Hosts = ["api.example.test"],
                Protocols = ["http1", "http2", "http3"],
                RequestMicroseconds = 30_000_000,
                IdleMicroseconds = 300_000_000,
                MaxRequestBodyBytes = 10_485_760,
                Policies = ["per-client"],
            },
        };
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await AssertGolden(result, "host-routed.openendpoints.routes.json");
    }

    [Test]
    public async Task WebTransportAndWebSocket_MatchesGoldenAndSchema()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot"),
        ]);
        await AssertGolden(result, "webtransport-websocket.openendpoints.routes.json");
    }

    private static async Task AssertGolden(MergeResult result, string fileName)
    {
        await Assert.That(result.Succeeded).IsTrue();
        var actual = Encoding
            .UTF8.GetString(result.WriteRouteTableUtf8())
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var goldenPath = Path.Combine(AppContext.BaseDirectory, "Golden", "route-table", fileName);
        var expected = File.ReadAllText(goldenPath).Replace("\r\n", "\n", StringComparison.Ordinal);
        await Assert.That(actual).IsEqualTo(expected);

        var schema = SchemaFiles.RouteTableV1();
        using var document = JsonDocument.Parse(actual);
        var evaluation = schema.Evaluate(
            document.RootElement,
            new EvaluationOptions { OutputFormat = OutputFormat.List }
        );
        await Assert.That(evaluation.IsValid).IsTrue();
    }
}
