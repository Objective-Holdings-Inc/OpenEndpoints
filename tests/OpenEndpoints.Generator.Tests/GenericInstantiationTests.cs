using System.Text.Json;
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
}
