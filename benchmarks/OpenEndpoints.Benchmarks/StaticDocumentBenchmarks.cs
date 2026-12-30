// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using BenchmarkDotNet.Attributes;
using OpenEndpoints.Extensions;

namespace OpenEndpoints.Benchmarks;

[MemoryDiagnoser]
public class StaticDocumentBenchmarks
{
    private RequestDelegate _handler = static _ => Task.CompletedTask;
    private DefaultHttpContext _okContext = new();
    private DefaultHttpContext _notModifiedContext = new();

    [Params(1024, 65_536)]
    public int DocumentBytes { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var payload = BenchmarkFixtures.CreateStaticDocumentPayload(DocumentBytes);
        _handler = BenchmarkFixtures.CreateStaticDocumentHandler(payload);

        _okContext = new DefaultHttpContext();
        _okContext.Response.Body = Stream.Null;

        _notModifiedContext = new DefaultHttpContext();
        _notModifiedContext.Response.Body = Stream.Null;
        _notModifiedContext.Request.Headers.IfNoneMatch = StaticDocumentBytes
            .FromUtf8(payload)
            .ETag;
    }

    [Benchmark(Description = "Static document 200 OK")]
    public Task ServeOkAsync() => _handler(_okContext);

    [Benchmark(Description = "Static document 304 Not Modified")]
    public Task ServeNotModifiedAsync() => _handler(_notModifiedContext);
}
