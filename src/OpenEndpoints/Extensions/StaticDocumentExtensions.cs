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
        endpoints.MapGet(pattern, async context =>
        {
            var document = StaticDocumentBytes.Load(fullPath);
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
        });
        return endpoints;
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
        var body = File.ReadAllBytes(filePath);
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
