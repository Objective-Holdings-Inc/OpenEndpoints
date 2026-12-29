// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.OpenApi;

internal static class OpenApiMerger
{
    internal static readonly string[] ComponentMaps =
    [
        "securitySchemes",
        "schemas",
        "responses",
        "parameters",
        "examples",
        "requestBodies",
        "headers",
        "links",
        "callbacks",
        "pathItems",
        "mediaTypes",
    ];

    private static readonly Comparer<(string MapName, string Key)> ComponentOrder = Comparer<(
        string MapName,
        string Key
    )>.Create(
        static (a, b) =>
        {
            var mapCompare = string.CompareOrdinal(a.MapName, b.MapName);
            return mapCompare != 0 ? mapCompare : string.CompareOrdinal(a.Key, b.Key);
        }
    );

    public static JsonObject? Merge(
        IReadOnlyList<NormalizedDocument> documents,
        MergeOptions options,
        List<MergeDiagnostic> diagnostics
    )
    {
        var openApiDocs = documents.Where(static d => d.OpenApi is not null).ToArray();
        if (openApiDocs.Length == 0)
        {
            return null;
        }

        var merged = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = options.Title, ["version"] = options.Version },
        };
        if (options.Self is not null)
        {
            merged["$self"] = options.Self;
        }

        if (options.JsonSchemaDialect is not null)
        {
            merged["jsonSchemaDialect"] = options.JsonSchemaDialect;
        }

        var loopbackCap = new DiagnosticCap(
            diagnostics,
            OemCodes.BakedLoopback,
            "forbidden server address"
        );
        var absoluteServerCap = new DiagnosticCap(
            diagnostics,
            OemCodes.AbsoluteServerKept,
            "absolute server override",
            MergeSeverity.Warning
        );

        if (options.Servers.Count > 0)
        {
            var servers = new JsonArray();
            for (var i = 0; i < options.Servers.Count; i++)
            {
                var server = options.Servers[i];
                if (string.IsNullOrWhiteSpace(server) || InjectedServerAddress.IsForbidden(server))
                {
                    if (loopbackCap.IsFull)
                    {
                        loopbackCap.CountOnly();
                    }
                    else
                    {
                        loopbackCap.Record(
                            new MergeDiagnostic(
                                OemCodes.BakedLoopback,
                                MergeSeverity.Error,
                                "/servers/" + i.ToString(CultureInfo.InvariantCulture),
                                "OpenAPI servers must be absolute http(s) and must not use localhost or a loopback address. Inject OT_BASE_ADDRESS or OpenTransport:BaseAddress, or omit servers.",
                                SourceA: null
                            )
                        );
                    }

                    continue;
                }

                JsonTree.Add(servers, new JsonObject { ["url"] = server.Trim() });
            }

            if (servers.Count > 0)
            {
                merged["servers"] = servers;
            }
        }

        var paths = new JsonObject();
        var components = new JsonObject();
        var componentOwners = new Dictionary<string, Dictionary<string, ComponentOwner>>(
            StringComparer.Ordinal
        );
        var componentConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.ComponentConflict,
            "component conflict"
        );
        var securitySchemeConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.SecuritySchemeConflict,
            "security scheme conflict"
        );
        var componentKeyCap = new DiagnosticCap(
            diagnostics,
            OemCodes.IdGrammar,
            "invalid component key"
        );
        var methodGrammarCap = new DiagnosticCap(
            diagnostics,
            OemCodes.IdGrammar,
            "invalid HTTP method"
        );
        var duplicatePathCap = new DiagnosticCap(
            diagnostics,
            OemCodes.DuplicatePathMethod,
            "duplicate path method"
        );
        var tagMismatchCap = new DiagnosticCap(
            diagnostics,
            OemCodes.TagDescriptionMismatch,
            "tag description mismatch",
            MergeSeverity.Warning
        );
        var webhookConflictCap = new DiagnosticCap(
            diagnostics,
            OemCodes.WebhookConflict,
            "webhook conflict"
        );
        var operationIdCap = new DiagnosticCap(
            diagnostics,
            OemCodes.OperationIdConflict,
            "operationId conflict"
        );
        var rootExtCap = new DiagnosticCap(
            diagnostics,
            OemCodes.RootExtensionDropped,
            "dropped root extension",
            MergeSeverity.Warning
        );
        var tagsByName = new Dictionary<string, (JsonObject Tag, string Service)>(
            StringComparer.Ordinal
        );
        var webhooks = new JsonObject();
        var operationIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var rootExtensions = new Dictionary<
            string,
            (JsonNode Node, string Service, long Length, string Sha256)
        >(StringComparer.Ordinal);
        var firstExtensions = true;

        var clampedMaxDepth = Math.Clamp(
            options.MaxNestingDepth,
            1,
            MergeConfiguration.MAX_NESTING_DEPTH
        );
        var maxDocBytes = Math.Clamp(
            (long)options.MaxDocumentBytes,
            1L,
            MergeConfiguration.MAX_DOCUMENT_BYTES
        );

        foreach (var document in openApiDocs)
        {
            var source = (JsonObject)JsonTree.Clone(document.OpenApi)!;
            var rewriteBudget = new RefRewriter.RewriteBudget(
                maxDocBytes,
                document.ServiceId,
                diagnostics
            );
            RefRewriter.CollectAndValidate(source, document.ServiceId, diagnostics);
            CheckMethodGrammar(source, document.ServiceId, methodGrammarCap);
            DropSourceServers(
                source,
                document.ServiceId,
                diagnostics,
                loopbackCap,
                absoluteServerCap
            );
            var securityPush = PrepareSecurityPush(
                source,
                document.ServiceId,
                clampedMaxDepth,
                options,
                rewriteBudget,
                diagnostics
            );
            if (rewriteBudget.Exceeded)
            {
                continue;
            }

            MergeComponents(
                source,
                document,
                options,
                components,
                componentOwners,
                componentConflicts,
                securitySchemeConflicts,
                componentKeyCap,
                operationIdCap,
                operationIds,
                rewriteBudget,
                maxDocBytes,
                securityPush,
                diagnostics
            );
            if (rewriteBudget.Exceeded)
            {
                continue;
            }

            FinishSecurityPush(
                source,
                document.ServiceId,
                clampedMaxDepth,
                securityPush,
                rewriteBudget,
                diagnostics
            );
            if (rewriteBudget.Exceeded)
            {
                continue;
            }
            CollectOperationIds(
                source,
                document,
                options,
                operationIdCap,
                operationIds,
                rewriteBudget,
                maxDocBytes
            );
            if (rewriteBudget.Exceeded)
            {
                continue;
            }

            PrefixPathsAndStamp(
                source,
                document,
                duplicatePathCap,
                paths,
                rewriteBudget,
                maxDocBytes
            );
            if (rewriteBudget.Exceeded)
            {
                continue;
            }

            MergeTags(source, document, tagsByName, tagMismatchCap, rewriteBudget, maxDocBytes);
            if (rewriteBudget.Exceeded)
            {
                continue;
            }

            MergeWebhooks(
                source,
                document,
                webhookConflictCap,
                webhooks,
                rewriteBudget,
                maxDocBytes
            );
            if (rewriteBudget.Exceeded)
            {
                continue;
            }

            MergeRootExtensions(source, document, ref firstExtensions, rootExtensions, rootExtCap);
        }

        loopbackCap.Close();
        absoluteServerCap.Close();
        componentConflicts.Close();
        securitySchemeConflicts.Close();
        componentKeyCap.Close();
        methodGrammarCap.Close();
        duplicatePathCap.Close();
        tagMismatchCap.Close();
        webhookConflictCap.Close();
        operationIdCap.Close();
        rootExtCap.Close();

        merged["paths"] = paths;
        if (components.Count > 0)
        {
            merged["components"] = components;
        }

        var tags = BuildTags(tagsByName, openApiDocs, options);
        if (tags.Count > 0)
        {
            merged["tags"] = tags;
        }

        if (webhooks.Count > 0)
        {
            merged["webhooks"] = webhooks;
        }

        foreach (
            var (name, (node, _, _, _)) in rootExtensions.OrderBy(
                static x => x.Key,
                StringComparer.Ordinal
            )
        )
        {
            merged[name] = JsonTree.Clone(node);
        }

        return merged;
    }

    private sealed class SecurityPushState(
        JsonArray rootSecurity,
        int componentOps,
        int pathsAndWebhookOps,
        int maxPathsWebhookDepth,
        long maxPathsWebhookHeaderBytes,
        long maxDocBytes,
        long perOpBudget,
        long initialBytes,
        Dictionary<string, int>? rootSecurityRefCounts,
        HashSet<(string MapName, string Key)> pushedComponents
    )
    {
        public JsonArray RootSecurity { get; } = rootSecurity;

        public int ComponentOps { get; } = componentOps;

        public int PathsAndWebhookOps { get; } = pathsAndWebhookOps;

        public int TotalOps => ComponentOps + PathsAndWebhookOps;

        public int MaxPathsWebhookDepth { get; } = maxPathsWebhookDepth;

        public long MaxPathsWebhookHeaderBytes { get; } = maxPathsWebhookHeaderBytes;

        public long MaxDocBytes { get; } = maxDocBytes;

        public long PerOpBudget { get; } = perOpBudget;

        public long CurrentBytes { get; set; } = initialBytes;

        public Dictionary<string, int>? RootSecurityRefCounts { get; } = rootSecurityRefCounts;

        public HashSet<(string MapName, string Key)> PushedComponents { get; } = pushedComponents;

        public bool Failed { get; set; }
    }

    private static SecurityPushState? PrepareSecurityPush(
        JsonObject source,
        string serviceId,
        int clampedMaxDepth,
        MergeOptions options,
        RefRewriter.RewriteBudget rewriteBudget,
        List<MergeDiagnostic> diagnostics
    )
    {
        var rootSecurity = JsonTree.GetArray(source, "security");
        if (rootSecurity is null)
        {
            return null;
        }

        var componentOps = 0;
        var maxComponentDepth = 5;
        var maxComponentHeaderBytes = 0L;
        foreach (var walked in JsonTree.EnumerateComponentPathItemsAndCallbacksTree(source))
        {
            foreach (
                var (_, _, operation, extraDepth) in JsonTree.EnumerateAllOperations(
                    walked.PathItem
                )
            )
            {
                if (!operation.ContainsKey("security"))
                {
                    componentOps++;
                    var depth = walked.SecurityBaseDepth + extraDepth;
                    if (depth > maxComponentDepth)
                    {
                        maxComponentDepth = depth;
                    }

                    var headerBytes = operation.Count == 0 ? 12L + 4L * depth : 14L + 2L * depth;
                    if (headerBytes > maxComponentHeaderBytes)
                    {
                        maxComponentHeaderBytes = headerBytes;
                    }
                }
            }
        }

        var pathsAndWebhookOps = 0;
        var maxPathsWebhookDepth = 4;
        var maxPathsWebhookHeaderBytes = 0L;
        foreach (var walked in JsonTree.EnumeratePathsAndWebhooksTree(source))
        {
            foreach (
                var (_, _, operation, extraDepth) in JsonTree.EnumerateAllOperations(
                    walked.PathItem
                )
            )
            {
                if (!operation.ContainsKey("security"))
                {
                    pathsAndWebhookOps++;
                    var depth = walked.SecurityBaseDepth + extraDepth;
                    if (depth > maxPathsWebhookDepth)
                    {
                        maxPathsWebhookDepth = depth;
                    }

                    var headerBytes = operation.Count == 0 ? 12L + 4L * depth : 14L + 2L * depth;
                    if (headerBytes > maxPathsWebhookHeaderBytes)
                    {
                        maxPathsWebhookHeaderBytes = headerBytes;
                    }
                }
            }
        }

        var totalOps = componentOps + pathsAndWebhookOps;
        var maxDocBytes = Math.Clamp(
            (long)options.MaxDocumentBytes,
            1L,
            MergeConfiguration.MAX_DOCUMENT_BYTES
        );
        var perOpBudget = totalOps > 0 ? maxDocBytes / totalOps : 0L;
        var pushedComponents = new HashSet<(string MapName, string Key)>();

        if (totalOps == 0)
        {
            return new SecurityPushState(
                rootSecurity,
                componentOps,
                pathsAndWebhookOps,
                maxPathsWebhookDepth,
                maxPathsWebhookHeaderBytes,
                maxDocBytes,
                perOpBudget,
                initialBytes: 0L,
                rootSecurityRefCounts: null,
                pushedComponents
            );
        }

        var checkDepth =
            componentOps > 0 && pathsAndWebhookOps > 0
                ? Math.Max(maxComponentDepth, maxPathsWebhookDepth)
            : componentOps > 0 ? maxComponentDepth
            : maxPathsWebhookDepth;
        var checkHeaderBytes =
            componentOps > 0 && pathsAndWebhookOps > 0
                ? Math.Max(maxComponentHeaderBytes, maxPathsWebhookHeaderBytes)
            : componentOps > 0 ? maxComponentHeaderBytes
            : maxPathsWebhookHeaderBytes;
        if (
            clampedMaxDepth <= checkDepth
            || JsonTree.ValidateTree(rootSecurity, clampedMaxDepth - checkDepth)
                != JsonTreeValidationError.None
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.NestingTooDeep,
                    MergeSeverity.Error,
                    "/security",
                    $"Pushing root security to operations exceeds nesting depth {clampedMaxDepth.ToString(CultureInfo.InvariantCulture)}.",
                    DiagnosticText.BoundedSource(serviceId)
                )
            );
            return new SecurityPushState(
                rootSecurity,
                componentOps,
                pathsAndWebhookOps,
                maxPathsWebhookDepth,
                maxPathsWebhookHeaderBytes,
                maxDocBytes,
                perOpBudget,
                initialBytes: 0L,
                rootSecurityRefCounts: null,
                pushedComponents
            )
            {
                Failed = true,
            };
        }

        if (
            perOpBudget == 0
            || ExceedsSecurityPushBudget(
                rootSecurity,
                perOpBudget,
                checkDepth,
                checkHeaderBytes,
                out var initialBytes
            )
        )
        {
            rewriteBudget.MarkExceeded();
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/security",
                    $"Pushing root security across {totalOps.ToString(CultureInfo.InvariantCulture)} operations exceeds maxDocumentBytes ({maxDocBytes.ToString(CultureInfo.InvariantCulture)}).",
                    DiagnosticText.BoundedSource(serviceId)
                )
            );
            return new SecurityPushState(
                rootSecurity,
                componentOps,
                pathsAndWebhookOps,
                maxPathsWebhookDepth,
                maxPathsWebhookHeaderBytes,
                maxDocBytes,
                perOpBudget,
                initialBytes: 0L,
                rootSecurityRefCounts: null,
                pushedComponents
            )
            {
                Failed = true,
            };
        }

        var totalPushBytes =
            initialBytes > 0 && totalOps > long.MaxValue / initialBytes
                ? long.MaxValue
                : initialBytes * totalOps;
        if (!rewriteBudget.TryConsumeDelta(totalPushBytes))
        {
            return new SecurityPushState(
                rootSecurity,
                componentOps,
                pathsAndWebhookOps,
                maxPathsWebhookDepth,
                maxPathsWebhookHeaderBytes,
                maxDocBytes,
                perOpBudget,
                initialBytes: 0L,
                rootSecurityRefCounts: null,
                pushedComponents
            )
            {
                Failed = true,
            };
        }

        var refCounts = (Dictionary<string, int>?)null;
        RefRewriter.CollectComponentBaseRefs(rootSecurity, baseRef =>
        {
            refCounts ??= new Dictionary<string, int>(StringComparer.Ordinal);
            refCounts[baseRef] = refCounts.TryGetValue(baseRef, out var c) ? c + 1 : 1;
        });

        if (componentOps > 0)
        {
            foreach (var walked in JsonTree.EnumerateComponentPathItemsAndCallbacksTree(source))
            {
                var pushedAny = false;
                foreach (
                    var (_, _, operation, _) in JsonTree.EnumerateAllOperations(walked.PathItem)
                )
                {
                    if (!operation.ContainsKey("security"))
                    {
                        operation["security"] = JsonTree.Clone(rootSecurity);
                        pushedAny = true;
                    }
                }

                if (
                    pushedAny
                    && walked.ComponentMapName is not null
                    && walked.ComponentKey is not null
                )
                {
                    pushedComponents.Add((walked.ComponentMapName, walked.ComponentKey));
                }
            }
        }

        return new SecurityPushState(
            rootSecurity,
            componentOps,
            pathsAndWebhookOps,
            maxPathsWebhookDepth,
            maxPathsWebhookHeaderBytes,
            maxDocBytes,
            perOpBudget,
            initialBytes,
            refCounts,
            pushedComponents
        );
    }

    private static void FinishSecurityPush(
        JsonObject source,
        string serviceId,
        int clampedMaxDepth,
        SecurityPushState? state,
        RefRewriter.RewriteBudget rewriteBudget,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (state is null || state.Failed)
        {
            return;
        }

        if (state.PathsAndWebhookOps == 0)
        {
            source.Remove("security");
            return;
        }

        var rootSecurity = state.RootSecurity;
        if (
            clampedMaxDepth <= state.MaxPathsWebhookDepth
            || JsonTree.ValidateTree(rootSecurity, clampedMaxDepth - state.MaxPathsWebhookDepth)
                != JsonTreeValidationError.None
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.NestingTooDeep,
                    MergeSeverity.Error,
                    "/security",
                    $"Pushing root security to operations exceeds nesting depth {clampedMaxDepth.ToString(CultureInfo.InvariantCulture)}.",
                    DiagnosticText.BoundedSource(serviceId)
                )
            );
            return;
        }

        if (
            state.PerOpBudget == 0
            || ExceedsSecurityPushBudget(
                rootSecurity,
                state.PerOpBudget,
                state.MaxPathsWebhookDepth,
                state.MaxPathsWebhookHeaderBytes,
                out _
            )
        )
        {
            rewriteBudget.MarkExceeded();
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/security",
                    $"Pushing root security across {state.TotalOps.ToString(CultureInfo.InvariantCulture)} operations exceeds maxDocumentBytes ({state.MaxDocBytes.ToString(CultureInfo.InvariantCulture)}).",
                    DiagnosticText.BoundedSource(serviceId)
                )
            );
            return;
        }

        foreach (var walked in JsonTree.EnumeratePathsAndWebhooksTree(source))
        {
            foreach (var (_, _, operation, _) in JsonTree.EnumerateAllOperations(walked.PathItem))
            {
                if (!operation.ContainsKey("security"))
                {
                    operation["security"] = JsonTree.Clone(rootSecurity);
                }
            }
        }

        source.Remove("security");
    }

    private static void RecordRename(
        Dictionary<string, string> rename,
        string oldRef,
        string newRef,
        SecurityPushState? securityPush,
        RefRewriter.RewriteBudget rewriteBudget,
        string serviceId,
        List<MergeDiagnostic> diagnostics
    )
    {
        rename[oldRef] = newRef;
        if (
            securityPush is { Failed: false, RootSecurityRefCounts: { } refCounts }
            && refCounts.Remove(oldRef, out var count)
        )
        {
            var delta = Math.Max(0L, (long)newRef.Length - oldRef.Length);
            var add =
                delta > 0 && count > long.MaxValue / delta ? long.MaxValue : (long)count * delta;
            securityPush.CurrentBytes =
                securityPush.CurrentBytes > long.MaxValue - add
                    ? long.MaxValue
                    : securityPush.CurrentBytes + add;
            if (securityPush.CurrentBytes > securityPush.PerOpBudget)
            {
                securityPush.Failed = true;
                rewriteBudget.MarkExceeded();
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.DocumentTooLarge,
                        MergeSeverity.Error,
                        "/security",
                        $"Pushing root security across {securityPush.TotalOps.ToString(CultureInfo.InvariantCulture)} operations exceeds maxDocumentBytes ({securityPush.MaxDocBytes.ToString(CultureInfo.InvariantCulture)}).",
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
            }
            else if (add > 0)
            {
                var extraCopies = Math.Max(0, securityPush.PathsAndWebhookOps - 1);
                if (extraCopies > 0)
                {
                    var totalAdd =
                        extraCopies > long.MaxValue / add ? long.MaxValue : add * extraCopies;
                    if (!rewriteBudget.TryConsumeDelta(totalAdd))
                    {
                        securityPush.Failed = true;
                    }
                }
            }
        }
    }

    private static bool ExceedsSecurityPushBudget(
        JsonNode root,
        long perOpBudget,
        int baseDepth,
        long headerBytes,
        out long finalBytes
    )
    {
        var nodes = 0L;
        // Indented key header: 14 + 2*baseDepth for non-empty operations, 12 + 4*baseDepth when
        // expanding an empty {} operation onto multiple lines.
        var bytes = headerBytes;
        if (bytes > perOpBudget)
        {
            finalBytes = bytes;
            return true;
        }

        var stack = new Stack<(JsonNode? Node, int Depth)>();
        stack.Push((root, baseDepth));
        while (stack.Count > 0)
        {
            var (current, depth) = stack.Pop();
            nodes++;
            if (nodes > perOpBudget || bytes > perOpBudget)
            {
                finalBytes = bytes;
                return true;
            }

            switch (current)
            {
                case null:
                    bytes += 4L;
                    break;
                case JsonObject obj:
                    if (obj.Count == 0)
                    {
                        bytes += 2L;
                        break;
                    }

                    bytes +=
                        1L
                        + (long)obj.Count * (1L + (depth + 1L) * 2L)
                        + (obj.Count - 1L)
                        + (1L + depth * 2L + 1L);
                    if (nodes + obj.Count > perOpBudget || bytes > perOpBudget)
                    {
                        finalBytes = bytes;
                        return true;
                    }

                    foreach (var property in obj)
                    {
                        // Quotes + ": " separator = 4 extra bytes.
                        if (!TryAddEscapedStringBytes(property.Key, 4L, ref bytes, perOpBudget))
                        {
                            finalBytes = bytes;
                            return true;
                        }

                        stack.Push((property.Value, depth + 1));
                    }

                    break;
                case JsonArray array:
                    if (array.Count == 0)
                    {
                        bytes += 2L;
                        break;
                    }

                    bytes +=
                        1L
                        + (long)array.Count * (1L + (depth + 1L) * 2L)
                        + (array.Count - 1L)
                        + (1L + depth * 2L + 1L);
                    if (nodes + array.Count > perOpBudget || bytes > perOpBudget)
                    {
                        finalBytes = bytes;
                        return true;
                    }

                    for (var i = 0; i < array.Count; i++)
                    {
                        stack.Push((array[i], depth + 1));
                    }

                    break;
                case JsonValue value:
                    if (JsonTree.TryGetElement(value, out var element))
                    {
                        var raw = JsonMarshal.GetRawUtf8Value(element);
                        if (element.ValueKind == JsonValueKind.String)
                        {
                            if (!TryAddEscapedJsonElementStringBytes(raw, ref bytes, perOpBudget))
                            {
                                finalBytes = bytes;
                                return true;
                            }
                        }
                        else
                        {
                            bytes += raw.Length;
                        }
                    }
                    else if (value.TryGetValue<string>(out var text))
                    {
                        if (!TryAddEscapedStringBytes(text, 2L, ref bytes, perOpBudget))
                        {
                            finalBytes = bytes;
                            return true;
                        }
                    }
                    else if (value.TryGetValue<Uri>(out var uri) && uri.GetType() == typeof(Uri))
                    {
                        if (
                            !TryAddEscapedStringBytes(
                                uri.OriginalString,
                                2L,
                                ref bytes,
                                perOpBudget
                            )
                        )
                        {
                            finalBytes = bytes;
                            return true;
                        }
                    }
                    else
                    {
                        bytes += FormatClrScalarUtf8Length(value);
                    }

                    break;
            }

            if (bytes > perOpBudget)
            {
                finalBytes = bytes;
                return true;
            }
        }

        finalBytes = bytes;
        return false;
    }

    private static bool TryAddEscapedStringBytes(
        string text,
        long extraBytes,
        ref long bytes,
        long perOpBudget
    )
    {
        if (bytes > perOpBudget - extraBytes || text.Length > perOpBudget - bytes - extraBytes)
        {
            return false;
        }

        bytes += extraBytes;
        var remaining = perOpBudget - bytes;
        var escaped = JsonTree.EscapedJsonStringBytes(
            text,
            remaining == long.MaxValue ? long.MaxValue : remaining + 1L
        );
        if (escaped > remaining)
        {
            return false;
        }

        bytes += escaped;
        return true;
    }

    private static bool TryAddEscapedJsonElementStringBytes(
        ReadOnlySpan<byte> raw,
        ref long bytes,
        long perOpBudget
    )
    {
        var minInner = raw.Length >= 2 ? (raw.Length - 2) / 2 : 0;
        if (bytes + minInner + 2L > perOpBudget)
        {
            return false;
        }

        bytes += 2L;
        var inner =
            raw.Length >= 2 && raw[0] == (byte)'"' && raw[^1] == (byte)'"' ? raw[1..^1] : raw;
        var i = 0;
        while (i < inner.Length)
        {
            var b = inner[i];
            if (b == (byte)'\\' && i + 1 < inner.Length)
            {
                var esc = inner[i + 1];
                if (esc == (byte)'"')
                {
                    bytes += 6L;
                    i += 2;
                }
                else if (esc == (byte)'u' && i + 6 <= inner.Length)
                {
                    bytes += 6L;
                    i += 6;
                }
                else
                {
                    bytes += 2L;
                    i += 2;
                }
            }
            else if (b < 0x80)
            {
                bytes += JavaScriptEncoder.Default.WillEncode(b) ? 6L : 1L;
                i++;
            }
            else
            {
                var status = Rune.DecodeFromUtf8(inner[i..], out var rune, out var consumed);
                if (status != OperationStatus.Done || consumed <= 0)
                {
                    bytes += 6L;
                    i++;
                }
                else
                {
                    bytes += rune.Utf16SequenceLength * 6L;
                    i += consumed;
                }
            }

            if (bytes > perOpBudget)
            {
                return false;
            }
        }

        return true;
    }

    private static int FormatClrScalarUtf8Length(JsonValue value)
    {
        if (!value.TryGetValue<object>(out var raw))
        {
            return 1;
        }

        Span<byte> scratch = stackalloc byte[64];
        return raw switch
        {
            bool b => b ? 4 : 5,
            Guid => 38,
            DateTimeOffset or DateTime => 40,
            DateOnly => 12,
            TimeOnly => 18,
            TimeSpan => 28,
            char c => 2 + (c >= 0x80 || JavaScriptEncoder.Default.WillEncode(c) ? 6 : 1),
            IUtf8SpanFormattable utf8Formattable
                when utf8Formattable.TryFormat(
                    scratch,
                    out var written,
                    default,
                    CultureInfo.InvariantCulture
                ) => written,
            _ => 1,
        };
    }

    private static void CheckMethodGrammar(
        JsonObject source,
        string serviceId,
        DiagnosticCap methodGrammarCap
    )
    {
        foreach (var walked in JsonTree.EnumerateAllDocumentPathItems(source))
        {
            var itemPointer = (string?)null;
            foreach (var member in walked.PathItem)
            {
                if (!OpenApiMethods.IsNonLowercaseMethod(member.Key))
                {
                    continue;
                }

                if (methodGrammarCap.IsFull)
                {
                    methodGrammarCap.CountOnly();
                }
                else
                {
                    itemPointer ??= walked.Pointer.Format();
                    methodGrammarCap.Record(
                        new MergeDiagnostic(
                            OemCodes.IdGrammar,
                            MergeSeverity.Error,
                            walked.Pointer.FormatWith("/", member.Key),
                            $"HTTP method '{DiagnosticText.Bounded(member.Key)}' at '{itemPointer}' must be lowercase.",
                            serviceId
                        )
                    );
                }
            }

            if (JsonTree.GetObject(walked.PathItem, "additionalOperations") is { } additionalOps)
            {
                foreach (var addMember in additionalOps)
                {
                    if (
                        OpenApiMethods.IsValidMethodToken(addMember.Key)
                        && !OpenApiMethods.IsStandardMethodIgnoreCase(addMember.Key)
                    )
                    {
                        continue;
                    }

                    if (methodGrammarCap.IsFull)
                    {
                        methodGrammarCap.CountOnly();
                    }
                    else
                    {
                        itemPointer ??= walked.Pointer.Format();
                        methodGrammarCap.Record(
                            new MergeDiagnostic(
                                OemCodes.IdGrammar,
                                MergeSeverity.Error,
                                walked.Pointer.FormatWith("/additionalOperations/", addMember.Key),
                                $"Additional HTTP method '{DiagnosticText.Bounded(addMember.Key)}' at '{itemPointer}' must be a non-standard RFC 9110 token.",
                                serviceId
                            )
                        );
                    }
                }
            }
        }
    }

    private static void DropSourceServers(
        JsonObject source,
        string serviceId,
        List<MergeDiagnostic> diagnostics,
        DiagnosticCap loopbackCap,
        DiagnosticCap absoluteServerCap
    )
    {
        if (source.ContainsKey("servers"))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.SourceServersDropped,
                    MergeSeverity.Warning,
                    "/servers",
                    "Source servers are dropped; merge configuration supplies servers.",
                    DiagnosticText.BoundedSource(serviceId)
                )
            );
            source.Remove("servers");
        }

        foreach (var walked in JsonTree.EnumerateAllDocumentPathItems(source))
        {
            if (walked.PathItem.ContainsKey("servers"))
            {
                KeepAbsoluteServers(
                    walked.PathItem,
                    walked.Pointer,
                    methodKey: null,
                    isAdditional: false,
                    serviceId,
                    loopbackCap,
                    absoluteServerCap
                );
            }

            foreach (
                var (methodKey, isAdditional, operation, _) in JsonTree.EnumerateAllOperations(
                    walked.PathItem
                )
            )
            {
                if (operation.ContainsKey("servers"))
                {
                    KeepAbsoluteServers(
                        operation,
                        walked.Pointer,
                        methodKey,
                        isAdditional,
                        serviceId,
                        loopbackCap,
                        absoluteServerCap
                    );
                }
            }
        }
    }

    private static string FormatServersPointer(
        JsonTree.PathPointer pathPointer,
        string? methodKey,
        bool isAdditional
    ) =>
        methodKey is null ? pathPointer.FormatWith("/servers")
        : isAdditional ? pathPointer.FormatWith("/additionalOperations/", methodKey, "/servers")
        : pathPointer.FormatWith("/" + methodKey, null, "/servers");

    private static void KeepAbsoluteServers(
        JsonObject container,
        JsonTree.PathPointer pathPointer,
        string? methodKey,
        bool isAdditional,
        string serviceId,
        DiagnosticCap loopbackCap,
        DiagnosticCap absoluteServerCap
    )
    {
        if (JsonTree.GetArray(container, "servers") is not { } servers)
        {
            return;
        }

        var pointer = (string?)null;
        var kept = new JsonArray();
        foreach (var item in servers)
        {
            if (
                item is JsonObject server
                && server.TryGetPropertyValue("url", out var urlNode)
                && urlNode is JsonValue urlValue
                && urlValue.TryGetValue<string>(out var url)
            )
            {
                var trimmedUrl = url.Trim();
                if (
                    !(
                        trimmedUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                        || trimmedUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                if (InjectedServerAddress.IsLoopback(url))
                {
                    if (loopbackCap.IsFull)
                    {
                        loopbackCap.CountOnly();
                    }
                    else
                    {
                        pointer ??= FormatServersPointer(pathPointer, methodKey, isAdditional);
                        loopbackCap.Record(
                            new MergeDiagnostic(
                                OemCodes.BakedLoopback,
                                MergeSeverity.Error,
                                pointer,
                                "Path or operation servers must not use localhost or a loopback address.",
                                serviceId
                            )
                        );
                    }

                    continue;
                }

                var clonedServer = (JsonObject)JsonTree.Clone(server)!;
                if (!string.Equals(trimmedUrl, url, StringComparison.Ordinal))
                {
                    clonedServer["url"] = trimmedUrl;
                }

                JsonTree.Add(kept, clonedServer);
                if (absoluteServerCap.IsFull)
                {
                    absoluteServerCap.CountOnly();
                }
                else
                {
                    pointer ??= FormatServersPointer(pathPointer, methodKey, isAdditional);
                    var queryOrFragment = trimmedUrl.IndexOfAny(['?', '#']);
                    var redactedUrl =
                        queryOrFragment >= 0 ? trimmedUrl[..queryOrFragment] : trimmedUrl;
                    absoluteServerCap.Record(
                        new MergeDiagnostic(
                            OemCodes.AbsoluteServerKept,
                            MergeSeverity.Warning,
                            pointer,
                            $"Absolute server '{DiagnosticText.Bounded(redactedUrl)}' kept as a path or operation override.",
                            serviceId
                        )
                    );
                }
            }
        }

        if (kept.Count > 0)
        {
            container["servers"] = kept;
        }
        else
        {
            container.Remove("servers");
        }
    }

    private static void PrefixPathsAndStamp(
        JsonObject source,
        NormalizedDocument document,
        DiagnosticCap duplicatePathCap,
        JsonObject paths,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    )
    {
        if (JsonTree.GetObject(source, "paths") is not { } sourcePaths)
        {
            return;
        }

        var cap = maxDocBytes == long.MaxValue ? long.MaxValue : maxDocBytes + 1L;
        var trimmedPrefix = document.MountPrefix.TrimEnd('/');
        var addedPrefixBytes =
            trimmedPrefix.Length > 0
                ? JsonTree.EscapedJsonStringBytes(trimmedPrefix, cap)
                    + (trimmedPrefix.StartsWith('/', StringComparison.Ordinal) ? 0L : 1L)
                : 0L;
        var escapedServiceIdBytes = JsonTree.EscapedJsonStringBytes(document.ServiceId, cap);
        var serviceIdStampBytes = 41L + escapedServiceIdBytes;

        foreach (var property in sourcePaths.ToArray())
        {
            if (!property.Key.StartsWith('/', StringComparison.Ordinal))
            {
                continue;
            }

            if (property.Value is not JsonObject pathItem)
            {
                continue;
            }

            if (!rewriteBudget.TryConsumeDelta(addedPrefixBytes + serviceIdStampBytes))
            {
                return;
            }

            var prefixed = CombinePath(document.MountPrefix, property.Key);
            pathItem["x-openendpoints-service"] = document.ServiceId;
            foreach (
                var (_, isAdditional, operation, _) in JsonTree.EnumerateAllOperations(pathItem)
            )
            {
                var opStampBytes =
                    (operation.Count == 0 ? (isAdditional ? 49L : 45L) : 41L)
                    + escapedServiceIdBytes;
                if (!rewriteBudget.TryConsumeDelta(opStampBytes))
                {
                    return;
                }

                operation["x-openendpoints-service"] = document.ServiceId;
            }

            if (
                !paths.TryGetPropertyValue(prefixed, out var existing)
                || existing is not JsonObject existingItem
            )
            {
                paths[prefixed] = JsonTree.Clone(pathItem);
                continue;
            }

            if (existingItem.ContainsKey("$ref") || pathItem.ContainsKey("$ref"))
            {
                if (duplicatePathCap.IsFull)
                {
                    duplicatePathCap.CountOnly();
                }
                else
                {
                    duplicatePathCap.Record(
                        new MergeDiagnostic(
                            OemCodes.DuplicatePathMethod,
                            MergeSeverity.Error,
                            new JsonTree.PathPointer(null, "/paths/", prefixed).Format(),
                            $"Path '{DiagnosticText.Bounded(prefixed)}' collides with a $ref path item from another service.",
                            JsonTree.GetString(existingItem, "x-openendpoints-service"),
                            document.ServiceId
                        )
                    );
                }

                continue;
            }

            foreach (
                var (methodKey, isAdditional, operation, _) in JsonTree.EnumerateAllOperations(
                    pathItem
                )
            )
            {
                if (!isAdditional)
                {
                    if (existingItem.ContainsKey(methodKey))
                    {
                        if (duplicatePathCap.IsFull)
                        {
                            duplicatePathCap.CountOnly();
                        }
                        else
                        {
                            duplicatePathCap.Record(
                                new MergeDiagnostic(
                                    OemCodes.DuplicatePathMethod,
                                    MergeSeverity.Error,
                                    new JsonTree.PathPointer(null, "/paths/", prefixed).FormatWith(
                                        "/" + methodKey
                                    ),
                                    $"Path '{DiagnosticText.Bounded(prefixed)}' method '{methodKey}' is defined by more than one service.",
                                    JsonTree.GetString(
                                        existingItem[methodKey] as JsonObject ?? existingItem,
                                        "x-openendpoints-service"
                                    ),
                                    document.ServiceId
                                )
                            );
                        }

                        continue;
                    }

                    existingItem[methodKey] = JsonTree.Clone(operation);
                    continue;
                }

                var existingAdditional = GetOrCreate(existingItem, "additionalOperations");
                if (existingAdditional.ContainsKey(methodKey))
                {
                    if (duplicatePathCap.IsFull)
                    {
                        duplicatePathCap.CountOnly();
                    }
                    else
                    {
                        duplicatePathCap.Record(
                            new MergeDiagnostic(
                                OemCodes.DuplicatePathMethod,
                                MergeSeverity.Error,
                                new JsonTree.PathPointer(null, "/paths/", prefixed).FormatWith(
                                    "/additionalOperations/",
                                    methodKey
                                ),
                                $"Path '{DiagnosticText.Bounded(prefixed)}' method '{DiagnosticText.Bounded(methodKey)}' is defined by more than one service.",
                                JsonTree.GetString(
                                    existingAdditional[methodKey] as JsonObject ?? existingItem,
                                    "x-openendpoints-service"
                                ),
                                document.ServiceId
                            )
                        );
                    }

                    continue;
                }

                existingAdditional[methodKey] = JsonTree.Clone(operation);
            }
        }
    }

    private sealed class ComponentOwner(string service, long length, string sha256)
    {
        public string Service { get; } = service;

        public long Length { get; } = length;

        public string Sha256 { get; } = sha256;

        public string? DiffPrefix { get; set; }
    }

    private readonly record struct IncomingComponent(
        string MapName,
        string Key,
        JsonNode Value,
        string RefKey
    );

    internal static bool IsValidComponentKey(string key)
    {
        if (key.Length == 0)
        {
            return false;
        }

        foreach (var c in key)
        {
            if (
                !(
                    (c >= 'a' && c <= 'z')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9')
                    || c is '.' or '-' or '_'
                )
            )
            {
                return false;
            }
        }

        return true;
    }

    private static void MergeComponents(
        JsonObject source,
        NormalizedDocument document,
        MergeOptions options,
        JsonObject components,
        Dictionary<string, Dictionary<string, ComponentOwner>> componentOwners,
        DiagnosticCap componentConflicts,
        DiagnosticCap securitySchemeConflicts,
        DiagnosticCap componentKeyCap,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes,
        SecurityPushState? securityPush,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (JsonTree.GetObject(source, "components") is not { } sourceComponents)
        {
            return;
        }

        var entries = new List<IncomingComponent>();
        var entriesByRef = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var mapName in ComponentMaps)
        {
            if (JsonTree.GetObject(sourceComponents, mapName) is not { } map)
            {
                continue;
            }

            foreach (var property in map)
            {
                if (!IsValidComponentKey(property.Key))
                {
                    RecordInvalidComponentKey(
                        componentKeyCap,
                        mapName,
                        property.Key,
                        document.ServiceId
                    );
                    continue;
                }

                if (property.Value is null)
                {
                    continue;
                }

                var refKey = "#/components/" + mapName + "/" + property.Key;
                entriesByRef[refKey] = entries.Count;
                entries.Add(new IncomingComponent(mapName, property.Key, property.Value, refKey));
            }
        }

        if (entries.Count == 0)
        {
            return;
        }

        var count = entries.Count;
        var deps = new List<int>?[count];
        var dependents = new List<int>?[count];
        var hasSelfLoop = new bool[count];
        for (var i = 0; i < count; i++)
        {
            var currentIndex = i;
            var seenDeps = (HashSet<int>?)null;
            RefRewriter.CollectComponentBaseRefs(entries[i].Value, baseRef =>
            {
                if (!entriesByRef.TryGetValue(baseRef, out var depIndex))
                {
                    return;
                }

                if (depIndex == currentIndex)
                {
                    hasSelfLoop[currentIndex] = true;
                    return;
                }

                seenDeps ??= [];
                if (seenDeps.Add(depIndex))
                {
                    (deps[currentIndex] ??= []).Add(depIndex);
                    (dependents[depIndex] ??= []).Add(currentIndex);
                }
            });
        }

        var (sccs, sccId) = ComputeStronglyConnectedComponents(entries, deps);
        var sccCount = sccs.Count;
        var sccDependents = new List<int>?[sccCount];
        var sccInDegree = new int[sccCount];
        for (var s = 0; s < sccCount; s++)
        {
            var seenDepSccs = (HashSet<int>?)null;
            foreach (var u in sccs[s])
            {
                if (deps[u] is not { } uDeps)
                {
                    continue;
                }

                foreach (var d in uDeps)
                {
                    var depScc = sccId[d];
                    if (depScc != s)
                    {
                        seenDepSccs ??= [];
                        if (seenDepSccs.Add(depScc))
                        {
                            (sccDependents[depScc] ??= []).Add(s);
                            sccInDegree[s]++;
                        }
                    }
                }
            }
        }

        var readySccs = new PriorityQueue<int, (string MapName, string Key)>(ComponentOrder);
        for (var s = 0; s < sccCount; s++)
        {
            if (sccInDegree[s] == 0)
            {
                var first = entries[sccs[s][0]];
                readySccs.Enqueue(s, (first.MapName, first.Key));
            }
        }

        var cap = maxDocBytes == long.MaxValue ? long.MaxValue : maxDocBytes + 1L;
        var qualifiedPrefixBytes =
            options.OnSchemaConflict == SchemaConflictPolicy.Prefix
                ? JsonTree.EscapedJsonStringBytes(
                    QualifyName(document.ServiceId, string.Empty),
                    cap
                )
                : 0L;
        var rename = new Dictionary<string, string>(StringComparer.Ordinal);
        while (readySccs.Count > 0 && !rewriteBudget.Exceeded)
        {
            var currentSccId = readySccs.Dequeue();
            var scc = sccs[currentSccId];
            if (scc.Count == 1 && !hasSelfLoop[scc[0]])
            {
                MergeSingletonComponent(
                    entries[scc[0]],
                    document,
                    options,
                    components,
                    componentOwners,
                    componentConflicts,
                    securitySchemeConflicts,
                    componentKeyCap,
                    operationIdCap,
                    operationIds,
                    rename,
                    rewriteBudget,
                    qualifiedPrefixBytes,
                    maxDocBytes,
                    securityPush,
                    diagnostics
                );
            }
            else
            {
                MergeCyclicScc(
                    currentSccId,
                    scc,
                    entries,
                    dependents,
                    sccId,
                    document,
                    options,
                    components,
                    componentOwners,
                    componentConflicts,
                    securitySchemeConflicts,
                    componentKeyCap,
                    operationIdCap,
                    operationIds,
                    rename,
                    rewriteBudget,
                    qualifiedPrefixBytes,
                    maxDocBytes,
                    securityPush,
                    diagnostics
                );
            }

            if (sccDependents[currentSccId] is { } nextSccs)
            {
                foreach (var nextScc in nextSccs)
                {
                    sccInDegree[nextScc]--;
                    if (sccInDegree[nextScc] == 0)
                    {
                        var first = entries[sccs[nextScc][0]];
                        readySccs.Enqueue(nextScc, (first.MapName, first.Key));
                    }
                }
            }
        }

        if (rename.Count > 0 && !rewriteBudget.Exceeded)
        {
            foreach (var property in source)
            {
                if (
                    property.Value is not null
                    && !string.Equals(property.Key, "components", StringComparison.Ordinal)
                    && !(
                        string.Equals(property.Key, "security", StringComparison.Ordinal)
                        && securityPush is { Failed: true } or { PathsAndWebhookOps: 0 }
                    )
                )
                {
                    RefRewriter.Rewrite(property.Value, rename, rewriteBudget);
                    if (rewriteBudget.Exceeded)
                    {
                        break;
                    }
                }
            }
        }

        if (rewriteBudget.Exceeded && securityPush is not null)
        {
            securityPush.Failed = true;
        }
    }

    private static (List<List<int>> Sccs, int[] SccId) ComputeStronglyConnectedComponents(
        List<IncomingComponent> entries,
        List<int>?[] deps
    )
    {
        var count = entries.Count;
        var index = new int[count];
        Array.Fill(index, -1);
        var lowlink = new int[count];
        var onStack = new bool[count];
        var tarjanStack = new Stack<int>();
        var callStack = new Stack<(int Node, int EdgeIndex)>();
        var sccId = new int[count];
        var sccs = new List<List<int>>();
        var nextIndex = 0;

        for (var start = 0; start < count; start++)
        {
            if (index[start] != -1)
            {
                continue;
            }

            index[start] = lowlink[start] = nextIndex++;
            tarjanStack.Push(start);
            onStack[start] = true;
            callStack.Push((start, 0));

            while (callStack.Count > 0)
            {
                var (v, edgeIdx) = callStack.Pop();
                var vDeps = deps[v];
                if (vDeps is not null && edgeIdx < vDeps.Count)
                {
                    callStack.Push((v, edgeIdx + 1));
                    var w = vDeps[edgeIdx];
                    if (index[w] == -1)
                    {
                        index[w] = lowlink[w] = nextIndex++;
                        tarjanStack.Push(w);
                        onStack[w] = true;
                        callStack.Push((w, 0));
                    }
                    else if (onStack[w] && index[w] < lowlink[v])
                    {
                        lowlink[v] = index[w];
                    }

                    continue;
                }

                if (callStack.Count > 0)
                {
                    var parent = callStack.Peek().Node;
                    if (lowlink[v] < lowlink[parent])
                    {
                        lowlink[parent] = lowlink[v];
                    }
                }

                if (lowlink[v] == index[v])
                {
                    var id = sccs.Count;
                    var scc = new List<int>();
                    while (true)
                    {
                        var w = tarjanStack.Pop();
                        onStack[w] = false;
                        sccId[w] = id;
                        scc.Add(w);
                        if (w == v)
                        {
                            break;
                        }
                    }

                    if (scc.Count > 1)
                    {
                        scc.Sort(
                            (a, b) =>
                                ComponentOrder.Compare(
                                    (entries[a].MapName, entries[a].Key),
                                    (entries[b].MapName, entries[b].Key)
                                )
                        );
                    }

                    sccs.Add(scc);
                }
            }
        }

        return (sccs, sccId);
    }

    private static void MergeSingletonComponent(
        IncomingComponent entry,
        NormalizedDocument document,
        MergeOptions options,
        JsonObject components,
        Dictionary<string, Dictionary<string, ComponentOwner>> componentOwners,
        DiagnosticCap componentConflicts,
        DiagnosticCap securitySchemeConflicts,
        DiagnosticCap componentKeyCap,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        Dictionary<string, string> rename,
        RefRewriter.RewriteBudget rewriteBudget,
        long qualifiedPrefixBytes,
        long maxDocBytes,
        SecurityPushState? securityPush,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (
            securityPush is { Failed: true }
            && securityPush.PushedComponents.Contains((entry.MapName, entry.Key))
        )
        {
            return;
        }

        var clone = JsonTree.Clone(entry.Value)!;
        if (rename.Count > 0)
        {
            RefRewriter.Rewrite(clone, rename, rewriteBudget);
            if (rewriteBudget.Exceeded)
            {
                return;
            }
        }

        var isSecurityScheme = string.Equals(
            entry.MapName,
            "securitySchemes",
            StringComparison.Ordinal
        );
        var policy = isSecurityScheme ? SchemaConflictPolicy.Error : options.OnSchemaConflict;
        var conflictCap = isSecurityScheme ? securitySchemeConflicts : componentConflicts;
        var target = GetOrCreate(components, entry.MapName);
        var owners = GetOrCreateOwners(componentOwners, entry.MapName);

        var (incomingLength, incomingSha256) = DeterministicJson.Signature(clone);
        if (!target.TryGetPropertyValue(entry.Key, out var existing) || existing is null)
        {
            CommitNewComponentEntry(
                target,
                owners,
                entry.MapName,
                entry.Key,
                clone,
                incomingLength,
                incomingSha256,
                document,
                options,
                operationIdCap,
                operationIds,
                rewriteBudget,
                maxDocBytes
            );
            return;
        }

        var hasOwner = owners.TryGetValue(entry.Key, out var owner);
        if (
            hasOwner
            && owner!.Length == incomingLength
            && string.Equals(owner.Sha256, incomingSha256, StringComparison.Ordinal)
            && DeterministicJson.StructurallyEqual(existing, clone)
        )
        {
            return;
        }

        if (policy == SchemaConflictPolicy.Prefix)
        {
            if (qualifiedPrefixBytes > 0 && !rewriteBudget.TryConsumeDelta(qualifiedPrefixBytes))
            {
                return;
            }

            var qualified = QualifyName(document.ServiceId, entry.Key);
            if (!IsValidComponentKey(qualified))
            {
                RecordInvalidComponentKey(
                    componentKeyCap,
                    entry.MapName,
                    qualified,
                    document.ServiceId
                );
                return;
            }

            if (!string.Equals(qualified, entry.Key, StringComparison.Ordinal))
            {
                var newRef = "#/components/" + entry.MapName + "/" + qualified;
                if (
                    CommitTargetEntry(
                        target,
                        owners,
                        entry.MapName,
                        qualified,
                        clone,
                        incomingLength,
                        incomingSha256,
                        document,
                        options,
                        OemCodes.ComponentConflict,
                        conflictCap,
                        operationIdCap,
                        operationIds,
                        rewriteBudget,
                        maxDocBytes
                    )
                )
                {
                    RecordRename(
                        rename,
                        entry.RefKey,
                        newRef,
                        securityPush,
                        rewriteBudget,
                        document.ServiceId,
                        diagnostics
                    );
                }

                return;
            }
        }

        RecordComponentConflict(
            conflictCap,
            isSecurityScheme ? OemCodes.SecuritySchemeConflict : OemCodes.ComponentConflict,
            entry.MapName,
            entry.Key,
            existing,
            hasOwner ? owner : null,
            clone,
            document.ServiceId
        );
    }

    private static void MergeCyclicScc(
        int currentSccId,
        List<int> scc,
        List<IncomingComponent> entries,
        List<int>?[] dependents,
        int[] sccId,
        NormalizedDocument document,
        MergeOptions options,
        JsonObject components,
        Dictionary<string, Dictionary<string, ComponentOwner>> componentOwners,
        DiagnosticCap componentConflicts,
        DiagnosticCap securitySchemeConflicts,
        DiagnosticCap componentKeyCap,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        Dictionary<string, string> rename,
        RefRewriter.RewriteBudget rewriteBudget,
        long qualifiedPrefixBytes,
        long maxDocBytes,
        SecurityPushState? securityPush,
        List<MergeDiagnostic> diagnostics
    )
    {
        var sccByMapKey = new Dictionary<(string MapName, string Key), int>(scc.Count);
        foreach (var idx in scc)
        {
            var e = entries[idx];
            sccByMapKey[(e.MapName, e.Key)] = idx;
        }

        var localRename = new Dictionary<string, string>(StringComparer.Ordinal);
        var promoted = new HashSet<int>();
        var invalidQualified = new HashSet<int>();
        var worklist = new Queue<int>();

        void TryPromote(int startIdx)
        {
            var pending = startIdx;
            while (true)
            {
                if (promoted.Contains(pending) || invalidQualified.Contains(pending))
                {
                    return;
                }

                var e = entries[pending];
                var isSec = string.Equals(e.MapName, "securitySchemes", StringComparison.Ordinal);
                var policy = isSec ? SchemaConflictPolicy.Error : options.OnSchemaConflict;
                if (policy != SchemaConflictPolicy.Prefix)
                {
                    return;
                }

                if (
                    qualifiedPrefixBytes > 0
                    && !rewriteBudget.TryConsumeDelta(qualifiedPrefixBytes)
                )
                {
                    return;
                }

                var qualified = QualifyName(document.ServiceId, e.Key);
                if (!IsValidComponentKey(qualified))
                {
                    invalidQualified.Add(pending);
                    return;
                }

                if (string.Equals(qualified, e.Key, StringComparison.Ordinal))
                {
                    return;
                }

                promoted.Add(pending);
                localRename[e.RefKey] = "#/components/" + e.MapName + "/" + qualified;
                worklist.Enqueue(pending);

                if (
                    sccByMapKey.TryGetValue((e.MapName, qualified), out var claimedIdx)
                    && !promoted.Contains(claimedIdx)
                    && !invalidQualified.Contains(claimedIdx)
                )
                {
                    var mapTarget = JsonTree.GetObject(components, e.MapName);
                    if (
                        mapTarget is null
                        || !mapTarget.TryGetPropertyValue(qualified, out var existingClaimed)
                        || existingClaimed is null
                    )
                    {
                        pending = claimedIdx;
                        continue;
                    }
                }

                return;
            }
        }

        // Step 1 (Seed): promote SCC members that already collide with target[e.Key].
        foreach (var idx in scc)
        {
            var e = entries[idx];
            var mapTarget = JsonTree.GetObject(components, e.MapName);
            if (
                mapTarget is null
                || !mapTarget.TryGetPropertyValue(e.Key, out var existing)
                || existing is null
            )
            {
                continue;
            }

            if (
                securityPush is { Failed: true }
                && securityPush.PushedComponents.Contains((e.MapName, e.Key))
            )
            {
                continue;
            }

            var seedClone = JsonTree.Clone(e.Value)!;
            if (rename.Count > 0)
            {
                RefRewriter.Rewrite(seedClone, rename, rewriteBudget);
                if (rewriteBudget.Exceeded)
                {
                    return;
                }
            }

            var (seedLength, seedSha256) = DeterministicJson.Signature(seedClone);
            var owners = GetOrCreateOwners(componentOwners, e.MapName);
            var hasOwner = owners.TryGetValue(e.Key, out var owner);
            if (
                hasOwner
                && owner!.Length == seedLength
                && string.Equals(owner.Sha256, seedSha256, StringComparison.Ordinal)
                && DeterministicJson.StructurallyEqual(existing, seedClone)
            )
            {
                continue;
            }

            TryPromote(idx);
            if (rewriteBudget.Exceeded)
            {
                return;
            }
        }

        // Step 2 (Monotone O(V+E) worklist propagation within this SCC).
        while (worklist.Count > 0 && !rewriteBudget.Exceeded)
        {
            var u = worklist.Dequeue();
            if (dependents[u] is not { } uDependents)
            {
                continue;
            }

            foreach (var v in uDependents)
            {
                if (
                    sccId[v] != currentSccId
                    || promoted.Contains(v)
                    || invalidQualified.Contains(v)
                )
                {
                    continue;
                }

                var vEntry = entries[v];
                var vTarget = JsonTree.GetObject(components, vEntry.MapName);
                if (
                    vTarget is not null
                    && vTarget.TryGetPropertyValue(vEntry.Key, out var vExisting)
                    && vExisting is not null
                )
                {
                    TryPromote(v);
                    if (rewriteBudget.Exceeded)
                    {
                        return;
                    }
                }
            }
        }

        // Step 3 (Commit): merge localRename into rename, then clone & rewrite each member ONCE.
        foreach (var pair in localRename)
        {
            RecordRename(
                rename,
                pair.Key,
                pair.Value,
                securityPush,
                rewriteBudget,
                document.ServiceId,
                diagnostics
            );
            if (rewriteBudget.Exceeded)
            {
                return;
            }
        }

        foreach (var idx in scc)
        {
            var e = entries[idx];
            if (invalidQualified.Contains(idx))
            {
                var badQualified = QualifyName(document.ServiceId, e.Key);
                RecordInvalidComponentKey(
                    componentKeyCap,
                    e.MapName,
                    badQualified,
                    document.ServiceId
                );
                continue;
            }

            if (
                securityPush is { Failed: true }
                && securityPush.PushedComponents.Contains((e.MapName, e.Key))
            )
            {
                continue;
            }

            var clone = JsonTree.Clone(e.Value)!;
            if (rename.Count > 0)
            {
                RefRewriter.Rewrite(clone, rename, rewriteBudget);
                if (rewriteBudget.Exceeded)
                {
                    return;
                }
            }

            var isSecurityScheme = string.Equals(
                e.MapName,
                "securitySchemes",
                StringComparison.Ordinal
            );
            var conflictCap = isSecurityScheme ? securitySchemeConflicts : componentConflicts;
            var code = isSecurityScheme
                ? OemCodes.SecuritySchemeConflict
                : OemCodes.ComponentConflict;
            var target = GetOrCreate(components, e.MapName);
            var owners = GetOrCreateOwners(componentOwners, e.MapName);
            var (incomingLength, incomingSha256) = DeterministicJson.Signature(clone);
            var targetKey = promoted.Contains(idx) ? QualifyName(document.ServiceId, e.Key) : e.Key;

            _ = CommitTargetEntry(
                target,
                owners,
                e.MapName,
                targetKey,
                clone,
                incomingLength,
                incomingSha256,
                document,
                options,
                code,
                conflictCap,
                operationIdCap,
                operationIds,
                rewriteBudget,
                maxDocBytes
            );
            if (rewriteBudget.Exceeded)
            {
                return;
            }
        }
    }

    private static bool CommitTargetEntry(
        JsonObject target,
        Dictionary<string, ComponentOwner> owners,
        string mapName,
        string targetKey,
        JsonNode clone,
        long incomingLength,
        string incomingSha256,
        NormalizedDocument document,
        MergeOptions options,
        string conflictCode,
        DiagnosticCap conflictCap,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    )
    {
        if (!target.TryGetPropertyValue(targetKey, out var existing) || existing is null)
        {
            CommitNewComponentEntry(
                target,
                owners,
                mapName,
                targetKey,
                clone,
                incomingLength,
                incomingSha256,
                document,
                options,
                operationIdCap,
                operationIds,
                rewriteBudget,
                maxDocBytes
            );
            return !rewriteBudget.Exceeded;
        }

        var hasOwner = owners.TryGetValue(targetKey, out var owner);
        if (
            hasOwner
            && owner!.Length == incomingLength
            && string.Equals(owner.Sha256, incomingSha256, StringComparison.Ordinal)
            && DeterministicJson.StructurallyEqual(existing, clone)
        )
        {
            return true;
        }

        RecordComponentConflict(
            conflictCap,
            conflictCode,
            mapName,
            targetKey,
            existing,
            hasOwner ? owner : null,
            clone,
            document.ServiceId
        );
        return false;
    }

    private static void CommitNewComponentEntry(
        JsonObject target,
        Dictionary<string, ComponentOwner> owners,
        string mapName,
        string committedKey,
        JsonNode clone,
        long incomingLength,
        string incomingSha256,
        NormalizedDocument document,
        MergeOptions options,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    )
    {
        if (
            clone is JsonObject cloneObj
            && (
                string.Equals(mapName, "pathItems", StringComparison.Ordinal)
                || string.Equals(mapName, "callbacks", StringComparison.Ordinal)
            )
            && CollectOperationIdsFromWalked(
                JsonTree.EnumerateSingleComponentTree(mapName, committedKey, cloneObj),
                document,
                options,
                operationIdCap,
                operationIds,
                rewriteBudget,
                maxDocBytes
            )
        )
        {
            if (rewriteBudget.Exceeded)
            {
                return;
            }

            (incomingLength, incomingSha256) = DeterministicJson.Signature(clone);
        }

        if (rewriteBudget.Exceeded)
        {
            return;
        }

        target[committedKey] = clone;
        owners[committedKey] = new ComponentOwner(
            document.ServiceId,
            incomingLength,
            incomingSha256
        );
    }

    private static void RecordComponentConflict(
        DiagnosticCap conflictCap,
        string code,
        string mapName,
        string key,
        JsonNode existing,
        ComponentOwner? owner,
        JsonNode incoming,
        string serviceId
    )
    {
        if (conflictCap.IsFull)
        {
            conflictCap.CountOnly();
            return;
        }

        var diff = owner is not null
            ? DeterministicJson.Diff(
                owner.DiffPrefix ??= DeterministicJson.CanonicalPrefix(existing),
                incoming
            )
            : DeterministicJson.Diff(existing, incoming);
        conflictCap.Record(
            new MergeDiagnostic(
                code,
                MergeSeverity.Error,
                new JsonTree.PathPointer(null, "/components/" + mapName + "/", key).Format(),
                $"Component '{mapName}/{DiagnosticText.Bounded(key)}' differs between services.",
                owner?.Service,
                serviceId,
                diff
            )
        );
    }

    private static void RecordInvalidComponentKey(
        DiagnosticCap componentKeyCap,
        string mapName,
        string key,
        string serviceId
    )
    {
        if (componentKeyCap.IsFull)
        {
            componentKeyCap.CountOnly();
            return;
        }

        componentKeyCap.Record(
            new MergeDiagnostic(
                OemCodes.IdGrammar,
                MergeSeverity.Error,
                new JsonTree.PathPointer(null, "/components/" + mapName + "/", key).Format(),
                $"Component key '{mapName}/{DiagnosticText.Bounded(key)}' must match ^[a-zA-Z0-9.\\-_]+$.",
                serviceId
            )
        );
    }

    private static Dictionary<string, ComponentOwner> GetOrCreateOwners(
        Dictionary<string, Dictionary<string, ComponentOwner>> componentOwners,
        string mapName
    )
    {
        if (!componentOwners.TryGetValue(mapName, out var owners))
        {
            owners = new Dictionary<string, ComponentOwner>(StringComparer.Ordinal);
            componentOwners[mapName] = owners;
        }

        return owners;
    }

    private static void MergeTags(
        JsonObject source,
        NormalizedDocument document,
        Dictionary<string, (JsonObject Tag, string Service)> tagsByName,
        DiagnosticCap tagMismatchCap,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    )
    {
        if (JsonTree.GetArray(source, "tags") is not { } tags)
        {
            return;
        }

        var cap = maxDocBytes == long.MaxValue ? long.MaxValue : maxDocBytes + 1L;
        var parentOverheadBytes =
            document.ServiceId.Length > 0
                ? 20L + JsonTree.EscapedJsonStringBytes(document.ServiceId, cap)
                : 0L;

        foreach (var item in tags)
        {
            if (item is not JsonObject tag)
            {
                continue;
            }

            var name = JsonTree.GetString(tag, "name");
            if (name is null)
            {
                continue;
            }

            if (!tagsByName.TryGetValue(name, out var existing))
            {
                var clone = (JsonObject)JsonTree.Clone(tag)!;
                if (document.ServiceId.Length > 0 && !clone.ContainsKey("parent"))
                {
                    if (!rewriteBudget.TryConsumeDelta(parentOverheadBytes))
                    {
                        return;
                    }

                    clone["parent"] = document.ServiceId;
                }

                tagsByName[name] = (clone, document.ServiceId);
                continue;
            }

            var existingDescription = JsonTree.GetString(existing.Tag, "description");
            var incomingDescription = JsonTree.GetString(tag, "description");
            if (!string.Equals(existingDescription, incomingDescription, StringComparison.Ordinal))
            {
                if (tagMismatchCap.IsFull)
                {
                    tagMismatchCap.CountOnly();
                }
                else
                {
                    tagMismatchCap.Record(
                        new MergeDiagnostic(
                            OemCodes.TagDescriptionMismatch,
                            MergeSeverity.Warning,
                            new JsonTree.PathPointer(null, "/tags/", name).Format(),
                            $"Tag '{DiagnosticText.Bounded(name)}' has different descriptions; the first service wins.",
                            existing.Service,
                            document.ServiceId
                        )
                    );
                }
            }
        }
    }

    private static JsonArray BuildTags(
        Dictionary<string, (JsonObject Tag, string Service)> tagsByName,
        NormalizedDocument[] documents,
        MergeOptions options
    )
    {
        var tags = new JsonArray();
        if (options.GroupByService)
        {
            foreach (
                var document in documents.OrderBy(static d => d.ServiceId, StringComparer.Ordinal)
            )
            {
                JsonTree.Add(
                    tags,
                    new JsonObject
                    {
                        ["name"] = document.ServiceId,
                        ["kind"] = "nav",
                        ["summary"] = document.ServiceId,
                    }
                );
            }
        }

        foreach (var name in tagsByName.Keys.OrderBy(static n => n, StringComparer.Ordinal))
        {
            JsonTree.Add(tags, tagsByName[name].Tag);
        }

        return tags;
    }

    private static void MergeWebhooks(
        JsonObject source,
        NormalizedDocument document,
        DiagnosticCap webhookConflictCap,
        JsonObject webhooks,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    )
    {
        if (JsonTree.GetObject(source, "webhooks") is not { } sourceWebhooks)
        {
            return;
        }

        var cap = maxDocBytes == long.MaxValue ? long.MaxValue : maxDocBytes + 1L;
        var prefixBytes = JsonTree.EscapedJsonStringBytes(document.ServiceId, cap) + 1L;
        foreach (var property in sourceWebhooks)
        {
            if (!rewriteBudget.TryConsumeDelta(prefixBytes))
            {
                return;
            }

            var name = document.ServiceId + "." + property.Key;
            if (webhooks.ContainsKey(name))
            {
                if (webhookConflictCap.IsFull)
                {
                    webhookConflictCap.CountOnly();
                }
                else
                {
                    webhookConflictCap.Record(
                        new MergeDiagnostic(
                            OemCodes.WebhookConflict,
                            MergeSeverity.Error,
                            new JsonTree.PathPointer(null, "/webhooks/", name).Format(),
                            $"Webhook '{DiagnosticText.Bounded(name)}' is defined more than once.",
                            document.ServiceId
                        )
                    );
                }

                continue;
            }

            webhooks[name] = JsonTree.Clone(property.Value);
        }
    }

    private static void CollectOperationIds(
        JsonObject source,
        NormalizedDocument document,
        MergeOptions options,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    ) =>
        _ = CollectOperationIdsFromWalked(
            JsonTree.EnumeratePathsAndWebhooksTree(source),
            document,
            options,
            operationIdCap,
            operationIds,
            rewriteBudget,
            maxDocBytes
        );

    private static bool CollectOperationIdsFromWalked(
        IEnumerable<JsonTree.WalkedPathItem> walkedItems,
        NormalizedDocument document,
        MergeOptions options,
        DiagnosticCap operationIdCap,
        Dictionary<string, string> operationIds,
        RefRewriter.RewriteBudget rewriteBudget,
        long maxDocBytes
    )
    {
        var mutated = false;
        var cap = maxDocBytes == long.MaxValue ? long.MaxValue : maxDocBytes + 1L;
        var prefixBytes = JsonTree.EscapedJsonStringBytes(document.ServiceId, cap) + 1L;
        foreach (var walked in walkedItems)
        {
            foreach (
                var (methodKey, isAdditional, operation, _) in JsonTree.EnumerateAllOperations(
                    walked.PathItem
                )
            )
            {
                var operationId = JsonTree.GetString(operation, "operationId");
                if (operationId is null)
                {
                    continue;
                }

                if (options.OnOperationIdConflict == OperationIdConflictPolicy.Prefix)
                {
                    if (!rewriteBudget.TryConsumeDelta(prefixBytes))
                    {
                        return mutated;
                    }

                    var qualified = document.ServiceId + "_" + operationId;
                    operation["operationId"] = qualified;
                    operationId = qualified;
                    mutated = true;
                }

                if (
                    operationIds.TryGetValue(operationId, out var owner)
                    && !string.Equals(owner, document.ServiceId, StringComparison.Ordinal)
                )
                {
                    if (operationIdCap.IsFull)
                    {
                        operationIdCap.CountOnly();
                    }
                    else
                    {
                        var location = isAdditional
                            ? walked.Pointer.FormatWith(
                                "/additionalOperations/",
                                methodKey,
                                "/operationId"
                            )
                            : walked.Pointer.FormatWith("/" + methodKey, null, "/operationId");
                        operationIdCap.Record(
                            new MergeDiagnostic(
                                OemCodes.OperationIdConflict,
                                MergeSeverity.Error,
                                location,
                                $"operationId '{DiagnosticText.Bounded(operationId)}' is not unique.",
                                owner,
                                document.ServiceId
                            )
                        );
                    }

                    continue;
                }

                operationIds[operationId] = document.ServiceId;
            }
        }

        return mutated;
    }

    private static void MergeRootExtensions(
        JsonObject source,
        NormalizedDocument document,
        ref bool first,
        Dictionary<
            string,
            (JsonNode Node, string Service, long Length, string Sha256)
        > rootExtensions,
        DiagnosticCap rootExtCap
    )
    {
        var incoming = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var property in source)
        {
            if (
                !property.Key.StartsWith("x-", StringComparison.Ordinal)
                || property.Key.Equals("x-openendpoints-service", StringComparison.Ordinal)
                || property.Key.Equals("x-openendpoints-route", StringComparison.Ordinal)
                || property.Key.Equals("x-openendpoints-entities", StringComparison.Ordinal)
                || property.Value is null
            )
            {
                continue;
            }

            incoming[property.Key] = property.Value;
        }

        if (first)
        {
            foreach (var pair in incoming)
            {
                var (length, sha256) = DeterministicJson.Signature(pair.Value);
                rootExtensions[pair.Key] = (
                    JsonTree.Clone(pair.Value)!,
                    document.ServiceId,
                    length,
                    sha256
                );
            }

            first = false;
            return;
        }

        var drop = new List<string>();
        foreach (var key in rootExtensions.Keys)
        {
            if (!incoming.TryGetValue(key, out var node))
            {
                drop.Add(key);
                continue;
            }

            var existing = rootExtensions[key];
            var (incomingLength, incomingSha256) = DeterministicJson.Signature(node);
            if (
                existing.Length != incomingLength
                || !string.Equals(existing.Sha256, incomingSha256, StringComparison.Ordinal)
                || !DeterministicJson.StructurallyEqual(existing.Node, node)
            )
            {
                drop.Add(key);
            }
        }

        foreach (var key in incoming.Keys)
        {
            if (!rootExtensions.ContainsKey(key))
            {
                drop.Add(key);
            }
        }

        foreach (var key in drop.Distinct(StringComparer.Ordinal))
        {
            if (rootExtCap.IsFull)
            {
                rootExtCap.CountOnly();
            }
            else
            {
                rootExtCap.Record(
                    new MergeDiagnostic(
                        OemCodes.RootExtensionDropped,
                        MergeSeverity.Warning,
                        new JsonTree.PathPointer(null, "/", key).Format(),
                        $"Root extension '{DiagnosticText.Bounded(key)}' is not identical in every source and was dropped.",
                        document.ServiceId
                    )
                );
            }

            rootExtensions.Remove(key);
        }
    }

    private static JsonObject GetOrCreate(JsonObject parent, string name)
    {
        if (parent.TryGetPropertyValue(name, out var existing) && existing is JsonObject obj)
        {
            return obj;
        }

        var created = new JsonObject();
        parent[name] = created;
        return created;
    }

    internal static string CombinePath(string prefix, string path)
    {
        if (string.IsNullOrEmpty(prefix) || prefix == "/")
        {
            return path.StartsWith('/', StringComparison.Ordinal) ? path : "/" + path;
        }

        var trimmedPrefix = prefix.TrimEnd('/');
        if (trimmedPrefix.Length == 0)
        {
            return path.StartsWith('/', StringComparison.Ordinal) ? path : "/" + path;
        }

        if (!trimmedPrefix.StartsWith('/', StringComparison.Ordinal))
        {
            trimmedPrefix = "/" + trimmedPrefix;
        }

        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return trimmedPrefix;
        }

        var trimmedPath = path.StartsWith('/', StringComparison.Ordinal) ? path : "/" + path;
        return trimmedPrefix + trimmedPath;
    }

    internal static string QualifyName(string serviceId, string name)
    {
        var builder = new StringBuilder();
        var upper = true;
        foreach (var ch in serviceId)
        {
            if (ch is '-' or '_' or '.')
            {
                upper = true;
                continue;
            }

            builder.Append(upper ? char.ToUpper(ch, CultureInfo.InvariantCulture) : ch);
            upper = false;
        }

        builder.Append(name);
        return builder.ToString();
    }
}
