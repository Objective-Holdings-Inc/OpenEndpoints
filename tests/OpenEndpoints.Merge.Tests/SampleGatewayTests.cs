// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using System.Text.Json.Nodes;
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
        var sample = Path.Combine(RepoRoot.Path, "samples", "Sample.Gateway");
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

        var openApiBytes = File.ReadAllBytes(openApiPath);
        await Assert.That(SchemaFiles.OpenApi32().IsValid(openApiBytes)).IsTrue();
        using var document = JsonDocument.Parse(openApiBytes);

        using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
        await Assert.That(report.RootElement.GetProperty("hasErrors"u8).GetBoolean()).IsFalse();
        var pathCounts = report.RootElement.GetProperty("pathCounts"u8);
        await Assert.That(pathCounts.GetProperty("orders"u8).GetInt32()).IsEqualTo(1);
        await Assert.That(pathCounts.GetProperty("notes"u8).GetInt32()).IsEqualTo(1);

        var openApiText = File.ReadAllText(openApiPath);
        await Assert
            .That(openApiText.Contains("localhost", StringComparison.OrdinalIgnoreCase))
            .IsFalse();
        await Assert.That(openApiText.Contains("127.0.0.1", StringComparison.Ordinal)).IsFalse();

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (
            document.RootElement.TryGetProperty("components"u8, out var components)
            && components.TryGetProperty("schemas"u8, out var schemas)
        )
        {
            foreach (var property in schemas.EnumerateObject())
            {
                await Assert.That(names.Add(property.Name)).IsTrue();
            }
        }
    }
}
