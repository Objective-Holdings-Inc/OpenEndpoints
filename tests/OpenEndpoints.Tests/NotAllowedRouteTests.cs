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
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
    }

    [Test]
    [Arguments("/v1/chat/client")]
    [Arguments("/v1/chat/client/x")]
    [Arguments("/v1/chat/client/x/y")]
    [Arguments("/v1/chat/client/detail")]
    public async Task Client_channel_root_and_subtree_answer_405_and_hide_placeholder_routes(
        string path,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var response = await client.GetAsync(path, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
        await Assert
            .That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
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
        GeneratedHandlers.MapNotAllowed(app, "/v1/chat/client");
        GeneratedHandlers.MapNotAllowed(app, "/v1/chat/client/{**_rest}");
        app.MapGet("/v1/chat/{name}/detail", static () => "detail");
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
