// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Merge;

public sealed class MergeOptions
{
    public static MergeOptions Default { get; } = new() { Title = "Merged API", Version = "1.0.0" };

    public required string Title { get; init; }

    public required string Version { get; init; }

    public IReadOnlyList<string> Servers { get; init; } = [];

    public string? Self { get; init; }

    public string? JsonSchemaDialect { get; init; }

    public SchemaConflictPolicy OnSchemaConflict { get; init; } = SchemaConflictPolicy.Error;

    public OperationIdConflictPolicy OnOperationIdConflict { get; init; } =
        OperationIdConflictPolicy.Error;

    public bool GroupByService { get; init; } = true;

    public bool AllowPartial { get; init; }

    public int MaxDocumentBytes { get; init; } = 32 * 1024 * 1024;

    public int MaxNestingDepth { get; init; } = 256;

    public IReadOnlyList<string>? AllowedRoots { get; init; }
}
