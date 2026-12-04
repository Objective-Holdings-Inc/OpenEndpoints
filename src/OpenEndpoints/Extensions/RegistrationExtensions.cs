using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using MinimalEndpoints.Interfaces;

namespace MinimalEndpoints.Extensions;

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
            builder
                .WithName(TEndpoint.Name)
                .WithDescription(TEndpoint.Description)
                .WithTags([.. TEndpoint.Tags])
                .AddOpenApiOperationTransformer(
                    (operation, _, _) =>
                    {
                        operation.Deprecated = TEndpoint.IsObsolete;
                        return Task.CompletedTask;
                    }
                );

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
