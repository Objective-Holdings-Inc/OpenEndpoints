using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Handlers;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.StartupExtensions;

public static class OpenEndpointsServiceCollectionExtensions
{
    [RequiresUnreferencedCode(
        "Scans assemblies for endpoint types. Generated AddOpenEndpoints() replaces this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Assembly scan of endpoint types. Generated AddOpenEndpoints() replaces this in a later slice. See docs/aot-baseline.md."
    )]
    public static IServiceCollection ConfigureEndpoints(
        this IServiceCollection services,
        params Assembly[] assemblies
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);

        services
            .AddOptions<OpenEndpointsOptions>()
            .Configure<IHostEnvironment>(
                (options, environment) => options.DetailedErrors = environment.IsDevelopment()
            );

        var endpoints = assemblies
            .SelectMany(static a => a.GetTypes())
            .Where(static x =>
                x is { IsAbstract: false, IsClass: true }
                && x.IsAssignableTo(typeof(EndpointBase))
                && x.IsAssignableTo(typeof(IEndpoint))
            );

        foreach (var endpointType in endpoints)
        {
            services.AddScoped(endpointType);
            services.AddScoped(sp => (EndpointBase)sp.GetRequiredService(endpointType));
        }

        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        return services;
    }
}
