// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenEndpoints.Handlers;
using OpenEndpoints.Runtime;

namespace OpenEndpoints.StartupExtensions;

public static class OpenEndpointsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services every endpoint host needs: <see cref="OpenEndpointsOptions"/>, the
    /// exception handler and problem details. It registers no endpoint and scans no assembly:
    /// the generated <c>AddOpenEndpoints()</c> calls it and then registers each endpoint type
    /// by name. <see cref="OpenEndpointsOptions.DetailedErrors"/> defaults to
    /// <see cref="HostEnvironmentEnvExtensions.IsDevelopment"/>; that default runs before every
    /// other options callback, so a host that sets the option wins whether its callback is
    /// registered before or after this call. Calling it more than once adds nothing twice.
    /// </summary>
    public static IServiceCollection AddOpenEndpointsCore(
        this IServiceCollection services,
        Action<OpenEndpointsOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<OpenEndpointsOptions>();
        if (!services.Any(static d => d.ImplementationType == typeof(DetailedErrorsDefault)))
        {
            services.Insert(
                0,
                ServiceDescriptor.Singleton<
                    IConfigureOptions<OpenEndpointsOptions>,
                    DetailedErrorsDefault
                >()
            );
        }

        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IExceptionHandler, GlobalExceptionHandler>()
        );
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<MatcherPolicy, OpenEndpointsRawPathPolicy>()
        );
        services.TryAddEnumerable(ServiceDescriptor.Singleton<MatcherPolicy, NotAllowedPolicy>());
        services.AddProblemDetails();
        return services;
    }

    private sealed class DetailedErrorsDefault(IHostEnvironment environment)
        : IConfigureOptions<OpenEndpointsOptions>
    {
        public void Configure(OpenEndpointsOptions options) =>
            options.DetailedErrors = environment.IsDevelopment();
    }
}
