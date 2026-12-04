using System.Text.Json;
using Json.Schema;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class SampleGatewayTests
{
    [Test]
    public async Task SampleGateway_BuildOutputPassesOpenApi32AndHasNoDuplicateEntity()
    {
        var wwwroot = Path.Combine(FindRepoRoot(), "samples", "Sample.Gateway", "wwwroot");
        var openApiPath = Path.Combine(wwwroot, "openapi.json");
        var reportPath = Path.Combine(wwwroot, "merge-report.json");
        var routesPath = Path.Combine(wwwroot, "openendpoints.routes.json");
        await Assert.That(File.Exists(openApiPath)).IsTrue();
        await Assert.That(File.Exists(reportPath)).IsTrue();
        await Assert.That(File.Exists(routesPath)).IsTrue();

        var schema = SchemaFiles.OpenApi32();
        using var document = JsonDocument.Parse(File.ReadAllBytes(openApiPath));
        var evaluation = schema.Evaluate(
            document.RootElement,
            new EvaluationOptions { OutputFormat = OutputFormat.List }
        );
        await Assert.That(evaluation.IsValid).IsTrue();

        using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
        await Assert.That(report.RootElement.GetProperty("hasErrors").GetBoolean()).IsFalse();
        var links = report.RootElement.GetProperty("entityLinks");
        await Assert.That(links.GetArrayLength()).IsEqualTo(1);
        await Assert.That(links[0].GetProperty("name").GetString()).IsEqualTo("Item");

        var openApiText = File.ReadAllText(openApiPath);
        await Assert
            .That(openApiText.Contains("localhost", StringComparison.OrdinalIgnoreCase))
            .IsFalse();
        await Assert.That(openApiText.Contains("127.0.0.1", StringComparison.Ordinal)).IsFalse();

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (
            document.RootElement.TryGetProperty("components", out var components)
            && components.TryGetProperty("schemas", out var schemas)
        )
        {
            foreach (var property in schemas.EnumerateObject())
            {
                await Assert.That(names.Add(property.Name)).IsTrue();
            }
        }
    }

    private static string FindRepoRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "OpenEndpoints.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("OpenEndpoints.slnx was not found.");
    }
}
