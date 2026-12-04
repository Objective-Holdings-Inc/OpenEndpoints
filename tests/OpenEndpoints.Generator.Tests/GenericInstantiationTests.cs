using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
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
        var expandedSchema = JsonSchema.FromText(expanded);
        var templateSchema = JsonSchema.FromText(template);
        var boundSchema = JsonSchema.FromText(bound);
        _ = templateSchema;
        await Assert.That(expandedSchema.Evaluate(instance.RootElement).IsValid).IsTrue();
        await Assert.That(expandedSchema.Evaluate(bad.RootElement).IsValid).IsFalse();
        await Assert.That(boundSchema.Evaluate(instance.RootElement).IsValid).IsTrue();
        await Assert.That(boundSchema.Evaluate(bad.RootElement).IsValid).IsFalse();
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
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var expanded = schemas.GetProperty("Box_Item");
        var template = schemas.GetProperty("Box");
        var item = schemas.GetProperty("Item");
        await Assert
            .That(
                expanded.GetProperty("x-openendpoints-generic").GetProperty("template").GetString()
            )
            .IsEqualTo("Box");
        await Assert
            .That(
                template
                    .GetProperty("$defs")
                    .GetProperty("T")
                    .GetProperty("$dynamicAnchor")
                    .GetString()
            )
            .IsEqualTo("T");

        var itemNode = JsonNode.Parse(item.GetRawText())!.AsObject();
        var expandedRoot = new JsonObject
        {
            ["$id"] = "https://openendpoints.test/generated-expanded",
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["type"] = expanded.GetProperty("type").GetString(),
            ["required"] = JsonNode.Parse(expanded.GetProperty("required").GetRawText()),
            ["properties"] = new JsonObject { ["value"] = itemNode.DeepClone() },
        };
        var templateRoot = new JsonObject
        {
            ["$id"] = "https://openendpoints.test/generated-box",
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["type"] = template.GetProperty("type").GetString(),
            ["required"] = JsonNode.Parse(template.GetProperty("required").GetRawText()),
            ["properties"] = JsonNode.Parse(template.GetProperty("properties").GetRawText()),
            ["$defs"] = JsonNode.Parse(template.GetProperty("$defs").GetRawText()),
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
        var expandedSchema = JsonSchema.FromText(expandedRoot.ToJsonString());
        var templateSchema = JsonSchema.FromText(templateRoot.ToJsonString());
        var boundSchema = JsonSchema.FromText(boundRoot.ToJsonString());
        _ = templateSchema;
        await Assert.That(expandedSchema.Evaluate(instance.RootElement).IsValid).IsTrue();
        await Assert.That(expandedSchema.Evaluate(bad.RootElement).IsValid).IsFalse();
        await Assert.That(boundSchema.Evaluate(instance.RootElement).IsValid).IsTrue();
        await Assert.That(boundSchema.Evaluate(bad.RootElement).IsValid).IsFalse();
    }

    [Test]
    public async Task Bound_envelope_of_box_list_matches_expanded_instances()
    {
        var schemas = ComposeNestedGenericSchemas();
        var options = new BuildOptions
        {
            Dialect = Dialect.Draft202012,
            SchemaRegistry = new SchemaRegistry(),
        };
        var registered = RegisterComponents(schemas, options);
        var expanded = registered["Envelope_Item"];
        var bound = BindTemplate(schemas, "Envelope", [("T", ItemAnchor(schemas))], options);
        using var accepted = JsonDocument.Parse("""{"inner":{"value":[{"name":"ok"}]}}""");
        using var rejected = JsonDocument.Parse("""{"inner":{"value":{"name":"ok"}}}""");
        await Assert.That(expanded.Evaluate(accepted.RootElement).IsValid).IsTrue();
        await Assert.That(expanded.Evaluate(rejected.RootElement).IsValid).IsFalse();
        await Assert.That(bound.Evaluate(accepted.RootElement).IsValid).IsTrue();
        await Assert.That(bound.Evaluate(rejected.RootElement).IsValid).IsFalse();
    }

    [Test]
    public async Task Bound_swap_of_permuted_pair_matches_expanded_instances()
    {
        var schemas = ComposeNestedGenericSchemas();
        var options = new BuildOptions
        {
            Dialect = Dialect.Draft202012,
            SchemaRegistry = new SchemaRegistry(),
        };
        var registered = RegisterComponents(schemas, options);
        var expanded = registered["Swap_Item_Int32"];
        var bound = BindTemplate(
            schemas,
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
            options
        );
        using var accepted = JsonDocument.Parse("""{"flipped":{"left":1,"right":{"name":"ok"}}}""");
        using var rejected = JsonDocument.Parse("""{"flipped":{"left":{"name":"ok"},"right":1}}""");
        await Assert.That(expanded.Evaluate(accepted.RootElement).IsValid).IsTrue();
        await Assert.That(expanded.Evaluate(rejected.RootElement).IsValid).IsFalse();
        await Assert.That(bound.Evaluate(accepted.RootElement).IsValid).IsTrue();
        await Assert.That(bound.Evaluate(rejected.RootElement).IsValid).IsFalse();
    }

    [Test]
    public async Task Template_ref_keeps_nested_and_permuted_generic_args()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "Holder", extraTypes: NestedGenericTypes)
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var inner = schemas.GetProperty("Envelope").GetProperty("properties").GetProperty("inner");
        await Assert.That(inner.TryGetProperty("$ref", out _)).IsFalse();
        await Assert.That(inner.GetProperty("type").GetString()).IsEqualTo("object");
        await Assert
            .That(
                inner.GetProperty("properties").GetProperty("value").GetProperty("type").GetString()
            )
            .IsEqualTo("array");
        await Assert
            .That(
                inner
                    .GetProperty("properties")
                    .GetProperty("value")
                    .GetProperty("items")
                    .GetProperty("$dynamicRef")
                    .GetString()
            )
            .IsEqualTo("#T");
        await Assert
            .That(inner.GetProperty("x-openendpoints-generic").GetProperty("template").GetString())
            .IsEqualTo("Box");
        var innerArgs = inner.GetProperty("x-openendpoints-generic").GetProperty("args");
        await Assert.That(innerArgs.GetArrayLength()).IsEqualTo(1);
        await Assert.That(innerArgs[0].GetProperty("type").GetString()).IsEqualTo("array");
        await Assert
            .That(innerArgs[0].GetProperty("items").GetProperty("$dynamicRef").GetString())
            .IsEqualTo("#T");
        var flipped = schemas.GetProperty("Swap").GetProperty("properties").GetProperty("flipped");
        await Assert.That(flipped.TryGetProperty("$ref", out _)).IsFalse();
        await Assert.That(flipped.GetProperty("type").GetString()).IsEqualTo("object");
        await Assert
            .That(
                flipped
                    .GetProperty("properties")
                    .GetProperty("left")
                    .GetProperty("$dynamicRef")
                    .GetString()
            )
            .IsEqualTo("#U");
        await Assert
            .That(
                flipped
                    .GetProperty("properties")
                    .GetProperty("right")
                    .GetProperty("$dynamicRef")
                    .GetString()
            )
            .IsEqualTo("#T");
        var flippedArgs = flipped.GetProperty("x-openendpoints-generic").GetProperty("args");
        await Assert.That(flippedArgs.GetArrayLength()).IsEqualTo(2);
        await Assert.That(flippedArgs[0].GetProperty("$dynamicRef").GetString()).IsEqualTo("#U");
        await Assert.That(flippedArgs[1].GetProperty("$dynamicRef").GetString()).IsEqualTo("#T");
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
            .RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("Box")
            .GetProperty("properties")
            .GetProperty("value");
        await Assert.That(value.TryGetProperty("$dynamicRef", out _)).IsFalse();
        var anyOf = value.GetProperty("anyOf");
        await Assert.That(anyOf.GetArrayLength()).IsEqualTo(2);
        await Assert.That(anyOf[0].GetProperty("$dynamicRef").GetString()).IsEqualTo("#T");
        await Assert.That(anyOf[1].GetProperty("type").GetString()).IsEqualTo("null");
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
        return document.RootElement.GetProperty("components").GetProperty("schemas").Clone();
    }

    private static JsonSchema BindTemplate(
        JsonElement schemas,
        string template,
        (string Name, JsonObject Schema)[] anchors,
        BuildOptions options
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
        return JsonSchema.FromText(bound.ToJsonString(), options);
    }

    private static JsonObject ItemAnchor(JsonElement schemas)
    {
        var item = JsonNode.Parse(schemas.GetProperty("Item").GetRawText())!.AsObject();
        item["$dynamicAnchor"] = "T";
        return item;
    }

    private static Dictionary<string, JsonSchema> RegisterComponents(
        JsonElement schemas,
        BuildOptions options
    )
    {
        var registered = new Dictionary<string, JsonSchema>(StringComparer.Ordinal);
        foreach (var schema in schemas.EnumerateObject())
        {
            registered[schema.Name] = JsonSchema.FromText(
                SchemaWithId(schema.Value, ComponentId(schema.Name)).ToJsonString(),
                options
            );
        }

        return registered;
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
