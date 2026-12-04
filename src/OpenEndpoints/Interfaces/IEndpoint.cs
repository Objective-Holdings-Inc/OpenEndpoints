using System.Net;
using Microsoft.AspNetCore.Builder;
using MinimalEndpoints.Enums;

namespace MinimalEndpoints.Interfaces;

public interface IEndpoint
{
    public static abstract string Pattern { get; }

    public static abstract EndpointMethods Method { get; }

    public static abstract string Name { get; }
    public static abstract string DisplayName { get; }
    public static abstract string Description { get; }

    public static virtual IReadOnlyCollection<string> Tags { get; } = [];

    public static abstract IReadOnlyCollection<HttpStatusCode> Problems { get; }

    public static abstract IReadOnlyCollection<Enum>? Roles { get; }

    public static virtual void Configure(RouteHandlerBuilder builder) { }

    public static virtual bool IsObsolete => false;
}
