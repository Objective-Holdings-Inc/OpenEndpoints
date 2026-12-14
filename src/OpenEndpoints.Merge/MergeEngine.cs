// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
    private readonly IReadOnlyList<IApiDocumentKind> _kinds;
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
                    $"Document kind '{kind.Kind}' is registered twice.",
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
        var documents = inputs.Select(ToSource).ToArray();
        return Merge(new LoadedDocumentSource(documents));
    }

    public MergeResult Merge(IApiDocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var diagnostics = new List<MergeDiagnostic>();
        var loaded = source.Read(_options, diagnostics);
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
            .ThenBy(static d => d.ServiceId, StringComparer.Ordinal)
            .ThenBy(static d => DocumentKindNames.Normalize(d.Kind), StringComparer.Ordinal)
            .ToArray();

        var normalized = new List<NormalizedDocument>(ordered.Length);
        foreach (var document in ordered)
        {
            var kindName = DocumentKindNames.Normalize(document.Kind);
            // A source names its kind; a name no registered kind has is an error, never a guess
            // from the document's content.
            var kind = _kinds.FirstOrDefault(k => k.Kind == kindName);
            if (kind is null)
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.UnknownKind,
                        MergeSeverity.Error,
                        "/",
                        $"Source '{document.ServiceId}' names the document kind '{document.Kind}', which is not registered (registered: {string.Join(", ", _kinds.Select(static k => k.Kind))}).",
                        document.ServiceId
                    )
                );
                continue;
            }

            var result = kind.Normalize(document, _options);
            diagnostics.AddRange(result.Diagnostics);
            if (result.Catalog is not null)
            {
                // The catalog merger and the entity link read a catalog without a type test, so a
                // catalog from any kind is walked here. For the built-in kind this walk is redundant:
                // it walked the catalog itself, because its own id and mount checks read it first.
                CatalogSchema.Check(result.Catalog, document.ServiceId, diagnostics);
            }

            var hints = RouteHints.Combine(
                result.RouteHints,
                document.RouteHints,
                diagnostics,
                document.ServiceId
            );
            result = new NormalizedDocument
            {
                ServiceId = result.ServiceId,
                Kind = result.Kind,
                OpenApi = result.OpenApi,
                Catalog = result.Catalog,
                MountPrefix = result.MountPrefix,
                Destination = result.Destination,
                StripPrefix = result.StripPrefix,
                Mounts = result.Mounts,
                RouteHints = hints,
                Diagnostics = result.Diagnostics,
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

        var links = EntityLinker.Link(openApi, catalog, diagnostics);
        EntityLinker.Stamp(openApi, links);

        if (openApi is not null)
        {
            diagnostics.AddRange(_validator.Validate(openApi));
        }

        if (diagnostics.Any(static d => d.Severity == MergeSeverity.Error))
        {
            return Failed(diagnostics, links);
        }

        var routeTable = RouteTableBuilder.Build(normalized, openApi);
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
        var root = input.Document is JsonObject obj
            ? (JsonNode)obj.DeepClone()
            : input.Document.DeepClone();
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
