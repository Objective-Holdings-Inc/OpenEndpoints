// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using OpenEndpoints.Extensions;
using OpenEndpoints.Merge;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// Deterministic allocation tests for static document serving and small-fixture merging.
/// Counts calling-thread bytes after warmup so results hold on any runner regardless of host load.
/// </summary>
public sealed class StaticDocumentAllocationTests
{
    private const int WARMUP_REQUESTS = 1_000;
    private const int MEASURED_REQUESTS = 2_000;
    private const long MAX_SMALL_MERGE_BYTES = 512 * 1024;

#if DEBUG
    // Debug builds emit async Task state machines as reference types (~80 B per ServeAsync call).
    private const long MAX_STATIC_SERVE_BYTES_PER_REQUEST = 128;
#else
    // Release builds emit ServeAsync's async Task state machine as a struct; synchronous completion
    // with Kestrel-style numeric ContentLength headers allocates zero bytes per request.
    private const long MAX_STATIC_SERVE_BYTES_PER_REQUEST = 0;
#endif

    [Test]
    [NotInParallel]
    public async Task Serving_static_document_utf8_allocates_zero_bytes_after_warmup(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var smallPayload = CreatePayload(1024);
        var largePayload = CreatePayload(65_536);

        var small = MeasureStaticServe(
            MapUtf8DocumentHandler(smallPayload),
            smallPayload.Length,
            StaticDocumentBytes.FromUtf8(smallPayload).ETag
        );
        var large = MeasureStaticServe(
            MapUtf8DocumentHandler(largePayload),
            largePayload.Length,
            StaticDocumentBytes.FromUtf8(largePayload).ETag
        );

        await Assert.That(small.BytesPerRequest).IsGreaterThanOrEqualTo(0);
        await Assert
            .That(small.BytesPerRequest)
            .IsLessThanOrEqualTo(MAX_STATIC_SERVE_BYTES_PER_REQUEST);
        await Assert.That(large.BytesPerRequest).IsEqualTo(small.BytesPerRequest);
        await Assert
            .That(small.TotalBytesWritten)
            .IsEqualTo((long)smallPayload.Length * MEASURED_REQUESTS);
        await Assert
            .That(large.TotalBytesWritten)
            .IsEqualTo((long)largePayload.Length * MEASURED_REQUESTS);
    }

    [Test]
    [NotInParallel]
    public async Task Serving_static_document_text_allocates_zero_bytes_after_warmup(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var json =
            """{"openapi":"3.2.0","info":{"title":"Static","version":"1.0.0"},"paths":{"/ping":{"get":{"operationId":"Ping","responses":{"200":{"description":"ok"}}}}}}""";
        var utf8Length = Encoding.UTF8.GetByteCount(json);
        var expectedETag = StaticDocumentBytes.FromText(json).ETag;

        var result = MeasureStaticServe(
            MapTextDocumentHandler(json),
            utf8Length,
            expectedETag
        );

        await Assert.That(result.BytesPerRequest).IsGreaterThanOrEqualTo(0);
        await Assert
            .That(result.BytesPerRequest)
            .IsLessThanOrEqualTo(MAX_STATIC_SERVE_BYTES_PER_REQUEST);
        await Assert
            .That(result.TotalBytesWritten)
            .IsEqualTo((long)utf8Length * MEASURED_REQUESTS);
    }

    [Test]
    [NotInParallel]
    public async Task Static_document_none_match_absent_header_allocates_zero_bytes(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var etag = StaticDocumentBytes.FromText("""{"ok":true}""").ETag;
        var matched = false;

        for (var i = 0; i < WARMUP_REQUESTS; i++)
        {
            matched |= StaticDocumentBytes.NoneMatch(null, etag);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MEASURED_REQUESTS; i++)
        {
            matched |= StaticDocumentBytes.NoneMatch(null, etag);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(matched).IsFalse();
        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    [NotInParallel]
    public async Task Merging_small_deterministic_fixture_has_deterministic_bounded_allocations(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var inputs = CreateSmallMergeFixture();
        var engine = new MergeEngine(
            new MergeOptions { Title = "Small Fixture API", Version = "1.0.0" }
        );

        // Drain any background Gen2 GC before warming shared runtime pools.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        GC.WaitForPendingFinalizers();

        var warmup = engine.Merge(inputs);
        await Assert.That(warmup.Succeeded).IsTrue();

        var first = MeasureMerge(engine, inputs);
        var second = MeasureMerge(engine, inputs);

        await Assert.That(first.RouteCount).IsEqualTo(2);
        await Assert.That(second.RouteCount).IsEqualTo(2);
        await Assert.That(second.AllocatedBytes).IsEqualTo(first.AllocatedBytes);
        await Assert.That(first.AllocatedBytes).IsGreaterThan(0);
        await Assert.That(first.AllocatedBytes).IsLessThanOrEqualTo(MAX_SMALL_MERGE_BYTES);
    }

    private static ServeMeasurement MeasureStaticServe(
        RequestDelegate handler,
        int expectedContentLength,
        string expectedETag
    )
    {
        var requestHeaders = new KestrelLikeHeaderDictionary();
        var responseHeaders = new KestrelLikeHeaderDictionary();
        var bodyStream = new CountingNullStream();

        var context = new DefaultHttpContext();
        context.Features.Get<IHttpRequestFeature>()!.Headers = requestHeaders;
        context.Features.Get<IHttpResponseFeature>()!.Headers = responseHeaders;
        context.Response.Body = bodyStream;

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        GC.WaitForPendingFinalizers();

        for (var i = 0; i < WARMUP_REQUESTS; i++)
        {
            var task = handler(context);
            if (!task.IsCompleted)
            {
                throw new InvalidOperationException(
                    "Expected synchronous completion while measuring current-thread allocations."
                );
            }

            task.GetAwaiter().GetResult();
        }

        bodyStream.Reset();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MEASURED_REQUESTS; i++)
        {
            var task = handler(context);
            if (!task.IsCompleted)
            {
                throw new InvalidOperationException(
                    "Expected synchronous completion while measuring current-thread allocations."
                );
            }

            task.GetAwaiter().GetResult();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        if (context.Response.StatusCode != StatusCodes.Status200OK)
        {
            throw new InvalidOperationException(
                $"Expected HTTP 200 OK, got {context.Response.StatusCode}."
            );
        }

        if (responseHeaders.ContentLength != expectedContentLength)
        {
            throw new InvalidOperationException(
                $"Expected Content-Length {expectedContentLength}, got {responseHeaders.ContentLength}."
            );
        }

        if (!string.Equals(responseHeaders.ETagValue, expectedETag, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Expected ETag {expectedETag}, got {responseHeaders.ETagValue}."
            );
        }

        if (
            !string.Equals(
                responseHeaders.CacheControlValue,
                "no-cache",
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Expected Cache-Control 'no-cache', got {responseHeaders.CacheControlValue}."
            );
        }

        return new ServeMeasurement(allocated / MEASURED_REQUESTS, bodyStream.BytesWritten);
    }

    private static MergeMeasurement MeasureMerge(MergeEngine engine, MergeInput[] inputs)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = engine.Merge(inputs);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        if (!result.Succeeded || result.OpenApi is null || result.RouteTable is null)
        {
            throw new InvalidOperationException("Small deterministic merge fixture failed.");
        }

        return new MergeMeasurement(allocated, result.RouteTable.Routes.Count);
    }

    private static RequestDelegate MapUtf8DocumentHandler(byte[] document)
    {
        var app = WebApplication.CreateSlimBuilder().Build();
        app.MapOpenEndpointsDocument("/openapi.json", document.AsSpan());
        return ExtractSingleHandler(app);
    }

    private static RequestDelegate MapTextDocumentHandler(string json)
    {
        var app = WebApplication.CreateSlimBuilder().Build();
        app.MapOpenEndpointsDocument("/openapi.json", json);
        return ExtractSingleHandler(app);
    }

    private static RequestDelegate ExtractSingleHandler(WebApplication app) =>
        ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(static source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single()
            .RequestDelegate!;

    private static byte[] CreatePayload(int approximateBytes)
    {
        var builder = new StringBuilder(Math.Max(approximateBytes + 64, 128));
        builder.Append(
            """{"openapi":"3.2.0","info":{"title":"AllocTest","version":"1.0.0"},"paths":{},"x-pad":"""
        );
        builder.Append('"');
        var padLength = Math.Max(0, approximateBytes - builder.Length - 2);
        builder.Append('x', padLength);
        builder.Append("\"}");
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static MergeInput[] CreateSmallMergeFixture() =>
        [
            new MergeInput
            {
                ServiceId = "orders",
                Kind = "openapi",
                Order = 0,
                Document = JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "orders", "version": "1.0.0" },
                      "paths": {
                        "/items": {
                          "get": {
                            "operationId": "GetOrders",
                            "responses": {
                              "200": {
                                "description": "ok",
                                "content": {
                                  "application/json": {
                                    "schema": { "$ref": "#/components/schemas/OrderItem" }
                                  }
                                }
                              }
                            }
                          }
                        }
                      },
                      "components": {
                        "schemas": {
                          "OrderItem": {
                            "type": "object",
                            "properties": {
                              "id": { "type": "string", "format": "uuid" }
                            }
                          }
                        }
                      }
                    }
                    """
                )!,
            },
            new MergeInput
            {
                ServiceId = "inventory",
                Kind = "openapi",
                Order = 1,
                Document = JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "inventory", "version": "1.0.0" },
                      "paths": {
                        "/stock": {
                          "get": {
                            "operationId": "GetStock",
                            "responses": {
                              "200": {
                                "description": "ok",
                                "content": {
                                  "application/json": {
                                    "schema": { "$ref": "#/components/schemas/StockItem" }
                                  }
                                }
                              }
                            }
                          }
                        }
                      },
                      "components": {
                        "schemas": {
                          "StockItem": {
                            "type": "object",
                            "properties": {
                              "sku": { "type": "string" }
                            }
                          }
                        }
                      }
                    }
                    """
                )!,
            },
        ];

    private readonly record struct ServeMeasurement(long BytesPerRequest, long TotalBytesWritten);

    private readonly record struct MergeMeasurement(long AllocatedBytes, int RouteCount);

    /// <summary>
    /// Minimal <see cref="IHeaderDictionary"/> modeling Kestrel's numeric
    /// <see cref="ContentLength"/> storage so static-document handler allocations are isolated
    /// from <see cref="HeaderDictionary"/>'s per-call string formatting of Content-Length.
    /// </summary>
    private sealed class KestrelLikeHeaderDictionary : IHeaderDictionary
    {
        private StringValues _contentType;
        private StringValues _etag;
        private StringValues _cacheControl;
        private StringValues _ifNoneMatch;

        internal StringValues ETagValue => _etag;

        internal StringValues CacheControlValue => _cacheControl;

        public long? ContentLength { get; set; }

        public StringValues this[string key]
        {
            get => TryGetValue(key, out var value) ? value : StringValues.Empty;
            set
            {
                if (string.Equals(key, HeaderNames.ContentType, StringComparison.OrdinalIgnoreCase))
                {
                    _contentType = value;
                }
                else if (string.Equals(key, HeaderNames.ETag, StringComparison.OrdinalIgnoreCase))
                {
                    _etag = value;
                }
                else if (
                    string.Equals(
                        key,
                        HeaderNames.CacheControl,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    _cacheControl = value;
                }
                else if (
                    string.Equals(
                        key,
                        HeaderNames.IfNoneMatch,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    _ifNoneMatch = value;
                }
            }
        }

        public ICollection<string> Keys => Array.Empty<string>();

        public ICollection<StringValues> Values => Array.Empty<StringValues>();

        public int Count => 0;

        public bool IsReadOnly => false;

        public void Add(string key, StringValues value) => this[key] = value;

        public void Add(KeyValuePair<string, StringValues> item) => this[item.Key] = item.Value;

        public void Clear()
        {
            _contentType = default;
            _etag = default;
            _cacheControl = default;
            _ifNoneMatch = default;
            ContentLength = null;
        }

        public bool Contains(KeyValuePair<string, StringValues> item) =>
            TryGetValue(item.Key, out var value) && value == item.Value;

        public bool ContainsKey(string key) => TryGetValue(key, out _);

        public void CopyTo(KeyValuePair<string, StringValues>[] array, int arrayIndex)
        {
            _ = array;
            _ = arrayIndex;
        }

        public IEnumerator<KeyValuePair<string, StringValues>> GetEnumerator() =>
            Enumerable.Empty<KeyValuePair<string, StringValues>>().GetEnumerator();

        public bool Remove(string key)
        {
            this[key] = StringValues.Empty;
            return true;
        }

        public bool Remove(KeyValuePair<string, StringValues> item) => Remove(item.Key);

        public bool TryGetValue(string key, out StringValues value)
        {
            if (string.Equals(key, HeaderNames.ContentType, StringComparison.OrdinalIgnoreCase))
            {
                value = _contentType;
                return !StringValues.IsNullOrEmpty(value);
            }

            if (string.Equals(key, HeaderNames.ETag, StringComparison.OrdinalIgnoreCase))
            {
                value = _etag;
                return !StringValues.IsNullOrEmpty(value);
            }

            if (string.Equals(key, HeaderNames.CacheControl, StringComparison.OrdinalIgnoreCase))
            {
                value = _cacheControl;
                return !StringValues.IsNullOrEmpty(value);
            }

            if (string.Equals(key, HeaderNames.IfNoneMatch, StringComparison.OrdinalIgnoreCase))
            {
                value = _ifNoneMatch;
                return !StringValues.IsNullOrEmpty(value);
            }

            value = default;
            return false;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CountingNullStream : Stream
    {
        public long BytesWritten { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public void Reset() => BytesWritten = 0;

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => 0;

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => BytesWritten += count;

        public override void Write(ReadOnlySpan<byte> buffer) => BytesWritten += buffer.Length;

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            _ = cancellationToken;
            BytesWritten += buffer.Length;
            return ValueTask.CompletedTask;
        }

        public override Task WriteAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        )
        {
            _ = cancellationToken;
            BytesWritten += count;
            return Task.CompletedTask;
        }
    }
}
