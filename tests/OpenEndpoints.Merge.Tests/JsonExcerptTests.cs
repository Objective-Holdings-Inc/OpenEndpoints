// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// Shared safety and bounding tests for <see cref="JsonExcerpt"/>,
/// <see cref="StrictJsonParser"/>, <see cref="JsonTree"/>, and <see cref="DeterministicJson"/>.
/// </summary>
public sealed class JsonExcerptTests
{
    [Test]
    public async Task Shown_stays_bounded_on_large_and_deep_inputs()
    {
        var shownString = JsonExcerpt.Shown(JsonValue.Create(new string('a', 1_000_000)));
        await Assert.That(shownString.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownString.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        var bigArray = new JsonArray();
        for (var i = 0; i < 10_000; i++)
        {
            bigArray.Add(i);
        }

        var shownArray = JsonExcerpt.Shown(bigArray);
        await Assert.That(shownArray.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownArray.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        var deep = new JsonObject();
        var cursor = deep;
        for (var i = 0; i < 20_000; i++)
        {
            var next = new JsonObject();
            cursor["a"] = next;
            cursor = next;
        }

        var shownDeep = JsonExcerpt.Shown(deep);
        await Assert.That(shownDeep.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownDeep.EndsWith("...", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task StrictJsonParser_clamps_MaxNestingDepth()
    {
        var hugeOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 5000,
        };
        var deepJson = new string('[', 1005) + new string(']', 1005);
        var ex = await Assert
            .That(() => StrictJsonParser.Parse(deepJson, hugeOptions, "deep.json"))
            .Throws<MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.NestingTooDeep);
        await Assert.That(ex.Diagnostic.Message).Contains("1000", StringComparison.Ordinal);
    }

    [Test]
    public async Task Non_finite_floats_and_deep_JsonElement_are_handled_safely_in_Shown()
    {
        var resolverOptions = new JsonSerializerOptions
        {
            MaxDepth = 256,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        var objTypeInfo = resolverOptions.GetTypeInfo<object>();
        var uriTypeInfo = resolverOptions.GetTypeInfo<Uri>();
        var elTypeInfo = resolverOptions.GetTypeInfo<JsonElement>();

        await Assert
            .That(JsonExcerpt.Shown(JsonValue.Create(double.NaN)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");
        await Assert
            .That(JsonExcerpt.Shown(JsonValue.Create(float.PositiveInfinity)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");
        await Assert
            .That(JsonExcerpt.Shown(JsonValue.Create(Half.NaN)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");
        await Assert
            .That(JsonExcerpt.Shown(JsonValue.Create<object>(double.NaN, objTypeInfo)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");

        foreach (
            var customUri in new Uri[]
            {
                new CustomUri("https://example.com/a", UriKind.Absolute),
                new CustomUri("/relative/path", UriKind.Relative),
            }
        )
        {
            var customUriNode = JsonValue.Create(customUri, uriTypeInfo);
            await Assert.That(JsonExcerpt.Shown(customUriNode)).IsEqualTo("<value>");
        }

        using var objDoc = JsonDocument.Parse("""{"k":"v"}""");
        using var doc = JsonDocument.Parse(
            new string('[', 200) + new string(']', 200),
            new JsonDocumentOptions { MaxDepth = 256 }
        );
        await Assert
            .That(() => JsonValue.Create(objDoc.RootElement.Clone(), elTypeInfo))
            .Throws<InvalidOperationException>();
        await Assert
            .That(() => JsonValue.Create(doc.RootElement.Clone(), elTypeInfo))
            .Throws<InvalidOperationException>();

        var deepArrayFromElement = JsonArray.Create(doc.RootElement.Clone());
        var shownElem = JsonExcerpt.Shown(deepArrayFromElement);
        await Assert.That(shownElem).Contains("...", StringComparison.Ordinal);

        var nested = (object)1;
        for (var i = 0; i < 200; i++)
        {
            nested = new[] { nested };
        }

        var deepCustomValue = JsonValue.Create(nested, objTypeInfo);
        await Assert.That(JsonExcerpt.Shown(deepCustomValue)).IsEqualTo("<value>");

        var compositeBoxValue = JsonValue.Create<object>(
            new ElementBox(objDoc.RootElement.Clone()),
            objTypeInfo
        );
        await Assert.That(JsonExcerpt.Shown(compositeBoxValue)).IsEqualTo("<value>");

        var undefinedElement = JsonValue.Create(default(JsonElement), elTypeInfo);
        await Assert.That(JsonExcerpt.Shown(undefinedElement)).IsEqualTo("<value>");

        var hugeUri = new Uri("https://example.com/" + new string('a', 2_000_000));
        var shownUri = JsonExcerpt.Shown(JsonValue.Create(hugeUri));
        await Assert.That(shownUri.Length).IsLessThanOrEqualTo(67);
        await Assert
            .That(shownUri.StartsWith("\"https://example.com/a", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(shownUri.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        var hugeJsonStringText =
            "\"line1\\n\\\"quoted\\\"\\uD83D\\uDE00\U0001F600" + new string('z', 2_000_000) + "\"";
        using var hugeStrDoc = JsonDocument.Parse(hugeJsonStringText);
        var hugeStrNode = JsonValue.Create(hugeStrDoc.RootElement.Clone());
        var shownHugeStr = JsonExcerpt.Shown(hugeStrNode);
        await Assert.That(shownHugeStr.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownHugeStr.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(shownHugeStr).Contains("\\n", StringComparison.Ordinal);
        await Assert.That(shownHugeStr).Contains("\\u0022quoted\\u0022", StringComparison.Ordinal);
        await Assert.That(char.IsHighSurrogate(shownHugeStr[^4])).IsFalse();

        var hugeStrInArray = new JsonArray(JsonValue.Create(hugeStrDoc.RootElement.Clone()));
        var shownHugeArray = JsonExcerpt.Shown(hugeStrInArray);
        await Assert.That(shownHugeArray.Length).IsLessThanOrEqualTo(67);
        await Assert
            .That(shownHugeArray.StartsWith("[\"line1\\n", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(shownHugeArray.EndsWith("...", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Boxed_JsonElement_via_custom_converter_is_refused_in_route_hints_and_config()
    {
        var customOptions = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            Converters = { new PassthroughJsonElementConverter() },
        };
        var elTypeInfo = customOptions.GetTypeInfo<JsonElement>();

        using var policyDoc = JsonDocument.Parse("\"auth\"");
        var hintDiagnostics = new List<MergeDiagnostic>();
        var badHints = new JsonObject
        {
            ["policies"] = new JsonArray(
                JsonValue.Create(policyDoc.RootElement.Clone(), elTypeInfo)
            ),
        };
        RouteHints.CheckNode(
            badHints,
            "/documents/0/routeHints",
            "merge.json",
            OemCodes.InvalidConfig,
            hintDiagnostics
        );
        await Assert.That(hintDiagnostics.Count).IsEqualTo(1);
        await Assert.That(hintDiagnostics[0].Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert
            .That(hintDiagnostics[0].Location)
            .IsEqualTo("/documents/0/routeHints/policies");
    }

    [Test]
    public async Task Clr_scalar_with_custom_converter_never_invokes_converter_Write()
    {
        var customOptions = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            Converters = { new ThrowingIntConverter() },
        };
        var intTypeInfo = customOptions.GetTypeInfo<int>();
        var wrappedInt = JsonValue.Create(42, intTypeInfo);

        await Assert.That(DeterministicJson.CanonicalText(wrappedInt)).IsEqualTo("42");
        await Assert.That(JsonExcerpt.Shown(wrappedInt)).IsEqualTo("42");
    }

    [Test]
    public async Task Boxed_JsonElement_number_via_custom_converter_is_refused_everywhere()
    {
        var customOptions = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            Converters = { new PassthroughJsonElementConverter() },
        };
        var elTypeInfo = customOptions.GetTypeInfo<JsonElement>();
        using var numDoc = JsonDocument.Parse("42");

        var hintDiagnostics = new List<MergeDiagnostic>();
        var badHints = new JsonObject
        {
            ["timeouts"] = new JsonObject
            {
                ["requestMicroseconds"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
            },
        };
        RouteHints.CheckNode(
            badHints,
            "/documents/0/routeHints",
            "merge.json",
            OemCodes.InvalidConfig,
            hintDiagnostics
        );
        await Assert.That(hintDiagnostics.Count).IsEqualTo(1);
        await Assert
            .That(hintDiagnostics[0].Location)
            .IsEqualTo("/documents/0/routeHints/timeouts/requestMicroseconds");

        var badConfigOrder = new JsonObject
        {
            ["title"] = "t",
            ["version"] = "1.0",
            ["documents"] = new JsonArray(
                new JsonObject
                {
                    ["serviceId"] = "s",
                    ["kind"] = "openapi",
                    ["path"] = "a.json",
                    ["order"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
                }
            ),
        };
        var orderEx = await Assert
            .That(() => MergeConfiguration.Parse(badConfigOrder, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(orderEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(orderEx.Diagnostic.Location).IsEqualTo("/documents/0/order");

        var badConfigBytes = new JsonObject
        {
            ["title"] = "t",
            ["version"] = "1.0",
            ["maxDocumentBytes"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
            ["documents"] = new JsonArray(),
        };
        var bytesEx = await Assert
            .That(() => MergeConfiguration.Parse(badConfigBytes, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(bytesEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(bytesEx.Diagnostic.Location).IsEqualTo("/maxDocumentBytes");
    }

    [Test]
    public async Task Extended_clr_scalars_and_custom_converter_work_across_diff_and_equality()
    {
        var customOptions = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            Converters = { new ThrowingIntConverter() },
        };
        var intTypeInfo = customOptions.GetTypeInfo<int>();
        var a = new JsonObject
        {
            ["n"] = JsonValue.Create(42, intTypeInfo),
            ["half"] = JsonValue.Create((Half)1.5f),
            ["i128"] = JsonValue.Create((Int128)1234567890123456789L),
            ["u128"] = JsonValue.Create((UInt128)9876543210UL),
            ["uri"] = JsonValue.Create(new Uri("https://example.test/a")),
            ["date"] = JsonValue.Create(new DateOnly(2026, 5, 1)),
            ["time"] = JsonValue.Create(new TimeOnly(12, 30, 0)),
            ["span"] = JsonValue.Create(TimeSpan.FromSeconds(5)),
        };
        var cloned = JsonTree.Clone(a)!;

        await Assert.That(DeterministicJson.StructurallyEqual(a, cloned)).IsTrue();
        await Assert
            .That(DeterministicJson.CanonicalText(a))
            .IsEqualTo(DeterministicJson.CanonicalText(cloned));
        var diff = DeterministicJson.Diff(a, new JsonObject { ["n"] = 1 });
        await Assert.That(diff).Contains("\"n\":42", StringComparison.Ordinal);
    }

    [Test]
    public async Task Clone_fails_closed_and_StructurallyEqual_handles_edge_cases()
    {
        var resolverOptions = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        using var objDoc = JsonDocument.Parse("""{"a":1}""");
        var nonScalar = JsonValue.Create<object>(
            new ElementBox(objDoc.RootElement.Clone()),
            resolverOptions.GetTypeInfo<object>()
        )!;
        await Assert.That(() => JsonTree.Clone(nonScalar)).Throws<InvalidOperationException>();

        var k1 = new JsonObject { ["b"] = 1, ["a"] = 2 };
        var k2 = new JsonObject { ["a"] = 2, ["b"] = 1 };
        await Assert.That(DeterministicJson.StructurallyEqual(k1, k2)).IsTrue();
        await Assert
            .That(DeterministicJson.StructurallyEqual(JsonValue.Create(1), JsonValue.Create("1")))
            .IsFalse();
        await Assert
            .That(DeterministicJson.StructurallyEqual(null, JsonValue.Create(false)))
            .IsFalse();

        var deepA = new JsonObject { ["v"] = 1 };
        var deepB = new JsonObject { ["v"] = 1 };
        for (var i = 0; i < 1_000; i++)
        {
            deepA = new JsonObject { ["n"] = deepA };
            deepB = new JsonObject { ["n"] = deepB };
        }

        await Assert.That(DeterministicJson.StructurallyEqual(deepA, deepB)).IsTrue();
        await Assert
            .That(
                DeterministicJson.StructurallyEqual(
                    JsonValue.Create(double.NaN),
                    JsonValue.Create(double.NaN)
                )
            )
            .IsTrue();
        await Assert
            .That(
                DeterministicJson.StructurallyEqual(
                    JsonValue.Create(double.NaN),
                    JsonValue.Create(1.0)
                )
            )
            .IsFalse();
    }

    private sealed class PassthroughJsonElementConverter : JsonConverter<JsonElement>
    {
        public override JsonElement Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => throw new NotSupportedException();

        public override void Write(
            Utf8JsonWriter writer,
            JsonElement value,
            JsonSerializerOptions options
        ) => value.WriteTo(writer);
    }

    private sealed class ThrowingIntConverter : JsonConverter<int>
    {
        public override int Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => throw new NotSupportedException();

        public override void Write(
            Utf8JsonWriter writer,
            int value,
            JsonSerializerOptions options
        ) => throw new InvalidOperationException("Custom converter Write must not be called.");
    }

    private sealed record ElementBox(JsonElement Element);

    private sealed class CustomUri(string uri, UriKind kind) : Uri(uri, kind);
}
