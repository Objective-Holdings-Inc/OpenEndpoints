using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// What this library owns of REST authentication for an anonymous operation (issue OpenEndpoints-archive#51): an
/// endpoint with <c>Roles</c> null is mapped allow-anonymous and one with roles requires them. The
/// judgment of an <c>Authorization</c> header (a missing, malformed or refused token) belongs to
/// the host's authentication handler; <c>docs/rest-authentication.md</c> states that contract. The
/// handler of these tests is a stand-in that accepts the one token <c>good</c>.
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
        await Assert.That(gated.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private static RouteEndpoint EndpointOf(WebApplication app, string route) =>
        app
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Single(e => string.Equals(e.RoutePattern.RawText, route, StringComparison.Ordinal));

    private static async Task<WebApplication> StartAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder.Services.AddLogging();
        builder.Services.AddHttpContextAccessor();
        builder
            .Services.AddAuthentication(SCHEME)
            .AddScheme<AuthenticationSchemeOptions, GoodTokenHandler>(SCHEME, null);
        builder.Services.AddAuthorization();
        builder.Services.AddOpenEndpointsCore();
        builder.Services.AddScoped<AnonymousEndpoint>();
        builder.Services.AddScoped<GatedEndpoint>();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        AnonymousEndpoint.Register(app);
        GatedEndpoint.Register(app);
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
