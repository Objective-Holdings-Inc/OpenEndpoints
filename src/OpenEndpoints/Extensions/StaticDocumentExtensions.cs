// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace OpenEndpoints.Extensions;

public static class StaticDocumentExtensions
{
    public const string JsonContentType = "application/json; charset=utf-8";

    public static IEndpointRouteBuilder MapOpenEndpointsDocumentFile(
        this IEndpointRouteBuilder endpoints,
        string pattern,
        string filePath
    )
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var fullPath = Path.GetFullPath(filePath);
        endpoints.MapGet(pattern, context =>
            ServeAsync(context, StaticDocumentBytes.Load(fullPath))
        );
        return endpoints;
    }

    /// <summary>
    /// Serves a document held in the assembly (the generated <c>OpenEndpointsDocument.Json</c>):
    /// encoded and hashed once, then the same bytes with a strong ETag and 304 for a matching
    /// <c>If-None-Match</c>. Nothing is generated or read from disk at run time.
    /// </summary>
    public static IEndpointRouteBuilder MapOpenEndpointsDocument(
        this IEndpointRouteBuilder endpoints,
        string pattern,
        string json
    )
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        ArgumentNullException.ThrowIfNull(json);
        var document = StaticDocumentBytes.FromText(json);
        endpoints.MapGet(pattern, context => ServeAsync(context, document));
        return endpoints;
    }

    /// <summary>
    /// Serves a document held in the assembly as UTF-8 (the generated
    /// <c>OpenEndpointsMergedDocument.Utf8</c> of a gateway): the same bytes, a strong ETag and 304
    /// for a matching <c>If-None-Match</c>. Nothing is generated, fetched or read from disk.
    /// </summary>
    public static IEndpointRouteBuilder MapOpenEndpointsDocument(
        this IEndpointRouteBuilder endpoints,
        string pattern,
        ReadOnlySpan<byte> utf8
    )
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        var document = StaticDocumentBytes.FromUtf8(utf8);
        endpoints.MapGet(pattern, context => ServeAsync(context, document));
        return endpoints;
    }

    private static async Task ServeAsync(HttpContext context, StaticDocumentPayload document)
    {
        if (StaticDocumentBytes.NoneMatch(context.Request.Headers.IfNoneMatch, document.ETag))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            context.Response.Headers.ETag = document.ETag;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = JsonContentType;
        context.Response.ContentLength = document.Body.Length;
        context.Response.Headers.ETag = document.ETag;
        context.Response.Headers.CacheControl = "no-cache";
        await context.Response.Body.WriteAsync(document.Body, context.RequestAborted);
    }
}

public readonly struct StaticDocumentPayload
{
    public StaticDocumentPayload(ReadOnlyMemory<byte> body, string etag)
    {
        Body = body;
        ETag = etag;
    }

    public ReadOnlyMemory<byte> Body { get; }

    public string ETag { get; }
}

public static class StaticDocumentBytes
{
    public static StaticDocumentPayload Load(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return Of(File.ReadAllBytes(filePath));
    }

    /// <summary>The UTF-8 bytes of <paramref name="json"/> and their strong ETag.</summary>
    public static StaticDocumentPayload FromText(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Of(System.Text.Encoding.UTF8.GetBytes(json));
    }

    /// <summary>A copy of <paramref name="utf8"/> and its strong ETag.</summary>
    public static StaticDocumentPayload FromUtf8(ReadOnlySpan<byte> utf8) => Of(utf8.ToArray());

    private static StaticDocumentPayload Of(byte[] body)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(body));
        return new StaticDocumentPayload(body, "\"" + hash + "\"");
    }

    public static bool NoneMatch(string? ifNoneMatch, string etag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(etag);
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
        {
            return false;
        }

        foreach (var token in ifNoneMatch.Split(',', StringSplitOptions.TrimEntries))
        {
            if (token == "*" || string.Equals(token, etag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
