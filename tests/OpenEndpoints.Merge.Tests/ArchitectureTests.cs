// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class ArchitectureTests
{
    [Test]
    public async Task CoreMergeReferencesNoTransport()
    {
        var names = typeof(MergeEngine)
            .Assembly.GetReferencedAssemblies()
            .Select(static r => r.Name ?? string.Empty)
            .ToArray();
        await Assert
            .That(names.Any(static n => n.Contains("OpenTransport", StringComparison.Ordinal)))
            .IsFalse();
        await Assert
            .That(names.Any(static n => n.Contains("Microsoft.OpenApi", StringComparison.Ordinal)))
            .IsFalse();
        await Assert
            .That(names.Any(static n => n.Contains("YamlDotNet", StringComparison.Ordinal)))
            .IsFalse();
    }
}
