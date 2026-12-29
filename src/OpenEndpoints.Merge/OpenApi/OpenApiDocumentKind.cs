// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge.OpenApi;

public sealed class OpenApiDocumentKind : IApiDocumentKind
{
    public string Kind => DocumentKindNames.OpenApi;

    public NormalizedDocument Normalize(SourceDocument source, MergeOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        var diagnostics = new List<MergeDiagnostic>();
        if (StrictJsonParser.IsPrototypePollutionKey(source.ServiceId))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.PrototypePollutionKey,
                    MergeSeverity.Error,
                    "/serviceId",
                    "ServiceId must not use a forbidden prototype-pollution property name.",
                    DiagnosticText.BoundedSource(source.ServiceId)
                )
            );
            return Fail(source, diagnostics);
        }

        if (
            source.Destination is not null
            && StrictJsonParser.IsPrototypePollutionKey(source.Destination)
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.PrototypePollutionKey,
                    MergeSeverity.Error,
                    "/destination",
                    "Destination must not use a forbidden prototype-pollution property name.",
                    DiagnosticText.BoundedSource(source.ServiceId)
                )
            );
            return Fail(source, diagnostics);
        }

        if (source.Root is not JsonObject document)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "OpenAPI document must be an object.",
                    DiagnosticText.BoundedSource(source.ServiceId)
                )
            );
            return Fail(source, diagnostics);
        }

        var clampedMaxDepth = Math.Clamp(
            options.MaxNestingDepth,
            1,
            MergeConfiguration.MAX_NESTING_DEPTH
        );
        var treeError = JsonTree.ValidateTree(document, clampedMaxDepth);
        if (
            JsonTree.CreateValidationDiagnostic(treeError, clampedMaxDepth, source.ServiceId) is
            { } treeDiag
        )
        {
            diagnostics.Add(treeDiag);
            return Fail(source, diagnostics);
        }

        if (
            OpenApiTexts.CheckVersionFloor(
                document,
                "OpenAPI 3.2 is the floor; found ",
                source.ServiceId
            ) is
            { } floorError
        )
        {
            diagnostics.Add(floorError);
            return Fail(source, diagnostics);
        }

        // The merge reads these texts without a type test: a value that is not a string is refused
        // here, never read as absent.
        OpenApiTexts.Check(document, source.ServiceId, diagnostics);
        RouteHints.Check(document, source.ServiceId, diagnostics);
        if (diagnostics.Count > 0)
        {
            return Fail(source, diagnostics);
        }

        var clone = (JsonObject)JsonTree.Clone(document)!;
        return new NormalizedDocument
        {
            ServiceId = source.ServiceId,
            Kind = Kind,
            OpenApi = clone,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            Destination = string.IsNullOrWhiteSpace(source.Destination)
                ? source.ServiceId
                : source.Destination,
            StripPrefix = source.StripPrefix,
            RouteHints = RouteHints.FromDocument(clone),
            Diagnostics = diagnostics,
        };
    }

    private static NormalizedDocument Fail(
        SourceDocument source,
        List<MergeDiagnostic> diagnostics
    ) =>
        new()
        {
            ServiceId = source.ServiceId,
            Kind = DocumentKindNames.OpenApi,
            Diagnostics = diagnostics,
            Destination = string.IsNullOrWhiteSpace(source.Destination)
                ? source.ServiceId
                : source.Destination,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            StripPrefix = source.StripPrefix,
        };
}
