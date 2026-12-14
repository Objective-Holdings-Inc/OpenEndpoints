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
        if (source.Root is not JsonObject document)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "OpenAPI document must be an object.",
                    source.ServiceId
                )
            );
            return Fail(source, diagnostics);
        }

        var version = JsonTree.GetString(document, "openapi");
        if (version is null || !version.StartsWith("3.2.", StringComparison.Ordinal))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.VersionFloor,
                    MergeSeverity.Error,
                    "/openapi",
                    $"OpenAPI 3.2 is the floor; found '{version ?? "<missing>"}'.",
                    source.ServiceId
                )
            );
            return Fail(source, diagnostics);
        }

        var clone = (JsonObject)document.DeepClone();
        return new NormalizedDocument
        {
            ServiceId = source.ServiceId,
            Kind = Kind,
            OpenApi = clone,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            Destination = source.Destination ?? source.ServiceId,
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
            Destination = source.Destination ?? source.ServiceId,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            StripPrefix = source.StripPrefix,
        };
}
