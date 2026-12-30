// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class GoldenMergeTests
{
    [Test]
    public async Task SingleServiceMerge_MatchesGoldenBytes()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}}}"""
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi]);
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
