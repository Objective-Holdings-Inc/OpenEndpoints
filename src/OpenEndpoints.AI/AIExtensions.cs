// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.AI;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.AI;

public static class AIExtensions
{
    [RequiresUnreferencedCode(
        "AIFunctionFactory reflects over the delegate. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "AIFunctionFactory reflects over the delegate. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    public static AIFunction ToAIFunction<TEndpoint, TRequest, TResponse>(this TEndpoint endpoint)
        where TEndpoint : IAIEndpoint<TEndpoint, TRequest, TResponse>, IEndpoint
        where TResponse : notnull
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return AIFunctionFactory.Create(HandleAsync, TEndpoint.Name, endpoint.AIUsageDescription);

        async Task<TResponse> HandleAsync(TRequest request)
        {
            var result = await endpoint.HandleAsync(request, CancellationToken.None);

            if (result.Value is Outcome outcome)
            {
                throw outcome.MapException();
            }

            return (TResponse)result.Value!;
        }
    }
}
