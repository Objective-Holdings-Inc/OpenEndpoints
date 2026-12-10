using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using OpenEndpoints.Abstractions;

namespace OpenEndpoints.Extensions;

public static class OpenEndpointsExtensions
{
    internal static async Task<IResult?> Validate<TRequest>(
        this IRequestValidator<TRequest>? validator,
        TRequest request,
        CancellationToken cancellationToken
    )
    {
        if (validator is null)
        {
            return null;
        }

        var errors = await validator.ValidateAsync(request, cancellationToken);
        return errors is { Count: > 0 } ? new ValidationError(errors).MapError() : null;
    }

    public static RouteHandlerBuilder AcceptsFormData<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : notnull =>
        builder.DisableAntiforgery().Accepts<TRequest>("multipart/form-data");
}
