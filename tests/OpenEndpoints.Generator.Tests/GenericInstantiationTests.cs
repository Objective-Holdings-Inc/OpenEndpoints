// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class GenericInstantiationTests
{
    [Test]
    public async Task Expanded_closed_schema_and_dynamic_ref_template_accept_the_same_instance()
    {
        const string expanded = """
            {
              "$id": "https://openendpoints.test/expanded",
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "required": ["value"],
              "properties": {
                "value": { "type": "string" }
              }
            }
            """;
        const string template = """
            {
              "$id": "https://openendpoints.test/box",
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "$defs": {
                "T": { "$dynamicAnchor": "T" }
              },
              "type": "object",
              "required": ["value"],
              "properties": {
                "value": { "$dynamicRef": "#T" }
              }
            }
            """;
        const string bound = """
            {
              "$id": "https://openendpoints.test/box-string",
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "$ref": "https://openendpoints.test/box",
              "$defs": {
                "T": {
                  "$dynamicAnchor": "T",
                  "type": "string"
                }
              }
            }
            """;
        using var instance = JsonDocument.Parse("""{"value":"ok"}""");
        using var bad = JsonDocument.Parse("""{"value":1}""");
        var expandedSchema = CompiledSchema.FromText(expanded);
        var boundSchema = CompiledSchema.FromText(
            bound,
            new Dictionary<string, string> { ["https://openendpoints.test/box"] = template }
        );
        await Assert.That(expandedSchema.IsValid(instance.RootElement)).IsTrue();
        await Assert.That(expandedSchema.IsValid(bad.RootElement)).IsFalse();
        await Assert.That(boundSchema.IsValid(instance.RootElement)).IsTrue();
        await Assert.That(boundSchema.IsValid(bad.RootElement)).IsFalse();
    }

    [Test]
    public async Task Generated_expanded_and_template_binding_accept_the_same_instance()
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
        var expanded = schemas.GetProperty("Box_Item"u8);
        var template = schemas.GetProperty("Box"u8);
        var item = schemas.GetProperty("Item"u8);
        await Assert
            .That(
                expanded
                    .GetProperty("x-openendpoints-generic"u8)
                    .GetProperty("template"u8)
                    .GetString()
            )
            .IsEqualTo("Box");
        await Assert
            .That(
                template
                    .GetProperty("$defs"u8)
                    .GetProperty("T"u8)
                    .GetProperty("$dynamicAnchor"u8)
                    .GetString()
            )
            .IsEqualTo("T");

        var itemNode = JsonNode.Parse(item.GetRawText())!.AsObject();
        var expandedRoot = new JsonObject
        {
            ["$id"] = "https://openendpoints.test/generated-expanded",
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["type"] = expanded.GetProperty("type"u8).GetString(),
            ["required"] = JsonNode.Parse(expanded.GetProperty("required"u8).GetRawText()),
            ["properties"] = new JsonObject { ["value"] = itemNode.DeepClone() },
        };
        var templateRoot = new JsonObject
        {
            ["$id"] = "https://openendpoints.test/generated-box",
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["type"] = template.GetProperty("type"u8).GetString(),
            ["required"] = JsonNode.Parse(template.GetProperty("required"u8).GetRawText()),
            ["properties"] = JsonNode.Parse(template.GetProperty("properties"u8).GetRawText()),
            ["$defs"] = JsonNode.Parse(template.GetProperty("$defs"u8).GetRawText()),
        };
        var boundT = itemNode.DeepClone().AsObject();
        boundT["$dynamicAnchor"] = "T";
        var boundRoot = new JsonObject
        {
            ["$id"] = "https://openendpoints.test/generated-box-item",
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$ref"] = "https://openendpoints.test/generated-box",
            ["$defs"] = new JsonObject { ["T"] = boundT },
        };
        using var instance = JsonDocument.Parse("""{"value":{"name":"ok"}}""");
        using var bad = JsonDocument.Parse("""{"value":1}""");
        var expandedSchema = CompiledSchema.FromText(expandedRoot.ToJsonString());
        var boundSchema = CompiledSchema.FromText(
            boundRoot.ToJsonString(),
            new Dictionary<string, string>
            {
                ["https://openendpoints.test/generated-box"] = templateRoot.ToJsonString(),
            }
        );
        await Assert.That(expandedSchema.IsValid(instance.RootElement)).IsTrue();
        await Assert.That(expandedSchema.IsValid(bad.RootElement)).IsFalse();
        await Assert.That(boundSchema.IsValid(instance.RootElement)).IsTrue();
        await Assert.That(boundSchema.IsValid(bad.RootElement)).IsFalse();
    }

    [Test]
    public async Task Bound_envelope_of_box_list_matches_expanded_instances()
    {
        var schemas = ComposeNestedGenericSchemas();
        var documents = ComponentDocuments(schemas);
        var expanded = CompiledSchema.FromText(documents[ComponentId("Envelope_Item")], documents);
        var bound = BindTemplate("Envelope", [("T", ItemAnchor(schemas))], documents);
        using var accepted = JsonDocument.Parse("""{"inner":{"value":[{"name":"ok"}]}}""");
        using var rejected = JsonDocument.Parse("""{"inner":{"value":{"name":"ok"}}}""");
        await Assert.That(expanded.IsValid(accepted.RootElement)).IsTrue();
        await Assert.That(expanded.IsValid(rejected.RootElement)).IsFalse();
        await Assert.That(bound.IsValid(accepted.RootElement)).IsTrue();
        await Assert.That(bound.IsValid(rejected.RootElement)).IsFalse();
    }

    [Test]
    public async Task Bound_swap_of_permuted_pair_matches_expanded_instances()
    {
        var schemas = ComposeNestedGenericSchemas();
        var documents = ComponentDocuments(schemas);
        var expanded = CompiledSchema.FromText(
            documents[ComponentId("Swap_Item_Int32")],
            documents
        );
        var bound = BindTemplate(
            "Swap",
            [
                ("T", ItemAnchor(schemas)),
                (
                    "U",
                    new JsonObject
                    {
                        ["$dynamicAnchor"] = "U",
                        ["type"] = "integer",
                        ["format"] = "int32",
                    }
                ),
            ],
            documents
        );
        using var accepted = JsonDocument.Parse("""{"flipped":{"left":1,"right":{"name":"ok"}}}""");
        using var rejected = JsonDocument.Parse("""{"flipped":{"left":{"name":"ok"},"right":1}}""");
        await Assert.That(expanded.IsValid(accepted.RootElement)).IsTrue();
        await Assert.That(expanded.IsValid(rejected.RootElement)).IsFalse();
        await Assert.That(bound.IsValid(accepted.RootElement)).IsTrue();
        await Assert.That(bound.IsValid(rejected.RootElement)).IsFalse();
    }

    [Test]
    public async Task Template_ref_keeps_nested_and_permuted_generic_args()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "Holder", extraTypes: NestedGenericTypes)
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components"u8).GetProperty("schemas"u8);
        var inner = schemas
            .GetProperty("Envelope"u8)
            .GetProperty("properties"u8)
            .GetProperty("inner"u8);
        await Assert.That(inner.TryGetProperty("$ref"u8, out _)).IsFalse();
        await Assert.That(inner.GetProperty("type"u8).GetString()).IsEqualTo("object");
        await Assert
            .That(
                inner
                    .GetProperty("properties"u8)
                    .GetProperty("value"u8)
                    .GetProperty("type"u8)
                    .GetString()
            )
            .IsEqualTo("array");
        await Assert
            .That(
                inner
                    .GetProperty("properties"u8)
                    .GetProperty("value"u8)
                    .GetProperty("items"u8)
                    .GetProperty("$dynamicRef"u8)
                    .GetString()
            )
            .IsEqualTo("#T");
        await Assert
            .That(
                inner.GetProperty("x-openendpoints-generic"u8).GetProperty("template"u8).GetString()
            )
            .IsEqualTo("Box");
        var innerArgs = inner.GetProperty("x-openendpoints-generic"u8).GetProperty("args"u8);
        await Assert.That(innerArgs.GetArrayLength()).IsEqualTo(1);
        await Assert.That(innerArgs[0].GetProperty("type"u8).GetString()).IsEqualTo("array");
        await Assert
            .That(innerArgs[0].GetProperty("items"u8).GetProperty("$dynamicRef"u8).GetString())
            .IsEqualTo("#T");
        var flipped = schemas
            .GetProperty("Swap"u8)
            .GetProperty("properties"u8)
            .GetProperty("flipped"u8);
        await Assert.That(flipped.TryGetProperty("$ref"u8, out _)).IsFalse();
        await Assert.That(flipped.GetProperty("type"u8).GetString()).IsEqualTo("object");
        await Assert
            .That(
                flipped
                    .GetProperty("properties"u8)
                    .GetProperty("left"u8)
                    .GetProperty("$dynamicRef"u8)
                    .GetString()
            )
            .IsEqualTo("#U");
        await Assert
            .That(
                flipped
                    .GetProperty("properties"u8)
                    .GetProperty("right"u8)
                    .GetProperty("$dynamicRef"u8)
                    .GetString()
            )
            .IsEqualTo("#T");
        var flippedArgs = flipped.GetProperty("x-openendpoints-generic"u8).GetProperty("args"u8);
        await Assert.That(flippedArgs.GetArrayLength()).IsEqualTo(2);
        await Assert.That(flippedArgs[0].GetProperty("$dynamicRef"u8).GetString()).IsEqualTo("#U");
        await Assert.That(flippedArgs[1].GetProperty("$dynamicRef"u8).GetString()).IsEqualTo("#T");
    }

    [Test]
    public async Task Template_nullable_type_parameter_is_any_of_dynamic_ref_and_null()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Box<Item>",
                extraTypes: """
                public sealed record Box<T> { public T? Value { get; init; } }
                public sealed record Item { public required string Name { get; init; } }
                """
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var value = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Box"u8)
            .GetProperty("properties"u8)
            .GetProperty("value"u8);
        await Assert.That(value.TryGetProperty("$dynamicRef"u8, out _)).IsFalse();
        var anyOf = value.GetProperty("anyOf"u8);
        await Assert.That(anyOf.GetArrayLength()).IsEqualTo(2);
        await Assert.That(anyOf[0].GetProperty("$dynamicRef"u8).GetString()).IsEqualTo("#T");
        await Assert.That(anyOf[1].GetProperty("type"u8).GetString()).IsEqualTo("null");
    }

    private const string NestedGenericTypes = """
        public sealed record Box<T> { public required T Value { get; init; } }
        public sealed record Pair<T, U>
        {
            public required T Left { get; init; }
            public required U Right { get; init; }
        }
        public sealed record Envelope<T> { public required Box<List<T>> Inner { get; init; } }
        public sealed record Swap<T, U> { public required Pair<U, T> Flipped { get; init; } }
        public sealed record Holder
        {
            public required Envelope<Item> Env { get; init; }
            public required Swap<Item, int> Sw { get; init; }
        }
        public sealed record Item { public required string Name { get; init; } }
        """;

    private static JsonElement ComposeNestedGenericSchemas()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "Holder", extraTypes: NestedGenericTypes)
        );
        if (!diagnostics.IsDefaultOrEmpty)
        {
            throw new InvalidOperationException(string.Join("\n", diagnostics));
        }

        using var document = JsonDocument.Parse(json!);
        return document.RootElement.GetProperty("components"u8).GetProperty("schemas"u8).Clone();
    }

    private static CompiledSchema BindTemplate(
        string template,
        (string Name, JsonObject Schema)[] anchors,
        Dictionary<string, string> documents
    )
    {
        var defs = new JsonObject();
        foreach (var (name, schema) in anchors)
        {
            defs[name] = schema;
        }

        var bound = new JsonObject
        {
            ["$id"] = "https://openendpoints.test/bound/" + template,
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$ref"] = ComponentId(template),
            ["$defs"] = defs,
        };
        return CompiledSchema.FromText(bound.ToJsonString(), documents);
    }

    private static JsonObject ItemAnchor(JsonElement schemas)
    {
        var item = JsonNode.Parse(schemas.GetProperty("Item"u8).GetRawText())!.AsObject();
        item["$dynamicAnchor"] = "T";
        return item;
    }

    /// <summary>The component schemas by absolute <c>$id</c>: what a bound template's <c>$ref</c> resolves against.</summary>
    private static Dictionary<string, string> ComponentDocuments(JsonElement schemas)
    {
        var documents = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var schema in schemas.EnumerateObject())
        {
            documents[ComponentId(schema.Name)] = SchemaWithId(
                    schema.Value,
                    ComponentId(schema.Name)
                )
                .ToJsonString();
        }

        return documents;
    }

    private static JsonObject SchemaWithId(JsonElement schema, string id)
    {
        var node = JsonNode.Parse(schema.GetRawText())!.AsObject();
        node["$id"] = id;
        node["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        RewriteComponentRefs(node);
        return node;
    }

    private static string ComponentId(string name) =>
        "https://openendpoints.test/components/" + name;

    private static void RewriteComponentRefs(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            if (obj["$ref"] is JsonNode reference)
            {
                var pointer = reference.GetValue<string>();
                const string prefix = "#/components/schemas/";
                if (pointer.StartsWith(prefix, StringComparison.Ordinal))
                {
                    obj["$ref"] = ComponentId(pointer[prefix.Length..]);
                }
            }

            foreach (var property in obj)
            {
                RewriteComponentRefs(property.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                RewriteComponentRefs(item);
            }
        }
    }
}
