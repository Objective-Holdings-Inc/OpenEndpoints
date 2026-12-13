// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Validation;

public interface IOpenApiDocumentValidator
{
    IReadOnlyList<MergeDiagnostic> Validate(JsonNode document);
}
