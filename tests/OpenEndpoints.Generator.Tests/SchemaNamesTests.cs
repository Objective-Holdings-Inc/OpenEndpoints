// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class SchemaNamesTests
{
    [Test]
    public async Task Property_is_camel_case()
    {
        await Assert.That(SchemaNames.Property("OrderId")).IsEqualTo("orderId");
        await Assert.That(SchemaNames.Property("Id")).IsEqualTo("id");
    }

    [Test]
    public async Task Closed_generic_uses_underscore_by_default()
    {
        var source = Snippets.GetEndpoint(
            responseType: "Box<Item>",
            extraTypes: """
            public sealed record Box<T> { public required T Value { get; init; } }
            public sealed record Item { public required string Name { get; init; } }
            """
        );
        var (underscore, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(underscore).IsNotNull();
        await Assert.That(underscore!.Contains("Box_Item", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Closed_generic_primitive_arguments_use_catalog_kind_names()
    {
        var source = Snippets.GetEndpoint(
            responseType: "Holder",
            extraTypes: """
            public sealed record Page<T> { public required T Item { get; init; } }
            public sealed record Pair<T, U>
            {
                public required T Left { get; init; }
                public required U Right { get; init; }
            }
            public sealed record Holder
            {
                public required Page<int> Numbers { get; init; }
                public required Pair<string, Guid> Keyed { get; init; }
            }
            """
        );
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components"u8).GetProperty("schemas"u8);
        await Assert.That(schemas.TryGetProperty("Page_int32"u8, out _)).IsTrue();
        await Assert.That(schemas.TryGetProperty("Pair_string_uuid"u8, out _)).IsTrue();
        await Assert.That(schemas.TryGetProperty("Page_Int32"u8, out _)).IsFalse();
        await Assert.That(schemas.TryGetProperty("Pair_String_Guid"u8, out _)).IsFalse();
    }

    [Test]
    public async Task Multidimensional_byte_array_is_not_named_bytes()
    {
        var source = """
            #nullable enable
            namespace RankProbe;

            public sealed record Page<T> { public required T Value { get; init; } }
            public sealed class Holder
            {
                public required Page<byte[]> Vector { get; init; }
                public required Page<byte[,]> Matrix { get; init; }
            }
            """;
        var compilation = CompilationHost.Compile(source);
        var holder = compilation.GetTypeByMetadataName("RankProbe.Holder");
        await Assert.That(holder).IsNotNull();
        var vectorProp = holder!.GetMembers("Vector").OfType<IPropertySymbol>().Single();
        var matrixProp = holder.GetMembers("Matrix").OfType<IPropertySymbol>().Single();
        await Assert.That(SchemaNames.Of(vectorProp.Type)).IsEqualTo("Page_bytes");
        await Assert.That(SchemaNames.Of(matrixProp.Type)).IsEqualTo("Page_uint8Array");
    }

    [Test]
    public async Task Closed_generic_arguments_and_nested_generics_honor_OpenApiSchemaName()
    {
        var endpointSource = Snippets.GetEndpoint(
            responseType: "Holder",
            extraTypes: """
            public sealed record Page<T> { public required T Value { get; init; } }

            [OpenApiSchemaName("CustomBox")]
            public sealed record Box<T> { public required T Payload { get; init; } }

            public sealed record Outer<T> { public required T Inner { get; init; } }

            public sealed record Holder
            {
                public required Page<Alpha.Item> AlphaPage { get; init; }
                public required Page<Beta.Item> BetaPage { get; init; }
                public required Outer<Box<Beta.Item>> Nested { get; init; }
            }
            """
        );
        const string namespacesSource = """
            #nullable enable
            using OpenEndpoints.Abstractions;

            namespace Alpha
            {
                public sealed record Item { public required string Name { get; init; } }
            }

            namespace Beta
            {
                [OpenApiSchemaName("BetaItem")]
                public sealed record Item { public required string Code { get; init; } }
            }
            """;
        var (json, diagnostics, _) = CompilationHost.Compose(endpointSource, namespacesSource);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components"u8).GetProperty("schemas"u8);
        await Assert.That(schemas.TryGetProperty("Page_Item"u8, out _)).IsTrue();
        await Assert.That(schemas.TryGetProperty("Page_BetaItem"u8, out _)).IsTrue();
        await Assert.That(schemas.TryGetProperty("Outer_CustomBox_BetaItem"u8, out _)).IsTrue();
        await Assert.That(schemas.TryGetProperty("Outer_Box_Item"u8, out _)).IsFalse();
    }

    [Test]
    [Arguments("a/b", "\"a/b\"", false)]
    [Arguments("a~b", "\"a~b\"", false)]
    [Arguments("bad\nname", "\"bad\\nname\"", false)]
    [Arguments("bad\u0001name", "\"bad\\u0001name\"", false)]
    [Arguments("a/b", "\"a/b\"", true)]
    [Arguments("", "\"\"", false)]
    public async Task Invalid_OpenApiSchemaName_is_refused_with_constant_OE0023(
        string rawBadName,
        string csharpLiteral,
        bool asGenericArgument
    )
    {
        var source = asGenericArgument
            ? Snippets.GetEndpoint(
                responseType: "Page<BadItem>",
                extraTypes: $$"""
                public sealed record Page<T> { public required T Value { get; init; } }

                [OpenApiSchemaName({{csharpLiteral}})]
                public sealed record BadItem { public required string Name { get; init; } }
                """
            )
            : Snippets.GetEndpoint(
                responseType: "BadItem",
                extraTypes: $$"""
                [OpenApiSchemaName({{csharpLiteral}})]
                public sealed record BadItem { public required string Name { get; init; } }
                """
            );
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(json).IsNull();
        var oe0023 = diagnostics.Single(static d => d.Id == "OE0023");
        var message = oe0023.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(message.Contains("invalid-schema-name:", StringComparison.Ordinal))
            .IsTrue();
        if (!string.IsNullOrEmpty(rawBadName))
        {
            await Assert.That(message.Contains(rawBadName, StringComparison.Ordinal)).IsFalse();
        }
    }

    [Test]
    public async Task Invalid_OpenApiSchemaName_on_enum_and_derived_type_is_refused_with_OE0023()
    {
        var enumSource = Snippets.GetEndpoint(
            responseType: "Holder",
            extraTypes: """
            public sealed record Holder { public required BadStatus Status { get; init; } }

            [OpenApiSchemaName("a/b")]
            public enum BadStatus { Open = 0 }
            """
        );
        var (enumJson, enumDiagnostics, _) = CompilationHost.Compose(enumSource);
        await Assert.That(enumJson).IsNull();
        var enumDiag = enumDiagnostics.Single(static d => d.Id == "OE0023");
        var enumMessage = enumDiag.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(enumMessage.Contains("invalid-schema-name:", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(enumMessage.Contains("a/b", StringComparison.Ordinal)).IsFalse();

        var derivedSource = Snippets.GetEndpoint(
            responseType: "Shape",
            extraTypes: """
            [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
            [JsonDerivedType(typeof(BadCircle), "circle")]
            public record Shape;

            [OpenApiSchemaName("a/b")]
            public sealed record BadCircle : Shape { public required int Radius { get; init; } }
            """
        );
        var (derivedJson, derivedDiagnostics, _) = CompilationHost.Compose(derivedSource);
        await Assert.That(derivedJson).IsNull();
        var derivedDiag = derivedDiagnostics.Single(static d => d.Id == "OE0023");
        var derivedMessage = derivedDiag.GetMessage(CultureInfo.InvariantCulture);
        await Assert
            .That(derivedMessage.Contains("invalid-schema-name:", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(derivedMessage.Contains("a/b", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Derived_names_match_golden_vectors()
    {
        var path = Path.Combine(RepoRoot.Path, "tests", "Golden", "derived-names.json");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var cases = document.RootElement.GetProperty("cases"u8).EnumerateArray().ToList();
        await Assert.That(cases.Count).IsGreaterThan(0);

        var properties = new List<string>(cases.Count);
        for (var i = 0; i < cases.Count; i++)
        {
            var expression = cases[i].GetProperty("expression"u8).GetString()!;
            var csharpType = CatalogExpressionToCSharp(expression);
            properties.Add($"    public {csharpType} Case{i} {{ get; init; }}");
        }

        var source =
            """
                #nullable enable
                using System;

                namespace DerivedNamesProbe;

                public sealed record Page<T> { public required T Value { get; init; } }
                public sealed record Pair<T, U>
                {
                    public required T Left { get; init; }
                    public required U Right { get; init; }
                }
                public sealed record Outer<T> { public required T Inner { get; init; } }
                public sealed record Item { public required string Name { get; init; } }
                public sealed record Item2 { public required string Name { get; init; } }
                public sealed record Date { public required string Value { get; init; } }

                public sealed class Holder
                {
                """
            + "\n"
            + string.Join("\n", properties)
            + "\n}\n";

        var compilation = CompilationHost.Compile(source);
        var errors = compilation
            .GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        await Assert.That(errors.Count).IsEqualTo(0);

        var holder = compilation.GetTypeByMetadataName("DerivedNamesProbe.Holder");
        await Assert.That(holder).IsNotNull();

        for (var i = 0; i < cases.Count; i++)
        {
            var id = cases[i].GetProperty("id"u8).GetString()!;
            var expected = cases[i].GetProperty("name"u8).GetString()!;
            var property = holder!.GetMembers($"Case{i}").OfType<IPropertySymbol>().Single();
            var actual = SchemaNames.Of(property.Type);
            await Assert
                .That(actual)
                .IsEqualTo(expected)
                .Because($"vector {id} ({cases[i].GetProperty("expression"u8).GetString()})");
        }
    }

    private static string CatalogExpressionToCSharp(string expression)
    {
        var open = expression.IndexOf('<', StringComparison.Ordinal);
        if (open < 0)
        {
            return expression switch
            {
                "boolean" => "bool",
                "int8" => "sbyte",
                "int16" => "short",
                "int32" => "int",
                "int64" => "long",
                "int128" => "System.Int128",
                "uint8" => "byte",
                "uint16" => "ushort",
                "uint32" => "uint",
                "uint64" => "ulong",
                "uint128" => "System.UInt128",
                "binary16" => "System.Half",
                "binary32" => "float",
                "binary64" => "double",
                "binary128" => "OpenEndpoints.Serialization.Binary128",
                "decimal32" => "System.Numerics.Decimal32",
                "decimal64" => "System.Numerics.Decimal64",
                "decimal128" => "decimal",
                "string" => "string",
                "bytes" => "byte[]",
                "uuid" => "System.Guid",
                "uri" => "System.Uri",
                "datetime" => "System.DateTimeOffset",
                "date" => "System.DateOnly",
                "time" => "System.TimeOnly",
                "duration" => "System.TimeSpan",
                "json" => "OpenEndpoints.Serialization.JsonNode",
                _ => expression,
            };
        }

        var head = expression[..open];
        var inner = expression[(open + 1)..^1];
        if (string.Equals(head, "nullable", StringComparison.Ordinal))
        {
            return CatalogExpressionToCSharp(inner) + "?";
        }

        var args = SplitTopLevelArgs(inner).Select(CatalogExpressionToCSharp);
        return $"{head}<{string.Join(", ", args)}>";
    }

    private static List<string> SplitTopLevelArgs(string text)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(text[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        parts.Add(text[start..].Trim());
        return parts;
    }
}
