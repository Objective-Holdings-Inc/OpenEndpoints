// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// Deterministic allocation gate (S11): merging the gateway fixture allocates the same bytes every
/// time on the calling thread, so a change that adds allocations shows as a different count on any
/// runner. Timing is not gated here (see benchmarks/).
/// </summary>
public sealed class AllocationGateTests
{
    [Test]
    public async Task Merging_the_gateway_fixture_allocates_the_same_bytes_every_time()
    {
        var documents = Path.Combine(RepoRoot.Path, "samples", "Sample.Gateway", "documents");
        MergeInput[] inputs =
        [
            Input("orders", "openapi", Path.Combine(documents, "orders.openapi.json")),
            Input("notes", "opentransport", Path.Combine(documents, "notes.catalog.json")),
        ];
        var engine = new MergeEngine(
            new MergeOptions { Title = "Platform API", Version = "1.0.0" }
        );
        _ = engine.Merge(inputs);

        var first = Allocated(() => engine.Merge(inputs));
        var second = Allocated(() => engine.Merge(inputs));

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).IsGreaterThan(0);
    }

    private static long Allocated(Func<MergeResult> merge)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = merge();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return result.Succeeded ? allocated : throw new InvalidOperationException("merge failed");
    }

    private static MergeInput Input(string service, string kind, string path) =>
        new()
        {
            ServiceId = service,
            Kind = kind,
            Document = JsonNode.Parse(File.ReadAllBytes(path))!,
        };
}
