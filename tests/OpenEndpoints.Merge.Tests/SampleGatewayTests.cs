using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class SampleGatewayTests
{
    [Test]
    public async Task SampleGateway_BuildOutputPassesOpenApi32AndHasNoDuplicateEntity()
    {
        // Merge the committed sample config into a per-test folder: no dependency on a prior
        // build of the sample (its wwwroot is git-ignored build output).
        var sample = Path.Combine(FindRepoRoot(), "samples", "Sample.Gateway");
        var wwwroot = Path.Combine(
            AppContext.BaseDirectory,
            "sample-" + Guid.NewGuid().ToString("N")
        );
        try
        {
            var configPath = Path.Combine(sample, "merge.json");
            var configuration = MergeConfiguration.Parse(
                JsonNode.Parse(File.ReadAllBytes(configPath))!,
                sample,
                configPath,
                static _ => null
            );
            var merged = MergeSession.Execute(configuration);
            await Assert.That(merged.Succeeded).IsTrue();
            MergeSession.Write(merged, wwwroot);
            await AssertSampleOutput(wwwroot);
        }
        finally
        {
            if (Directory.Exists(wwwroot))
            {
                Directory.Delete(wwwroot, recursive: true);
            }
        }
    }

    private static async Task AssertSampleOutput(string wwwroot)
    {
        var openApiPath = Path.Combine(wwwroot, MergeSession.OpenApiFileName);
        var reportPath = Path.Combine(wwwroot, MergeSession.ReportFileName);
        var routesPath = Path.Combine(wwwroot, MergeSession.RouteTableFileName);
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
