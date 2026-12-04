using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class OpenApiSchemaTests
{
    [Test]
    public async Task MergedDocument_PassesVendoredOpenApi32Schema()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.OpenApi("orders", "/items", schemaName: "Item"),
            SampleDocuments.Catalog("notes", "Note"),
        ]);
        await Assert.That(result.Succeeded).IsTrue();
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "Schemas", "openapi-3.2.json");
        var schema = JsonSchema.FromText(File.ReadAllText(schemaPath));
        using var document = JsonDocument.Parse(result.WriteOpenApiUtf8());
        var evaluation = schema.Evaluate(
            document.RootElement,
            new EvaluationOptions { OutputFormat = OutputFormat.List }
        );
        await Assert.That(evaluation.IsValid).IsTrue();
    }

    [Test]
    public async Task ValidatorSeam_CanBeReplaced()
    {
        var called = false;
        var engine = new MergeEngine(
            SampleDocuments.Options(),
            validator: new DelegateValidator(_ =>
            {
                called = true;
                return [];
            })
        );
        var result = engine.Merge([SampleDocuments.OpenApi("orders", "/items")]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(called).IsTrue();
    }

    private sealed class DelegateValidator(
        Func<JsonNode, IReadOnlyList<OpenEndpoints.Merge.Diagnostics.MergeDiagnostic>> validate
    ) : OpenEndpoints.Merge.Validation.IOpenApiDocumentValidator
    {
        public IReadOnlyList<OpenEndpoints.Merge.Diagnostics.MergeDiagnostic> Validate(
            JsonNode document
        ) => validate(document);
    }
}
