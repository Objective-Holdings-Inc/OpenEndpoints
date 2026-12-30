// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenEndpoints.Runtime;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// The route of an operation that lists no <c>rest</c> (OT-CAT-061) answers 405 <c>not-allowed</c>
/// with any method and with no token, before the credentials are judged (OT-SES-800, OT-SES-803),
/// while a path that names no route stays 404. Most tests run a host that requires an authenticated
/// principal for every endpoint that says nothing else, so a route that did not allow anonymous
/// callers would answer 401. (Such a fallback policy also answers 401 for a path that matches no
/// endpoint; that is the host's policy, so the unknown-path test runs without it.)
/// </summary>
public sealed class NotAllowedRouteTests
{
    private const string SCHEME = "Test";

    [Test]
    [Arguments("GET")]
    [Arguments("POST")]
    [Arguments("DELETE")]
    [Arguments("PATCH")]
    [Arguments("OPTIONS")]
    public async Task Any_method_without_a_token_is_405_not_allowed(
        string method,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(new HttpMethod(method), "/v1/local/latest");

        using var response = await client.SendAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
        await Assert.That(response.Headers.Vary.ToString()).IsEqualTo("Origin");
        await Assert
            .That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        using var problem = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken)
        );
        await Assert
            .That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo("https://opentransport.dev/problems/not-allowed");
        await Assert
            .That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo("not-allowed");
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32()).IsEqualTo(405);
    }

    [Test]
    public async Task A_token_does_not_change_the_answer(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "good"
        );

        using var response = await client.GetAsync("/v1/local/latest", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
    }

    [Test]
    public async Task A_path_parameter_route_answers_405(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var response = await client.GetAsync("/v1/local/items/7", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
    }

    [Test]
    public async Task An_unknown_path_stays_404(CancellationToken cancellationToken = default)
    {
        await using var app = await StartAsync(cancellationToken, requirePrincipal: false);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var unknown = await client.GetAsync("/v1/local/nothing", cancellationToken);
        using var known = await client.GetAsync("/v1/local/latest", cancellationToken);

        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(known.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
    }

    [Test]
    public async Task Raw_path_matching_runs_as_matcher_policy_on_loopback_host(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken, requirePrincipal: false);
        var uri = new Uri(app.Urls.First());
        using var client = new HttpClient { BaseAddress = uri };

        // Literal GET /v1/items/summary does not shadow DELETE /v1/items/{id}.
        using var getSummary = await client.GetAsync("/v1/items/summary", cancellationToken);
        await Assert.That(getSummary.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert
            .That(await getSummary.Content.ReadAsStringAsync(cancellationToken))
            .IsEqualTo("literal");

        using var deleteSummary = await client.DeleteAsync("/v1/items/summary", cancellationToken);
        await Assert.That(deleteSummary.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert
            .That(await deleteSummary.Content.ReadAsStringAsync(cancellationToken))
            .IsEqualTo("placeholder:summary");

        // Send encoded %73ummary over a raw TCP socket so System.Uri never decodes it.
        var encodedResponse = await SendRawGetAsync(
            uri.Port,
            "/v1/items/%73ummary",
            cancellationToken
        );
        await Assert.That(encodedResponse).Contains("200 OK");
        await Assert.That(encodedResponse).Contains("placeholder:summary");

        // Encoded dot-segment traversal is rejected before selecting a managed catch-all endpoint.
        var dotResponse = await SendRawGetAsync(
            uri.Port,
            "/v1/open/admin/%2e%2e/keys",
            cancellationToken
        );
        await Assert.That(dotResponse).Contains("404 Not Found");

        // Letter-case mismatch never matches lowercase literal; falls through to placeholder.
        using var upper = await client.GetAsync("/v1/items/Summary", cancellationToken);
        await Assert.That(upper.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert
            .That(await upper.Content.ReadAsStringAsync(cancellationToken))
            .IsEqualTo("placeholder:Summary");

        // Host checks (RequireHost) remain enforced on host-owned endpoints.
        using var metrics = await client.GetAsync("/metrics", cancellationToken);
        await Assert.That(metrics.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // Extra trailing slash is 404.
        using var trailingSlash = await client.GetAsync("/v1/items/summary/", cancellationToken);
        await Assert.That(trailingSlash.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // Mismatched raw paths on a MapNotAllowed route answer 404, not 405.
        foreach (
            var badTarget in new[] { "/V1/local/latest", "/v1/local/%6Catest", "/v1/local/latest/" }
        )
        {
            var notAllowedMismatch = await SendRawGetAsync(uri.Port, badTarget, cancellationToken);
            await Assert.That(notAllowedMismatch).StartsWith("HTTP/1.1 404");
        }
    }

    [Test]
    [Arguments("/files/a%2Fb.json", 200, "file:a%2Fb")]
    [Arguments("/files/a%2fb.json", 200, "file:a%2fb")]
    [Arguments("/files/caf%E9.json", 200, "file:caf%E9")]
    [Arguments("/files/%C3.json", 200, "file:%C3")]
    [Arguments("/files/%C0%AF.json", 200, "file:%C0%AF")]
    [Arguments("/opt/a%2Fb", 200, "opt:a%2Fb|")]
    [Arguments("/opt/a.b.", 200, "opt:a|b.")]
    [Arguments("/opt/report..", 200, "opt:report|.")]
    [Arguments("/opt/report.", 404, "")]
    [Arguments("/opt/report%2Ejson", 404, "")]
    [Arguments("/v1/A%C3%A9", 200, "upperA:é")]
    [Arguments("/v1/x2%20y", 200, "two:x| y")]
    [Arguments("/v1/cab%2cd", 200, "lowerC:ab,d")]
    [Arguments("/v1/a[b]", 200, "brackets")]
    [Arguments("/v1/a%5Bb%5D", 200, "brackets")]
    [Arguments("/v1/a|b", 200, "pipe")]
    [Arguments("/v1/a%7Cb", 200, "pipe")]
    [Arguments("/uni/%E6%9C%AC%E6%97%A5y", 200, "uni:本|y")]
    [Arguments("/emoji/x%F0%9F%98%80z", 200, "emoji:x|z")]
    [Arguments("/emoji/%F0%9F%98%81%F0%9F%98%80z", 200, "emoji:😁|z")]
    public async Task Composite_and_encoded_routes_match_or_refuse_on_loopback_kestrel(
        string rawTarget,
        int expectedStatus,
        string expectedBody,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expectedBody);
        await using var app = await StartAsync(cancellationToken, requirePrincipal: false);
        var port = new Uri(app.Urls.First()).Port;
        var response = await SendRawGetAsync(port, rawTarget, cancellationToken);
        await Assert.That(response).StartsWith($"HTTP/1.1 {expectedStatus}");
        if (expectedBody.Length > 0)
        {
            await Assert.That(DecodeHttpBody(response)).IsEqualTo(expectedBody);
        }
    }

    private static string DecodeHttpBody(string rawResponse)
    {
        var split = rawResponse.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (split < 0)
        {
            return string.Empty;
        }

        var headers = rawResponse[..split];
        var body = rawResponse[(split + 4)..];
        if (!headers.Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase))
        {
            return body;
        }

        var result = new System.Text.StringBuilder();
        var pos = 0;
        while (pos < body.Length)
        {
            var lineEnd = body.IndexOf("\r\n", pos, StringComparison.Ordinal);
            if (lineEnd < 0)
            {
                break;
            }

            var sizeText = body[pos..lineEnd];
            var semi = sizeText.IndexOf(';', StringComparison.Ordinal);
            if (semi >= 0)
            {
                sizeText = sizeText[..semi];
            }

            var byteCount = int.Parse(
                sizeText.Trim(),
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture
            );
            if (byteCount == 0)
            {
                break;
            }

            var dataStart = lineEnd + 2;
            var chunkBytes = new byte[byteCount];
            var decodedCount = 0;
            var charPos = dataStart;
            while (decodedCount < byteCount && charPos < body.Length)
            {
                var rune = System.Text.Rune.GetRuneAt(body, charPos);
                decodedCount += rune.EncodeToUtf8(chunkBytes.AsSpan(decodedCount));
                charPos += rune.Utf16SequenceLength;
            }

            result.Append(System.Text.Encoding.UTF8.GetString(chunkBytes));
            pos = charPos + 2;
        }

        return result.ToString();
    }

    private static async Task<string> SendRawGetAsync(
        int port,
        string rawTarget,
        CancellationToken cancellationToken
    )
    {
        using var tcp = new System.Net.Sockets.TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
        await using var stream = tcp.GetStream();
        var request = System.Text.Encoding.ASCII.GetBytes(
            $"GET {rawTarget} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\n\r\n"
        );
        await stream.WriteAsync(request, cancellationToken);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    [Test]
    public async Task The_host_requires_a_principal_for_the_other_routes_and_the_document_does_not_name_the_route(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var gated = await client.GetAsync("/v1/local/other", cancellationToken);

        await Assert.That(gated.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        var endpoint = app
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Single(static e => e.RoutePattern.RawText == "/v1/local/latest");
        await Assert
            .That(
                endpoint
                    .Metadata.GetMetadata<IExcludeFromDescriptionMetadata>()!
                    .ExcludeFromDescription
            )
            .IsTrue();
    }

    private static async Task<WebApplication> StartAsync(
        CancellationToken cancellationToken,
        bool requirePrincipal = true
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder.Services.AddLogging();
        builder
            .Services.AddAuthentication(SCHEME)
            .AddScheme<AuthenticationSchemeOptions, GoodTokenHandler>(SCHEME, null);
        builder.Services.AddAuthorization(options =>
        {
            if (requirePrincipal)
            {
                options.FallbackPolicy =
                    new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                        .RequireAuthenticatedUser()
                        .Build();
            }
        });
        builder.Services.AddOpenEndpointsCore();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        GeneratedHandlers.MapNotAllowed(app, "/v1/local/latest");
        GeneratedHandlers.MapNotAllowed(app, "/v1/local/items/{id}");
        app.MapGet("/v1/items/summary", static () => "literal")
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/v1/items/{id}", static (string id) => "placeholder:" + id)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapDelete("/v1/items/{id}", static (string id) => "placeholder:" + id)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        // Catch-all scoped under /v1/open so /v1/local/nothing and /v1/items/summary/ stay 404.
        app.MapGet("/v1/open/{**path}", static (string path) => "catchall:" + path)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/files/{name}.json", static (string name) => "file:" + name)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/opt/{name}.{ext?}", static (string name, string? ext) =>
                "opt:" + name + "|" + (ext ?? "")
            )
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/v1/A{id}", static (string id) => "upperA:" + id)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/v1/{a}2{b}", static (string a, string b) => "two:" + a + "|" + b)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/v1/c{id}", static (string id) => "lowerC:" + id)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/v1/a[b]", static () => "brackets")
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/v1/a|b", static () => "pipe").WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/uni/{a}日{b}", static (string a, string b) => "uni:" + a + "|" + b)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/emoji/{a}😀{b}", static (string a, string b) => "emoji:" + a + "|" + b)
            .WithMetadata(new OpenEndpointsRouteMetadata());
        app.MapGet("/metrics", static () => "metrics").RequireHost("*:9090");
        app.MapGet("/v1/local/other", static () => "other");
        await app.StartAsync(cancellationToken);
        return app;
    }
}

// A stand-in for the host's handler: no header is no result, the token "good" is a principal, any
// other token is refused.
file sealed class GoodTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var header))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!string.Equals(header, "Bearer good", StringComparison.Ordinal))
        {
            return Task.FromResult(AuthenticateResult.Fail("the token is refused"));
        }

        var identity = new System.Security.Claims.ClaimsIdentity("Test");
        return Task.FromResult(
            AuthenticateResult.Success(
                new AuthenticationTicket(
                    new System.Security.Claims.ClaimsPrincipal(identity),
                    Scheme.Name
                )
            )
        );
    }
}
