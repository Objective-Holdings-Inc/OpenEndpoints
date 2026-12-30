// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// OpenEndpoints#35 (spec OT-WIRE-420 to 422; point P82): a <c>System.Uri</c> member, nullable
/// member and list item in a REST body and response project to the <c>openapi.schema</c> of
/// <c>uri</c> in the spec's <c>slots.json</c> (see <c>SlotProjectionTests</c>).
/// </summary>
public sealed class UriKindTests
{
    private const string Types = """
        [DataContract]
        public sealed record Bookmark
        {
            [DataMember(Order = 0)] public required Uri Link { get; init; }
            [DataMember(Order = 1)] public Uri? Next { get; init; }
            [DataMember(Order = 2)] public required IReadOnlyList<Uri> Mirrors { get; init; }
        }
        """;

    [Test]
    public async Task A_Uri_in_a_REST_body_and_response_is_the_uri_slot_projection()
    {
        var expected = SlotProjectionTests.SlotProjection("uri");
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "Bookmark", extraTypes: Types)
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Bookmark"u8)
            .GetProperty("properties"u8);

        await Assert
            .That(SlotProjectionTests.Same(properties.GetProperty("link"u8), expected))
            .IsTrue();
        await Assert
            .That(
                SlotProjectionTests.Same(
                    properties.GetProperty("mirrors"u8).GetProperty("items"u8),
                    expected
                )
            )
            .IsTrue();
        var next = properties.GetProperty("next"u8);
        await Assert
            .That(
                string.Join(
                    ",",
                    next.GetProperty("type"u8).EnumerateArray().Select(static t => t.GetString())
                )
            )
            .IsEqualTo("string,null");
        foreach (var keyword in expected.EnumerateObject().Where(static k => k.Name != "type"))
        {
            await Assert
                .That(JsonElement.DeepEquals(next.GetProperty(keyword.Name), keyword.Value))
                .IsTrue();
        }
    }
}
