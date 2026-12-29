// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.OpenApi;

namespace OpenEndpoints.Merge.Json;

internal static class RefRewriter
{
    private static readonly HashSet<string> KnownComponentMaps = new(
        OpenApiMerger.ComponentMaps,
        StringComparer.Ordinal
    );

    internal sealed class RewriteBudget(
        long maxGrowthBytes,
        string serviceId,
        List<MergeDiagnostic> diagnostics
    )
    {
        private long _growthBytes;
        private Dictionary<string, (string Target, long Delta)>? _deltas;

        public bool Exceeded { get; private set; }

        public void MarkExceeded() => Exceeded = true;

        public bool TryConsume(string baseRef, string rewrittenBase)
        {
            if (Exceeded)
            {
                return false;
            }

            _deltas ??= new Dictionary<string, (string Target, long Delta)>(StringComparer.Ordinal);
            var delta =
                _deltas.TryGetValue(baseRef, out var cached)
                && ReferenceEquals(cached.Target, rewrittenBase)
                    ? cached.Delta
                    : CacheDelta(baseRef, rewrittenBase);
            return TryConsumeDelta(delta);
        }

        public bool TryConsumeDelta(long delta)
        {
            if (Exceeded)
            {
                return false;
            }

            if (delta <= 0)
            {
                return true;
            }

            _growthBytes =
                _growthBytes > long.MaxValue - delta ? long.MaxValue : _growthBytes + delta;
            if (_growthBytes > maxGrowthBytes)
            {
                Exceeded = true;
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.DocumentTooLarge,
                        MergeSeverity.Error,
                        "/",
                        $"Rewriting or prefixing exceeds maxDocumentBytes ({maxGrowthBytes.ToString(CultureInfo.InvariantCulture)}).",
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
                return false;
            }

            return true;
        }

        private long CacheDelta(string baseRef, string rewrittenBase)
        {
            var cap = maxGrowthBytes == long.MaxValue ? long.MaxValue : maxGrowthBytes + 1L;
            var baseBytes = JsonTree.EscapedJsonStringBytes(baseRef, long.MaxValue);
            var rewrittenCap = baseBytes > long.MaxValue - cap ? long.MaxValue : baseBytes + cap;
            var rewrittenBytes = JsonTree.EscapedJsonStringBytes(rewrittenBase, rewrittenCap);
            var delta = Math.Max(0L, rewrittenBytes - baseBytes);
            _deltas![baseRef] = (rewrittenBase, delta);
            return delta;
        }
    }

    public static void Rewrite(
        JsonNode? node,
        IReadOnlyDictionary<string, string> map,
        RewriteBudget? budget = null
    )
    {
        if (map.Count == 0 || node is null || budget is { Exceeded: true })
        {
            return;
        }

        Walk(
            node,
            value =>
            {
                if (map.TryGetValue(value, out var exact))
                {
                    if (budget is not null && !budget.TryConsume(value, exact))
                    {
                        return value;
                    }

                    return exact;
                }

                if (
                    TryParseComponentRef(value, out _, out _, out var baseRef, out var suffix)
                    && suffix.Length > 0
                    && map.TryGetValue(baseRef, out var rewrittenBase)
                )
                {
                    if (budget is not null && !budget.TryConsume(baseRef, rewrittenBase))
                    {
                        return value;
                    }

                    return rewrittenBase + suffix;
                }

                return value;
            },
            budget
        );
    }

    private enum WalkState
    {
        Normal,
        KeyMap,
        Discriminator,
        Components,
        DiscriminatorMapping,
    }

    private static bool IsSchemaKeyMap(string key) =>
        key
            is "properties"
                or "patternProperties"
                or "dependentSchemas"
                or "$defs"
                or "definitions";

    private static WalkState NextWalkState(WalkState state, string key) =>
        state switch
        {
            WalkState.KeyMap or WalkState.DiscriminatorMapping => WalkState.Normal,
            WalkState.Discriminator => string.Equals(key, "mapping", StringComparison.Ordinal)
                ? WalkState.DiscriminatorMapping
                : WalkState.Normal,
            WalkState.Components => KnownComponentMaps.Contains(key)
                ? WalkState.KeyMap
                : WalkState.Normal,
            _ => string.Equals(key, "discriminator", StringComparison.Ordinal)
                ? WalkState.Discriminator
            : IsSchemaKeyMap(key) ? WalkState.KeyMap
            : string.Equals(key, "components", StringComparison.Ordinal) ? WalkState.Components
            : WalkState.Normal,
        };

    internal static void CollectComponentBaseRefs(JsonNode node, Action<string> onBaseRef)
    {
        var stack = new Stack<(JsonNode Node, WalkState State)>();
        stack.Push((node, WalkState.Normal));
        while (stack.Count > 0)
        {
            var (current, state) = stack.Pop();
            if (current is JsonObject obj)
            {
                if (
                    state != WalkState.DiscriminatorMapping
                    && obj.TryGetPropertyValue("$ref", out var refNode)
                    && refNode is JsonValue refValue
                    && refValue.TryGetValue<string>(out var refText)
                    && TryParseComponentRef(refText, out _, out _, out var baseRef, out _)
                )
                {
                    onBaseRef(baseRef);
                }

                if (state == WalkState.Discriminator)
                {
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
                                && TryParseComponentRef(
                                    mapped,
                                    out _,
                                    out _,
                                    out var mapBaseRef,
                                    out _
                                )
                            )
                            {
                                onBaseRef(mapBaseRef);
                            }
                        }
                    }

                    if (
                        obj.TryGetPropertyValue("defaultMapping", out var defaultNode)
                        && defaultNode is JsonValue defaultValue
                        && defaultValue.TryGetValue<string>(out var defaultMapped)
                        && TryParseComponentRef(
                            defaultMapped,
                            out _,
                            out _,
                            out var defaultBaseRef,
                            out _
                        )
                    )
                    {
                        onBaseRef(defaultBaseRef);
                    }
                }

                foreach (var property in obj)
                {
                    if (property.Value is JsonObject or JsonArray)
                    {
                        stack.Push((property.Value, NextWalkState(state, property.Key)));
                    }
                }
            }
            else if (current is JsonArray array)
            {
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    if (array[i] is JsonObject or JsonArray)
                    {
                        stack.Push((array[i]!, WalkState.Normal));
                    }
                }
            }
        }
    }

    public static void CollectAndValidate(
        JsonNode? node,
        string source,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        if (node is null)
        {
            return;
        }

        var externalCap = new DiagnosticCap(
            diagnostics,
            OemCodes.ExternalRef,
            "external $ref refusal"
        );
        var missingCap = new DiagnosticCap(
            diagnostics,
            OemCodes.MissingRefTarget,
            "missing $ref target"
        );
        var cycleCap = new DiagnosticCap(diagnostics, OemCodes.RefCycle, "$ref cycle");
        var sources = new List<JsonNode>();
        var graph = new Dictionary<JsonNode, List<(JsonNode Target, string RawRef)>>(
            ReferenceEqualityComparer.Instance
        );

        CollectAndCheck(node, source, externalCap, missingCap, sources, graph);
        DetectCycles(sources, graph, source, cycleCap);

        externalCap.Close();
        missingCap.Close();
        cycleCap.Close();
    }

    private static void Walk(JsonNode root, Func<string, string> rewrite, RewriteBudget? budget)
    {
        var stack = new Stack<(JsonNode Node, WalkState State)>();
        stack.Push((root, WalkState.Normal));
        while (stack.Count > 0 && budget is not { Exceeded: true })
        {
            var (current, state) = stack.Pop();
            if (current is JsonObject obj)
            {
                if (
                    state != WalkState.DiscriminatorMapping
                    && obj.TryGetPropertyValue("$ref", out var refNode)
                    && refNode is JsonValue refValue
                    && refValue.TryGetValue<string>(out var refText)
                )
                {
                    var updated = rewrite(refText);
                    if (budget is { Exceeded: true })
                    {
                        return;
                    }

                    if (!ReferenceEquals(updated, refText))
                    {
                        obj["$ref"] = updated;
                    }
                }

                if (state == WalkState.Discriminator)
                {
                    if (
                        obj.TryGetPropertyValue("mapping", out var mapping)
                        && mapping is JsonObject mappingObj
                    )
                    {
                        var updates = (List<(string Key, string Value)>?)null;
                        foreach (var property in mappingObj)
                        {
                            if (
                                property.Value is JsonValue mapValue
                                && mapValue.TryGetValue<string>(out var mapped)
                                && mapped.StartsWith('#', StringComparison.Ordinal)
                            )
                            {
                                var updated = rewrite(mapped);
                                if (budget is { Exceeded: true })
                                {
                                    return;
                                }

                                if (!ReferenceEquals(updated, mapped))
                                {
                                    updates ??= [];
                                    updates.Add((property.Key, updated));
                                }
                            }
                        }

                        if (updates is not null)
                        {
                            foreach (var (key, value) in updates)
                            {
                                mappingObj[key] = value;
                            }
                        }
                    }

                    if (
                        obj.TryGetPropertyValue("defaultMapping", out var defaultNode)
                        && defaultNode is JsonValue defaultValue
                        && defaultValue.TryGetValue<string>(out var defaultMapped)
                        && defaultMapped.StartsWith('#', StringComparison.Ordinal)
                    )
                    {
                        var updated = rewrite(defaultMapped);
                        if (budget is { Exceeded: true })
                        {
                            return;
                        }

                        if (!ReferenceEquals(updated, defaultMapped))
                        {
                            obj["defaultMapping"] = updated;
                        }
                    }
                }

                foreach (var property in obj)
                {
                    if (property.Value is JsonObject or JsonArray)
                    {
                        stack.Push((property.Value, NextWalkState(state, property.Key)));
                    }
                }
            }
            else if (current is JsonArray array)
            {
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    if (array[i] is JsonObject or JsonArray)
                    {
                        stack.Push((array[i]!, WalkState.Normal));
                    }
                }
            }
        }
    }

    private static void CollectAndCheck(
        JsonNode root,
        string source,
        DiagnosticCap externalCap,
        DiagnosticCap missingCap,
        List<JsonNode> sources,
        Dictionary<JsonNode, List<(JsonNode Target, string RawRef)>> graph
    )
    {
        var path = new List<(string? Key, int Index)>();
        var stack =
            new Stack<(JsonNode Node, int PathDepth, string? Key, int Index, WalkState State)>();
        stack.Push((root, 0, null, -1, WalkState.Normal));

        while (stack.Count > 0)
        {
            var (current, depth, key, index, state) = stack.Pop();
            while (path.Count > depth)
            {
                path.RemoveAt(path.Count - 1);
            }

            if (key is not null || index >= 0)
            {
                path.Add((key, index));
            }

            if (current is JsonObject obj)
            {
                if (
                    state != WalkState.DiscriminatorMapping
                    && obj.TryGetPropertyValue("$ref", out var refNode)
                    && refNode is JsonValue refValue
                    && refValue.TryGetValue<string>(out var refText)
                )
                {
                    CheckRef(
                        root,
                        obj,
                        path,
                        extraKey1: "$ref",
                        extraKey2: null,
                        refText,
                        source,
                        externalCap,
                        missingCap,
                        sources,
                        graph
                    );
                }

                if (state == WalkState.Discriminator)
                {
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
                                CheckRef(
                                    root,
                                    mapValue,
                                    path,
                                    extraKey1: "mapping",
                                    extraKey2: property.Key,
                                    mapped,
                                    source,
                                    externalCap,
                                    missingCap,
                                    sources,
                                    graph
                                );
                            }
                        }
                    }

                    if (
                        obj.TryGetPropertyValue("defaultMapping", out var defaultNode)
                        && defaultNode is JsonValue defaultValue
                        && defaultValue.TryGetValue<string>(out var defaultMapped)
                    )
                    {
                        CheckRef(
                            root,
                            defaultValue,
                            path,
                            extraKey1: "defaultMapping",
                            extraKey2: null,
                            defaultMapped,
                            source,
                            externalCap,
                            missingCap,
                            sources,
                            graph
                        );
                    }
                }

                var childDepth = path.Count;
                var children = new List<(string Key, JsonNode Value)>();
                foreach (var property in obj)
                {
                    if (property.Value is JsonObject or JsonArray)
                    {
                        children.Add((property.Key, property.Value));
                    }
                }

                for (var i = children.Count - 1; i >= 0; i--)
                {
                    stack.Push(
                        (
                            children[i].Value,
                            childDepth,
                            children[i].Key,
                            -1,
                            NextWalkState(state, children[i].Key)
                        )
                    );
                }
            }
            else if (current is JsonArray array)
            {
                var childDepth = path.Count;
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    if (array[i] is JsonObject or JsonArray)
                    {
                        stack.Push((array[i]!, childDepth, null, i, WalkState.Normal));
                    }
                }
            }
        }
    }

    private static void CheckRef(
        JsonNode root,
        JsonNode fromNode,
        List<(string? Key, int Index)> path,
        string extraKey1,
        string? extraKey2,
        string target,
        string source,
        DiagnosticCap externalCap,
        DiagnosticCap missingCap,
        List<JsonNode> sources,
        Dictionary<JsonNode, List<(JsonNode Target, string RawRef)>> graph
    )
    {
        if (!IsComponentRef(target))
        {
            if (externalCap.IsFull)
            {
                externalCap.CountOnly();
            }
            else
            {
                externalCap.Record(
                    new MergeDiagnostic(
                        OemCodes.ExternalRef,
                        MergeSeverity.Error,
                        FormatRefLocation(path, extraKey1, extraKey2),
                        $"External or non-component $ref '{DiagnosticText.Bounded(target)}' is refused.",
                        source
                    )
                );
            }

            return;
        }

        if (!TryResolvePointer(root, target, out var targetNode) || targetNode is null)
        {
            if (missingCap.IsFull)
            {
                missingCap.CountOnly();
            }
            else
            {
                missingCap.Record(
                    new MergeDiagnostic(
                        OemCodes.MissingRefTarget,
                        MergeSeverity.Error,
                        FormatRefLocation(path, extraKey1, extraKey2),
                        $"$ref '{DiagnosticText.Bounded(target)}' has no target in this document.",
                        source
                    )
                );
            }

            return;
        }

        if (!graph.TryGetValue(fromNode, out var list))
        {
            list = [];
            graph[fromNode] = list;
            sources.Add(fromNode);
        }

        list.Add((targetNode, target));
    }

    private static string FormatRefLocation(
        List<(string? Key, int Index)> path,
        string extraKey1,
        string? extraKey2
    )
    {
        path.Add((extraKey1, -1));
        if (extraKey2 is not null)
        {
            path.Add((extraKey2, -1));
        }

        var location = DiagnosticText.FormatPath(path);
        if (extraKey2 is not null)
        {
            path.RemoveAt(path.Count - 1);
        }

        path.RemoveAt(path.Count - 1);
        return location;
    }

    private static bool TryResolvePointer(JsonNode root, string reference, out JsonNode? targetNode)
    {
        var span = reference.AsSpan();
        if (span.Length == 0 || span[0] != '#')
        {
            targetNode = null;
            return false;
        }

        if (span.Length == 1)
        {
            targetNode = root;
            return true;
        }

        if (span[1] != '/')
        {
            targetNode = null;
            return false;
        }

        var current = (JsonNode?)root;
        var start = 2;
        var tokenIndex = 0;
        var inComponents = false;
        while (true)
        {
            var slash = span[start..].IndexOf('/');
            var token = slash < 0 ? span[start..] : span.Slice(start, slash);
            if (tokenIndex == 0 && token.SequenceEqual("components"))
            {
                inComponents = true;
            }

            if (current is JsonObject obj)
            {
                if (
                    !JsonPointer.TryUnescape(token, out var unescaped)
                    || !obj.TryGetPropertyValue(unescaped, out current)
                    || current is null
                )
                {
                    targetNode = null;
                    return false;
                }
            }
            else if (current is JsonArray array && !(inComponents && tokenIndex <= 2))
            {
                if (
                    token.Length == 0
                    || (token.Length > 1 && token[0] == '0')
                    || !int.TryParse(
                        token,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var idx
                    )
                    || idx >= array.Count
                    || array[idx] is null
                )
                {
                    targetNode = null;
                    return false;
                }

                current = array[idx];
            }
            else
            {
                targetNode = null;
                return false;
            }

            if (slash < 0)
            {
                targetNode = current;
                return true;
            }

            start += slash + 1;
            tokenIndex++;
        }
    }

    private static void DetectCycles(
        List<JsonNode> sources,
        Dictionary<JsonNode, List<(JsonNode Target, string RawRef)>> graph,
        string source,
        DiagnosticCap cycleCap
    )
    {
        var state = new Dictionary<JsonNode, byte>(ReferenceEqualityComparer.Instance);
        var stack =
            new Stack<(JsonNode Node, List<(JsonNode Target, string RawRef)>? Edges, int Index)>();
        foreach (var start in sources)
        {
            if (state.ContainsKey(start))
            {
                continue;
            }

            state[start] = 1;
            graph.TryGetValue(start, out var startEdges);
            stack.Push((start, startEdges, 0));

            while (stack.Count > 0)
            {
                var (current, edges, idx) = stack.Pop();
                if (edges is null || idx >= edges.Count)
                {
                    state[current] = 2;
                    continue;
                }

                stack.Push((current, edges, idx + 1));
                var (next, rawRef) = edges[idx];
                if (state.TryGetValue(next, out var nextState))
                {
                    if (nextState == 1)
                    {
                        if (cycleCap.IsFull)
                        {
                            cycleCap.CountOnly();
                        }
                        else
                        {
                            var ptr = ToJsonPointer(rawRef);
                            cycleCap.Record(
                                new MergeDiagnostic(
                                    OemCodes.RefCycle,
                                    MergeSeverity.Error,
                                    DiagnosticText.BoundedPrintable(ptr, 256),
                                    $"$ref cycle involving '{DiagnosticText.Bounded(ptr)}'.",
                                    source
                                )
                            );
                        }
                    }

                    continue;
                }

                state[next] = 1;
                graph.TryGetValue(next, out var nextEdges);
                stack.Push((next, nextEdges, 0));
            }
        }
    }

    internal static bool TryParseComponentRef(
        string reference,
        out string mapName,
        out string entryToken,
        out string baseRef,
        out string suffix
    )
    {
        const string PREFIX = "#/components/";
        if (!reference.StartsWith(PREFIX, StringComparison.Ordinal))
        {
            mapName = string.Empty;
            entryToken = string.Empty;
            baseRef = string.Empty;
            suffix = string.Empty;
            return false;
        }

        var mapEnd = reference.IndexOf('/', PREFIX.Length, StringComparison.Ordinal);
        if (mapEnd < 0)
        {
            mapName = string.Empty;
            entryToken = string.Empty;
            baseRef = string.Empty;
            suffix = string.Empty;
            return false;
        }

        mapName = reference[PREFIX.Length..mapEnd];
        if (!KnownComponentMaps.Contains(mapName))
        {
            entryToken = string.Empty;
            baseRef = string.Empty;
            suffix = string.Empty;
            return false;
        }

        var entryStart = mapEnd + 1;
        if (entryStart >= reference.Length)
        {
            entryToken = string.Empty;
            baseRef = string.Empty;
            suffix = string.Empty;
            return false;
        }

        var entryEnd = reference.IndexOf('/', entryStart, StringComparison.Ordinal);
        if (entryEnd < 0)
        {
            entryToken = reference[entryStart..];
            baseRef = reference;
            suffix = string.Empty;
            return true;
        }

        if (entryEnd == entryStart)
        {
            entryToken = string.Empty;
            baseRef = string.Empty;
            suffix = string.Empty;
            return false;
        }

        entryToken = reference[entryStart..entryEnd];
        baseRef = reference[..entryEnd];
        suffix = reference[entryEnd..];
        return true;
    }

    private static bool IsComponentRef(string target) =>
        TryParseComponentRef(target, out _, out _, out _, out _);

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
