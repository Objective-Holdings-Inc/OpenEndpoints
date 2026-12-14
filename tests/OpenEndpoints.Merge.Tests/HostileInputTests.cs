// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class HostileInputTests
{
    [Test]
    public async Task DuplicateJsonKeys_AreRefused()
    {
        var json =
            """{"openapi":"3.2.0","openapi":"3.1.0","info":{"title":"a","version":"1"},"paths":{}}""";
        var thrown = false;
        try
        {
            StrictJsonParser.Parse(json, MergeOptions.Default, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.DuplicateJsonKey);
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    [Arguments("__proto__")]
    [Arguments("constructor")]
    [Arguments("prototype")]
    public async Task PrototypePollutionKeys_AreRefused(string key)
    {
        var json =
            "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"a\",\"version\":\"1\"},\""
            + key
            + "\":{\"x\":1},\"paths\":{}}";
        var thrown = false;
        try
        {
            StrictJsonParser.Parse(json, MergeOptions.Default, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.PrototypePollutionKey);
            await Assert.That(ex.Diagnostic.Location).IsEqualTo("/" + key);
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task DeepNesting_IsRefused()
    {
        var builder = new StringBuilder();
        const int depth = 300;
        for (var i = 0; i < depth; i++)
        {
            builder.Append("{\"a\":");
        }

        builder.Append('1');
        for (var i = 0; i < depth; i++)
        {
            builder.Append('}');
        }

        var thrown = false;
        try
        {
            StrictJsonParser.Parse(builder.ToString(), MergeOptions.Default, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert
                .That(ex.Diagnostic.Code is OemCodes.NestingTooDeep or OemCodes.InvalidJson)
                .IsTrue();
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task HugeDocument_IsRefused()
    {
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 64,
        };
        var json =
            """{"openapi":"3.2.0","info":{"title":"this-title-is-too-long-for-the-limit","version":"1"},"paths":{}}""";
        var thrown = false;
        try
        {
            StrictJsonParser.Parse(json, options, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task RefCycle_IsRefused()
    {
        var input = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenApi,
            Document = StrictJsonParser.Parse(
                """
                {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok"}}}}},"components":{"schemas":{"A":{"$ref":"#/components/schemas/B"},"B":{"$ref":"#/components/schemas/A"}}}}
                """u8,
                MergeOptions.Default,
                "orders"
            ),
        };
        var result = new MergeEngine(new MergeOptions { Title = "t", Version = "1" }).Merge([
            input,
        ]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.RefCycle))
            .IsTrue();
    }

    [Test]
    public async Task RefCycle_WithMatchingCatalogType_DoesNotOverflow()
    {
        var openApi = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenApi,
            Document = StrictJsonParser.Parse(
                """
                {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Item"}}}}}}}},"components":{"schemas":{"Item":{"$ref":"#/components/schemas/Item"}}}}
                """u8,
                MergeOptions.Default,
                "orders"
            ),
        };
        var catalog = SampleDocuments.Catalog("orders", "Item");
        var result = new MergeEngine(new MergeOptions { Title = "t", Version = "1" }).Merge([
            openApi,
            catalog,
        ]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.RefCycle))
            .IsTrue();
    }

    [Test]
    public async Task FileEscape_IsOem0001()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var allowed = Path.Combine(AppContext.BaseDirectory, "allowed-root");
        Directory.CreateDirectory(allowed);
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = Path.Combine(AppContext.BaseDirectory, "escaped.json"),
            },
        ]);
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1",
            AllowedRoots = [allowed],
        };
        source.Read(options, diagnostics);
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }

    [Test]
    public async Task EmptyAllowedRoots_IsOem0001()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var root = Path.Combine(AppContext.BaseDirectory, "empty-root");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "doc.json");
        File.WriteAllText(
            file,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{}}"""
        );
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = file,
            },
        ]);
        source.Read(new MergeOptions { Title = "t", Version = "1" }, diagnostics);
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }

    [Test]
    public async Task SymlinkOutsideRoot_IsOem0001()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var allowed = Path.Combine(AppContext.BaseDirectory, "symlink-root");
        var outside = Path.Combine(AppContext.BaseDirectory, "symlink-outside");
        Directory.CreateDirectory(allowed);
        Directory.CreateDirectory(outside);
        var secret = Path.Combine(outside, "secret.json");
        File.WriteAllText(
            secret,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{}}"""
        );
        var link = Path.Combine(allowed, "inside.json");
        if (File.Exists(link) || Directory.Exists(link))
        {
            File.Delete(link);
        }

        File.CreateSymbolicLink(link, secret);
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = link,
            },
        ]);
        source.Read(
            new MergeOptions
            {
                Title = "t",
                Version = "1",
                AllowedRoots = [allowed],
            },
            diagnostics
        );
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }

    [Test]
    public async Task MissingFile_IsOem0002()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var root = Path.Combine(AppContext.BaseDirectory, "missing-root");
        Directory.CreateDirectory(root);
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = Path.Combine(root, "nope.json"),
            },
        ]);
        source.Read(
            new MergeOptions
            {
                Title = "t",
                Version = "1",
                AllowedRoots = [root],
            },
            diagnostics
        );
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.MissingFile)).IsTrue();
    }
}
