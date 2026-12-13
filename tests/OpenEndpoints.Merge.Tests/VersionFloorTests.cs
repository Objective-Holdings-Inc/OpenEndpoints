// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class VersionFloorTests
{
    [Test]
    public async Task DocumentsBelow32AreRefused()
    {
        var input = SampleDocuments.FromJson(
            "legacy",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.1.0","info":{"title":"x","version":"1"},"paths":{}}"""
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.VersionFloor))
            .IsTrue();
    }

    [Test]
    public async Task DocumentsAt32AreAccepted()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.OpenApi("orders", "/items"),
        ]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(SampleDocuments.RequireOpenApi(result)["openapi"]!.GetValue<string>())
            .IsEqualTo("3.2.0");
    }
}
