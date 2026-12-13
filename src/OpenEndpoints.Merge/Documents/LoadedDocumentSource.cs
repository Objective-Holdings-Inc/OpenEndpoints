// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Documents;

public sealed class LoadedDocumentSource(IReadOnlyList<SourceDocument> documents)
    : IApiDocumentSource
{
    public IReadOnlyList<SourceDocument> Read(
        MergeOptions options,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        return documents;
    }
}
