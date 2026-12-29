// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Reflection;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenEndpoints.Abstractions;
using OpenEndpoints.AI;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.AI.Tests;

public sealed class AiAdapterTests
{
    [Test]
    public async Task AddOpenEndpointsAi_registers_a_keyed_function(
        CancellationToken cancellationToken = default
    )
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment, TestHostEnvironment>();
        services.AddOpenEndpointsCore();
        services.AddScoped<EchoAiEndpoint>();
        services.AddOpenEndpointsAi(typeof(EchoAiEndpoint).Assembly);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var fn = scope.ServiceProvider.GetRequiredKeyedService<AIFunction>(
            typeof(EchoAiEndpoint).GetTypeInfo().Name
        );
        await Assert.That(fn.Name).IsEqualTo(EchoAiEndpoint.Name);

        var result = await fn.InvokeAsync(
            new AIFunctionArguments(StringComparer.OrdinalIgnoreCase)
            {
                ["request"] = new EchoRequest { Name = "bot" },
            },
            cancellationToken
        );
        await Assert.That(result).IsNotNull();
    }

    [Test]
    public async Task ToAIFunction_throws_on_an_outcome_arm(
        CancellationToken cancellationToken = default
    )
    {
        var endpoint = new EchoAiEndpoint { ForceError = true };
        var fn = endpoint.ToAIFunction<EchoAiEndpoint, EchoRequest, EchoResponse>();
        await Assert
            .That(async () =>
                await fn.InvokeAsync(
                    new AIFunctionArguments(StringComparer.OrdinalIgnoreCase)
                    {
                        ["request"] = new EchoRequest { Name = "x" },
                    },
                    cancellationToken
                )
            )
            .Throws<Exception>();
    }
}

file sealed record EchoRequest
{
    public string Name { get; init; } = "";
}

file sealed record EchoResponse
{
    public required string Name { get; init; }
}

file sealed class EchoAiEndpoint
    : RequestResponseEndpoint<EchoAiEndpoint, EchoRequest, EchoResponse>,
        IAIEndpoint<EchoAiEndpoint, EchoRequest, EchoResponse>,
        IEndpoint
{
    public bool ForceError { get; init; }
    public string AIUsageDescription => "echo for tools";

    public static string Pattern => "/ai-echo";
    public static EndpointMethods Method => EndpointMethods.Post;
    public static string Name => nameof(EchoAiEndpoint);
    public static string DisplayName => "AI Echo";
    public static string Description => "ai";
    public static IReadOnlyCollection<System.Net.HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    )
    {
        if (ForceError)
        {
            return ValueTask.FromResult<EndpointResult<EchoResponse>>(
                new ValidationError(
                    new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["Name"] = ["bad"],
                    },
                    "bad"
                )
            );
        }

        return ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
    }
}

file sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "OpenEndpoints.AI.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
        new Microsoft.Extensions.FileProviders.NullFileProvider();
}
