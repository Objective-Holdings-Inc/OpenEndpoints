using System.Reflection;
using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// #46: a C# <c>decimal</c> is the spec's <c>decimal128</c> kind (D11, D12), so its schema is the
/// slot table's OpenAPI projection of that kind, read from the spec's <c>slots.json</c> here and
/// never copied; <c>System.Numerics.Decimal128</c> is the same kind and the same schema.
/// </summary>
public sealed class SlotProjectionTests
{
    private const string Types = """
        public sealed record PriceDto
        {
            public required decimal Amount { get; init; }
            public decimal? Discount { get; init; }
            public required IReadOnlyList<decimal> Tiers { get; init; }
            public required System.Numerics.Decimal128 Exact { get; init; }
        }
        """;

    [Test]
    public async Task Decimal_members_are_the_decimal128_projection_of_the_slot_table()
    {
        var expected = SlotProjection("decimal128");
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "PriceDto", extraTypes: Types)
        );

        await Assert.That(diagnostics.Length).IsEqualTo(0);
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var properties = schemas.GetProperty("PriceDto").GetProperty("properties");

        await Assert.That(Same(properties.GetProperty("amount"), expected)).IsTrue();
        await Assert.That(Same(properties.GetProperty("exact"), expected)).IsTrue();
        await Assert
            .That(Same(properties.GetProperty("tiers").GetProperty("items"), expected))
            .IsTrue();
        await Assert.That(schemas.TryGetProperty("Decimal128", out _)).IsFalse();
    }

    [Test]
    public async Task A_nullable_decimal_is_the_projection_or_null()
    {
        var expected = SlotProjection("decimal128");
        var (json, _, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "PriceDto", extraTypes: Types)
        );

        using var document = JsonDocument.Parse(json!);
        var discount = document
            .RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("PriceDto")
            .GetProperty("properties")
            .GetProperty("discount");

        var type = discount.GetProperty("type");
        await Assert.That(type.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert
            .That(string.Join(",", type.EnumerateArray().Select(static t => t.GetString())))
            .IsEqualTo("number,null");
        foreach (var keyword in expected.EnumerateObject().Where(static k => k.Name != "type"))
        {
            await Assert
                .That(JsonElement.DeepEquals(discount.GetProperty(keyword.Name), keyword.Value))
                .IsTrue();
        }
    }

    [Test]
    public async Task Every_scalar_kind_is_its_slot_projection()
    {
        (string Member, string Type, string Kind)[] kinds =
        [
            ("text", "string", "string"),
            ("flag", "bool", "boolean"),
            ("i8", "sbyte", "int8"),
            ("i16", "short", "int16"),
            ("i32", "int", "int32"),
            ("i64", "long", "int64"),
            ("i128", "Int128", "int128"),
            ("u8", "byte", "uint8"),
            ("u16", "ushort", "uint16"),
            ("u32", "uint", "uint32"),
            ("u64", "ulong", "uint64"),
            ("u128", "UInt128", "uint128"),
            ("f16", "Half", "binary16"),
            ("f32", "float", "binary32"),
            ("f64", "double", "binary64"),
            ("money", "decimal", "decimal128"),
            ("id", "Guid", "uuid"),
            ("at", "DateTimeOffset", "datetime"),
            ("on", "DateOnly", "date"),
            ("clock", "TimeOnly", "time"),
            ("data", "byte[]", "bytes"),
        ];
        var members = string.Join(
            "\n",
            kinds.Select(static k =>
                $"    public required {k.Type} {char.ToUpperInvariant(k.Member[0])}{k.Member[1..]} {{ get; init; }}"
            )
        );
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Scalars",
                extraTypes: "public sealed record Scalars\n{\n" + members + "\n}\n"
            )
        );

        await Assert.That(diagnostics.Length).IsEqualTo(0);
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("Scalars")
            .GetProperty("properties");
        foreach (var (member, _, kind) in kinds)
        {
            await Assert
                .That(Same(properties.GetProperty(member), SlotProjection(kind)))
                .IsTrue()
                .Because(member + " is the " + kind + " projection of spec/slots.json");
        }
    }

    [Test]
    public async Task A_long_or_ulong_enum_is_documented_with_its_exact_values()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(
                responseType: "Wide",
                extraTypes: """
                public enum Big : long { Low = long.MinValue, High = long.MaxValue }
                public enum Huge : ulong { Top = ulong.MaxValue }
                public sealed record Wide
                {
                    public required Big Big { get; init; }
                    public required Huge Huge { get; init; }
                }
                """
            )
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        using var document = JsonDocument.Parse(json!);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        await Assert
            .That(
                string.Join(
                    ",",
                    schemas
                        .GetProperty("Big")
                        .GetProperty("enum")
                        .EnumerateArray()
                        .Select(static v => v.GetRawText())
                )
            )
            .IsEqualTo("-9223372036854775808,9223372036854775807");
        await Assert
            .That(
                string.Join(
                    ",",
                    schemas
                        .GetProperty("Huge")
                        .GetProperty("enum")
                        .EnumerateArray()
                        .Select(static v => v.GetRawText())
                )
            )
            .IsEqualTo("18446744073709551615");
    }

    private static bool Same(JsonElement actual, JsonElement expected) =>
        JsonElement.DeepEquals(actual, expected);

    private static JsonElement SlotProjection(string kind)
    {
        var root = typeof(SlotProjectionTests)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(static a => a.Key == "OpenTransportSpec")
            ?.Value;
        if (string.IsNullOrEmpty(root))
        {
            throw new InvalidOperationException(
                "The spec repository was not found: set OPENTRANSPORT_SPEC to its path."
            );
        }

        using var slots = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(root, "spec", "slots.json"))
        );
        foreach (var slot in slots.RootElement.GetProperty("kinds").EnumerateArray())
        {
            if (slot.GetProperty("id").GetString() == kind)
            {
                return slot.GetProperty("openapi").GetProperty("schema").Clone();
            }
        }

        throw new InvalidOperationException($"spec/slots.json has no kind '{kind}'.");
    }
}
