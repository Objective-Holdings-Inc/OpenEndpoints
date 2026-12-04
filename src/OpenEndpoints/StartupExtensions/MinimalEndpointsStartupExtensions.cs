using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using MinimalEndpoints.Endpoints;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Handlers;
using MinimalEndpoints.Interfaces;

namespace MinimalEndpoints.StartupExtensions;

public static class MinimalEndpointsStartupExtensions
{
    public static IServiceCollection ConfigureEndpoints(
        this IServiceCollection services,
        params Assembly[] assemblies
    )
    {
        //Perfect world this would be a source generator that was registering every one that it found
        //but this executes once on startup and is very fast because there are very few of them.
        var endpoints = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(x =>
                x is { IsAbstract: false, IsClass: true }
                && x.IsAssignableTo(typeof(EndpointBase))
                && x.IsAssignableTo(typeof(IEndpoint))
            );

        foreach (var endpointType in endpoints)
        {
            services.AddScoped(endpointType);

            services.AddScoped(sp => (EndpointBase)sp.GetRequiredService(endpointType));

            var aiEndpointInterface = endpointType
                .GetInterfaces()
                .FirstOrDefault(x =>
                    x.IsGenericType && (x.GetGenericTypeDefinition() == typeof(IAIEndpoint<,,>))
                );

            if (aiEndpointInterface is null)
            {
                continue;
            }

            services.AddScoped(aiEndpointInterface, sp => sp.GetRequiredService(endpointType));

            var aiEndpointGenericArguments = aiEndpointInterface.GetGenericArguments();
            var toAIFunction = typeof(AIExtensions)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m =>
                    m.Name == nameof(AIExtensions.ToAIFunction)
                    && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == aiEndpointGenericArguments.Length
                )
                .MakeGenericMethod(aiEndpointGenericArguments);
            var createAIFunction = CompileToAIFunctionFactory(toAIFunction, endpointType);

            services.AddKeyedScoped(
                endpointType.Name,
                (sp, _) => createAIFunction(sp.GetRequiredService(endpointType))
            );
        }

        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        return services;
    }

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
