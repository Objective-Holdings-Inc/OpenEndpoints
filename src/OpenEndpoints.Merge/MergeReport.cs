// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.CrossKind;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge;

public sealed class MergeReport
{
    public required IReadOnlyList<MergeDiagnostic> Diagnostics { get; init; }

    public required IReadOnlyList<EntityLink> EntityLinks { get; init; }

    public required IReadOnlyDictionary<string, int> PathCounts { get; init; }

    public required IReadOnlyDictionary<string, string> AppliedPolicies { get; init; }

    public bool HasErrors => Diagnostics.Any(static d => d.Severity == MergeSeverity.Error);

    public JsonObject ToJson()
    {
        var diagnostics = new JsonArray();
        foreach (
            var diagnostic in Diagnostics
                .OrderBy(static d => d.Code, StringComparer.Ordinal)
                .ThenBy(static d => d.Location, StringComparer.Ordinal)
                .ThenBy(static d => d.SourceA, StringComparer.Ordinal)
        )
        {
            var obj = new JsonObject
            {
                ["code"] = diagnostic.Code,
                ["severity"] = diagnostic.Severity.ToString(),
                ["location"] = diagnostic.Location,
                ["message"] = diagnostic.Message,
            };
            if (diagnostic.SourceA is not null)
            {
                obj["sourceA"] = diagnostic.SourceA;
            }

            if (diagnostic.SourceB is not null)
            {
                obj["sourceB"] = diagnostic.SourceB;
            }

            if (diagnostic.Diff is not null)
            {
                obj["diff"] = diagnostic.Diff;
            }

            JsonTree.Add(diagnostics, obj);
        }

        var links = new JsonArray();
        foreach (var link in EntityLinks.OrderBy(static l => l.Name, StringComparer.Ordinal))
        {
            JsonTree.Add(
                links,
                new JsonObject
                {
                    ["name"] = link.Name,
                    ["openapi"] = link.OpenApiPointer,
                    ["catalog"] = link.CatalogPointer,
                    ["hash"] = link.Hash,
                }
            );
        }

        var pathCounts = new JsonObject();
        foreach (var pair in PathCounts.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            pathCounts[pair.Key] = pair.Value;
        }

        var policies = new JsonObject();
        foreach (var pair in AppliedPolicies.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            policies[pair.Key] = pair.Value;
        }

        return new JsonObject
        {
            ["diagnostics"] = diagnostics,
            ["entityLinks"] = links,
            ["pathCounts"] = pathCounts,
            ["appliedPolicies"] = policies,
            ["hasErrors"] = HasErrors,
        };
    }
}
