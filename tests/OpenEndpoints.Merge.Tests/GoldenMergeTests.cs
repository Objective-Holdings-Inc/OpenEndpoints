using System.Text;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class GoldenMergeTests
{
    [Test]
    public async Task TwoServiceMerge_MatchesGoldenBytes()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}}}"""
        );
        var catalog = SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);
        await Assert.That(result.Succeeded).IsTrue();
        var actual = Encoding
            .UTF8.GetString(result.WriteOpenApiUtf8())
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var goldenPath = Path.Combine(
            AppContext.BaseDirectory,
            "Golden",
            "two-service.openapi.json"
        );
        if (!File.Exists(goldenPath))
        {
            throw new FileNotFoundException(goldenPath);
        }

        var expected = File.ReadAllText(goldenPath).Replace("\r\n", "\n", StringComparison.Ordinal);
        await Assert.That(actual).IsEqualTo(expected);
    }
}
