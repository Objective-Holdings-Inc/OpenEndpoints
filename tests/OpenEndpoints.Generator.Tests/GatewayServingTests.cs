// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using System.Security.Cryptography;
using Sample.Gateway;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// S10 (D6): the gateway sample serves the document merged at compile time from its assembly,
/// byte-identical to the file the merge wrote, with an ETag and 304; no service runs and nothing is
/// fetched.
/// </summary>
public sealed class GatewayServingTests
{
    [Test]
    public async Task EmbeddedDocumentIsServedWithoutGeneration(CancellationToken cancellationToken)
    {
        var file = await File.ReadAllBytesAsync(
            Path.Combine(RepoRoot.Path, "samples", "Sample.Gateway", "wwwroot", "openapi.json"),
            cancellationToken
        );
        await using var app = GatewayApp.Create(["--urls", "http://127.0.0.1:0"]);
        await app.StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var first = await client.GetAsync(GatewayApp.DOCUMENT_PATH, cancellationToken);
        var served = await first.Content.ReadAsByteArrayAsync(cancellationToken);

        await Assert.That(first.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert
            .That(SHA256.HashData(served).AsSpan().SequenceEqual(SHA256.HashData(file)))
            .IsTrue();
        await Assert.That(first.Headers.ETag).IsNotNull();

        using var again = new HttpRequestMessage(HttpMethod.Get, GatewayApp.DOCUMENT_PATH);
        again.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await client.SendAsync(again, cancellationToken);
        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NotModified);
        await app.StopAsync(cancellationToken);
    }
}
