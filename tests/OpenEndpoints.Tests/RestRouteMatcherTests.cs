// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Routing.Template;
using OpenEndpoints.Runtime;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class RestRouteMatcherTests
{
    private static bool MatchViaRoutingAndPolicy(
        string template,
        string rawPath,
        string? kestrelDecodedPath = null
    )
    {
        var pattern = RoutePatternFactory.Parse(template);
        var routeTemplate = new RouteTemplate(pattern);
        var matcher = new TemplateMatcher(routeTemplate, new RouteValueDictionary());
        var rawSegments = RestRouteMatcher.SplitRequestSegments(rawPath);
        var decodedPath =
            kestrelDecodedPath is not null ? new PathString(kestrelDecodedPath)
            : rawSegments.Length == 0 ? new PathString("/")
            : new PathString(
                "/" + string.Join('/', rawSegments.Select(RestRouteMatcher.DecodePathSegment))
            );
        var values = new RouteValueDictionary();
        if (!matcher.TryMatch(decodedPath, values))
        {
            return false;
        }

        return RestRouteMatcher.RoutePatternMatchesRaw(pattern, rawSegments, values);
    }

    [Test]
    [Arguments("/files/{name}.json", "/files/report.json", true)]
    [Arguments("/files/{name}.json", "/files/report.JSON", false)]
    [Arguments("/files/{name}.json", "/files/a.json.json", true)]
    [Arguments("/files/{name}.json", "/files/a%20b.json", true)]
    [Arguments("/files/{name}.json", "/files/a%2Fb.json", true)]
    [Arguments("/files/{name}.json", "/files/a%2fb.json", true)]
    [Arguments("/files/{name}.{ext?}", "/files/report.json", true)]
    [Arguments("/files/{name}.{ext?}", "/files/report", true)]
    [Arguments("/files/{name}.{ext?}", "/files/report.", false)]
    [Arguments("/files/{name}.{ext?}", "/files/a.b.", true)]
    [Arguments("/files/{name}.{ext?}", "/files/report..", true)]
    [Arguments("/files/{name}.{ext?}", "/files/a%2Fb", true)]
    [Arguments("/files/{name}.{ext?}", "/files/report%2Ejson", false)]
    [Arguments("/files/{a}x{b}", "/files/1x2X3", false)]
    [Arguments("/v1/A{id}", "/v1/A%C3%A9", true)]
    [Arguments("/v1/{a}2{b}", "/v1/x2%20y", true)]
    [Arguments("/v1/c{id}", "/v1/cab%2cd", true)]
    [Arguments("/v1/café", "/v1/caf%C3%A9", true)]
    [Arguments("/v1/café", "/v1/caf%c3%a9", false)]
    [Arguments("/v1/my items", "/v1/my%20items", true)]
    [Arguments("/v1/my items", "/v1/my%20ITEMS", false)]
    [Arguments("/v1/a[b]", "/v1/a[b]", true)]
    [Arguments("/v1/a[b]", "/v1/a%5Bb%5D", true)]
    [Arguments("/v1/a|b", "/v1/a|b", true)]
    [Arguments("/v1/a|b", "/v1/a%7Cb", true)]
    [Arguments("/v1/a%2Fb", "/v1/a%2Fb", true)]
    [Arguments("~/a/{y}", "/a/value", true)]
    [Arguments("/files/{*path}", "/files/a/b", true)]
    [Arguments("/files/{*path}", "/files", true)]
    [Arguments("/items/{id?}", "/items", true)]
    [Arguments("/items/{id?}", "/items/42", true)]
    [Arguments("/items/summary", "/items/summary", true)]
    [Arguments("/items/summary", "/items/Summary", false)]
    [Arguments("/items/summary", "/items/%73ummary", false)]
    [Arguments("/items/summary", "/items/summary/", false)]
    public async Task RoutePatternMatchesRaw_agrees_with_TemplateMatcher_and_enforces_strict_literals(
        string template,
        string rawPath,
        bool expected
    )
    {
        await Assert.That(MatchViaRoutingAndPolicy(template, rawPath)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("/files/{name}.json", "/files/caf%E9.json", "/files/caf%E9.json", true)]
    [Arguments("/files/{name}.json", "/files/%C3.json", "/files/%C3.json", true)]
    [Arguments("/files/{name}.json", "/files/%C0%AF.json", "/files/%C0%AF.json", true)]
    [Arguments("/v1/{a}日{b}", "/v1/%E6%9C%AC%E6%97%A5y", "/v1/本日y", true)]
    [Arguments("/v1/{a}😀{b}", "/v1/x%F0%9F%98%80z", "/v1/x😀z", true)]
    [Arguments("/v1/{a}😀{b}", "/v1/%F0%9F%98%81%F0%9F%98%80z", "/v1/😁😀z", true)]
    public async Task RoutePatternMatchesRaw_matches_kestrel_decoded_utf8_and_invalid_escapes(
        string template,
        string rawPath,
        string kestrelDecodedPath,
        bool expected
    )
    {
        await Assert
            .That(MatchViaRoutingAndPolicy(template, rawPath, kestrelDecodedPath))
            .IsEqualTo(expected);
    }

    [Test]
    public async Task RoutePatternMatchesRaw_three_non_final_parameters_do_not_backtrack()
    {
        var rawPath = "/files/" + new string('-', 8150) + "%5Ftail";
        await Assert.That(MatchViaRoutingAndPolicy("/files/{a}-{b}_{c}", rawPath)).IsFalse();
    }

    [Test]
    public async Task StripPathBase_decodes_base_segments_only_and_keeps_percent_2f_encoded()
    {
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/my%20app/v1/items",
                    new PathString("/my app"),
                    new PathString("/v1/items")
                )
            )
            .IsEqualTo("/v1/items");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/my%20app/items/%73ummary",
                    new PathString("/my app"),
                    new PathString("/items/summary")
                )
            )
            .IsEqualTo("/items/%73ummary");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/a%2Fb/v1/items",
                    new PathString("/a%2Fb"),
                    new PathString("/v1/items")
                )
            )
            .IsEqualTo("/v1/items");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/other/v1/items",
                    new PathString("/my app"),
                    new PathString("/other/v1/items")
                )
            )
            .IsEqualTo("/other/v1/items");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/v1/items",
                    new PathString("/v1"),
                    new PathString("/v1/items")
                )
            )
            .IsEqualTo("/v1/items");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/v1/items",
                    new PathString("/v1"),
                    new PathString("/items")
                )
            )
            .IsEqualTo("/items");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase(
                    "/app/items",
                    new PathString("/ext/app"),
                    new PathString("/items")
                )
            )
            .IsEqualTo("/items");
        await Assert
            .That(
                RestRouteMatcher.StripPathBase("/app", new PathString("/ext/app"), PathString.Empty)
            )
            .IsEqualTo("/");
    }

    [Test]
    public async Task Policy_rejects_dot_segment_inside_path_base_before_stripping()
    {
        var endpoint = new Microsoft.AspNetCore.Routing.RouteEndpoint(
            static _ => Task.CompletedTask,
            RoutePatternFactory.Parse("/v1/admin/keys"),
            order: 0,
            new EndpointMetadataCollection(new OpenEndpointsRouteMetadata()),
            displayName: "keys"
        );
        var context = new DefaultHttpContext();
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = "/public/../v1/admin/keys";
        context.Request.PathBase = new PathString("/public/..");
        context.Request.Path = new PathString("/v1/admin/keys");

        var candidates = new Microsoft.AspNetCore.Routing.Matching.CandidateSet(
            [endpoint],
            [new RouteValueDictionary()],
            [0]
        );
        var policy = new OpenEndpointsRawPathPolicy();
        await policy.ApplyAsync(context, candidates);

        await Assert.That(candidates.IsValidCandidate(0)).IsFalse();
    }

    [Test]
    public async Task TryRawPath_parses_absolute_form_strips_query_before_backslash_check_and_fails_closed()
    {
        var originContext = new DefaultHttpContext();
        originContext.Features.Get<IHttpRequestFeature>()!.RawTarget = "/items/1?a=b";
        await Assert.That(RestRouteMatcher.TryRawPath(originContext)).IsEqualTo("/items/1");

        var fragmentContext = new DefaultHttpContext();
        fragmentContext.Features.Get<IHttpRequestFeature>()!.RawTarget = "/items/summary#x";
        await Assert
            .That(RestRouteMatcher.TryRawPath(fragmentContext))
            .IsEqualTo("/items/summary#x");

        var absoluteContext = new DefaultHttpContext();
        absoluteContext.Features.Get<IHttpRequestFeature>()!.RawTarget =
            "http://example.invalid/items/1?a=b";
        await Assert.That(RestRouteMatcher.TryRawPath(absoluteContext)).IsEqualTo("/items/1");

        var queryInAuthority = new DefaultHttpContext();
        queryInAuthority.Features.Get<IHttpRequestFeature>()!.RawTarget =
            "http://example.invalid?x=/items/1";
        await Assert.That(RestRouteMatcher.TryRawPath(queryInAuthority)).IsEqualTo("/");

        var backslashInQuery = new DefaultHttpContext();
        backslashInQuery.Features.Get<IHttpRequestFeature>()!.RawTarget =
            "http://host/v1/items?q=a\\b";
        await Assert.That(RestRouteMatcher.TryRawPath(backslashInQuery)).IsEqualTo("/v1/items");

        var backslashInAbsolutePath = new DefaultHttpContext();
        backslashInAbsolutePath.Features.Get<IHttpRequestFeature>()!.RawTarget =
            "http://host/v1/open/x\\..\\keys";
        await Assert.That(RestRouteMatcher.TryRawPath(backslashInAbsolutePath)).IsNull();

        var fragmentInAbsolute = new DefaultHttpContext();
        fragmentInAbsolute.Features.Get<IHttpRequestFeature>()!.RawTarget =
            "http://host/v1/items#x";
        await Assert.That(RestRouteMatcher.TryRawPath(fragmentInAbsolute)).IsEqualTo("/v1/items");

        var trailingSlashFragmentInAbsolute = new DefaultHttpContext();
        trailingSlashFragmentInAbsolute.Features.Get<IHttpRequestFeature>()!.RawTarget =
            "http://host/v1/items/#x";
        await Assert
            .That(RestRouteMatcher.TryRawPath(trailingSlashFragmentInAbsolute))
            .IsEqualTo("/v1/items/");

        var missingContext = new DefaultHttpContext();
        missingContext.Request.Path = "/items/%73ummary";
        missingContext.Features.Get<IHttpRequestFeature>()!.RawTarget = string.Empty;
        await Assert.That(RestRouteMatcher.TryRawPath(missingContext)).IsNull();
    }

    [Test]
    public async Task HasDotSegment_detects_plain_and_encoded_dot_segments()
    {
        await Assert.That(RestRouteMatcher.HasDotSegment("/v1/admin/../keys")).IsTrue();
        await Assert.That(RestRouteMatcher.HasDotSegment("/v1/admin/%2e%2e/keys")).IsTrue();
        await Assert.That(RestRouteMatcher.HasDotSegment("/v1/admin/%2E/keys")).IsTrue();
        await Assert.That(RestRouteMatcher.HasDotSegment("/v1/items/a.b")).IsFalse();
    }

    [Test]
    public async Task WriteNotAllowedAsync_emits_problem_json_vary_origin_and_no_store_with_auth()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.Request.Headers.Accept = "text/plain";
        context.Request.Headers.Authorization = "Bearer token";

        await RestRouteMatcher.WriteNotAllowedAsync(context);

        await Assert
            .That(context.Response.StatusCode)
            .IsEqualTo(StatusCodes.Status405MethodNotAllowed);
        await Assert.That(context.Response.ContentType).IsEqualTo("application/problem+json");
        await Assert.That(context.Response.Headers.Vary.ToString()).IsEqualTo("Origin");
        await Assert.That(context.Response.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        await Assert.That(context.Response.Headers.ContainsKey("Allow")).IsFalse();
        await Assert
            .That(context.Response.Headers.ContainsKey("Access-Control-Allow-Origin"))
            .IsFalse();
    }
}
