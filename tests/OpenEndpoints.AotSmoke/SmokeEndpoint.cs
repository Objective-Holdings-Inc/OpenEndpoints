using System.Net;
using OpenEndpoints;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.AotSmoke;

public sealed class SmokeEndpoint : ResponseEndpoint<SmokeEndpoint, SmokeDto>, IEndpoint
{
    public static string Pattern => "/smoke";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "Smoke";

    public static string DisplayName => "Smoke";

    public static string Description => "AOT document smoke.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<SmokeDto>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        EndpointResult<SmokeDto> result = new SmokeDto { Ok = true };
        return ValueTask.FromResult(result);
    }
}

public sealed record SmokeDto
{
    public required bool Ok { get; init; }
}
