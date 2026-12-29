// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Merge.Documents;

/// <summary>
/// A reader and normalizer for one document format. Kinds are registered explicitly with
/// <see cref="MergeEngine"/> (the OpenAPI and OpenTransport kinds always, others through
/// <c>extraKinds</c>), never found by scanning; a source names its kind.
/// </summary>
public interface IApiDocumentKind
{
    /// <summary>The kind name a source uses, for example <c>openapi</c>.</summary>
    string Kind { get; }

    /// <summary>
    /// The source as OpenAPI paths and components, catalog services and types, and session mounts,
    /// with the diagnostics of the reading.
    /// </summary>
    NormalizedDocument Normalize(SourceDocument source, MergeOptions options);
}
