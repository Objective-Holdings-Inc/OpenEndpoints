using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Extensions;
using OpenEndpoints.Handlers;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.StartupExtensions;

public static class OpenEndpointsServiceCollectionExtensions
{
    [RequiresUnreferencedCode(
        "Scans assemblies for endpoint types. Generated AddOpenEndpoints() replaces this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Compiles a generic AI function factory per endpoint. Generated closed factories replace this in a later slice. See docs/aot-baseline.md."
    )]
    public static IServiceCollection ConfigureEndpoints(
        this IServiceCollection services,
        params Assembly[] assemblies
    )
    {
        services
            .AddOptions<OpenEndpointsOptions>()
            .Configure<IHostEnvironment>(
                (options, environment) => options.DetailedErrors = environment.IsDevelopment()
            );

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

            services.AddKeyedScoped(endpointType.Name, (sp, _) =>
                createAIFunction(sp.GetRequiredService(endpointType))
            );
        }

        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        return services;
    }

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
