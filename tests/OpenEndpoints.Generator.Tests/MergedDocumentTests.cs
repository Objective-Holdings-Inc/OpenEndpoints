// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>The merged document is embedded from exactly one marked AdditionalFiles item (OE0022).</summary>
public sealed class MergedDocumentTests
{
    private const string Empty = "namespace Probe;\npublic sealed class Nothing;\n";

    private static Dictionary<string, string> Marked() =>
        new(StringComparer.Ordinal)
        {
            ["build_metadata.AdditionalFiles.OpenEndpointsMerged"] = "true",
        };

    [Test]
    public async Task Two_marked_files_are_OE0022_and_embed_nothing()
    {
        var run = CompilationHost.RunWithAdditionalFiles(
            Empty,
            Marked(),
            ("a/openapi.json", "{\"openapi\":\"3.2.0\"}\n"),
            ("b/openapi.json", "{\"openapi\":\"3.2.0\"}\n")
        );

        var diagnostic = run.Diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("OE0022");
        await Assert
            .That(diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
            .IsEqualTo(
                "merged-document-not-single: 2 AdditionalFiles items carry OpenEndpointsMerged and 2 of them can be read; exactly one readable item may carry it"
            );
        await Assert
            .That(
                run.Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName == "OpenEndpointsMergedDocument.g.cs"
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task One_marked_file_is_embedded_as_its_exact_text()
    {
        const string json = "{\"openapi\":\"3.2.0\",\"q\":\"\\\"\\\"\\\"\"}\n";
        var run = CompilationHost.RunWithAdditionalFiles(Empty, Marked(), ("openapi.json", json));

        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
        var source = run.Results[0]
            .GeneratedSources.Single(static s => s.HintName == "OpenEndpointsMergedDocument.g.cs")
            .SourceText.ToString();
        await Assert.That(source).Contains("\n" + json + "\n");
        await Assert.That(source).Contains("u8;");
    }
}
