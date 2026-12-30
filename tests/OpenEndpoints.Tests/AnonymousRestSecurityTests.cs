// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Runtime;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// What this library owns of REST authentication for an anonymous operation (issue OpenEndpoints-archive#51): an
/// endpoint with <c>Roles</c> null is mapped allow-anonymous and one with roles requires them. An
/// anonymous endpoint also judges an <c>Authorization</c> header that is present (OT-SES-830): the
/// form, and a failure of the host's authentication; the validation of the token belongs to the
/// host's handler (<c>docs/rest-authentication.md</c>). The handler of these tests is a stand-in
/// that accepts the one token <c>good</c> and fails every other header.
/// </summary>
public sealed class AnonymousRestSecurityTests
{
    private const string SCHEME = "Test";

    [Test]
    public async Task An_endpoint_with_null_roles_allows_anonymous_and_one_with_roles_requires_them(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);

        var anonymous = EndpointOf(app, "/anonymous");
        await Assert.That(anonymous.Metadata.GetMetadata<IAllowAnonymous>()).IsNotNull();
        await Assert.That(anonymous.Metadata.GetMetadata<IAuthorizeData>()).IsNull();

        var gated = EndpointOf(app, "/gated");
        await Assert.That(gated.Metadata.GetMetadata<IAllowAnonymous>()).IsNull();
        await Assert.That(gated.Metadata.GetMetadata<IAuthorizeData>()).IsNotNull();
        var policy = gated.Metadata.GetMetadata<AuthorizationPolicy>();
        await Assert.That(policy).IsNotNull();
        var roles = policy!.Requirements.OfType<RolesAuthorizationRequirement>().Single();
        await Assert.That(roles.AllowedRoles).IsEquivalentTo(new[] { "Admin" });
    }

    [Test]
    public async Task A_call_without_a_token_reaches_the_anonymous_operation_and_is_refused_by_the_gated_one(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var anonymous = await client.GetAsync("/anonymous", cancellationToken);
        using var gated = await client.GetAsync("/gated", cancellationToken);

        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(gated.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task A_call_with_a_token_the_host_accepts_reaches_both_operations(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "good"
        );

        using var anonymous = await client.GetAsync("/anonymous", cancellationToken);
        using var gated = await client.GetAsync("/gated", cancellationToken);

        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(anonymous.Headers.CacheControl?.NoStore).IsTrue();
        await Assert.That(gated.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(gated.Headers.CacheControl?.NoStore).IsTrue();
    }

    [Test]
    public async Task An_authenticated_problem_response_carries_CacheControl_no_store(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static authentication =>
            {
                authentication.Services.Configure<AuthenticationOptions>(static options =>
                    options.DefaultScheme = SCHEME
                );
                authentication.AddScheme<AuthenticationSchemeOptions, GoodTokenHandler>(
                    SCHEME,
                    null
                );
            },
            static app => ProblemEndpoint.Register(app),
            cancellationToken
        );
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/problem");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "good");

        using var problem = await client.SendAsync(request, cancellationToken);
        using var unauthenticated = await client.GetAsync("/anonymous", cancellationToken);

        await Assert
            .That((int)problem.StatusCode)
            .IsEqualTo(StatusCodes.Status422UnprocessableEntity);
        await Assert.That(problem.Headers.CacheControl?.NoStore).IsTrue();
        await Assert.That(unauthenticated.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(unauthenticated.Headers.CacheControl?.NoStore ?? false).IsFalse();
    }

    // OT-SES-830: a header that is present is judged on an anonymous operation too. These cases run
    // with AcceptAnyHeaderHandler, which accepts any Authorization header, so only the form check
    // can refuse them.
    [Test]
    [Arguments("Basic Zm9vOmJhcg==")]
    [Arguments("Digest username=\"x\"")]
    [Arguments("Bearer")]
    [Arguments("")]
    [Arguments("bearer good")]
    [Arguments("BEARER good")]
    [Arguments("Bearer  good")]
    [Arguments("Bearer\tgood")]
    [Arguments("Bearer good, Bearer other")]
    [Arguments("Bearer go od")]
    [Arguments("Bearer =good")]
    public async Task A_header_that_is_not_the_accepted_form_is_401_on_the_anonymous_operation(
        string header,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync<AcceptAnyHeaderHandler>(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", header);

        using var response = await client.SendAsync(request, cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
    }

    [Test]
    public async Task A_second_Authorization_header_is_401_on_the_anonymous_operation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync<AcceptAnyHeaderHandler>(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", ["Bearer good", "Bearer good"]);

        using var response = await client.SendAsync(request, cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
    }

    // Over HTTP/1.1 a client may fold two fields into one line, so the field count is pinned here.
    [Test]
    public async Task Two_values_of_the_header_are_not_the_accepted_form()
    {
        await Assert
            .That(
                CredentialGate.IsBearerForm(
                    new Microsoft.Extensions.Primitives.StringValues(["Bearer good", "Bearer good"])
                )
            )
            .IsFalse();
        await Assert
            .That(
                CredentialGate.IsBearerForm(
                    new Microsoft.Extensions.Primitives.StringValues("Bearer good")
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("Bearer good")]
    [Arguments("Bearer a.b-c_d~e+f/g==")]
    [Arguments("Bearer x=")]
    public async Task A_header_of_the_accepted_form_is_not_refused_by_the_form_check(
        string header,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync<AcceptAnyHeaderHandler>(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", header);

        using var response = await client.SendAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
    }

    // The form is right and the host's handler refuses the token: its failure is the 401.
    [Test]
    public async Task A_token_the_hosts_handler_refuses_is_401_on_the_anonymous_operation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer bad");

        using var response = await client.SendAsync(request, cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
    }

    // The generated path reaches the same gate through the same ApplySecurity.
    [Test]
    public async Task The_gate_covers_an_endpoint_mapped_by_the_generated_path(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            authenticate: null,
            static app =>
                GeneratedHandlers.Map<GeneratedAnonymousEndpoint>(app, static context =>
                    context.Response.WriteAsync("ok")
                ),
            cancellationToken
        );
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/generated-anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", "Basic Zm9v");

        using var refused = await client.SendAsync(request, cancellationToken);
        using var served = await client.GetAsync("/generated-anonymous", cancellationToken);

        await AssertUnauthenticated(refused, cancellationToken);
        await Assert.That(served.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    // OT-SES-830: "a server does not ignore a credential it was given". A default scheme that
    // answers "no result" for a header of the accepted form (a cookie scheme is the default and
    // bearer another, or the bearer handler does not know the token's issuer) has not validated
    // the token, so the credential would be ignored: 401, never a fall back to anonymous.
    [Test]
    public async Task A_token_that_the_default_scheme_does_not_judge_is_401_on_the_anonymous_operation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync<NoResultHandler>(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer anything");

        using var response = await client.SendAsync(request, cancellationToken);
        using var anonymous = await client.GetAsync("/anonymous", cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    // Two schemes and no default: the host cannot validate the credential, so the anonymous
    // endpoint fails closed with 401 (OT-SES-830: a server does not ignore a credential it was given).
    [Test]
    public async Task A_host_with_schemes_and_no_default_is_401_on_the_anonymous_operation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(
            static authentication =>
            {
                authentication.AddScheme<AuthenticationSchemeOptions, NoResultHandler>(
                    SCHEME,
                    null
                );
                authentication.AddScheme<AuthenticationSchemeOptions, NoResultHandler>(
                    "Other",
                    null
                );
            },
            null,
            cancellationToken
        );
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer anything");

        using var response = await client.SendAsync(request, cancellationToken);
        using var anonymous = await client.GetAsync("/anonymous", cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    // No authentication scheme at all: a credential on an anonymous endpoint cannot be validated,
    // so it fails closed with 401 while an unauthenticated call still succeeds.
    [Test]
    public async Task A_host_with_no_authentication_scheme_is_401_on_the_anonymous_operation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync(authenticate: null, null, cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer good");

        using var response = await client.SendAsync(request, cancellationToken);
        using var anonymous = await client.GetAsync("/anonymous", cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    // OT-SES-830 judges a header on every operation. Stock bearer middleware accepts `bearer x` and
    // `Bearer  x`, so an endpoint with roles needs the form check too.
    [Test]
    [Arguments("bearer good")]
    [Arguments("Bearer  good")]
    [Arguments("Basic Zm9vOmJhcg==")]
    [Arguments("Digest username=\"x\"")]
    [Arguments("Bearer good, Bearer other")]
    public async Task A_header_that_is_not_the_accepted_form_is_401_on_an_operation_with_roles(
        string header,
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync<AcceptAnyHeaderHandler>(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/gated");
        request.Headers.TryAddWithoutValidation("Authorization", header);

        using var response = await client.SendAsync(request, cancellationToken);

        await AssertUnauthenticated(response, cancellationToken);
    }

    [Test]
    public async Task A_header_of_the_accepted_form_reaches_an_operation_with_roles(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await StartAsync<AcceptAnyHeaderHandler>(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/gated");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer good");

        using var response = await client.SendAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    // The gate runs inside the telemetry wrapper, so the span of the endpoint records the 401.
    [Test]
    [NotInParallel(nameof(OpenEndpoints.Runtime.EndpointTelemetry))]
    public async Task The_span_of_an_endpoint_records_the_401_the_gate_answers(
        CancellationToken cancellationToken = default
    )
    {
        var traceId = System.Diagnostics.ActivityTraceId.CreateRandom();
        var spanId = System.Diagnostics.ActivitySpanId.CreateRandom();
        var stopped = new TaskCompletionSource<System.Diagnostics.Activity>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var listener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = static source =>
                source.Name == OpenEndpoints.Runtime.EndpointTelemetry.NAME,
            Sample = static (
                ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _
            ) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (
                    activity.TraceId == traceId
                    && activity.DisplayName == nameof(AnonymousEndpoint)
                )
                {
                    stopped.TrySetResult(activity);
                }
            },
        };
        System.Diagnostics.ActivitySource.AddActivityListener(listener);
        await using var app = await StartAsync(authenticate: null, null, cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/anonymous");
        request.Headers.TryAddWithoutValidation("traceparent", $"00-{traceId}-{spanId}-01");
        request.Headers.TryAddWithoutValidation("Authorization", "Basic Zm9v");

        using var response = await client.SendAsync(request, cancellationToken);
        var activity = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(activity.GetTagItem("http.response.status_code")).IsEqualTo(401);
    }

    private static async Task AssertUnauthenticated(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert
            .That(response.Headers.WwwAuthenticate.Select(static h => h.ToString()))
            .IsEquivalentTo(new[] { "Bearer" });
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        await Assert
            .That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        using var problem = System.Text.Json.JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken)
        );
        await Assert
            .That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo("https://opentransport.dev/problems/unauthenticated");
        await Assert
            .That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo("unauthenticated");
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32()).IsEqualTo(401);
    }

    private static RouteEndpoint EndpointOf(WebApplication app, string route) =>
        app
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Single(e => string.Equals(e.RoutePattern.RawText, route, StringComparison.Ordinal));

    private static Task<WebApplication> StartAsync(CancellationToken cancellationToken) =>
        StartAsync<GoodTokenHandler>(cancellationToken);

    private static Task<WebApplication> StartAsync<THandler>(CancellationToken cancellationToken)
        where THandler : AuthenticationHandler<AuthenticationSchemeOptions> =>
        StartAsync(
            static authentication =>
            {
                authentication.Services.Configure<AuthenticationOptions>(static options =>
                    options.DefaultScheme = SCHEME
                );
                authentication.AddScheme<AuthenticationSchemeOptions, THandler>(SCHEME, null);
            },
            null,
            cancellationToken
        );

    // `authenticate` adds the host's one scheme, the default one; null is a host with no
    // authentication at all.
    private static async Task<WebApplication> StartAsync(
        Action<AuthenticationBuilder>? authenticate,
        Action<WebApplication>? map,
        CancellationToken cancellationToken
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder.Services.AddLogging();
        builder.Services.AddHttpContextAccessor();
        if (authenticate is not null)
        {
            authenticate(builder.Services.AddAuthentication());
        }

        builder.Services.AddAuthorization();
        builder.Services.AddOpenEndpointsCore();
        builder.Services.AddScoped<AnonymousEndpoint>();
        builder.Services.AddScoped<GatedEndpoint>();
        builder.Services.AddScoped<ProblemEndpoint>();

        var app = builder.Build();
        if (authenticate is not null)
        {
            app.UseAuthentication();
        }

        app.UseAuthorization();
        AnonymousEndpoint.Register(app);
        GatedEndpoint.Register(app);
        map?.Invoke(app);
        await app.StartAsync(cancellationToken);
        return app;
    }
}

file enum Role
{
    Admin,
}

file sealed record Pong
{
    public required string Name { get; init; }
}

file sealed class AnonymousEndpoint : ResponseEndpoint<AnonymousEndpoint, Pong>, IEndpoint
{
    public static string Pattern => "/anonymous";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(AnonymousEndpoint);
    public static string DisplayName => "Anonymous";
    public static string Description => "No principal is needed.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<Pong>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<Pong>>(new Pong { Name = "anonymous" });
}

file sealed class GeneratedAnonymousEndpoint
    : ResponseEndpoint<GeneratedAnonymousEndpoint, Pong>,
        IEndpoint
{
    public static string Pattern => "/generated-anonymous";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(GeneratedAnonymousEndpoint);
    public static string DisplayName => "Generated anonymous";
    public static string Description => "Mapped by the generated path.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<Pong>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<Pong>>(new Pong { Name = "generated" });
}

file sealed class ProblemEndpoint : ResponseEndpoint<ProblemEndpoint, Pong>, IEndpoint
{
    public static string Pattern => "/problem";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(ProblemEndpoint);
    public static string DisplayName => "Problem";
    public static string Description => "Always returns 422.";
    public static IReadOnlyCollection<HttpStatusCode> Problems =>
        [HttpStatusCode.UnprocessableEntity];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<Pong>> HandleAsync(
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<Pong>>(
            new OpenEndpoints.Abstractions.UnprocessableEntity("bad")
        );
}

file sealed class GatedEndpoint : ResponseEndpoint<GatedEndpoint, Pong>, IEndpoint
{
    public static string Pattern => "/gated";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(GatedEndpoint);
    public static string DisplayName => "Gated";
    public static string Description => "Needs the Admin role.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => [Role.Admin];

    public override ValueTask<EndpointResult<Pong>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<Pong>>(new Pong { Name = "gated" });
}

// A stand-in for the host's handler: no header is no result, the token "good" is an Admin, any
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

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], Scheme.Name);
        return Task.FromResult(
            AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)
            )
        );
    }
}

// A stand-in for a host whose default scheme does not judge a bearer token (a cookie scheme).
file sealed class NoResultHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(AuthenticateResult.NoResult());
}

// A stand-in for stock bearer middleware: any Authorization header is an Admin, whatever its form.
file sealed class AcceptAnyHeaderHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey("Authorization"))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], Scheme.Name);
        return Task.FromResult(
            AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)
            )
        );
    }
}
