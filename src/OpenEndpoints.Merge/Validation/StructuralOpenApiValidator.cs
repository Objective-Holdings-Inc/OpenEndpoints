// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.OpenApi;

namespace OpenEndpoints.Merge.Validation;

public sealed class StructuralOpenApiValidator : IOpenApiDocumentValidator
{
    public IReadOnlyList<MergeDiagnostic> Validate(JsonNode document)
    {
        var diagnostics = new List<MergeDiagnostic>();
        if (document is not JsonObject obj)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "OpenAPI document must be an object."
                )
            );
            return diagnostics;
        }

        if (
            OpenApiTexts.CheckVersionFloor(obj, "OpenAPI 3.2 is required; found ") is { } floorError
        )
        {
            diagnostics.Add(floorError);
        }

        if (JsonTree.GetObject(obj, "info") is null)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/info",
                    "info is required."
                )
            );
        }

        if (
            !obj.ContainsKey("paths")
            && !obj.ContainsKey("components")
            && !obj.ContainsKey("webhooks")
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "A document must have paths, components or webhooks."
                )
            );
        }

        return diagnostics;
    }
}
