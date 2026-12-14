// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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

    private readonly IValidator<TRequest>[] _validators = [.. validators];

    /// <summary>
    /// Runs every registered <see cref="IValidator{T}"/> in registration order and merges their
    /// failures per field, keeping each validator's messages in order.
    /// </summary>
    public async ValueTask<IReadOnlyDictionary<string, string[]>?> ValidateAsync(
        TRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        Dictionary<string, List<string>>? fields = null;
        foreach (var validator in _validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            if (result.IsValid)
            {
                continue;
            }

            fields ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var (field, messages) in result.ToDictionary())
            {
                if (!fields.TryGetValue(field, out var list))
                {
                    list = [];
                    fields[field] = list;
                }

                list.AddRange(messages);
            }
        }

        return fields?.ToDictionary(
            static pair => pair.Key,
            static pair => pair.Value.ToArray(),
            StringComparer.Ordinal
        );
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
