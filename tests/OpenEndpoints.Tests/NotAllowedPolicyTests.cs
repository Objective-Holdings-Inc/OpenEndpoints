// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Runtime;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// Which endpoint answers a request on the path of a generated endpoint (OT-SES-800): one test per
/// row of the state table of <see cref="NotAllowedPolicy"/>, on a loopback Kestrel host.
/// </summary>
public sealed class NotAllowedPolicyTests
{
    private const string SCHEME = "Test";
    private const string ORIGIN = "https://app.invalid";
    private const string PROBLEM_JSON = "application/problem+json";

    [Test]
    [Arguments("GET", "/v1/items/summary", "summary")]
    [Arguments("DELETE", "/v1/items/7", "item")]
    [Arguments("GET", "/v1/numbers/5", "number")]
    public async Task Matching_method_reaches_the_endpoint(
        string method,
        string path,
        string expected,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapManaged, cancellationToken);

        using var response = await SendAsync(app, method, path, cancellationToken);

        await AssertBodyAsync(response, expected, cancellationToken);
    }

    [Test]
    [Arguments("PUT", "/v1/items/summary", "DELETE, GET")]
    [Arguments("HEAD", "/v1/items/summary", "DELETE, GET")]
    [Arguments("OPTIONS", "/v1/items/summary", "DELETE, GET")]
    [Arguments("PUT", "/v1/items/7", "DELETE")]
    [Arguments("GET", "/v1/items/7", "DELETE")]
    [Arguments("DELETE", "/v1/numbers/5", "GET")]
    public async Task Wrong_method_is_405_with_exact_Allow(
        string method,
        string path,
        string allow,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapManaged, cancellationToken);

        using var response = await SendAsync(app, method, path, cancellationToken);

        await AssertProblemAsync(response, allow);
    }

    [Test]
    [Arguments("GET", HttpStatusCode.NoContent)]
    [Arguments("PUT", HttpStatusCode.NotFound)]
    public async Task Preflight_of_a_cors_endpoint_is_answered_by_cors(
        string requestedMethod,
        HttpStatusCode expected,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                host.UseCors();
                GeneratedHandlers.Map<CorsEndpoint>(host, Answer("cors"));
            },
            cancellationToken
        );

        using var response = await PreflightAsync(
            app,
            "/v1/cors",
            requestedMethod,
            cancellationToken
        );

        await Assert.That(response.StatusCode).IsEqualTo(expected);
        await Assert
            .That(response.Headers.Contains("Access-Control-Allow-Origin"))
            .IsEqualTo(expected == HttpStatusCode.NoContent);
    }

    [Test]
    public async Task Preflight_with_a_host_wide_policy_is_answered_by_cors(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                host.UseCors(static policy => policy.WithOrigins(ORIGIN).AllowAnyMethod());
                MapManaged(host);
            },
            cancellationToken
        );

        using var response = await PreflightAsync(
            app,
            "/v1/items/summary",
            "GET",
            cancellationToken
        );

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert
            .That(response.Headers.GetValues("Access-Control-Allow-Origin").Single())
            .IsEqualTo(ORIGIN);
    }

    [Test]
    public async Task Preflight_without_cors_is_405(CancellationToken cancellationToken = default)
    {
        await using var app = await StartAsync(MapManaged, cancellationToken);

        using var response = await PreflightAsync(app, "/v1/items/7", "DELETE", cancellationToken);

        await AssertProblemAsync(response, "DELETE");
    }

    [Test]
    public async Task Literal_does_not_shadow_the_parameter(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapManaged, cancellationToken);

        using var response = await SendAsync(app, "DELETE", "/v1/items/summary", cancellationToken);

        await AssertBodyAsync(response, "item", cancellationToken);
    }

    [Test]
    [Arguments("GET")]
    [Arguments("PUT")]
    public async Task Encoded_literal_counts_only_the_parameter(
        string method,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapManaged, cancellationToken);

        var response = await SendRawAsync(app, method, "/v1/items/%73ummary", cancellationToken);

        await Assert.That(response).StartsWith("HTTP/1.1 405");
        await Assert.That(response).Contains("\r\nAllow: DELETE\r\n");
    }

    [Test]
    [Arguments("GET", "/V1/items/summary")]
    [Arguments("PUT", "/V1/Items/summary")]
    [Arguments("GET", "/v1/items/summary/")]
    [Arguments("PUT", "/v1/items/summary/")]
    [Arguments("GET", "/v1/numbers/abc")]
    [Arguments("PUT", "/v1/numbers/abc")]
    [Arguments("PUT", "/v1/nothing")]
    public async Task Unknown_path_is_404(
        string method,
        string path,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapManaged, cancellationToken);

        using var response = await SendAsync(app, method, path, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Path_base_gives_the_same_answers(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                host.UsePathBase("/base");
                host.UseRouting();
                MapManaged(host);
            },
            cancellationToken
        );

        using var real = await SendAsync(app, "GET", "/base/v1/items/summary", cancellationToken);
        using var wrong = await SendAsync(app, "PUT", "/base/v1/items/summary", cancellationToken);
        using var unknown = await SendAsync(app, "PUT", "/base/V1/items/7", cancellationToken);

        await AssertBodyAsync(real, "summary", cancellationToken);
        await AssertProblemAsync(wrong, "DELETE, GET");
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Absent_raw_target_leaves_the_match_to_routing(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                host.Use(
                    static (context, next) =>
                    {
                        context.Features.Get<IHttpRequestFeature>()!.RawTarget = string.Empty;
                        return next(context);
                    }
                );
                host.UseRouting();
                MapManaged(host);
            },
            cancellationToken
        );

        using var real = await SendAsync(app, "GET", "/v1/items/summary", cancellationToken);
        using var otherCase = await SendAsync(app, "GET", "/V1/items/summary", cancellationToken);
        using var wrong = await SendAsync(app, "PUT", "/v1/items/summary", cancellationToken);
        using var unknown = await SendAsync(app, "PUT", "/v1/nothing", cancellationToken);

        await AssertBodyAsync(real, "summary", cancellationToken);
        await AssertBodyAsync(otherCase, "summary", cancellationToken);
        await AssertProblemAsync(wrong, "DELETE, GET");
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    [Arguments("GET")]
    [Arguments("PUT")]
    public async Task Rewritten_path_is_404(
        string method,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                host.Use(
                    static (context, next) =>
                    {
                        context.Request.Path = "/v1/items/summary";
                        return next(context);
                    }
                );
                host.UseRouting();
                MapManaged(host);
            },
            cancellationToken
        );

        using var response = await SendAsync(app, method, "/old", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Host_endpoint_on_a_managed_path_keeps_its_method(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapWithHostEndpoints, cancellationToken);

        using var host = await SendAsync(app, "PATCH", "/v1/items/7", cancellationToken);
        using var managed = await SendAsync(app, "DELETE", "/v1/items/7", cancellationToken);

        await AssertBodyAsync(host, "host", cancellationToken);
        await AssertBodyAsync(managed, "item", cancellationToken);
    }

    [Test]
    [Arguments("/v1/items/7", "DELETE, PATCH")]
    [Arguments("/v1/items/summary", "DELETE, GET, PATCH")]
    [Arguments("/v1/numbers/5", "GET")]
    public async Task Allow_names_the_methods_of_a_host_endpoint(
        string path,
        string allow,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapWithHostEndpoints, cancellationToken);

        using var response = await SendAsync(app, "PUT", path, cancellationToken);

        await AssertProblemAsync(response, allow);
    }

    [Test]
    public async Task Host_only_path_keeps_the_bare_405(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(MapWithHostEndpoints, cancellationToken);

        using var response = await SendAsync(app, "PUT", "/v1/numbers/abc", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
        await Assert.That(AllowOf(response)).IsEqualTo("PATCH");
        await Assert.That(response.Content.Headers.ContentType).IsNull();
    }

    [Test]
    public async Task Refused_content_type_stays_415(CancellationToken cancellationToken = default)
    {
        await using var app = await StartAsync(
            static host =>
            {
                MapManaged(host);
                host.MapPost("/v1/items/{id}", static () => "posted")
                    .Accepts<string>("application/json");
            },
            cancellationToken
        );

        using var refused = await SendAsync(
            app,
            "POST",
            "/v1/items/7",
            cancellationToken,
            "text/plain"
        );
        using var accepted = await SendAsync(
            app,
            "POST",
            "/v1/items/7",
            cancellationToken,
            "application/json"
        );
        using var wrongMethod = await SendAsync(
            app,
            "PUT",
            "/v1/items/7",
            cancellationToken,
            "text/plain"
        );

        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.UnsupportedMediaType);
        await AssertBodyAsync(accepted, "posted", cancellationToken);
        await AssertProblemAsync(wrongMethod, "DELETE, POST");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Host_any_method_route_wins(
        bool isFallback,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            host =>
            {
                MapManaged(host);
                if (isFallback)
                {
                    host.MapFallback(static () => "host");
                }
                else
                {
                    host.Map("/v1/items/{id}", static () => "host");
                }
            },
            cancellationToken
        );

        using var other = await SendAsync(app, "PUT", "/v1/items/7", cancellationToken);
        using var managed = await SendAsync(app, "DELETE", "/v1/items/7", cancellationToken);

        await AssertBodyAsync(other, "host", cancellationToken);
        await AssertBodyAsync(managed, "item", cancellationToken);
    }

    [Test]
    public async Task Wrong_host_is_404(CancellationToken cancellationToken = default)
    {
        await using var app = await StartAsync(
            static host => GeneratedHandlers.Map<HostedEndpoint>(host, Answer("hosted")),
            cancellationToken
        );

        using var response = await SendAsync(app, "GET", "/v1/hosted", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Dynamic_endpoint_in_the_node_leaves_the_answer_to_the_framework(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                MapManaged(host);
                host.Map("/{**path}", static () => "dynamic").WithMetadata(new DynamicMarker());
            },
            cancellationToken
        );

        using var other = await SendAsync(app, "PUT", "/v1/items/7", cancellationToken);
        using var managed = await SendAsync(app, "DELETE", "/v1/items/7", cancellationToken);

        await AssertBodyAsync(other, "dynamic", cancellationToken);
        await AssertBodyAsync(managed, "item", cancellationToken);
    }

    [Test]
    public async Task Dynamic_endpoint_that_resolves_to_nothing_leaves_the_real_endpoint(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                MapManaged(host);
                host.Map("/{**path}", static () => "dynamic").WithMetadata(new DynamicMarker());
            },
            cancellationToken,
            dynamicPolicy: new DynamicResolver(null)
        );

        using var managed = await SendAsync(app, "DELETE", "/v1/items/7", cancellationToken);
        using var other = await SendAsync(app, "PUT", "/v1/items/7", cancellationToken);

        await AssertBodyAsync(managed, "item", cancellationToken);
        await Assert.That(other.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Dynamic_endpoint_that_resolves_to_an_action_keeps_the_framework_405_and_415(
        CancellationToken cancellationToken = default
    )
    {
        var action = new Endpoint(
            Answer("action"),
            new EndpointMetadataCollection(
                new HttpMethodMetadata(["GET"]),
                new AcceptsMetadata(["application/json"])
            ),
            "action"
        );
        await using var app = await StartAsync(
            static host =>
            {
                MapManaged(host);
                GeneratedHandlers.Map<TypedEndpoint>(host, Answer("typed"));
                host.Map("/{**path}", static () => "dynamic").WithMetadata(new DynamicMarker());
            },
            cancellationToken,
            dynamicPolicy: new DynamicResolver(action)
        );

        using var managed = await SendAsync(app, "DELETE", "/v1/items/7", cancellationToken);
        using var wrong = await SendAsync(app, "PUT", "/v1/items/7", cancellationToken);
        using var refused = await SendAsync(
            app,
            "POST",
            "/v1/typed",
            cancellationToken,
            "text/plain"
        );

        await AssertBodyAsync(managed, "item", cancellationToken);
        await Assert.That(wrong.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
        await Assert.That(AllowOf(wrong)).IsEqualTo("DELETE, GET");
        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.UnsupportedMediaType);
    }

    [Test]
    public async Task Group_gates_do_not_apply_to_the_405_and_still_guard_the_endpoint(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static host =>
            {
                var group = host.MapGroup("/group").RequireAuthorization();
                group.AddEndpointFilter(
                    static (_, _) =>
                        ValueTask.FromResult<object?>(
                            Results.StatusCode(StatusCodes.Status418ImATeapot)
                        )
                );
                GeneratedHandlers.Map<SummaryEndpoint>(group, Answer("summary"));
                GeneratedHandlers.Map<GatedEndpoint>(group, Answer("gated"));
            },
            cancellationToken,
            requirePrincipal: true
        );

        using var filtered = await SendAsync(
            app,
            "GET",
            "/group/v1/items/summary",
            cancellationToken
        );
        using var gated = await SendAsync(app, "GET", "/group/v1/gated", cancellationToken);
        using var wrong = await SendAsync(app, "PUT", "/group/v1/items/summary", cancellationToken);
        using var wrongGated = await SendAsync(app, "PUT", "/group/v1/gated", cancellationToken);

        await Assert.That((int)filtered.StatusCode).IsEqualTo(StatusCodes.Status418ImATeapot);
        await Assert.That(gated.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await AssertProblemAsync(wrong, "GET");
        await AssertProblemAsync(wrongGated, "GET");
    }

    [Test]
    public async Task Reserved_route_ends_the_search(CancellationToken cancellationToken = default)
    {
        await using var above = await StartAsync(
            static host =>
            {
                MapManaged(host);
                GeneratedHandlers.MapNotAllowed(host, "/v1/items/latest");
            },
            cancellationToken
        );
        await using var below = await StartAsync(
            static host =>
            {
                GeneratedHandlers.Map<SummaryEndpoint>(host, Answer("summary"));
                GeneratedHandlers.MapNotAllowed(host, "/v1/items/{id}");
            },
            cancellationToken
        );

        using var reserved = await SendAsync(
            above,
            "DELETE",
            "/v1/items/latest",
            cancellationToken
        );
        using var literal = await SendAsync(below, "GET", "/v1/items/summary", cancellationToken);
        using var wrongLiteral = await SendAsync(
            below,
            "PUT",
            "/v1/items/summary",
            cancellationToken
        );
        using var parameter = await SendAsync(below, "GET", "/v1/items/7", cancellationToken);

        await AssertProblemAsync(reserved, null);
        await AssertBodyAsync(literal, "summary", cancellationToken);
        await AssertProblemAsync(wrongLiteral, "GET");
        await AssertProblemAsync(parameter, null);
    }

    private static void MapManaged(WebApplication app)
    {
        GeneratedHandlers.Map<SummaryEndpoint>(app, Answer("summary"));
        GeneratedHandlers.Map<ItemEndpoint>(app, Answer("item"));
        GeneratedHandlers.Map<NumberEndpoint>(app, Answer("number"));
    }

    private static void MapWithHostEndpoints(WebApplication app)
    {
        MapManaged(app);
        app.MapPatch("/v1/items/{id}", static () => "host");
        app.MapPatch("/v1/numbers/{name:alpha}", static () => "host");
    }

    private static RequestDelegate Answer(string text) =>
        context => context.Response.WriteAsync(text, context.RequestAborted);

    private static async Task AssertBodyAsync(
        HttpResponseMessage response,
        string expected,
        CancellationToken cancellationToken
    )
    {
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert
            .That(await response.Content.ReadAsStringAsync(cancellationToken))
            .IsEqualTo(expected);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, string? allow)
    {
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
        await Assert.That(AllowOf(response)).IsEqualTo(allow);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo(PROBLEM_JSON);
    }

    private static string? AllowOf(HttpResponseMessage response) =>
        response.Content.Headers.Allow.Count == 0
            ? null
            : string.Join(", ", response.Content.Headers.Allow);

    private static async Task<HttpResponseMessage> SendAsync(
        WebApplication app,
        string method,
        string path,
        CancellationToken cancellationToken,
        string? contentType = null
    )
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (contentType is not null)
        {
            request.Content = new StringContent("{}", Encoding.UTF8, contentType);
        }

        return await client.SendAsync(request, cancellationToken);
    }

    private static async Task<HttpResponseMessage> PreflightAsync(
        WebApplication app,
        string path,
        string requestedMethod,
        CancellationToken cancellationToken
    )
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", ORIGIN);
        request.Headers.Add("Access-Control-Request-Method", requestedMethod);
        return await client.SendAsync(request, cancellationToken);
    }

    // System.Uri decodes an escaped unreserved character, so an encoded literal needs a socket.
    private static async Task<string> SendRawAsync(
        WebApplication app,
        string method,
        string target,
        CancellationToken cancellationToken
    )
    {
        var port = new Uri(app.Urls.First()).Port;
        using var tcp = new System.Net.Sockets.TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
        await using var stream = tcp.GetStream();
        var request =
            $"{method} {target} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static async Task<WebApplication> StartAsync(
        Action<WebApplication> map,
        CancellationToken cancellationToken,
        bool requirePrincipal = false,
        MatcherPolicy? dynamicPolicy = null
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder
            .Services.AddAuthentication(SCHEME)
            .AddScheme<AuthenticationSchemeOptions, NoTokenHandler>(SCHEME, null);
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
        builder.Services.AddCors();
        builder.Services.AddOpenEndpointsCore();
        if (dynamicPolicy is not null)
        {
            builder.Services.AddSingleton(dynamicPolicy);
        }

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        map(app);
        await app.StartAsync(cancellationToken);
        return app;
    }

    private enum Role
    {
        Admin,
    }

    private sealed class SummaryEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/items/summary";
        public static EndpointMethods Method => EndpointMethods.Get;
        public static string Name => "Summary";
        public static string DisplayName => "Summary";
        public static string Description => "A literal path.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;
    }

    private sealed class ItemEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/items/{id}";
        public static EndpointMethods Method => EndpointMethods.Delete;
        public static string Name => "Item";
        public static string DisplayName => "Item";
        public static string Description => "A parameter beside the literal.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;
    }

    private sealed class NumberEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/numbers/{number:int}";
        public static EndpointMethods Method => EndpointMethods.Get;
        public static string Name => "Number";
        public static string DisplayName => "Number";
        public static string Description => "A constrained parameter.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;
    }

    private sealed class CorsEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/cors";
        public static EndpointMethods Method => EndpointMethods.Get;
        public static string Name => "Cors";
        public static string DisplayName => "Cors";
        public static string Description => "An endpoint with its own CORS policy.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;

        public static void Configure(RouteHandlerBuilder builder) =>
            builder.RequireCors(static policy => policy.WithOrigins(ORIGIN));
    }

    private sealed class HostedEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/hosted";
        public static EndpointMethods Method => EndpointMethods.Get;
        public static string Name => "Hosted";
        public static string DisplayName => "Hosted";
        public static string Description => "An endpoint of another host name.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;

        public static void Configure(RouteHandlerBuilder builder) =>
            builder.RequireHost("other.invalid");
    }

    private sealed class GatedEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/gated";
        public static EndpointMethods Method => EndpointMethods.Get;
        public static string Name => "Gated";
        public static string DisplayName => "Gated";
        public static string Description => "An endpoint with a role.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => [Role.Admin];
    }

    private sealed class TypedEndpoint : IEndpoint
    {
        public static string Pattern => "/v1/typed";
        public static EndpointMethods Method => EndpointMethods.Post;
        public static string Name => "Typed";
        public static string DisplayName => "Typed";
        public static string Description => "An endpoint that lists its content type.";
        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;

        public static void Configure(RouteHandlerBuilder builder) =>
            builder.Accepts<string>("application/json");
    }

    // Resolves a dynamic candidate as MVC's DynamicControllerEndpointMatcherPolicy does: same order,
    // null when the transformer finds no action.
    private sealed class DynamicResolver(Endpoint? resolved)
        : MatcherPolicy,
            IEndpointSelectorPolicy
    {
        public override int Order => int.MinValue + 100;

        public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) =>
            ContainsDynamicEndpoints(endpoints);

        public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
        {
            for (var i = 0; i < candidates.Count; i++)
            {
                if (
                    candidates.IsValidCandidate(i)
                    && candidates[i].Endpoint.Metadata.GetMetadata<DynamicMarker>() is not null
                )
                {
                    candidates.ReplaceEndpoint(i, resolved, candidates[i].Values);
                }
            }

            return Task.CompletedTask;
        }
    }

    private sealed class DynamicMarker : IDynamicEndpointMetadata
    {
        public bool IsDynamic => true;
    }
}

// A stand-in for the host's handler: no request has a principal.
file sealed class NoTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(AuthenticateResult.NoResult());
}
