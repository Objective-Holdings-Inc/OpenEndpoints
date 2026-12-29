// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Runtime;

namespace OpenEndpoints.Endpoints;

public abstract class RequestEndpoint<TEndpoint, TRequest> : EndpointBase, IEndpointRegistration
    where TEndpoint : RequestEndpoint<TEndpoint, TRequest>, IEndpoint
    where TRequest : notnull
{
    public abstract ValueTask<EndpointSuccessResult> HandleAsync(
        TRequest request,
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
    private static RouteHandlerBuilder MapMethod(IEndpointRouteBuilder builder)
    {
        var handler = TEndpoint.Method.ToRequestLocation() switch
        {
            RequestLocations.Parameters => builder.MapMethods(
                TEndpoint.Pattern,
                [TEndpoint.Method.ToHttpMethod().Method],
                (
                    [AsParameters] TRequest request,
                    [FromServices] TEndpoint endpoint,
                    [FromServices] IRequestValidator<TRequest>? validator,
                    CancellationToken cancellationToken
                ) => HandleRequestAsync(request, endpoint, validator, cancellationToken)
            ),
            RequestLocations.Form => builder
                .MapMethods(
                    TEndpoint.Pattern,
                    [TEndpoint.Method.ToHttpMethod().Method],
                    (
                        [FromForm] TRequest request,
                        [FromServices] TEndpoint endpoint,
                        [FromServices] IRequestValidator<TRequest>? validator,
                        CancellationToken cancellationToken
                    ) => HandleRequestAsync(request, endpoint, validator, cancellationToken)
                )
                .AcceptsFormData<TRequest>()
                .DisableAntiforgery(),
            RequestLocations.Body => builder
                .MapMethods(
                    TEndpoint.Pattern,
                    [TEndpoint.Method.ToHttpMethod().Method],
                    (
                        [FromBody] TRequest request,
                        [FromServices] TEndpoint endpoint,
                        [FromServices] IRequestValidator<TRequest>? validator,
                        CancellationToken cancellationToken
                    ) => HandleRequestAsync(request, endpoint, validator, cancellationToken)
                )
                .Accepts<TRequest>("application/json"),
            _ => throw new NotSupportedException(),
        };

        handler.Produces(
            TEndpoint.Method == EndpointMethods.Get
                ? StatusCodes.Status200OK
                : StatusCodes.Status202Accepted
        );

        return handler;
    }

    private static async ValueTask<IResult> HandleRequestAsync(
        TRequest request,
        TEndpoint endpoint,
        IRequestValidator<TRequest>? validator,
        CancellationToken cancellationToken
    )
    {
        if (
            validator is not null
            && await validator.Validate(request, cancellationToken) is { } validationProblem
        )
        {
            return validationProblem;
        }

        var result = await endpoint.HandleAsync(request, cancellationToken);

        return result.ToHttpErrorResult<TEndpoint>();
    }
}
