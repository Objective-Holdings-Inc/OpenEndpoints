// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Extensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// Deterministic allocation gates (S11): they count bytes on the calling thread, so they hold on
/// any runner, busy or not. Timing is not gated here (see benchmarks/).
/// </summary>
public sealed class AllocationGateTests
{
    private const int REQUESTS = 1_000;

    [Test]
    public async Task Serving_the_static_document_does_not_copy_it_per_request()
    {
        var small = PerRequest(new byte[1024]);
        var large = PerRequest(new byte[1024 * 1024]);

        // The body is written from the bytes held since mapping: a per-request copy of a 1 MiB
        // document would add about 1 MiB. What remains is the test context's header dictionary,
        // which formats Content-Length as a string (seven digits instead of four: 8 bytes more);
        // Kestrel keeps it as a number. Measured 112 and 120 bytes per request on 2026-12-06.
        await Assert.That(large - small).IsLessThanOrEqualTo(16);
        await Assert.That(small).IsLessThanOrEqualTo(128);
    }

    [Test]
    public async Task Answering_304_allocates_nothing_that_grows_with_the_document()
    {
        var small = PerRequest(new byte[1024], notModified: true);
        var large = PerRequest(new byte[1024 * 1024], notModified: true);

        await Assert.That(large).IsEqualTo(small);
    }

    private static long PerRequest(byte[] document, bool notModified = false)
    {
        var handler = Handler(document);
        var context = new DefaultHttpContext();
        context.Response.Body = Stream.Null;
        if (notModified)
        {
            context.Request.Headers.IfNoneMatch = StaticDocumentBytes.FromUtf8(document).ETag;
        }

        for (var i = 0; i < REQUESTS; i++)
        {
            handler(context).GetAwaiter().GetResult();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < REQUESTS; i++)
        {
            handler(context).GetAwaiter().GetResult();
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / REQUESTS;
    }

    private static RequestDelegate Handler(byte[] document)
    {
        var app = WebApplication.CreateSlimBuilder().Build();
        app.MapOpenEndpointsDocument("/openapi.json", document);
        return ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(static s => s.Endpoints)
            .OfType<RouteEndpoint>()
            .Single()
            .RequestDelegate!;
    }
}
