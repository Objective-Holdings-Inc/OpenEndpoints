using System.Diagnostics.CodeAnalysis;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenEndpoints.Abstractions;

namespace OpenEndpoints.FluentValidation;

/// <summary>
/// Wraps a FluentValidation <see cref="IValidator{T}"/> as an
/// <see cref="IRequestValidator{TRequest}"/>. Not Native AOT compatible.
/// </summary>
[RequiresUnreferencedCode(AotMessage)]
[RequiresDynamicCode(AotMessage)]
public sealed class FluentValidationRequestValidator<TRequest>(
    IEnumerable<IValidator<TRequest>> validators
) : IRequestValidator<TRequest>
{
    private const string AotMessage =
        "FluentValidation builds rules from expression trees and reflection. This adapter is not Native AOT compatible. Implement IRequestValidator<T> directly for AOT. See docs/aot-baseline.md.";

    private readonly IValidator<TRequest>? _validator = validators.FirstOrDefault();

    public async ValueTask<IReadOnlyDictionary<string, string[]>?> ValidateAsync(
        TRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_validator is null)
        {
            return null;
        }

        var result = await _validator.ValidateAsync(request, cancellationToken);
        if (result.IsValid)
        {
            return null;
        }

        return new Dictionary<string, string[]>(result.ToDictionary(), StringComparer.Ordinal);
    }
}

/// <summary>
/// Registers the open-generic FluentValidation adapter for
/// <see cref="IRequestValidator{TRequest}"/>.
/// </summary>
public static class FluentValidationServiceCollectionExtensions
{
    [RequiresUnreferencedCode(
        "FluentValidationRequestValidator is not Native AOT compatible. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "FluentValidationRequestValidator is not Native AOT compatible. See docs/aot-baseline.md."
    )]
    public static IServiceCollection AddOpenEndpointsFluentValidation(
        this IServiceCollection services
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddTransient(
            typeof(IRequestValidator<>),
            typeof(FluentValidationRequestValidator<>)
        );
        return services;
    }
}
