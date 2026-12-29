// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using Microsoft.CodeAnalysis;
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class DiagnosticTests
{
    [Test]
    public async Task OE0001_pattern_not_constant()
    {
        await AssertCode("OE0001", Snippets.GetEndpoint(pattern: "DateTime.UtcNow.ToString()"));
    }

    [Test]
    public async Task OE0002_method_not_constant()
    {
        await AssertCode(
            "OE0002",
            Snippets.GetEndpoint(
                method: "Environment.UserInteractive ? EndpointMethods.Get : EndpointMethods.Post"
            )
        );
    }

    [Test]
    public async Task OE0003_name_not_constant()
    {
        await AssertCode("OE0003", Snippets.GetEndpoint(name: "Guid.NewGuid().ToString()"));
    }

    [Test]
    public async Task OE0004_display_name_not_constant()
    {
        await AssertCode("OE0004", Snippets.GetEndpoint(display: "DateTime.UtcNow.ToString()"));
    }

    [Test]
    public async Task OE0005_description_not_constant()
    {
        await AssertCode("OE0005", Snippets.GetEndpoint(description: "DateTime.UtcNow.ToString()"));
    }

    [Test]
    public async Task OE0006_problems_not_constant()
    {
        await AssertCode(
            "OE0006",
            Snippets.GetEndpoint(
                extraMembers: """
                public static HttpStatusCode[] Load() => [HttpStatusCode.NotFound];
                """,
                problems: "Load()"
            )
        );
    }

    [Test]
    public async Task OE0007_roles_not_constant()
    {
        await AssertCode(
            "OE0007",
            Snippets.GetEndpoint(
                extraMembers: """
                public static IReadOnlyCollection<Enum> Load() => [];
                """,
                roles: "Load()"
            )
        );
    }

    [Test]
    public async Task OE0008_tags_not_constant()
    {
        await AssertCode(
            "OE0008",
            Snippets.GetEndpoint(
                extraMembers: """
                public static string[] LoadTags() => ["a"];
                public static IReadOnlyCollection<string> Tags => LoadTags();
                """
            )
        );
    }

    [Test]
    public async Task OE0008_obsolete_not_constant()
    {
        await AssertCode(
            "OE0008",
            Snippets.GetEndpoint(
                extraMembers: """
                public static bool IsObsolete => DateTime.UtcNow.Year > 2000;
                """
            )
        );
    }

    [Test]
    public async Task OE0008_group_pattern_not_constant()
    {
        var source = Snippets.Group(Snippets.GetEndpoint(), "ProbeEndpoint.Register(builder);");
        source = source.Replace(
            "public static string Pattern => \"/g\";",
            "public static string Pattern => DateTime.UtcNow.ToString();",
            StringComparison.Ordinal
        );
        await AssertCode("OE0008", source);
    }

    [Test]
    public async Task OE0009_object_is_not_describable()
    {
        await AssertCode(
            "OE0009",
            Snippets.GetEndpoint(
                responseType: "LooseDto",
                extraTypes: """
                public sealed record LooseDto
                {
                    public required object Value { get; init; }
                }
                """
            )
        );
    }

    [Test]
    public async Task OE0020_schema_name_collision()
    {
        await AssertCode(
            "OE0020",
            Snippets.GetEndpoint(
                responseType: "Wrapper",
                extraTypes: """
                public sealed record Wrapper
                {
                    public required Alpha.Item Left { get; init; }
                    public required Beta.Item Right { get; init; }
                }
                namespace Alpha { public sealed record Item { public required string Name { get; init; } } }
                namespace Beta { public sealed record Item { public required int Count { get; init; } } }
                """
            )
        );
    }

    [Test]
    public async Task OE0020_enum_simple_name_collision()
    {
        await AssertCode(
            "OE0020",
            Snippets.GetEndpoint(
                responseType: "Wrapper",
                extraTypes: """
                public sealed record Wrapper
                {
                    public required Alpha.Status Left { get; init; }
                    public required Beta.Status Right { get; init; }
                }
                public static class Alpha { public enum Status { Open = 1 } }
                public static class Beta { public enum Status { Closed = 2 } }
                """
            )
        );
    }

    [Test]
    public async Task OE0020_dto_then_enum_simple_name_collision()
    {
        await AssertCode(
            "OE0020",
            Snippets.GetEndpoint(
                responseType: "Wrapper",
                extraTypes: """
                public sealed record Wrapper
                {
                    public required Alpha.Status Left { get; init; }
                    public required Beta.Status Right { get; init; }
                }
                public static class Alpha { public sealed record Status { public required string Name { get; init; } } }
                public static class Beta { public enum Status { Open = 1 } }
                """
            )
        );
    }

    [Test]
    [Arguments("ProblemDetails")]
    [Arguments("ValidationProblemDetails")]
    public async Task OE0020_user_type_named_like_built_in_problem_schema(string schemaName)
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: $"Custom.{schemaName}",
                extraTypes: $$"""
                public static class Custom
                {
                    public sealed record {{schemaName}}
                    {
                        public required string Detail { get; init; }
                    }
                }
                """
            )
        );
        await Assert.That(json).IsNull();
        var oe0020 = diagnostics.Single(static d => d.Id == "OE0020");
        await Assert
            .That(
                oe0020
                    .GetMessage(CultureInfo.InvariantCulture)
                    .Contains(schemaName, StringComparison.Ordinal)
            )
            .IsTrue();
    }

    [Test]
    [Arguments("ProblemDetails")]
    [Arguments("ValidationProblemDetails")]
    public async Task OE0020_schema_name_attribute_colliding_with_built_in_problem_schema(
        string schemaName
    )
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "CustomResponse",
                extraTypes: $$"""
                [OpenApiSchemaName("{{schemaName}}")]
                public sealed record CustomResponse
                {
                    public required string Detail { get; init; }
                }
                """
            )
        );
        await Assert.That(json).IsNull();
        var oe0020 = diagnostics.Single(static d => d.Id == "OE0020");
        await Assert
            .That(
                oe0020
                    .GetMessage(CultureInfo.InvariantCulture)
                    .Contains(schemaName, StringComparison.Ordinal)
            )
            .IsTrue();
    }

    [Test]
    public async Task OE0021_invalid_profile()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            "{ not json",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(d => d.Id == "OE0021")).IsTrue();
    }

    [Test]
    public async Task OE0009_duplicate_path_and_method()
    {
        var source =
            Snippets.GetEndpoint("One")
            + Snippets
                .GetEndpoint("Two")
                .Replace("namespace Probe;", string.Empty, StringComparison.Ordinal)
                .Replace(Snippets.Usings, string.Empty, StringComparison.Ordinal);
        await AssertCode("OE0009", source);
    }

    [Test]
    public async Task OE0010_registration_loop_is_not_static()
    {
        await AssertCode(
            "OE0010",
            Snippets.Group(
                Snippets.GetEndpoint(),
                """
                foreach (var _ in new[] { 1 })
                {
                    ProbeEndpoint.Register(builder);
                }
                """
            )
        );
    }

    [Test]
    public async Task Every_unshipped_code_is_documented()
    {
        var text = await File.ReadAllTextAsync(
            Path.Combine(
                RepoRoot.Path,
                "src",
                "OpenEndpoints.Generator",
                "AnalyzerReleases.Unshipped.md"
            )
        );
        foreach (var descriptor in OeDiagnostics.AllDescriptors)
        {
            await Assert.That(text.Contains(descriptor.Id, StringComparison.Ordinal)).IsTrue();
        }
    }

    // The ids that say why no catalog or document was written: a project must not be able to lower
    // or suppress them in an editorconfig or a pragma (issue 27).
    [Test]
    [Arguments("OE0035")]
    [Arguments("OE0036")]
    [Arguments("OE0037")]
    [Arguments("OE0301")]
    [Arguments("OE0302")]
    public async Task A_refusal_that_stops_a_catalog_is_not_configurable(string id)
    {
        var descriptor = OeDiagnostics.AllDescriptors.Single(d => d.Id == id);

        await Assert
            .That(descriptor.CustomTags.Contains(WellKnownDiagnosticTags.NotConfigurable))
            .IsTrue();
        await Assert.That(descriptor.DefaultSeverity).IsEqualTo(DiagnosticSeverity.Error);
    }

    private static async Task AssertCode(string code, string source)
    {
        var (_, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.Any(d => d.Id == code)).IsTrue();
    }
}
