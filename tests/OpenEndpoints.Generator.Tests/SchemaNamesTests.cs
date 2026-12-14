// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
    public async Task OfAnd_and_underscore_differ_on_closed_generics()
    {
        var source = Snippets.GetEndpoint(
            responseType: "Box<Item>",
            extraTypes: """
            public sealed record Box<T> { public required T Value { get; init; } }
            public sealed record Item { public required string Name { get; init; } }
            """
        );
        var (underscore, first, _) = CompilationHost.Compose(source);
        var (ofAnd, second, _) = CompilationHost.Compose(
            new DocumentOptions(true, "API", "0.1.0", SchemaNames.OfAnd),
            source
        );
        await Assert.That(first.IsDefaultOrEmpty).IsTrue();
        await Assert.That(second.IsDefaultOrEmpty).IsTrue();
        await Assert.That(underscore).IsNotNull();
        await Assert.That(ofAnd).IsNotNull();
        await Assert.That(underscore!.Contains("Box_Item", StringComparison.Ordinal)).IsTrue();
        await Assert.That(ofAnd!.Contains("BoxOfItem", StringComparison.Ordinal)).IsTrue();
    }
}
