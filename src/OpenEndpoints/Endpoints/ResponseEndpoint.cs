// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Runtime;

namespace OpenEndpoints.Endpoints;

public abstract class ResponseEndpoint<TEndpoint, TResponse> : EndpointBase, IEndpointRegistration
    where TEndpoint : ResponseEndpoint<TEndpoint, TResponse>, IEndpoint
    where TResponse : notnull
{
    public abstract ValueTask<EndpointResult<TResponse>> HandleAsync(
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Maps the endpoint: its generated handler when the generated <c>MapOpenEndpoints()</c>
    /// installed one, else the dynamic path while <see cref="DynamicRegistration.IsSupported"/>.
    /// </summary>
    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2026",
        Justification = DynamicRegistration.GUARDED
    )]
    public static RouteHandlerBuilder Register(IEndpointRouteBuilder builder)
    {
        if (GeneratedEndpoint<TEndpoint>.Map is { } generated)
        {
            return generated(builder);
        }

        if (RuntimeFeature.IsDynamicCodeSupported && DynamicRegistration.IsSupported)
        {
            return RegisterDynamic(builder);
        }

        throw DynamicRegistration.NotGenerated(typeof(TEndpoint).Name);
    }

    [RequiresUnreferencedCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    private static RouteHandlerBuilder RegisterDynamic(IEndpointRouteBuilder builder)
    {
        var handler = MapMethod(builder);

        if (TEndpoint.Method == EndpointMethods.FormPost)
        {
            handler.DisableAntiforgery();
        }

        handler.ApplyProblems<TEndpoint>();
        handler.ApplySecurity<TEndpoint>();
        handler.ApplyMetadata<TEndpoint>();
        TEndpoint.Configure(handler);

        return handler;
    }

    [RequiresUnreferencedCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    private static RouteHandlerBuilder MapMethod(IEndpointRouteBuilder builder) =>
        builder
            .MapMethods(
                TEndpoint.Pattern,
                [TEndpoint.Method.ToHttpMethod().Method],
                async ([FromServices] TEndpoint endpoint, CancellationToken cancellationToken) =>
                {
                    var result = await endpoint.HandleAsync(cancellationToken);

                    return result.ToHttpResult<TEndpoint, TResponse>();
                }
            )
            .Produces<TResponse>();
}
