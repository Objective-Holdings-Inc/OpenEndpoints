// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net.Http.Json;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.FluentValidation;
using OpenEndpoints.Interfaces;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.FluentValidation.Tests;

public sealed class FluentValidationAdapterTests
{
    [Test]
    public async Task Adapter_returns_null_when_the_request_is_valid()
    {
        var validator = new FluentValidationRequestValidator<EchoRequest>([new EchoRequestRules()]);
        var errors = await validator.ValidateAsync(
            new EchoRequest { Name = "Ada" },
            CancellationToken.None
        );
        await Assert.That(errors).IsNull();
    }

    [Test]
    public async Task Adapter_returns_field_errors_when_the_request_is_invalid()
    {
        var validator = new FluentValidationRequestValidator<EchoRequest>([new EchoRequestRules()]);
        var errors = await validator.ValidateAsync(
            new EchoRequest { Name = "" },
            CancellationToken.None
        );
        await Assert.That(errors).IsNotNull();
        await Assert.That(errors!.ContainsKey("Name")).IsTrue();
    }

    [Test]
    public async Task Adapter_runs_every_registered_validator_and_merges_their_fields()
    {
        var validator = new FluentValidationRequestValidator<EchoRequest>([
            new EchoRequestRules(),
            new EchoRequestLengthRules(),
            new EchoRequestNameRules(),
        ]);
        var errors = await validator.ValidateAsync(
            new EchoRequest { Name = "" },
            CancellationToken.None
        );
        await Assert.That(errors).IsNotNull();
        await Assert.That(errors!.ContainsKey("Name")).IsTrue();
        await Assert.That(errors.ContainsKey("Length")).IsTrue();
        await Assert.That(errors["Name"].Length).IsEqualTo(2);
    }

    [Test]
    public async Task Adapter_returns_null_when_no_inner_validator_is_registered()
    {
        var validator = new FluentValidationRequestValidator<EchoRequest>([]);
        var errors = await validator.ValidateAsync(
            new EchoRequest { Name = "" },
            CancellationToken.None
        );
        await Assert.That(errors).IsNull();
    }

    [Test]
    public async Task Host_returns_422_when_fluent_validation_rejects_the_body(
        CancellationToken cancellationToken = default
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IHostEnvironment, TestHostEnvironment>();
        builder.Services.AddOpenEndpointsCore();
        builder.Services.AddScoped<EchoPostEndpoint>();
        builder.Services.AddSingleton<IValidator<EchoRequest>, EchoRequestRules>();
        builder.Services.AddOpenEndpointsFluentValidation();

        await using var app = builder.Build();
        EchoPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var bad = await client.PostAsJsonAsync(
            "/echo",
            new EchoRequest { Name = "" },
            cancellationToken
        );
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status422UnprocessableEntity);

        using var ok = await client.PostAsJsonAsync(
            "/echo",
            new EchoRequest { Name = "Ada" },
            cancellationToken
        );
        ok.EnsureSuccessStatusCode();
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

file sealed class EchoRequestRules : AbstractValidator<EchoRequest>
{
    public EchoRequestRules() => RuleFor(x => x.Name).NotEmpty();
}

file sealed class EchoRequestLengthRules : AbstractValidator<EchoRequest>
{
    public EchoRequestLengthRules() =>
        RuleFor(x => x.Name.Length).GreaterThan(0).OverridePropertyName("Length");
}

file sealed class EchoRequestNameRules : AbstractValidator<EchoRequest>
{
    public EchoRequestNameRules() => RuleFor(x => x.Name).MinimumLength(1);
}

file sealed class EchoPostEndpoint
    : RequestResponseEndpoint<EchoPostEndpoint, EchoRequest, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/echo";
    public static EndpointMethods Method => EndpointMethods.Post;
    public static string Name => nameof(EchoPostEndpoint);
    public static string DisplayName => "Echo";
    public static string Description => "echo";
    public static IReadOnlyCollection<System.Net.HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
}

file sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "OpenEndpoints.FluentValidation.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
        new Microsoft.Extensions.FileProviders.NullFileProvider();
}
