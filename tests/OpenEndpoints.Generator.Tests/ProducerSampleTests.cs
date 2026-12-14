// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenTransport.Validation.Testing;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// The sample producer of docs/catalog-producer.md: the project <c>samples/Sample.Connectors</c>
/// writes its catalog (format 1.0, one service, one duplex hub operation, a union of six cases) at
/// build time, and the shared validator of the spec repository accepts it. The precursor dialect of
/// a consuming application is refused by that validator.
/// </summary>
public sealed class ProducerSampleTests
{
    private static string BuiltCatalog() =>
        File.ReadAllText(
            Path.Combine(
                RepoRoot.Path,
                "samples",
                "Sample.Connectors",
                "wwwroot",
                "help",
                "v1",
                "catalog.json"
            )
        );

    [Test]
    public async Task The_sample_writes_format_1_0_with_services_and_types()
    {
        using var document = JsonDocument.Parse(BuiltCatalog());
        var root = document.RootElement;

        await Assert.That(root.GetProperty("format"u8).GetString()).IsEqualTo("1.0");
        await Assert.That(root.GetProperty("services"u8).GetArrayLength()).IsEqualTo(1);
        await Assert.That(root.GetProperty("types"u8).GetArrayLength()).IsGreaterThan(0);

        var operation = root.GetProperty("services"u8)[0]
            .GetProperty("hubs"u8)[0]
            .GetProperty("operations"u8)[0];
        await Assert.That(operation.GetProperty("shape"u8).GetString()).IsEqualTo("duplex");
        await Assert
            .That(operation.GetProperty("request"u8).GetString())
            .IsEqualTo("AccountStreamMessage");
        await Assert
            .That(operation.GetProperty("response"u8).GetString())
            .IsEqualTo("AccountStreamMessage");
    }

    [Test]
    public async Task The_sample_catalog_passes_SpecAssert()
    {
        var json = BuiltCatalog();

        await Assert.That(() => SpecAssert.IsValid(json)).ThrowsNothing();
    }

    [Test]
    public async Task The_sample_catalog_is_the_spec_duplex_fixture_key_by_key()
    {
        using var fixture = JsonDocument.Parse(
            File.ReadAllText(SpecFixture.Path("duplex-hub.catalog.json"))
        );
        using var built = JsonDocument.Parse(BuiltCatalog());

        var differences = SpecFixture.Differences(
            fixture.RootElement,
            built.RootElement,
            "catalog"
        );

        await Assert.That(string.Join("\n", differences)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task The_precursor_dialect_is_refused_by_SpecAssert()
    {
        var exception = await Assert
            .That(() => SpecAssert.IsValid(PrecursorCatalog.Json))
            .Throws<SpecValidationException>();

        await Assert
            .That(exception!.Findings.Select(static f => f.Code))
            .IsEquivalentTo(["unknown-document"]);
    }

    [Test]
    public async Task The_precursor_body_under_a_format_field_is_refused_by_SpecAssert()
    {
        var precursor = JsonNode.Parse(PrecursorCatalog.Json)!.AsObject();
        precursor.Remove("version");
        precursor.Add("format", "1.0");
        var hybrid = precursor.ToJsonString();

        var exception = await Assert
            .That(() => SpecAssert.IsValid(hybrid))
            .Throws<SpecValidationException>();

        await Assert
            .That(
                exception!.Findings.Any(static f =>
                    f.Path.StartsWith("/types", StringComparison.Ordinal)
                    || f.Path.StartsWith("/services", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }
}
