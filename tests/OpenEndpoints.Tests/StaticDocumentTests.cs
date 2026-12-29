// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Security.Cryptography;
using System.Text;
using OpenEndpoints.Extensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class StaticDocumentTests
{
    [Test]
    public async Task Load_ComputesStableSha256Etag()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "static-doc.json");
        var body = Encoding.UTF8.GetBytes("{\"ok\":true}\n");
        File.WriteAllBytes(path, body);
        var payload = StaticDocumentBytes.Load(path);
        var expected = "\"" + Convert.ToHexStringLower(SHA256.HashData(body)) + "\"";
        await Assert.That(payload.ETag).IsEqualTo(expected);
        await Assert.That(payload.Body.ToArray()).IsEquivalentTo(body);
    }

    [Test]
    public async Task NoneMatch_HonorsStarAndExactTag()
    {
        await Assert.That(StaticDocumentBytes.NoneMatch(null, "\"abc\"")).IsFalse();
        await Assert.That(StaticDocumentBytes.NoneMatch("*", "\"abc\"")).IsTrue();
        await Assert.That(StaticDocumentBytes.NoneMatch("\"abc\"", "\"abc\"")).IsTrue();
        await Assert.That(StaticDocumentBytes.NoneMatch("\"zzz\", \"abc\"", "\"abc\"")).IsTrue();
        await Assert.That(StaticDocumentBytes.NoneMatch("\"zzz\"", "\"abc\"")).IsFalse();
    }
}
