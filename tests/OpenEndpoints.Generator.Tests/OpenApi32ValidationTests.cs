using System.Text.Json;
using Json.Schema;
using Microsoft.OpenApi;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class OpenApi32ValidationTests
{
    [Test]
    public async Task Sample_document_matches_official_oas_32_schema()
    {
        var path = Path.Combine(
            RepoRoot.Path,
            "samples",
            "Sample.Orders",
            "wwwroot",
            "help",
            "v1",
            "openapi.json"
        );
        await Assert.That(File.Exists(path)).IsTrue();
        var json = await File.ReadAllTextAsync(path);
        await AssertValid(json);
    }

    [Test]
    public async Task Composed_document_matches_official_oas_32_schema()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(Snippets.GetEndpoint());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        await AssertValid(json!);
    }

    [Test]
    public async Task Microsoft_open_api_reads_the_document()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(Snippets.GetEndpoint());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json!));
        var read = OpenApiDocument.Load(stream, "json");
        await Assert.That(read.Document).IsNotNull();
        var diagnostic = read.Diagnostic
            ?? throw new InvalidOperationException("OpenAPI diagnostic is missing.");
        await Assert.That(diagnostic.SpecificationVersion).IsEqualTo(OpenApiSpecVersion.OpenApi3_2);
        await Assert.That(diagnostic.Errors.Count).IsEqualTo(0);
    }

    internal static async Task AssertValid(string json)
    {
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "Vendor", "oas-3.2-schema.json");
        await Assert.That(File.Exists(schemaPath)).IsTrue();
        // JsonSchema.Net 9.7.1 registers the 2020-12 meta-schema's $dynamicAnchor
        // "meta" into the same registry as this document's $defs/schema $dynamicAnchor
        // "meta" when FromFile follows $schema. Dialect is supplied here so the
        // official file stays byte-for-byte and the evaluator does not load that
        // meta-schema document. Swap for the shared OpenTransport validator later.
        var schemaText = await File.ReadAllTextAsync(schemaPath);
        var schema = JsonSchema.FromText(
            schemaText,
            new BuildOptions
            {
                Dialect = Dialect.Draft202012,
                SchemaRegistry = new SchemaRegistry(),
            }
        );
        using var document = JsonDocument.Parse(json);
        var result = schema.Evaluate(
            document.RootElement,
            new EvaluationOptions { OutputFormat = OutputFormat.List }
        );
        if (!result.IsValid)
        {
            var details = string.Join(
                "\n",
                (result.Details ?? [])
                    .Where(static d => !d.IsValid)
                    .Select(static d => d.ToString())
            );
            throw new InvalidOperationException("OAS 3.2 schema refused the document:\n" + details);
        }
    }
}
