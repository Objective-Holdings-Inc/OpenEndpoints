// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.Extensions;

public static class RegistrationExtensions
{
    extension(RouteHandlerBuilder builder)
    {
        internal void ApplyProblems<TEndpoint>()
            where TEndpoint : IEndpoint
        {
            builder.ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);
            foreach (var statusCode in TEndpoint.Problems)
            {
                builder.ProducesProblem((int)statusCode);
            }

            if (TEndpoint.Problems.All(p => p != HttpStatusCode.InternalServerError))
            {
                builder.ProducesProblem(StatusCodes.Status500InternalServerError);
            }
        }

        internal void ApplySecurity<TEndpoint>()
            where TEndpoint : IEndpoint
        {
            Runtime.CredentialGate.Apply(builder, anonymous: TEndpoint.Roles is null);
            if (TEndpoint.Roles is null)
            {
                builder.AllowAnonymous();
            }
            else
            {
                builder.RequireAuthorization(b =>
                {
                    b.RequireRole(TEndpoint.Roles.Select(e => e.ToString()));
                });
            }
        }

        internal void ApplyMetadata<TEndpoint>()
            where TEndpoint : IEndpoint
        {
            Runtime.EndpointTelemetry.Apply(
                builder,
                TEndpoint.Name,
                TEndpoint.Method.ToHttpMethod().Method
            );
            builder
                .WithName(TEndpoint.Name)
                .WithDescription(TEndpoint.Description)
                .WithTags([.. TEndpoint.Tags])
                .WithMetadata(new Runtime.OpenEndpointsRouteMetadata());

            if (TEndpoint.IsObsolete)
            {
                builder.WithMetadata(new ObsoleteAttribute());
            }

            if (!string.IsNullOrWhiteSpace(TEndpoint.DisplayName))
            {
                builder.WithDisplayName(TEndpoint.DisplayName);
            }
        }

        internal RouteHandlerBuilder ApplyFileProduces()
        {
            builder.Produces<byte[]>(
                StatusCodes.Status200OK,
                contentType: "application/octet-stream"
            );
            return builder;
        }
    }
}
