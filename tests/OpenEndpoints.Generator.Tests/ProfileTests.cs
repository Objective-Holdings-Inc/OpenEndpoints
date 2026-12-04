using System.Text.Json;
using Json.Schema;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class ProfileTests
{
    [Test]
    public async Task Sample_profile_matches_shipped_schema()
    {
        var schemaPath = Path.Combine(
            RepoRoot.Path,
            "src",
            "OpenEndpoints.Generator",
            "profile.schema.json"
        );
        var profilePath = Path.Combine(
            RepoRoot.Path,
            "samples",
            "Sample.Orders",
            "openendpoints.profile.json"
        );
        var schema = JsonSchema.FromText(
            await File.ReadAllTextAsync(schemaPath),
            new BuildOptions
            {
                Dialect = Dialect.Draft202012,
                SchemaRegistry = new SchemaRegistry(),
            }
        );
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(profilePath));
        var result = schema.Evaluate(document.RootElement);
        await Assert.That(result.IsValid).IsTrue();
    }
}
