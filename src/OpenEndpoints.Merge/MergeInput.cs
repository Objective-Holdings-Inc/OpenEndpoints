// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge;

public sealed class MergeInput
{
    public required string ServiceId { get; init; }

    public required string Kind { get; init; }

    public required JsonNode Document { get; init; }

    public string? Path { get; init; }

    /// <summary>
    /// Path prefix applied to OpenAPI paths. Null means <c>/{ServiceId}</c>. Empty means none.
    /// </summary>
    public string? MountPrefix { get; init; }

    public string? Destination { get; init; }

    public int Order { get; init; }

    public bool StripPrefix { get; init; } = true;

    public RouteHints? RouteHints { get; init; }
}
