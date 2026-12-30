// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.AspNetCore.Routing.Patterns;

namespace OpenEndpoints.Runtime;

/// <summary>Marks a route registered by OpenEndpoints, a 405 route included: its raw path is checked.</summary>
internal sealed class OpenEndpointsRouteMetadata;

/// <summary>
/// Enforces OT-SES-800 raw-path literal matching and dot-segment rejection for OpenEndpoints
/// routes inside ASP.NET Core's own routing pipeline (via <see cref="IEndpointSelectorPolicy"/>),
/// leaving host checks (<c>RequireHost</c>), constraints, <c>IRequestSizeLimitMetadata</c>,
/// <c>PathBase</c>, branch middleware, route-value decoding, and non-OpenEndpoints endpoints intact.
/// </summary>
internal sealed class OpenEndpointsRawPathPolicy : MatcherPolicy, IEndpointSelectorPolicy
{
    public override int Order => -1002;

    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints)
    {
        for (var i = 0; i < endpoints.Count; i++)
        {
            if (endpoints[i].Metadata.GetMetadata<OpenEndpointsRouteMetadata>() is not null)
            {
                return true;
            }
        }

        return false;
    }

    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(candidates);

        if (string.IsNullOrEmpty(httpContext.Features.Get<IHttpRequestFeature>()?.RawTarget))
        {
            // The server gives no raw target (an in-memory test server), so there is nothing to compare
            // and routing's own match stands. Kestrel always sets one.
            return Task.CompletedTask;
        }

        var rawPath = RestRouteMatcher.TryRawPath(httpContext);
        var hasDot = rawPath is not null && RestRouteMatcher.HasDotSegment(rawPath);
        if (rawPath is not null && !hasDot)
        {
            rawPath = RestRouteMatcher.StripPathBase(
                rawPath,
                httpContext.Request.PathBase,
                httpContext.Request.Path
            );
        }

        string[]? rawSegments =
            rawPath is not null && !hasDot ? RestRouteMatcher.SplitRequestSegments(rawPath) : null;

        for (var i = 0; i < candidates.Count; i++)
        {
            if (!candidates.IsValidCandidate(i))
            {
                continue;
            }

            var endpoint = candidates[i].Endpoint;
            if (endpoint.Metadata.GetMetadata<OpenEndpointsRouteMetadata>() is null)
            {
                continue;
            }

            if (rawPath is null || hasDot)
            {
                candidates.SetValidity(i, false);
                continue;
            }

            if (endpoint is not RouteEndpoint route)
            {
                continue;
            }

            if (
                !RestRouteMatcher.RoutePatternMatchesRaw(
                    route.RoutePattern,
                    rawSegments!,
                    candidates[i].Values ?? new RouteValueDictionary()
                )
            )
            {
                candidates.SetValidity(i, false);
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Helpers for raw-path matching (<see cref="OpenEndpointsRawPathPolicy"/>) and the 405
/// <c>not-allowed</c> problem response of the 405 routes (<see cref="NotAllowedPolicy"/>).
/// </summary>
internal static class RestRouteMatcher
{
    private const string PROBLEM_JSON = "application/problem+json";

    private static readonly byte[] NotAllowedProblem =
        """{"type":"https://opentransport.dev/problems/not-allowed","title":"not-allowed","status":405}"""u8.ToArray();

    /// <summary>
    /// Extracts the raw path from <see cref="IHttpRequestFeature.RawTarget"/> without
    /// percent-decoding (supporting origin-form and RFC 9112 section 3.2.2 absolute-form targets).
    /// Returns <see langword="null"/> when the target holds no path that can be compared.
    /// </summary>
    internal static string? TryRawPath(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rawTarget = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (string.IsNullOrEmpty(rawTarget))
        {
            return null;
        }

        var path = rawTarget;
        var isAbsolute = path[0] != '/';
        if (isAbsolute)
        {
            // RFC 9112 section 3.2.2 absolute-form target: scheme://authority/path?query
            var schemeEnd = path.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
            {
                return null;
            }

            var authorityStart = schemeEnd + 3;
            var slash = path.IndexOf('/', authorityStart, StringComparison.Ordinal);
            var queryInAuth = path.IndexOf('?', authorityStart, StringComparison.Ordinal);
            var fragInAuth = path.IndexOf('#', authorityStart, StringComparison.Ordinal);
            var delim = path.Length;
            if (slash >= 0 && slash < delim)
            {
                delim = slash;
            }

            if (queryInAuth >= 0 && queryInAuth < delim)
            {
                delim = queryInAuth;
            }

            if (fragInAuth >= 0 && fragInAuth < delim)
            {
                delim = fragInAuth;
            }

            if (delim >= path.Length || path[delim] != '/')
            {
                return "/";
            }

            path = path[delim..];
        }

        // For absolute-form targets, Kestrel takes Uri.AbsolutePath which strips both '?query' and
        // '#fragment'. Origin-form targets keep '#'.
        var query = path.IndexOf('?', StringComparison.Ordinal);
        if (isAbsolute)
        {
            var fragment = path.IndexOf('#', StringComparison.Ordinal);
            if (fragment >= 0 && (query < 0 || fragment < query))
            {
                query = fragment;
            }
        }

        path = query < 0 ? path : path[..query];

        // System.Uri normalizes '\' to '/' for http/https absolute-form targets, which can hide
        // dot segments such as http://host/v1/open/x\..\keys from HasDotSegment. Check only the
        // path portion (after stripping '?query'/'#fragment') so backslashes in the query stay allowed.
        if (isAbsolute && path.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        return path;
    }

    /// <summary>
    /// Strips the portion of <paramref name="pathBase"/> present in <paramref name="rawPath"/>
    /// segment by segment, decoding only the base segments so an encoded base such as
    /// <c>/my%20app/v1/items</c> matches decoded <c>PathBase</c> <c>/my app</c> without decoding
    /// the remainder of the path. Handles <c>X-Forwarded-Prefix</c> alone or combined with
    /// <c>UsePathBase</c>/<c>Map</c> (including an empty <paramref name="requestPath"/>, counted as
    /// zero slashes) by stripping the first <c>n</c> raw segments
    /// (<c>n = slashes(rawPath) - slashes(requestPath)</c>) when they equal the last <c>n</c>
    /// segments of <paramref name="pathBase"/>.
    /// </summary>
    internal static string StripPathBase(
        string rawPath,
        PathString pathBase,
        PathString requestPath
    )
    {
        var baseValue = pathBase.Value;
        if (string.IsNullOrEmpty(baseValue) || baseValue == "/")
        {
            return rawPath;
        }

        if (rawPath.Length == 0 || rawPath[0] != '/')
        {
            return rawPath;
        }

        var baseSegments = SplitRequestSegments(baseValue);
        var rawSegments = SplitRequestSegments(rawPath);
        var stripCount = CountSlashes(rawPath) - CountSlashes(requestPath.Value ?? string.Empty);
        if (stripCount <= 0 || stripCount > baseSegments.Length || stripCount > rawSegments.Length)
        {
            return rawPath;
        }

        var baseOffset = baseSegments.Length - stripCount;
        for (var i = 0; i < stripCount; i++)
        {
            var decoded = DecodePathSegment(rawSegments[i]);
            if (!string.Equals(decoded, baseSegments[baseOffset + i], StringComparison.Ordinal))
            {
                return rawPath;
            }
        }

        if (rawSegments.Length == stripCount)
        {
            return "/";
        }

        return "/" + string.Join('/', rawSegments, stripCount, rawSegments.Length - stripCount);
    }

    /// <summary>
    /// Whether any segment of <paramref name="rawPath"/> equals <c>.</c> or <c>..</c> after
    /// decoding <c>%2e</c> / <c>%2E</c> (preventing dot-segment divergence between raw target and
    /// Kestrel's normalized <c>Request.Path</c>).
    /// </summary>
    internal static bool HasDotSegment(string rawPath)
    {
        foreach (var segment in SplitRequestSegments(rawPath))
        {
            if (segment is "." or "..")
            {
                return true;
            }

            if (segment.Length is 3 or 4 or 6 && segment.Contains('%', StringComparison.Ordinal))
            {
                var decoded = segment.Replace("%2e", ".", StringComparison.OrdinalIgnoreCase);
                if (decoded is "." or "..")
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Verifies that raw request segments match a parsed ASP.NET Core <see cref="RoutePattern"/>
    /// that routing already accepted: preserves empty segments and trailing slashes, matches literal
    /// and separator parts byte-for-byte in the raw segment (<c>pchar</c> raw, non-<c>pchar</c>
    /// ASCII except <c>%</c> raw or uppercase <c>%XX</c>, literal <c>%2F</c>/<c>%2f</c>, and
    /// canonical uppercase UTF-8 <c>%XX</c> for non-ASCII characters), and advances across composite
    /// parameters using the exact decoded values in <paramref name="routeValues"/> (no searching
    /// and no backtracking).
    /// </summary>
    internal static bool RoutePatternMatchesRaw(
        RoutePattern pattern,
        string[] requestSegments,
        RouteValueDictionary routeValues
    )
    {
        var pathSegments = pattern.PathSegments;
        var hasCatchAll = false;
        var maxFixed = pathSegments.Count;
        var minRequired = pathSegments.Count;
        if (pathSegments.Count > 0)
        {
            var last = pathSegments[^1];
            if (
                last.Parts.Count == 1
                && last.Parts[0] is RoutePatternParameterPart { IsCatchAll: true }
            )
            {
                hasCatchAll = true;
                maxFixed = pathSegments.Count - 1;
                minRequired = maxFixed;
            }
            else
            {
                while (minRequired > 0 && IsOptionalSegment(pathSegments[minRequired - 1]))
                {
                    minRequired--;
                }
            }
        }

        if (requestSegments.Length < minRequired)
        {
            return false;
        }

        if (!hasCatchAll && requestSegments.Length > maxFixed)
        {
            return false;
        }

        var count = Math.Min(maxFixed, requestSegments.Length);
        for (var i = 0; i < count; i++)
        {
            if (!SegmentMatchesRaw(pathSegments[i], requestSegments[i], routeValues))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsOptionalSegment(RoutePatternPathSegment segment) =>
        segment.Parts.Count == 1
        && segment.Parts[0] is RoutePatternParameterPart parameter
        && (parameter.IsOptional || parameter.Default is not null);

    private static bool SegmentMatchesRaw(
        RoutePatternPathSegment segment,
        string raw,
        RouteValueDictionary routeValues
    )
    {
        if (segment.Parts.Count == 1 && segment.Parts[0] is RoutePatternLiteralPart singleLiteral)
        {
            var rawPos = 0;
            var decPos = 0;
            return MatchLiteralAt(singleLiteral.Content, raw, ref rawPos, ref decPos)
                && rawPos == raw.Length;
        }

        if (segment.Parts.Count == 1 && segment.Parts[0] is RoutePatternParameterPart)
        {
            return raw.Length > 0;
        }

        return MatchCompositeWithRouteValues(segment.Parts, raw, routeValues);
    }

    // Walks a composite segment left-to-right using routing's own decoded parameter values to
    // locate every literal/separator boundary in O(n) time with zero searching or backtracking.
    private static bool MatchCompositeWithRouteValues(
        IReadOnlyList<RoutePatternPart> parts,
        string raw,
        RouteValueDictionary routeValues
    )
    {
        DecodePathSegmentWithMap(raw, out var decoded, out var rawEndOffsets);
        if (MatchCompositeWalk(parts, parts.Count, raw, decoded, rawEndOffsets, routeValues))
        {
            return true;
        }

        // If the segment ends with (separator, optional/default parameter) and the candidate
        // omitted that parameter (or kept its default), try once without those last two parts.
        if (
            parts.Count >= 2
            && parts[^2] is RoutePatternSeparatorPart
            && parts[^1] is RoutePatternParameterPart trailingParam
            && (trailingParam.IsOptional || trailingParam.Default is not null)
            && OptionalValueOmittedOrDefault(trailingParam, routeValues)
        )
        {
            return MatchCompositeWalk(
                parts,
                parts.Count - 2,
                raw,
                decoded,
                rawEndOffsets,
                routeValues
            );
        }

        return false;
    }

    private static bool MatchCompositeWalk(
        IReadOnlyList<RoutePatternPart> parts,
        int partCount,
        string raw,
        string decoded,
        int[]? rawEndOffsets,
        RouteValueDictionary routeValues
    )
    {
        var rawPos = 0;
        var decPos = 0;

        for (var i = 0; i < partCount; i++)
        {
            switch (parts[i])
            {
                case RoutePatternLiteralPart literal:
                    if (!MatchLiteralAt(literal.Content, raw, ref rawPos, ref decPos))
                    {
                        return false;
                    }

                    break;

                case RoutePatternSeparatorPart separator:
                    if (!MatchLiteralAt(separator.Content, raw, ref rawPos, ref decPos))
                    {
                        return false;
                    }

                    break;

                case RoutePatternParameterPart parameter:
                    if (!routeValues.TryGetValue(parameter.Name, out var value) || value is null)
                    {
                        return false;
                    }

                    var expected = value.ToString();
                    if (
                        string.IsNullOrEmpty(expected)
                        || !decoded
                            .AsSpan(decPos)
                            .StartsWith(expected.AsSpan(), StringComparison.Ordinal)
                    )
                    {
                        return false;
                    }

                    decPos += expected.Length;
                    rawPos = rawEndOffsets is null ? decPos : rawEndOffsets[decPos];
                    break;

                default:
                    return false;
            }
        }

        return decPos == decoded.Length && rawPos == raw.Length;
    }

    private static bool OptionalValueOmittedOrDefault(
        RoutePatternParameterPart parameter,
        RouteValueDictionary routeValues
    )
    {
        if (!routeValues.TryGetValue(parameter.Name, out var value) || value is null)
        {
            return true;
        }

        return parameter.Default is not null
            && string.Equals(
                value.ToString(),
                parameter.Default.ToString(),
                StringComparison.Ordinal
            );
    }

    /// <summary>
    /// Decodes a raw path segment with Kestrel's <c>UrlDecoder</c> rule: percent escapes are
    /// decoded as UTF-8 bytes except <c>%2F</c> and <c>%2f</c>, which remain encoded verbatim.
    /// </summary>
    internal static string DecodePathSegment(string raw)
    {
        DecodePathSegmentWithMap(raw, out var decoded, out _);
        return decoded;
    }

    private static void DecodePathSegmentWithMap(
        string raw,
        out string decoded,
        out int[]? rawEndOffsets
    )
    {
        if (!raw.Contains('%', StringComparison.Ordinal))
        {
            decoded = raw;
            rawEndOffsets = null;
            return;
        }

        var builder = new System.Text.StringBuilder(raw.Length);
        var offsets = new List<int>(raw.Length + 1) { 0 };
        var pendingBytes = new List<byte>();
        var pendingStart = 0;

        void FlushBytes()
        {
            if (pendingBytes.Count == 0)
            {
                return;
            }

            var bytes = pendingBytes.ToArray();
            var byteIndex = 0;
            while (byteIndex < bytes.Length)
            {
                var status = System.Text.Rune.DecodeFromUtf8(
                    bytes.AsSpan(byteIndex),
                    out var rune,
                    out var bytesConsumed
                );
                if (status == System.Buffers.OperationStatus.Done)
                {
                    byteIndex += bytesConsumed;
                    var endOffset = pendingStart + (byteIndex * 3);
                    builder.Append(rune);
                    for (var u = 0; u < rune.Utf16SequenceLength; u++)
                    {
                        offsets.Add(endOffset);
                    }
                }
                else
                {
                    // Kestrel leaves invalid UTF-8 escapes verbatim (never U+FFFD).
                    var count = Math.Max(1, bytesConsumed);
                    for (var k = 0; k < count && byteIndex < bytes.Length; k++, byteIndex++)
                    {
                        var escapeStart = pendingStart + (byteIndex * 3);
                        for (var j = 0; j < 3; j++)
                        {
                            builder.Append(raw[escapeStart + j]);
                            offsets.Add(escapeStart + j + 1);
                        }
                    }
                }
            }

            pendingBytes.Clear();
        }

        var i = 0;
        while (i < raw.Length)
        {
            if (
                raw[i] == '%'
                && i + 2 < raw.Length
                && TryHexByte(raw[i + 1], raw[i + 2], out var b)
            )
            {
                if (b == '/')
                {
                    // Kestrel leaves %2F and %2f encoded so segment boundaries never shift.
                    FlushBytes();
                    for (var j = 0; j < 3; j++)
                    {
                        builder.Append(raw[i + j]);
                        offsets.Add(i + j + 1);
                    }

                    i += 3;
                    continue;
                }

                if (b < 0x80)
                {
                    FlushBytes();
                    builder.Append((char)b);
                    offsets.Add(i + 3);
                }
                else
                {
                    if (pendingBytes.Count == 0)
                    {
                        pendingStart = i;
                    }

                    pendingBytes.Add(b);
                }

                i += 3;
                continue;
            }

            FlushBytes();
            builder.Append(raw[i]);
            offsets.Add(i + 1);
            i++;
        }

        FlushBytes();

        decoded = builder.ToString();
        rawEndOffsets = [.. offsets];
    }

    private static int CountSlashes(string value)
    {
        var count = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '/')
            {
                count++;
            }
        }

        return count;
    }

    private static bool TryHexByte(char hi, char lo, out byte value)
    {
        var h = HexDigit(hi);
        var l = HexDigit(lo);
        if (h < 0 || l < 0)
        {
            value = 0;
            return false;
        }

        value = (byte)((h << 4) | l);
        return true;
    }

    private static int HexDigit(char c) =>
        c is >= '0' and <= '9' ? c - '0'
        : c is >= 'A' and <= 'F' ? c - 'A' + 10
        : c is >= 'a' and <= 'f' ? c - 'a' + 10
        : -1;

    /// <summary>
    /// Matches a template literal or separator byte-for-byte against <paramref name="raw"/> at
    /// <paramref name="rawPos"/>: <c>pchar</c> characters must appear raw (never percent-encoded),
    /// non-<c>pchar</c> ASCII characters except <c>%</c> accept raw or uppercase <c>%XX</c>,
    /// <c>%2F</c>/<c>%2f</c> stays literal, and all other characters require canonical uppercase
    /// UTF-8 <c>%XX</c>.
    /// </summary>
    private static bool MatchLiteralAt(string literal, string raw, ref int rawPos, ref int decPos)
    {
        const string HEX = "0123456789ABCDEF";
        Span<byte> utf8 = stackalloc byte[4];
        var i = 0;
        while (i < literal.Length)
        {
            var c = literal[i];
            if (
                c == '%'
                && i + 2 < literal.Length
                && literal[i + 1] == '2'
                && literal[i + 2] is 'F' or 'f'
            )
            {
                if (!raw.AsSpan(rawPos).StartsWith(literal.AsSpan(i, 3), StringComparison.Ordinal))
                {
                    return false;
                }

                rawPos += 3;
                decPos += 3;
                i += 3;
                continue;
            }

            if (IsRawPathSegmentChar(c))
            {
                if (rawPos >= raw.Length || raw[rawPos] != c)
                {
                    return false;
                }

                rawPos += 1;
                decPos += 1;
                i++;
                continue;
            }

            // Clients (System.Uri, browsers) may send non-pchar ASCII characters such as '[', ']',
            // '|', '^', '"' raw or uppercase percent-encoded; '%' itself must stay encoded.
            if (c < 0x80 && c != '%' && rawPos < raw.Length && raw[rawPos] == c)
            {
                rawPos += 1;
                decPos += 1;
                i++;
                continue;
            }

            var runeLen =
                char.IsHighSurrogate(c)
                && i + 1 < literal.Length
                && char.IsLowSurrogate(literal[i + 1])
                    ? 2
                    : 1;
            var byteCount = System.Text.Encoding.UTF8.GetBytes(literal.AsSpan(i, runeLen), utf8);
            for (var b = 0; b < byteCount; b++)
            {
                var value = utf8[b];
                if (
                    rawPos + 3 > raw.Length
                    || raw[rawPos] != '%'
                    || raw[rawPos + 1] != HEX[value >> 4]
                    || raw[rawPos + 2] != HEX[value & 0x0F]
                )
                {
                    return false;
                }

                rawPos += 3;
            }

            decPos += runeLen;
            i += runeLen;
        }

        return true;
    }

    private static bool IsRawPathSegmentChar(char c) =>
        (c >= 'A' && c <= 'Z')
        || (c >= 'a' && c <= 'z')
        || (c >= '0' && c <= '9')
        || c
            is '-'
                or '.'
                or '_'
                or '~'
                or '!'
                or '$'
                or '&'
                or '\''
                or '('
                or ')'
                or '*'
                or '+'
                or ','
                or ';'
                or '='
                or ':'
                or '@';

    internal static async Task WriteNotAllowedAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        context.Response.Headers.Append("Vary", "Origin");
        if (context.Request.Headers.ContainsKey("Authorization"))
        {
            context.Response.Headers.CacheControl = "no-store";
        }

        context.Response.Headers.Allow = context.Features.Get<AllowedMethods>()?.Value;
        context.Response.ContentType = PROBLEM_JSON;
        context.Response.ContentLength = NotAllowedProblem.Length;
        await context.Response.BodyWriter.WriteAsync(NotAllowedProblem, context.RequestAborted);
    }

    /// <summary>
    /// Splits a raw request path after stripping exactly one leading <c>'/'</c>, preserving all
    /// empty segments so <c>/items/</c>, <c>//items</c>, and <c>/items//</c> never collapse to
    /// <c>/items</c> (OT-SES-800).
    /// </summary>
    internal static string[] SplitRequestSegments(string path)
    {
        var span = path.AsSpan(1);
        if (span.IsEmpty)
        {
            return [];
        }

        var list = new List<string>();
        foreach (var range in span.Split('/'))
        {
            list.Add(span[range].ToString());
        }

        return [.. list];
    }
}
