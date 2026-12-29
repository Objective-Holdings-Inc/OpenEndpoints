// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Catalog;
using OpenEndpoints.Merge.CrossKind;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.OpenApi;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Validation;

namespace OpenEndpoints.Merge;

public sealed class MergeEngine
{
    private readonly MergeOptions _options;
    private readonly List<IApiDocumentKind> _kinds;
    private readonly IOpenApiDocumentValidator _validator;

    public MergeEngine()
        : this(MergeOptions.Default, extraKinds: null, validator: null) { }

    public MergeEngine(
        MergeOptions options,
        IEnumerable<IApiDocumentKind>? extraKinds = null,
        IOpenApiDocumentValidator? validator = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        var kinds = new List<IApiDocumentKind>
        {
            new OpenApiDocumentKind(),
            new OpenTransportDocumentKind(),
        };
        if (extraKinds is not null)
        {
            kinds.AddRange(extraKinds);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kind in kinds)
        {
            if (!seen.Add(kind.Kind))
            {
                throw new ArgumentException(
                    $"Document kind '{DiagnosticText.Bounded(kind.Kind ?? "")}' is registered twice.",
                    nameof(extraKinds)
                );
            }
        }

        _kinds = kinds;
        _validator = validator ?? new StructuralOpenApiValidator();
    }

    public MergeResult Merge(IReadOnlyList<MergeInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var clampedMaxDepth = Math.Clamp(
            _options.MaxNestingDepth,
            1,
            MergeConfiguration.MAX_NESTING_DEPTH
        );
        var diagnostics = new List<MergeDiagnostic>();
        var orderedInputs = inputs
            .OrderBy(static d => d.Order)
            .ThenBy(static d => d.ServiceId ?? "", StringComparer.Ordinal)
            .ThenBy(
                static d =>
                    string.IsNullOrWhiteSpace(d.Kind) ? "" : DocumentKindNames.Normalize(d.Kind),
                StringComparer.Ordinal
            )
            .ToArray();
        foreach (var input in orderedInputs)
        {
            var error = JsonTree.ValidateTree(input.Document, clampedMaxDepth);
            if (
                JsonTree.CreateValidationDiagnostic(
                    error,
                    clampedMaxDepth,
                    input.ServiceId ?? ""
                ) is
                { } diag
            )
            {
                diagnostics.Add(diag);
            }
        }

        if (diagnostics.Count > 0)
        {
            return Failed(diagnostics);
        }

        var documents = inputs.Select(ToSource).ToArray();
        return Merge(new LoadedDocumentSource(documents));
    }

    public MergeResult Merge(IApiDocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var diagnostics = new List<MergeDiagnostic>();
        var loaded = source.Read(_options, diagnostics);
        NormalizeDiagnosticsRange(diagnostics, 0);
        if (diagnostics.Any(static d => d.Severity == MergeSeverity.Error))
        {
            return Failed(diagnostics);
        }

        if (loaded.Count == 0)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.NoSources,
                    MergeSeverity.Error,
                    "/",
                    "Zero usable sources."
                )
            );
            return Failed(diagnostics);
        }

        var ordered = loaded
            .OrderBy(static d => d.Order)
            .ThenBy(static d => d.ServiceId ?? "", StringComparer.Ordinal)
            .ThenBy(
                static d =>
                    string.IsNullOrWhiteSpace(d.Kind) ? "" : DocumentKindNames.Normalize(d.Kind),
                StringComparer.Ordinal
            )
            .ToArray();

        var clampedMaxDepth = Math.Clamp(
            _options.MaxNestingDepth,
            1,
            MergeConfiguration.MAX_NESTING_DEPTH
        );
        var normalized = new List<NormalizedDocument>(ordered.Length);
        foreach (var document in ordered)
        {
            var serviceId = document.ServiceId ?? "";
            var rawKind = document.Kind ?? "";
            if (StrictJsonParser.IsPrototypePollutionKey(serviceId))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.PrototypePollutionKey,
                        MergeSeverity.Error,
                        "/serviceId",
                        "ServiceId must not use a forbidden prototype-pollution property name.",
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
                continue;
            }

            if (
                document.Destination is not null
                && StrictJsonParser.IsPrototypePollutionKey(document.Destination)
            )
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.PrototypePollutionKey,
                        MergeSeverity.Error,
                        "/destination",
                        "Destination must not use a forbidden prototype-pollution property name.",
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
                continue;
            }

            // A source names its kind; a name no registered kind has is an error, never a guess
            // from the document's content.
            var kind = (IApiDocumentKind?)null;
            if (!string.IsNullOrWhiteSpace(rawKind))
            {
                var kindName = DocumentKindNames.Normalize(rawKind);
                kind = _kinds.FirstOrDefault(k => k.Kind == kindName);
            }
            if (kind is null)
            {
                var message = new StringBuilder();
                message
                    .Append("Source '")
                    .Append(DiagnosticText.Bounded(serviceId))
                    .Append("' names the document kind '")
                    .Append(DiagnosticText.Bounded(rawKind))
                    .Append("', which is not registered (registered: ");
                var truncated = false;
                for (var i = 0; i < _kinds.Count; i++)
                {
                    var entry = DiagnosticText.Bounded(_kinds[i].Kind ?? "");
                    var separatorLength = i == 0 ? 0 : 2;
                    if (message.Length + separatorLength + entry.Length + 2 > 2048)
                    {
                        message.Append(i == 0 ? "..." : ", ...");
                        truncated = true;
                        break;
                    }

                    if (i > 0)
                    {
                        message.Append(", ");
                    }

                    message.Append(entry);
                }

                if (!truncated)
                {
                    message.Append(").");
                }

                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.UnknownKind,
                        MergeSeverity.Error,
                        "/",
                        message.ToString(),
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
                continue;
            }

            var rootError = JsonTree.ValidateTree(document.Root, clampedMaxDepth);
            if (
                JsonTree.CreateValidationDiagnostic(rootError, clampedMaxDepth, serviceId) is
                { } rootDiag
            )
            {
                diagnostics.Add(rootDiag);
                continue;
            }

            var normalizedSource =
                kind is OpenApiDocumentKind or OpenTransportDocumentKind
                && document.ServiceId is not null
                && document.Kind is not null
                    ? document
                    : new SourceDocument
                    {
                        ServiceId = serviceId,
                        Kind = rawKind,
                        Root = kind is OpenApiDocumentKind or OpenTransportDocumentKind
                            ? document.Root
                            : JsonTree.Clone(document.Root)!,
                        Path = document.Path,
                        MountPrefix = document.MountPrefix,
                        Destination = document.Destination,
                        Order = document.Order,
                        StripPrefix = document.StripPrefix,
                        RouteHints = document.RouteHints,
                    };
            var result = kind.Normalize(normalizedSource, _options);
            var beforeKindDiags = diagnostics.Count;
            var resultDiagnostics = result.Diagnostics ?? [];
            diagnostics.AddRange(resultDiagnostics);
            NormalizeDiagnosticsRange(diagnostics, beforeKindDiags);
            var resultServiceId = result.ServiceId ?? "";
            var resultKind = result.Kind ?? "";
            var normalizedDestination = string.IsNullOrWhiteSpace(result.Destination)
                ? resultServiceId
                : result.Destination;
            if (StrictJsonParser.IsPrototypePollutionKey(resultServiceId))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.PrototypePollutionKey,
                        MergeSeverity.Error,
                        "/serviceId",
                        "ServiceId must not use a forbidden prototype-pollution property name.",
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
                continue;
            }

            if (StrictJsonParser.IsPrototypePollutionKey(normalizedDestination))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.PrototypePollutionKey,
                        MergeSeverity.Error,
                        "/destination",
                        "Destination must not use a forbidden prototype-pollution property name.",
                        DiagnosticText.BoundedSource(serviceId)
                    )
                );
                continue;
            }

            var beforeRouteHintCheck = diagnostics.Count;
            if (result.OpenApi is not null)
            {
                var openApiError = JsonTree.ValidateTree(result.OpenApi, clampedMaxDepth);
                if (
                    JsonTree.CreateValidationDiagnostic(openApiError, clampedMaxDepth, serviceId) is
                    { } openApiDiag
                )
                {
                    diagnostics.Add(openApiDiag);
                }
                else
                {
                    // Run the same OpenAPI floor, text, and route-hint checks for custom
                    // IApiDocumentKind plugins (the built-in kind returns OpenApi = null on
                    // failure, so no duplicates).
                    if (
                        OpenApiTexts.CheckVersionFloor(
                            result.OpenApi,
                            "OpenAPI 3.2 is the floor; found ",
                            serviceId
                        ) is
                        { } floorError
                    )
                    {
                        diagnostics.Add(floorError);
                    }

                    OpenApiTexts.Check(result.OpenApi, serviceId, diagnostics);
                    beforeRouteHintCheck = diagnostics.Count;
                    RouteHints.Check(result.OpenApi, serviceId, diagnostics);
                }
            }

            if (result.RouteHints is not null && diagnostics.Count == beforeRouteHintCheck)
            {
                RouteHints.CheckValues(
                    result.RouteHints,
                    "/x-openendpoints-route",
                    serviceId,
                    OemCodes.InvalidJson,
                    diagnostics
                );
            }

            RouteHints.CheckValues(
                document.RouteHints,
                "/routeHints",
                serviceId,
                OemCodes.InvalidConfig,
                diagnostics
            );

            if (result.Catalog is not null)
            {
                var catalogError = JsonTree.ValidateTree(result.Catalog, clampedMaxDepth);
                if (catalogError != JsonTreeValidationError.None)
                {
                    diagnostics.Add(
                        JsonTree.CreateValidationDiagnostic(
                            catalogError,
                            clampedMaxDepth,
                            serviceId
                        )!
                    );
                }
                else
                {
                    // The catalog merger and the entity link read a catalog without a type test, so a
                    // catalog from any kind is walked here. For the built-in kind this walk is redundant:
                    // it walked the catalog itself, because its own id and mount checks read it first.
                    var beforeCatalogCheck = diagnostics.Count;
                    if (
                        kind is not OpenTransportDocumentKind
                        && OpenTransportDocumentKind.CheckFormat(result.Catalog, serviceId)
                            is { } formatError
                    )
                    {
                        diagnostics.Add(formatError);
                    }

                    CatalogSchema.Check(result.Catalog, serviceId, diagnostics, clampedMaxDepth);
                    if (
                        kind is not OpenTransportDocumentKind
                        && diagnostics.Count == beforeCatalogCheck
                    )
                    {
                        OpenTransportDocumentKind.ValidateServiceIdsAndMounts(
                            result.Catalog,
                            serviceId,
                            diagnostics
                        );
                        if (diagnostics.Count == beforeCatalogCheck)
                        {
                            var beforeSharedValidator = diagnostics.Count;
                            OpenTransportDocumentKind.ValidateWithSharedValidator(
                                (JsonObject)JsonTree.Clone(result.Catalog)!,
                                serviceId,
                                clampedMaxDepth,
                                diagnostics
                            );
                            NormalizeDiagnosticsRange(diagnostics, beforeSharedValidator);
                        }
                    }
                }
            }

            var hints = RouteHints.Combine(
                result.RouteHints,
                document.RouteHints,
                diagnostics,
                serviceId
            );
            result = new NormalizedDocument
            {
                ServiceId = resultServiceId,
                Kind = resultKind,
                OpenApi = result.OpenApi,
                Catalog = result.Catalog,
                MountPrefix = result.MountPrefix ?? "",
                Destination = normalizedDestination,
                StripPrefix = result.StripPrefix,
                Mounts = result.Mounts ?? [],
                RouteHints = hints,
                Diagnostics = resultDiagnostics,
            };

            normalized.Add(result);
        }

        if (diagnostics.Any(static d => d.Severity == MergeSeverity.Error))
        {
            return Failed(diagnostics);
        }

        var openApi = OpenApiMerger.Merge(normalized, _options, diagnostics);
        var catalog = CatalogMerger.Merge(normalized, _options, diagnostics);
        if (diagnostics.Any(static d => d.Severity == MergeSeverity.Error))
        {
            return Failed(diagnostics);
        }

        var hasMergedCycles = false;
        if (openApi is not null)
        {
            var beforePostRefCheck = diagnostics.Count;
            RefRewriter.CollectAndValidate(openApi, "merged", diagnostics);
            for (var i = beforePostRefCheck; i < diagnostics.Count; i++)
            {
                if (diagnostics[i].Code == OemCodes.RefCycle)
                {
                    hasMergedCycles = true;
                    break;
                }
            }
        }

        var links = EntityLinker.Link(
            openApi,
            catalog,
            diagnostics,
            assumeAcyclic: !hasMergedCycles
        );
        EntityLinker.Stamp(openApi, links);

        if (openApi is not null)
        {
            var beforeValidatorDiags = diagnostics.Count;
            diagnostics.AddRange(_validator.Validate(openApi));
            NormalizeDiagnosticsRange(diagnostics, beforeValidatorDiags);
        }

        if (diagnostics.Any(static d => d.Severity == MergeSeverity.Error))
        {
            return Failed(diagnostics, links);
        }

        var maxDocBytes = Math.Clamp(
            (long)_options.MaxDocumentBytes,
            1L,
            MergeConfiguration.MAX_DOCUMENT_BYTES
        );
        var routeTable = RouteTableBuilder.Build(normalized, openApi, maxDocBytes, diagnostics);
        if (routeTable is null)
        {
            return Failed(diagnostics, links);
        }
        var pathCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var document in normalized)
        {
            var count = 0;
            if (document.OpenApi is not null)
            {
                count += JsonTree.EnumeratePathItems(document.OpenApi).Count();
            }

            pathCounts[document.ServiceId] =
                pathCounts.GetValueOrDefault(document.ServiceId) + count;
        }

        var policies = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["onSchemaConflict"] = _options.OnSchemaConflict.ToString(),
            ["onOperationIdConflict"] = _options.OnOperationIdConflict.ToString(),
            ["groupByService"] = _options.GroupByService ? "true" : "false",
        };

        return new MergeResult
        {
            OpenApi = openApi,
            Catalog = catalog,
            RouteTable = routeTable,
            Report = new MergeReport
            {
                Diagnostics = diagnostics,
                EntityLinks = links,
                PathCounts = pathCounts,
                AppliedPolicies = policies,
            },
        };
    }

    private static SourceDocument ToSource(MergeInput input)
    {
        var root = JsonTree.Clone(input.Document)!;
        return new SourceDocument
        {
            ServiceId = input.ServiceId,
            Kind = input.Kind,
            Root = root,
            Path = input.Path,
            MountPrefix = input.MountPrefix,
            Destination = input.Destination,
            Order = input.Order,
            StripPrefix = input.StripPrefix,
            RouteHints = input.RouteHints,
        };
    }

    private static void NormalizeDiagnosticsRange(List<MergeDiagnostic> diagnostics, int startIndex)
    {
        for (var i = startIndex; i < diagnostics.Count; i++)
        {
            var d = diagnostics[i];
            var code = DiagnosticText.NormalizeBounded(d.Code ?? "", 64);
            var loc = DiagnosticText.NormalizeBounded(d.Location ?? "", 256);
            var msg = DiagnosticText.NormalizeBounded(d.Message ?? "", 2048);
            var srcA = DiagnosticText.NormalizeBoundedSource(d.SourceA);
            var srcB = DiagnosticText.NormalizeBoundedSource(d.SourceB);
            var diff = DiagnosticText.NormalizeBoundedDiff(d.Diff, 2048);
            if (
                !ReferenceEquals(code, d.Code)
                || !ReferenceEquals(loc, d.Location)
                || !ReferenceEquals(msg, d.Message)
                || !ReferenceEquals(srcA, d.SourceA)
                || !ReferenceEquals(srcB, d.SourceB)
                || !ReferenceEquals(diff, d.Diff)
            )
            {
                diagnostics[i] = d with
                {
                    Code = code,
                    Location = loc,
                    Message = msg,
                    SourceA = srcA,
                    SourceB = srcB,
                    Diff = diff,
                };
            }
        }
    }

    private static MergeResult Failed(
        List<MergeDiagnostic> diagnostics,
        IReadOnlyList<EntityLink>? links = null
    ) =>
        new()
        {
            Report = new MergeReport
            {
                Diagnostics = diagnostics,
                EntityLinks = links ?? [],
                PathCounts = new Dictionary<string, int>(StringComparer.Ordinal),
                AppliedPolicies = new Dictionary<string, string>(StringComparer.Ordinal),
            },
        };
}
