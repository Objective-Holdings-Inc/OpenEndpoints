// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenEndpoints.Extensions;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class RuntimeHygieneTests
{
    [Test]
    public async Task DetailedErrors_set_before_registration_is_kept(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ProductionEnvironment());
        services.Configure<OpenEndpointsOptions>(static options => options.DetailedErrors = true);
        services.AddOpenEndpointsCore();
        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenEndpointsOptions>>().Value;

        await Assert.That(options.DetailedErrors).IsTrue();
    }

    [Test]
    public async Task DetailedErrors_defaults_to_the_development_environment(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ProductionEnvironment());
        services.AddOpenEndpointsCore();
        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenEndpointsOptions>>().Value;

        await Assert.That(options.DetailedErrors).IsFalse();
    }

    [Test]
    public async Task DetailedErrors_set_by_the_registration_callback_wins(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ProductionEnvironment());
        services.AddOpenEndpointsCore(static options => options.DetailedErrors = true);
        services.AddOpenEndpointsCore();
        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenEndpointsOptions>>().Value;

        await Assert.That(options.DetailedErrors).IsTrue();
        await Assert
            .That(
                provider.GetServices<Microsoft.AspNetCore.Diagnostics.IExceptionHandler>().Count()
            )
            .IsEqualTo(1);
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "OpenEndpoints.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
