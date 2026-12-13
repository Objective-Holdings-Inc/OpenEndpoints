// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class ProfileTests
{
    [Test]
    public async Task Sample_profile_matches_shipped_schema()
    {
        var schemaPath = Path.Combine(
            RepoRoot.Path,
            "src",
            "OpenEndpoints.Generator",
            "profile.schema.json"
        );
        var profilePath = Path.Combine(
            RepoRoot.Path,
            "samples",
            "Sample.Orders",
            "openendpoints.profile.json"
        );
        var schema = CompiledSchema.FromText(await File.ReadAllTextAsync(schemaPath));
        var profile = await File.ReadAllTextAsync(profilePath);
        await Assert.That(schema.IsValid(profile)).IsTrue();
    }
}
