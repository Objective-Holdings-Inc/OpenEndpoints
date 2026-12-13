// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Json;

internal static class RefRewriter
{
    public static void Rewrite(JsonNode? node, IReadOnlyDictionary<string, string> map)
    {
        if (map.Count == 0)
        {
            return;
        }

        Walk(node, value =>
        {
            if (map.TryGetValue(value, out var rewritten))
            {
                return rewritten;
            }

            return value;
        });
    }

    public static void CollectAndValidate(
        JsonNode? node,
        string source,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        var refs = new List<(string Pointer, string Target)>();
        Collect(node, "/", refs);
        var targets = new HashSet<string>(StringComparer.Ordinal);
        CollectTargets(node, "#", targets);

        foreach (var (pointer, target) in refs)
        {
            if (!IsComponentRef(target))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.ExternalRef,
                        MergeSeverity.Error,
                        pointer,
                        $"External or non-component $ref '{target}' is refused.",
                        source
                    )
                );
                continue;
            }

            if (!targets.Contains(target))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.MissingRefTarget,
                        MergeSeverity.Error,
                        pointer,
                        $"$ref '{target}' has no target in this document.",
                        source
                    )
                );
            }
        }

        DetectCycles(refs, source, diagnostics);
    }

    private static void Walk(JsonNode? node, Func<string, string> rewrite)
    {
        switch (node)
        {
            case JsonObject obj:
                if (
                    obj.TryGetPropertyValue("$ref", out var refNode)
                    && refNode is JsonValue refValue
                    && refValue.TryGetValue<string>(out var refText)
                )
                {
                    obj["$ref"] = rewrite(refText);
                }

                if (
                    obj.TryGetPropertyValue("mapping", out var mapping)
                    && mapping is JsonObject mappingObj
                )
                {
                    foreach (var property in mappingObj.ToArray())
                    {
                        if (
                            property.Value is JsonValue mapValue
                            && mapValue.TryGetValue<string>(out var mapped)
                            && mapped.StartsWith('#', StringComparison.Ordinal)
                        )
                        {
                            mappingObj[property.Key] = rewrite(mapped);
                        }
                    }
                }

                foreach (var property in obj.ToArray())
                {
                    Walk(property.Value, rewrite);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Walk(item, rewrite);
                }

                break;
        }
    }

    private static void Collect(
        JsonNode? node,
        string pointer,
        List<(string Pointer, string Target)> refs
    )
    {
        switch (node)
        {
            case JsonObject obj:
                if (
                    obj.TryGetPropertyValue("$ref", out var refNode)
                    && refNode is JsonValue refValue
                    && refValue.TryGetValue<string>(out var refText)
                )
                {
                    refs.Add((pointer + "/$ref", refText));
                }

                if (
                    obj.TryGetPropertyValue("mapping", out var mapping)
                    && mapping is JsonObject mappingObj
                )
                {
                    foreach (var property in mappingObj)
                    {
                        if (
                            property.Value is JsonValue mapValue
                            && mapValue.TryGetValue<string>(out var mapped)
                        )
                        {
                            refs.Add(
                                (pointer + "/mapping/" + JsonPointer.Escape(property.Key), mapped)
                            );
                        }
                    }
                }

                foreach (var property in obj)
                {
                    var child =
                        pointer == "/"
                            ? "/" + JsonPointer.Escape(property.Key)
                            : pointer + "/" + JsonPointer.Escape(property.Key);
                    Collect(property.Value, child, refs);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    Collect(
                        array[i],
                        pointer
                            + "/"
                            + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        refs
                    );
                }

                break;
        }
    }

    private static void CollectTargets(JsonNode? node, string pointer, HashSet<string> targets)
    {
        if (node is null)
        {
            return;
        }

        targets.Add(pointer);
        switch (node)
        {
            case JsonObject obj:
                foreach (var property in obj)
                {
                    var child = pointer + "/" + JsonPointer.Escape(property.Key);
                    CollectTargets(property.Value, child, targets);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    CollectTargets(
                        array[i],
                        pointer
                            + "/"
                            + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        targets
                    );
                }

                break;
        }
    }

    private static void DetectCycles(
        List<(string Pointer, string Target)> refs,
        string source,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        var graph = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (pointer, target) in refs)
        {
            var from = ToJsonPointer(
                pointer.EndsWith("/$ref", StringComparison.Ordinal)
                    ? pointer[..^"/$ref".Length]
                    : pointer
            );
            if (!graph.TryGetValue(from, out var list))
            {
                list = [];
                graph[from] = list;
            }

            list.Add(ToJsonPointer(target));
        }

        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in graph.Keys)
        {
            Visit(node, graph, visiting, visited, source, diagnostics);
        }
    }

    private static void Visit(
        string node,
        Dictionary<string, List<string>> graph,
        HashSet<string> visiting,
        HashSet<string> visited,
        string source,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        if (visited.Contains(node))
        {
            return;
        }

        if (!visiting.Add(node))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.RefCycle,
                    MergeSeverity.Error,
                    node,
                    $"$ref cycle involving '{node}'.",
                    source
                )
            );
            return;
        }

        if (graph.TryGetValue(node, out var edges))
        {
            foreach (var next in edges)
            {
                Visit(next, graph, visiting, visited, source, diagnostics);
            }
        }

        visiting.Remove(node);
        visited.Add(node);
    }

    private static bool IsComponentRef(string target) =>
        target.StartsWith("#/components/", StringComparison.Ordinal) && target.Length > 13;

    private static string ToJsonPointer(string reference)
    {
        if (reference.Length == 0)
        {
            return "/";
        }

        if (reference[0] == '#')
        {
            return reference.Length == 1 ? "/" : reference[1..];
        }

        return reference;
    }
}
