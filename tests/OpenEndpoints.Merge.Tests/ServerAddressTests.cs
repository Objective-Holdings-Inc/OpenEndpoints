// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class ServerAddressTests
{
    [Test]
    public async Task MissingServers_OmitsOpenApiServers()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string"}}}"""
        );
        var result = new MergeEngine(
            new MergeOptions { Title = "Platform API", Version = "1.0.0" }
        ).Merge([openApi]);
        await Assert.That(result.Succeeded).IsTrue();
        var json = System.Text.Encoding.UTF8.GetString(result.WriteOpenApiUtf8());
        await Assert.That(json.Contains("\"servers\"", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task OtBaseAddress_IsUsedWhenConfigOmitsServers()
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [InjectedServerAddress.OtBaseAddressVariable] = "https://injected.example.test",
        };
        var config = MergeConfiguration.Parse(
            JsonNode.Parse(
                """
                {
                  "title": "Platform API",
                  "version": "1.0.0",
                  "documents": [
                    { "serviceId": "orders", "kind": "openapi", "path": "orders.json" }
                  ]
                }
                """u8
            )!,
            AppContext.BaseDirectory,
            "merge.json",
            name => env.TryGetValue(name, out var value) ? value : null
        );
        await Assert.That(config.Options.Servers.Count).IsEqualTo(1);
        await Assert.That(config.Options.Servers[0]).IsEqualTo("https://injected.example.test");
    }

    [Test]
    [Arguments("http://localhost:5000")]
    [Arguments("localhost:5000")]
    [Arguments("//127.0.0.1/v1")]
    [Arguments("http://localhost.")]
    [Arguments("/v1")]
    public async Task ForbiddenServer_IsOem1117(string server)
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string"}}}"""
        );
        var result = new MergeEngine(
            new MergeOptions
            {
                Title = "Platform API",
                Version = "1.0.0",
                Servers = [server],
            }
        ).Merge([openApi]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback))
            .IsTrue();
    }

    [Test]
    public async Task PathOperationLoopbackServer_IsOem1117()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"servers":[{"url":"http://127.0.0.1:8080"}],"get":{"responses":{"200":{"description":"ok"}}}}}}
            """
        );
        var result = new MergeEngine(
            new MergeOptions { Title = "Platform API", Version = "1.0.0" }
        ).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback))
            .IsTrue();
    }

    [Test]
    public async Task OutputDirectoryOutsideProject_IsOem0001()
    {
        var project = Path.Combine(AppContext.BaseDirectory, "output-project");
        Directory.CreateDirectory(project);
        var diagnostics = new List<MergeDiagnostic>();
        var resolved = PathScope.ResolveDirectory(
            Path.Combine(project, "..", ".."),
            [project],
            diagnostics,
            "build"
        );
        await Assert.That(resolved).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }
}
