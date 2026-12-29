// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;

namespace OpenEndpoints.Merge.Documents;

public sealed class SourceDocument
{
    public required string ServiceId { get; init; }

    public required string Kind { get; init; }

    public required JsonNode Root { get; init; }

    public string? Path { get; init; }

    public string? MountPrefix { get; init; }

    public string? Destination { get; init; }

    public int Order { get; init; }

    public bool StripPrefix { get; init; } = true;

    public Routing.RouteHints? RouteHints { get; init; }
}
