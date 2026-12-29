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
                ["code"] = DiagnosticText.NormalizeBounded(diagnostic.Code ?? "", 64),
                ["severity"] = diagnostic.Severity.ToString(),
                ["location"] = DiagnosticText.NormalizeBounded(diagnostic.Location ?? "", 256),
                ["message"] = DiagnosticText.NormalizeBounded(diagnostic.Message ?? "", 2048),
            };
            if (diagnostic.SourceA is not null)
            {
                obj["sourceA"] = DiagnosticText.NormalizeBounded(diagnostic.SourceA, 256);
            }

            if (diagnostic.SourceB is not null)
            {
                obj["sourceB"] = DiagnosticText.NormalizeBounded(diagnostic.SourceB, 256);
            }

            if (diagnostic.Diff is not null)
            {
                obj["diff"] = DiagnosticText.NormalizeBoundedDiff(diagnostic.Diff, 2048);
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
