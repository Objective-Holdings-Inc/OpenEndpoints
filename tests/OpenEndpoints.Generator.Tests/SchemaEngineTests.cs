// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class SchemaEngineTests
{
    [Test]
    public async Task String_enum_uses_member_names()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Paint",
                extraTypes: """
                [JsonConverter(typeof(JsonStringEnumConverter))]
                public enum Finish { Matte = 1, Gloss = 2 }
                public sealed record Paint { public required Finish Finish { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var finish = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Finish"u8);
        await Assert.That(finish.GetProperty("type"u8).GetString()).IsEqualTo("string");
        await Assert.That(finish.GetProperty("enum"u8)[0].GetString()).IsEqualTo("Matte");
    }

    [Test]
    public async Task Stream_and_form_file_are_binary()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.RequestEndpoint(
                "Upload",
                "UploadRequest",
                "UploadResponse",
                "\"/upload\"",
                "EndpointMethods.FormPost",
                """
                public sealed record UploadRequest
                {
                    public required Stream Body { get; init; }
                    public required Microsoft.AspNetCore.Http.IFormFile File { get; init; }
                }
                public sealed record UploadResponse { public required string Name { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert
            .That(json!.Contains("\"format\": \"binary\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(json.Contains("multipart/form-data", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Polymorphic_type_emits_one_of_and_discriminator()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Shape",
                extraTypes: """
                [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
                [JsonDerivedType(typeof(Circle), "circle")]
                [JsonDerivedType(typeof(Square), "square")]
                public record Shape;
                public sealed record Circle : Shape { public required int Radius { get; init; } }
                public sealed record Square : Shape { public required int Side { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var shape = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Shape"u8);
        await Assert.That(shape.GetProperty("oneOf"u8).GetArrayLength()).IsEqualTo(2);
        await Assert
            .That(shape.GetProperty("discriminator"u8).GetProperty("propertyName"u8).GetString())
            .IsEqualTo("kind");
        await Assert
            .That(shape.GetProperty("discriminator"u8).TryGetProperty("defaultMapping"u8, out _))
            .IsFalse();
    }

    [Test]
    public async Task Union_emits_one_of_with_x_union()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "OpenEndpoints.Abstractions.Results.Result<Item>",
                extraTypes: """
                public sealed record Item { public required string Name { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var measure = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Result_Item"u8);
        await Assert.That(measure.GetProperty("x-union"u8).GetBoolean()).IsTrue();
        await Assert.That(measure.GetProperty("oneOf"u8).GetArrayLength()).IsEqualTo(2);
    }

    [Test]
    public async Task Closed_generic_has_three_layers()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Box<Item>",
                extraTypes: """
                public sealed record Box<T> { public required T Value { get; init; } }
                public sealed record Item { public required string Name { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components"u8).GetProperty("schemas"u8);
        var closed = schemas.GetProperty("Box_Item"u8);
        await Assert
            .That(
                closed
                    .GetProperty("x-openendpoints-generic"u8)
                    .GetProperty("template"u8)
                    .GetString()
            )
            .IsEqualTo("Box");
        var template = schemas.GetProperty("Box"u8);
        await Assert
            .That(
                template
                    .GetProperty("x-openendpoints-generic-template"u8)
                    .GetProperty("parameters"u8)[0]
                    .GetString()
            )
            .IsEqualTo("T");
        await Assert
            .That(
                template
                    .GetProperty("properties"u8)
                    .GetProperty("value"u8)
                    .GetProperty("$dynamicRef"u8)
                    .GetString()
            )
            .IsEqualTo("#T");
    }

    [Test]
    public async Task OfAnd_profile_names_closed_generics()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            new DocumentOptions(true, "API", "0.1.0", SchemaNames.OfAnd),
            Snippets.GetEndpoint(
                responseType: "Box<Item>",
                extraTypes: """
                public sealed record Box<T> { public required T Value { get; init; } }
                public sealed record Item { public required string Name { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json!.Contains("BoxOfItem", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task OpenApiSchemaName_avoids_collision()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Wrapper",
                extraTypes: """
                public sealed record Wrapper
                {
                    public required Alpha.Item Left { get; init; }
                    public required Beta.Item Right { get; init; }
                }
                namespace Alpha { public sealed record Item { public required string Name { get; init; } } }
                namespace Beta
                {
                    [OpenApiSchemaName("BetaItem")]
                    public sealed record Item { public required int Count { get; init; } }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json!.Contains("BetaItem", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Profile_type_map_and_legacy_nullable_and_security()
    {
        const string profile = """
            {
              "info": { "description": "Orders API", "title": "FromProfile" },
              "servers": [{ "url": "https://example.test", "description": "test" }],
              "legacyNullableExtension": true,
              "securitySchemeName": "oidc",
              "securitySchemes": {
                "oidc": { "type": "openIdConnect", "openIdConnectUrl": "https://example.test/.well-known/openid-configuration" }
              },
              "typeMap": {
                "System.Guid": { "type": "string", "pattern": "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$" }
              },
              "extraSchemas": {
                "Forced": { "type": "object", "properties": { "n": { "type": "integer" } } }
              }
            }
            """;
        var source = Snippets.GetEndpoint(
            roles: "[ProbeRoles.Reader]",
            extraTypes: """
            public enum ProbeRoles { Reader = 1 }
            public sealed record ProbeDto
            {
                public required Guid Id { get; init; }
                public string? Note { get; init; }
            }
            """
        );
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(profile, source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json!.Contains("FromProfile", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("https://example.test", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"nullable\": true", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"oidc\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("Forced", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("^[0-9a-f]{8}", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Include_in_open_api_adds_unreferenced_type()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public sealed record ProbeDto { public required string Name { get; init; } }
                [IncludeInOpenApi]
                public sealed record ExtraCard { public required string Code { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json!.Contains("ExtraCard", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Endpoint_result_is_not_a_schema()
    {
        var (_, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Holder",
                extraTypes: """
                public sealed record Holder
                {
                    public required EndpointResult<string> Result { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.Any(d => d.Id == "OE0009")).IsTrue();
    }

    [Test]
    public async Task Required_keyword_keeps_nullable_property_required()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public sealed record ProbeDto
                {
                    public required string? Note { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var required = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProbeDto"u8)
            .GetProperty("required"u8);
        await Assert.That(required[0].GetString()).IsEqualTo("note");
    }

    [Test]
    public async Task Integer_enum_emits_varnames()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public enum Kind { Alpha = 1, Beta = 2 }
                public sealed record ProbeDto { public required Kind Kind { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var kind = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Kind"u8);
        await Assert.That(kind.GetProperty("type"u8).GetString()).IsEqualTo("integer");
        await Assert.That(kind.GetProperty("enum"u8)[0].GetInt32()).IsEqualTo(1);
        await Assert.That(kind.GetProperty("x-enum-varnames"u8)[0].GetString()).IsEqualTo("Alpha");
    }

    [Test]
    public async Task Hash_set_is_unique_items_array()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public sealed record ProbeDto
                {
                    public required HashSet<string> Tags { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var tags = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProbeDto"u8)
            .GetProperty("properties"u8)
            .GetProperty("tags"u8);
        await Assert.That(tags.GetProperty("type"u8).GetString()).IsEqualTo("array");
        await Assert.That(tags.GetProperty("uniqueItems"u8).GetBoolean()).IsTrue();
    }

    [Test]
    public async Task Dictionary_is_additional_properties()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public sealed record ProbeDto
                {
                    public required Dictionary<string, int> Counts { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var counts = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProbeDto"u8)
            .GetProperty("properties"u8)
            .GetProperty("counts"u8);
        await Assert.That(counts.GetProperty("type"u8).GetString()).IsEqualTo("object");
        await Assert
            .That(counts.GetProperty("additionalProperties"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("integer");
    }

    [Test]
    public async Task Form_file_collection_is_binary_array()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.RequestEndpoint(
                "UploadMany",
                "UploadManyRequest",
                "UploadManyResponse",
                "\"/uploads\"",
                "EndpointMethods.FormPost",
                """
                public sealed record UploadManyRequest
                {
                    public required Microsoft.AspNetCore.Http.IFormFileCollection Files { get; init; }
                }
                public sealed record UploadManyResponse { public required int Count { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var files = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("UploadManyRequest"u8)
            .GetProperty("properties"u8)
            .GetProperty("files"u8);
        await Assert.That(files.GetProperty("type"u8).GetString()).IsEqualTo("array");
        await Assert
            .That(files.GetProperty("items"u8).GetProperty("format"u8).GetString())
            .IsEqualTo("binary");
    }

    [Test]
    public async Task File_response_is_octet_stream()
    {
        var source =
            Snippets.Usings
            + """

                namespace Probe;

                public sealed class Download : FileResponseEndpoint<Download>, IEndpoint
                {
                    public static string Pattern => "/file";
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static string Name => "Download";
                    public static string DisplayName => "Download";
                    public static string Description => "A file.";
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                    public static IReadOnlyCollection<Enum>? Roles => null;
                    public override ValueTask<EndpointResult<OpenEndpoints.Models.FileResponse>> HandleAsync(
                        CancellationToken cancellationToken
                    )
                    {
                        throw new NotImplementedException();
                    }
                }
                """;
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var content = document
            .RootElement.GetProperty("paths"u8)
            .GetProperty("/file"u8)
            .GetProperty("get"u8)
            .GetProperty("responses"u8)
            .GetProperty("200"u8)
            .GetProperty("content"u8);
        await Assert
            .That(content.TryGetProperty("application/octet-stream"u8, out var octet))
            .IsTrue();
        await Assert
            .That(octet.GetProperty("schema"u8).GetProperty("format"u8).GetString())
            .IsEqualTo("binary");
    }

    [Test]
    public async Task Data_contract_emits_only_data_members()
    {
        const string profile = """{ "dataContract": true }""";
        var source = Snippets.GetEndpoint(
            extraTypes: """
            [System.Runtime.Serialization.DataContract]
            public sealed record ProbeDto
            {
                [System.Runtime.Serialization.DataMember(Name = "n")]
                public required string Name { get; init; }
                public string Hidden { get; init; } = "";
            }
            """
        );
        var (json, diagnostics, _) = CompilationHost.ComposeProfile(profile, source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProbeDto"u8)
            .GetProperty("properties"u8);
        await Assert.That(properties.TryGetProperty("n"u8, out _)).IsTrue();
        await Assert.That(properties.TryGetProperty("hidden"u8, out _)).IsFalse();
        await Assert.That(properties.TryGetProperty("name"u8, out _)).IsFalse();
    }

    [Test]
    public async Task Json_property_name_is_the_wire_name()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public sealed record ProbeDto
                {
                    [JsonPropertyName("n")]
                    public required string Name { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProbeDto"u8)
            .GetProperty("properties"u8);
        await Assert.That(properties.TryGetProperty("n"u8, out _)).IsTrue();
        await Assert.That(properties.TryGetProperty("name"u8, out _)).IsFalse();
    }

    [Test]
    public async Task Problem_types_list_declared_outcomes()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(problems: "[HttpStatusCode.NotFound, HttpStatusCode.Conflict]")
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var types = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProblemDetails"u8)
            .GetProperty("x-problem-types"u8);
        var names = types.EnumerateArray().Select(e => e.GetString()).ToHashSet();
        await Assert.That(names.Contains("NotFound")).IsTrue();
        await Assert.That(names.Contains("Conflict")).IsTrue();
        await Assert.That(names.Contains("ValidationError")).IsTrue();
    }

    [Test]
    public async Task Same_enum_used_twice_does_not_report_collision()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public enum Kind { Open = 1, Closed = 2 }
                public sealed record ProbeDto
                {
                    public required Kind Left { get; init; }
                    public required Kind Right { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ProbeDto"u8)
            .GetProperty("properties"u8);
        await Assert
            .That(properties.GetProperty("left"u8).GetProperty("$ref"u8).GetString())
            .IsEqualTo("#/components/schemas/Kind");
        await Assert
            .That(properties.GetProperty("right"u8).GetProperty("$ref"u8).GetString())
            .IsEqualTo("#/components/schemas/Kind");
    }

    [Test]
    public async Task Derived_dto_includes_base_properties()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "ChildDto",
                extraTypes: """
                public record BaseDto
                {
                    public required string Name { get; init; }
                }
                public sealed record ChildDto : BaseDto
                {
                    public required int Count { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ChildDto"u8)
            .GetProperty("properties"u8);
        await Assert
            .That(properties.GetProperty("name"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("string");
        await Assert
            .That(properties.GetProperty("count"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("integer");
    }

    [Test]
    public async Task Discriminator_keeps_declared_const_and_omits_sorted_default()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Shape",
                extraTypes: """
                [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
                [JsonDerivedType(typeof(Circle), "circle")]
                [JsonDerivedType(typeof(Square), "square")]
                public record Shape
                {
                    public required string Label { get; init; }
                }
                public sealed record Circle : Shape { public required int Radius { get; init; } }
                public sealed record Square : Shape { public required int Side { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components"u8).GetProperty("schemas"u8);
        var discriminator = schemas.GetProperty("Shape"u8).GetProperty("discriminator"u8);
        await Assert.That(discriminator.TryGetProperty("defaultMapping"u8, out _)).IsFalse();
        await Assert
            .That(discriminator.GetProperty("mapping"u8).GetProperty("circle"u8).GetString())
            .IsEqualTo("#/components/schemas/Circle");
        await Assert
            .That(discriminator.GetProperty("mapping"u8).GetProperty("square"u8).GetString())
            .IsEqualTo("#/components/schemas/Square");
        var circle = schemas.GetProperty("Circle"u8).GetProperty("properties"u8);
        await Assert
            .That(circle.GetProperty("kind"u8).GetProperty("const"u8).GetString())
            .IsEqualTo("circle");
        await Assert
            .That(circle.GetProperty("label"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("string");
        await Assert
            .That(circle.GetProperty("radius"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("integer");
        var square = schemas.GetProperty("Square"u8).GetProperty("properties"u8);
        await Assert
            .That(square.GetProperty("kind"u8).GetProperty("const"u8).GetString())
            .IsEqualTo("square");
        await Assert
            .That(square.GetProperty("label"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("string");
        await Assert
            .That(square.GetProperty("side"u8).GetProperty("type"u8).GetString())
            .IsEqualTo("integer");
    }
}
