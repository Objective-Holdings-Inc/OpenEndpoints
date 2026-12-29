// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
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
        var schema = CompiledSchema.FromText(await File.ReadAllTextAsync(schemaPath));
        var profile = await File.ReadAllTextAsync(profilePath);
        await Assert.That(schema.IsValid(profile)).IsTrue();
    }

    [Test]
    public async Task Shipped_schema_accepts_Underscore_and_refuses_OfAnd()
    {
        var schemaPath = Path.Combine(
            RepoRoot.Path,
            "src",
            "OpenEndpoints.Generator",
            "profile.schema.json"
        );
        var schema = CompiledSchema.FromText(await File.ReadAllTextAsync(schemaPath));
        await Assert.That(schema.IsValid("""{ "genericNaming": "Underscore" }""")).IsTrue();
        await Assert.That(schema.IsValid("""{ "genericNaming": "OfAnd" }""")).IsFalse();
    }

    [Test]
    public async Task Profile_with_OfAnd_is_refused_with_OE0021()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            """{ "genericNaming": "OfAnd" }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        await Assert
            .That(
                diagnostics.Any(static d =>
                    d.Id == "OE0021"
                    && d.GetMessage(CultureInfo.InvariantCulture)
                        .Contains("genericNaming must be Underscore", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Msbuild_OpenEndpointsGenericNaming_OfAnd_is_refused_with_OE0021()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsGenericNaming"] = "OfAnd";
        var result = CompilationHost.RunGenerator(Snippets.GetEndpoint(), properties);
        await Assert
            .That(
                result.Diagnostics.Any(static d =>
                    d.Id == "OE0021"
                    && d.GetMessage(CultureInfo.InvariantCulture)
                        .Contains(
                            "OpenEndpointsGenericNaming must be Underscore",
                            StringComparison.Ordinal
                        )
                )
            )
            .IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task Msbuild_OpenEndpointsGenericNaming_Underscore_emits_underscore_names()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsGenericNaming"] = "Underscore";
        var source = Snippets.GetEndpoint(
            responseType: "Box<Item>",
            extraTypes: """
            public sealed record Box<T> { public required T Value { get; init; } }
            public sealed record Item { public required string Name { get; init; } }
            """
        );
        var result = CompilationHost.RunGenerator(source, properties);
        await Assert.That(result.Diagnostics.IsDefaultOrEmpty).IsTrue();
        var generated = result
            .Results[0]
            .GeneratedSources.Single(static s =>
                s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
            );
        await Assert
            .That(generated.SourceText.ToString().Contains("Box_Item", StringComparison.Ordinal))
            .IsTrue();
    }

    [Test]
    public async Task Unset_OpenEndpointsProfile_and_no_file_uses_default_without_diagnostics()
    {
        var properties = CompilationHost.Defaults();
        var result = CompilationHost.RunGenerator(Snippets.GetEndpoint(), properties);
        await Assert.That(result.Diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
                    )
            )
            .IsTrue();
    }

    [Test]
    public async Task Missing_configured_OpenEndpointsProfile_is_refused_with_OE0021()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsProfile"] = "missing.profile.json";
        var result = CompilationHost.RunGenerator(Snippets.GetEndpoint(), properties);
        await Assert.That(result.Diagnostics.Any(static d => d.Id == "OE0021")).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
                    )
            )
            .IsFalse();
    }

    [Test]
    [Arguments("")]
    [Arguments("   \n\t  ")]
    public async Task Blank_profile_file_is_refused_with_OE0021(string content)
    {
        var properties = CompilationHost.Defaults();
        var result = CompilationHost.RunWithAdditionalFiles(
            Snippets.GetEndpoint(),
            properties,
            ("openendpoints.profile.json", content)
        );
        await Assert.That(result.Diagnostics.Any(static d => d.Id == "OE0021")).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task Unreadable_profile_file_is_refused_with_OE0021()
    {
        var properties = CompilationHost.Defaults();
        var result = CompilationHost.RunWithAdditionalFiles(
            Snippets.GetEndpoint(),
            properties,
            ("openendpoints.profile.json", null)
        );
        await Assert.That(result.Diagnostics.Any(static d => d.Id == "OE0021")).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task Configured_OpenEndpointsProfile_ignores_unmarked_default_profile_file()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsProfile"] = "missing.profile.json";
        var result = CompilationHost.RunWithAdditionalFiles(
            Snippets.GetEndpoint(),
            properties,
            ("openendpoints.profile.json", """{ "propertyNaming": "camelCase" }""")
        );
        await Assert.That(result.Diagnostics.Any(static d => d.Id == "OE0021")).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("OpenEndpointsDocument", StringComparison.Ordinal)
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task Duplicate_key_in_profile_refuses_with_constant_OE0021_without_echoing_key()
    {
        const string secretKey = "sensitiveDuplicateKey";
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            $$"""{ "{{secretKey}}": 1, "{{secretKey}}": 2 }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        var oe0021 = diagnostics.Single(static d => d.Id == "OE0021");
        var message = oe0021.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(
                message.Contains(
                    "profile-invalid: duplicate key in object",
                    StringComparison.Ordinal
                )
            )
            .IsTrue();
        await Assert.That(message.Contains(secretKey, StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    [Arguments("a/b", "a/b")]
    [Arguments("", "")]
    [Arguments("bad\\u0001key", "bad\u0001key")]
    public async Task Invalid_extraSchemas_key_is_refused_with_constant_OE0021(
        string jsonKey,
        string rawKey
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            $$"""{ "extraSchemas": { "{{jsonKey}}": { "type": "object" } } }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        var oe0021 = diagnostics.Single(static d => d.Id == "OE0021");
        var message = oe0021.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(
                message.Contains(
                    "profile-invalid: extraSchemas keys must match ^[a-zA-Z0-9.\\-_]+$",
                    StringComparison.Ordinal
                )
            )
            .IsTrue();
        if (!string.IsNullOrEmpty(rawKey))
        {
            await Assert.That(message.Contains(rawKey, StringComparison.Ordinal)).IsFalse();
        }
    }

    [Test]
    [Arguments("a/b", "a/b")]
    [Arguments("", "")]
    [Arguments("bad\\u0001key", "bad\u0001key")]
    public async Task Invalid_securitySchemes_key_is_refused_with_constant_OE0021(
        string jsonKey,
        string rawKey
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            $$"""{ "securitySchemes": { "{{jsonKey}}": { "type": "http", "scheme": "bearer" } } }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        var oe0021 = diagnostics.Single(static d => d.Id == "OE0021");
        var message = oe0021.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(
                message.Contains(
                    "profile-invalid: securitySchemes keys must match ^[a-zA-Z0-9.\\-_]+$",
                    StringComparison.Ordinal
                )
            )
            .IsTrue();
        if (!string.IsNullOrEmpty(rawKey))
        {
            await Assert.That(message.Contains(rawKey, StringComparison.Ordinal)).IsFalse();
        }
    }

    [Test]
    [Arguments("a/b", "a/b")]
    [Arguments("", "")]
    [Arguments("bad\\u0001key", "bad\u0001key")]
    public async Task Invalid_securitySchemeName_is_refused_with_constant_OE0021(
        string jsonKey,
        string rawKey
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            $$"""{ "securitySchemeName": "{{jsonKey}}" }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        var oe0021 = diagnostics.Single(static d => d.Id == "OE0021");
        var message = oe0021.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(
                message.Contains(
                    "profile-invalid: securitySchemeName must match ^[a-zA-Z0-9.\\-_]+$",
                    StringComparison.Ordinal
                )
            )
            .IsTrue();
        if (!string.IsNullOrEmpty(rawKey))
        {
            await Assert.That(message.Contains(rawKey, StringComparison.Ordinal)).IsFalse();
        }
    }

    [Test]
    public async Task Shipped_schema_validates_component_key_grammar()
    {
        var schemaPath = Path.Combine(
            RepoRoot.Path,
            "src",
            "OpenEndpoints.Generator",
            "profile.schema.json"
        );
        var schema = CompiledSchema.FromText(await File.ReadAllTextAsync(schemaPath));
        await Assert
            .That(
                schema.IsValid(
                    """
                    {
                      "securitySchemeName": "bearer_1.0-a",
                      "securitySchemes": { "bearer_1.0-a": { "type": "http" } },
                      "extraSchemas": { "My_Type.1-a": { "type": "object" } }
                    }
                    """
                )
            )
            .IsTrue();
        await Assert.That(schema.IsValid("""{ "securitySchemeName": "a/b" }""")).IsFalse();
        await Assert.That(schema.IsValid("""{ "securitySchemeName": "" }""")).IsFalse();
        await Assert
            .That(schema.IsValid("""{ "securitySchemes": { "a/b": { "type": "http" } } }"""))
            .IsFalse();
        await Assert
            .That(schema.IsValid("""{ "securitySchemes": { "": { "type": "http" } } }"""))
            .IsFalse();
        await Assert
            .That(schema.IsValid("""{ "extraSchemas": { "a/b": { "type": "object" } } }"""))
            .IsFalse();
        await Assert
            .That(schema.IsValid("""{ "extraSchemas": { "": { "type": "object" } } }"""))
            .IsFalse();
        await Assert.That(schema.IsValid("""{ "securitySchemeName": "bad\u0001key" }""")).IsFalse();
        await Assert
            .That(
                schema.IsValid("""{ "securitySchemes": { "bad\u0001key": { "type": "http" } } }""")
            )
            .IsFalse();
        await Assert
            .That(
                schema.IsValid("""{ "extraSchemas": { "bad\u0001key": { "type": "object" } } }""")
            )
            .IsFalse();
    }

    [Test]
    public async Task Undeclared_securitySchemeName_with_empty_schemes_is_refused_with_constant_OE0021()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            """{ "securitySchemeName": "oidc" }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        var oe0021 = diagnostics.Single(static d => d.Id == "OE0021");
        var message = oe0021.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(
                message.Contains(
                    "profile-invalid: securitySchemeName must match a declared securitySchemes key",
                    StringComparison.Ordinal
                )
            )
            .IsTrue();
        await Assert.That(message.Contains("oidc", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Default_bearer_missing_from_declared_securitySchemes_is_refused_with_constant_OE0021()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            """{ "securitySchemes": { "oidc": { "type": "http", "scheme": "bearer" } } }""",
            Snippets.GetEndpoint()
        );
        await Assert.That(json).IsNull();
        var oe0021 = diagnostics.Single(static d => d.Id == "OE0021");
        var message = oe0021.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(
                message.Contains(
                    "profile-invalid: securitySchemeName must match a declared securitySchemes key",
                    StringComparison.Ordinal
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("ProblemDetails")]
    [Arguments("ValidationProblemDetails")]
    public async Task ExtraSchemas_colliding_with_built_in_problem_schema_is_refused_with_OE0020(
        string schemaName
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(
            $$"""{ "extraSchemas": { "{{schemaName}}": { "type": "object" } } }""",
            Snippets.GetEndpoint()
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
}
