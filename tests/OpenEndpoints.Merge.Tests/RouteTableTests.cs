using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class RouteTableTests
{
    [Test]
    public async Task RouteTableIsReadableWithoutProxyTypes()
    {
        var openApi = SampleDocuments.OpenApi("orders", "/items");
        var catalog = SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);
        await Assert.That(result.Succeeded).IsTrue();
        var json = System.Text.Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(json).Contains("\"version\": 1");
        await Assert.That(json).Contains("\"shape\": \"rest\"");
        await Assert.That(json).Contains("webtransport");
        await Assert.That(json).Contains("websocket");
        await Assert.That(json.Contains("Yarp", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert
            .That(json.Contains("ReverseProxy", StringComparison.OrdinalIgnoreCase))
            .IsFalse();
        await Assert
            .That(
                typeof(MergeEngine)
                    .Assembly.GetReferencedAssemblies()
                    .Any(static r =>
                        (r.Name ?? "").Contains("Yarp", StringComparison.OrdinalIgnoreCase)
                    )
            )
            .IsFalse();
    }
}
