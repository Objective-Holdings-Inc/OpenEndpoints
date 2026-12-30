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
                .WithTags([.. TEndpoint.Tags]);

            if (TEndpoint.IsObsolete)
            {
                builder.WithMetadata(new ObsoleteAttribute());
            }

            if (!string.IsNullOrWhiteSpace(TEndpoint.DisplayName))
            {
                builder.WithDisplayName(TEndpoint.DisplayName);
            }
        }

        internal RouteHandlerBuilder ApplyFileProduces(string contentType)
        {
            builder.Produces<byte[]>(
                StatusCodes.Status200OK,
                contentType: ValidateFileContentType(contentType)
            );
            return builder;
        }
    }

    internal static string ValidateFileContentType(string? contentType)
    {
        if (contentType is null || !IsValidMediaType(contentType))
        {
            throw new ArgumentException(
                "File endpoint ContentType must be a valid media type in 'type/subtype' form with no whitespace or control characters.",
                nameof(contentType)
            );
        }

        return contentType;
    }

    private static bool IsValidMediaType(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        var slash = -1;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '/')
            {
                if (slash >= 0)
                {
                    return false;
                }

                slash = i;
                continue;
            }

            if (!IsTokenChar(c))
            {
                return false;
            }
        }

        return slash > 0 && slash < value.Length - 1;
    }

    private static bool IsTokenChar(char c) =>
        c switch
        {
            >= 'a' and <= 'z' => true,
            >= 'A' and <= 'Z' => true,
            >= '0' and <= '9' => true,
            '!'
            or '#'
            or '$'
            or '%'
            or '&'
            or '\''
            or '*'
            or '+'
            or '-'
            or '.'
            or '^'
            or '_'
            or '`'
            or '|'
            or '~' => true,
            _ => false,
        };
}
