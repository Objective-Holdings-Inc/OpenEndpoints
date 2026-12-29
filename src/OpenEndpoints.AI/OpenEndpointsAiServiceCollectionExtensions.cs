// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.AI;

public static class OpenEndpointsAiServiceCollectionExtensions
{
    [RequiresUnreferencedCode(
        "Scans assemblies for IAIEndpoint types and compiles AI function factories. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Compiles a generic AI function factory per endpoint. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    public static IServiceCollection AddOpenEndpointsAi(
        this IServiceCollection services,
        params Assembly[] assemblies
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);

        var endpoints = assemblies
            .SelectMany(static a => a.GetTypes())
            .Where(static x =>
                x is { IsAbstract: false, IsClass: true }
                && x.IsAssignableTo(typeof(EndpointBase))
                && x.IsAssignableTo(typeof(IEndpoint))
            );

        foreach (var endpointType in endpoints)
        {
            var aiEndpointInterface = endpointType
                .GetInterfaces()
                .FirstOrDefault(static x =>
                    x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IAIEndpoint<,,>)
                );

            if (aiEndpointInterface is null)
            {
                continue;
            }

            services.AddScoped(aiEndpointInterface, sp => sp.GetRequiredService(endpointType));

            var aiEndpointGenericArguments = aiEndpointInterface.GetGenericArguments();
            var toAIFunction = typeof(AIExtensions)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(static m =>
                    m.Name == nameof(AIExtensions.ToAIFunction)
                    && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == 3
                )
                .MakeGenericMethod(aiEndpointGenericArguments);
            var createAIFunction = CompileToAIFunctionFactory(toAIFunction, endpointType);

            services.AddKeyedScoped(endpointType.Name, (sp, _) =>
                createAIFunction(sp.GetRequiredService(endpointType))
            );
        }

        return services;
    }

    [RequiresUnreferencedCode(
        "Expression.Compile of the AI function factory. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Expression.Compile of the AI function factory. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    private static Func<object, AIFunction> CompileToAIFunctionFactory(
        MethodInfo toAIFunctionMethod,
        Type endpointType
    )
    {
        var endpointParam = Expression.Parameter(typeof(object), "endpoint");
        var instance = Expression.Convert(endpointParam, endpointType);
        var call = Expression.Call(toAIFunctionMethod, instance);
        return Expression.Lambda<Func<object, AIFunction>>(call, endpointParam).Compile();
    }
}
