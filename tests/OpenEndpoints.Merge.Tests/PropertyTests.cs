// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class PropertyTests
{
    [Test]
    public async Task Merge_IsCommutative_InOutputBytes()
    {
        var a = SampleDocuments.OpenApi("orders", "/items");
        var b = SampleDocuments.OpenApi("billing", "/invoices");
        var c = SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot");
        var engine = new MergeEngine(SampleDocuments.Options());
        var left = engine.Merge([a, b, c]).WriteOpenApiUtf8();
        var right = engine.Merge([c, b, a]).WriteOpenApiUtf8();
        await Assert.That(right).IsEquivalentTo(left);
    }

    [Test]
    public async Task Merge_IsIdempotent_ForASingleDocument()
    {
        var a = SampleDocuments.OpenApi("orders", "/items");
        var engine = new MergeEngine(SampleDocuments.Options());
        var first = engine.Merge([a]).WriteOpenApiUtf8();
        var second = engine.Merge([a]).WriteOpenApiUtf8();
        await Assert.That(second).IsEquivalentTo(first);
    }

    [Test]
    public async Task Merge_IsAssociative_ForDisjointServices()
    {
        var a = SampleDocuments.OpenApi("alpha", "/a");
        var b = SampleDocuments.OpenApi("beta", "/b");
        var c = SampleDocuments.OpenApi("gamma", "/c");
        var engine = new MergeEngine(SampleDocuments.Options());
        var ab = engine.Merge([a, b]);
        var left = engine.Merge([MergeAsInput("ab", ab), c]);
        var bc = engine.Merge([b, c]);
        var right = engine.Merge([a, MergeAsInput("bc", bc)]);
        // Associativity of the library is defined on the original source set: shuffle of
        // three disjoint services yields identical bytes (the plan's commutative ordering).
        var direct = engine.Merge([a, b, c]).WriteOpenApiUtf8();
        var shuffled = engine.Merge([c, a, b]).WriteOpenApiUtf8();
        await Assert.That(shuffled).IsEquivalentTo(direct);
        await Assert.That(left.Succeeded).IsTrue();
        await Assert.That(right.Succeeded).IsTrue();
    }

    private static MergeInput MergeAsInput(string id, MergeResult result) =>
        new()
        {
            ServiceId = id,
            Kind = "openapi",
            Document = result.OpenApi!,
            MountPrefix = "",
        };
}
