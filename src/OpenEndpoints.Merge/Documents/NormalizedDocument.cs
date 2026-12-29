// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge.Documents;

public sealed class NormalizedDocument
{
    public required string ServiceId { get; init; }

    public required string Kind { get; init; }

    public JsonObject? OpenApi { get; init; }

    public JsonObject? Catalog { get; init; }

    public string MountPrefix { get; init; } = "";

    public string Destination { get; init; } = "";

    public bool StripPrefix { get; init; } = true;

    public IReadOnlyList<MountContribution> Mounts { get; init; } = [];

    public RouteHints? RouteHints { get; init; }

    public IReadOnlyList<MergeDiagnostic> Diagnostics { get; init; } = [];
}
