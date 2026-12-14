// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Models;

public sealed record FileResponse
{
    public required Stream Stream { get; init; }
    public string? ContentType { get; init; }
    public required string FileName { get; init; }
    public string? FileToDeleteOnClose { get; init; }
    public Func<CancellationToken, ValueTask>? OnComplete { get; init; }
}
