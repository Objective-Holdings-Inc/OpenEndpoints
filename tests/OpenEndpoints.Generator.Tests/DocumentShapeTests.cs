// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class DocumentShapeTests
{
    [Test]
    public async Task Happy_path_has_paths_operations_and_components()
    {
        var source = Snippets.RequestEndpoint(
            "CreateThing",
            "CreateThingRequest",
            "ThingDto",
            "\"/things\"",
            "EndpointMethods.Post",
            """
            public sealed record CreateThingRequest
            {
                public required string Name { get; init; }
            }

            public sealed record ThingDto
            {
                public required Guid Id { get; init; }
                public required string Name { get; init; }
            }
            """
        );
        var get = Snippets
            .GetEndpoint(
                "GetThing",
                pattern: "\"/things/{Id:guid}\"",
                name: "\"GetThing\"",
                problems: "[HttpStatusCode.NotFound]",
                roles: "[ProbeRoles.Reader]",
                extraTypes: """
                public enum ProbeRoles { Reader = 1 }
                public sealed record ProbeDto { public required string Name { get; init; } }
                """
            )
            .Replace(Snippets.Usings, string.Empty, StringComparison.Ordinal)
            .Replace("namespace Probe;", string.Empty, StringComparison.Ordinal);
        var (json, diagnostics, _) = CompilationHost.Compose(source + get);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        await Assert
            .That(json!.Contains("\"openapi\": \"3.2.0\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(json.Contains("\"/things\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"/things/{Id}\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"format\": \"uuid\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"202\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"200\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"404\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"422\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"500\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("ThingDto", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"bearer\"", StringComparison.Ordinal)).IsTrue();
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.TryGetProperty("servers"u8, out _)).IsFalse();
        await Assert.That(json.Contains("localhost", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(json.Contains("127.0.0.1", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Nullable_component_ref_is_any_of_ref_and_null()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                extraTypes: """
                public sealed record ProbeDto
                {
                    public required string Name { get; init; }
                    public OrderDto? Parent { get; init; }
                    public string? Note { get; init; }
                }
                public sealed record OrderDto
                {
                    public required string Id { get; init; }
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
        var parent = properties.GetProperty("parent"u8);
        await Assert.That(parent.TryGetProperty("$ref"u8, out _)).IsFalse();
        var anyOf = parent.GetProperty("anyOf"u8);
        await Assert.That(anyOf.GetArrayLength()).IsEqualTo(2);
        await Assert
            .That(anyOf[0].GetProperty("$ref"u8).GetString())
            .IsEqualTo("#/components/schemas/OrderDto");
        await Assert.That(anyOf[1].GetProperty("type"u8).GetString()).IsEqualTo("null");
        var note = properties.GetProperty("note"u8);
        await Assert.That(note.TryGetProperty("$ref"u8, out _)).IsFalse();
        await Assert.That(note.GetProperty("type"u8)[0].GetString()).IsEqualTo("string");
        await Assert.That(note.GetProperty("type"u8)[1].GetString()).IsEqualTo("null");
    }

    [Test]
    public async Task Anonymous_roles_emit_empty_security()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(Snippets.GetEndpoint(roles: "null"));
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        using var document = JsonDocument.Parse(json!);
        var security = document
            .RootElement.GetProperty("paths"u8)
            .GetProperty("/probe"u8)
            .GetProperty("get"u8)
            .GetProperty("security"u8);
        await Assert.That(security.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(security.GetArrayLength()).IsEqualTo(0);
    }

    [Test]
    public async Task Form_post_is_multipart()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.RequestEndpoint(
                "Upload",
                "UploadRequest",
                "ProbeDto",
                "\"/upload\"",
                "EndpointMethods.FormPost",
                """
                public sealed record UploadRequest { public required string Name { get; init; } }
                public sealed record ProbeDto { public required string Name { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        await Assert.That(json!.Contains("multipart/form-data", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"post\"", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Deterministic_bytes()
    {
        var source = Snippets.GetEndpoint();
        var first = CompilationHost.Compose(source).Json;
        var second = CompilationHost.Compose(source).Json;
        await Assert.That(first).IsEqualTo(second);
        await Assert.That(first).IsNotNull();
        await Assert.That(first!.Contains('\r', StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Closed_generic_uses_underscore_names()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Wrapper<Item>",
                extraTypes: """
                public sealed record Wrapper<T>
                {
                    public required T Value { get; init; }
                }
                public sealed record Item
                {
                    public required string Name { get; init; }
                }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        await Assert.That(json!.Contains("\"Wrapper_Item\"", StringComparison.Ordinal)).IsTrue();
    }
}
