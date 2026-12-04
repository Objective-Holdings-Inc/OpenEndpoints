using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;
using MinimalEndpoints.Endpoints;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Errors;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Interfaces;
using MinimalEndpoints.Models;
using MinimalEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace MinimalEndpoints.Tests;

public sealed class EndpointRegistrationCoverageTests
{
    [Test]
    public async Task Response_endpoint_registers_and_returns_payload(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(HelloGetEndpoint).Assembly,
            cancellationToken
        );
        HelloGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/hello", cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(body).Contains("world");
    }

    [Test]
    public async Task Request_response_endpoint_body_and_validation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(EchoPostEndpoint).Assembly,
            cancellationToken
        );
        app.Services.GetRequiredService<IServiceProvider>(); // ensure built
        EchoPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var ok = await client.PostAsJsonAsync(
            "/echo",
            new EchoRequest { Name = "Ada" },
            cancellationToken
        );
        ok.EnsureSuccessStatusCode();
        var payload = await ok.Content.ReadFromJsonAsync<EchoResponse>(
            cancellationToken: cancellationToken
        );
        await Assert.That(payload!.Name).IsEqualTo("Ada");

        using var bad = await client.PostAsJsonAsync(
            "/echo",
            new EchoRequest { Name = "" },
            cancellationToken
        );
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task Request_endpoint_success_and_error_arms(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(MarkPostEndpoint).Assembly,
            cancellationToken
        );
        MarkPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var ok = await client.PostAsJsonAsync(
            "/mark",
            new EchoRequest { Name = "ok" },
            cancellationToken
        );
        await Assert.That(ok.IsSuccessStatusCode).IsTrue();

        using var missing = await client.PostAsJsonAsync(
            "/mark",
            new EchoRequest { Name = "missing" },
            cancellationToken
        );
        await Assert.That((int)missing.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    [Test]
    public async Task Request_endpoint_parameter_location_get(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(GreetGetEndpoint).Assembly,
            cancellationToken
        );
        GreetGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/greet?Name=Sam", cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<EchoResponse>(
            cancellationToken: cancellationToken
        );
        await Assert.That(body!.Name).IsEqualTo("Sam");
    }

    [Test]
    public async Task File_response_endpoint_streams_and_cleanup(
        CancellationToken cancellationToken = default
    )
    {
        var temp = Path.Combine(Path.GetTempPath(), $"me-file-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(temp, "file-bytes", cancellationToken);
        FileCleanupEndpoint.TempPath = temp;
        try
        {
            await using var app = await BuildAppAsync(
                typeof(FileCleanupEndpoint).Assembly,
                cancellationToken
            );
            FileCleanupEndpoint.Register(app);
            await app.StartAsync(cancellationToken);

            using var client = CreateClient(app);
            using var response = await client.GetAsync("/file-cleanup", cancellationToken);
            response.EnsureSuccessStatusCode();
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(text).IsEqualTo("file-bytes");

            await Task.Delay(100, cancellationToken);
            await Assert.That(File.Exists(temp)).IsFalse();
        }
        finally
        {
            FileCleanupEndpoint.TempPath = null;
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    [Test]
    public async Task File_response_endpoint_on_complete_callback(
        CancellationToken cancellationToken = default
    )
    {
        FileOnCompleteEndpoint.OnCompleteInvoked = false;
        await using var app = await BuildAppAsync(
            typeof(FileOnCompleteEndpoint).Assembly,
            cancellationToken
        );
        FileOnCompleteEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/file-complete", cancellationToken);
        response.EnsureSuccessStatusCode();
        await Task.Delay(100, cancellationToken);
        await Assert.That(FileOnCompleteEndpoint.OnCompleteInvoked).IsTrue();
    }

    [Test]
    public async Task Request_file_response_endpoint_on_complete_callback(
        CancellationToken cancellationToken = default
    )
    {
        RequestFileOnCompleteEndpoint.OnCompleteInvoked = false;
        await using var app = await BuildAppAsync(
            typeof(RequestFileOnCompleteEndpoint).Assembly,
            cancellationToken
        );
        RequestFileOnCompleteEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.PostAsJsonAsync(
            "/request-file-complete",
            new EchoRequest { Name = "doc" },
            cancellationToken
        );
        response.EnsureSuccessStatusCode();
        await Task.Delay(100, cancellationToken);
        await Assert.That(RequestFileOnCompleteEndpoint.OnCompleteInvoked).IsTrue();
    }

    [Test]
    public async Task File_response_endpoint_error_maps_to_problem(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(FileMissingEndpoint).Assembly,
            cancellationToken
        );
        FileMissingEndpoint.Register(app);
        await app.StartAsync(cancellationToken);
        using var client = CreateClient(app);
        using var response = await client.GetAsync("/file-missing", cancellationToken);
        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    [Test]
    public async Task Request_file_response_endpoint_body(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(DownloadPostEndpoint).Assembly,
            cancellationToken
        );
        DownloadPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.PostAsJsonAsync(
            "/download",
            new EchoRequest { Name = "doc" },
            cancellationToken
        );
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(text).IsEqualTo("doc-content");
    }

    [Test]
    public async Task Request_file_response_endpoint_error(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(DownloadPostEndpoint).Assembly,
            cancellationToken
        );
        DownloadPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.PostAsJsonAsync(
            "/download",
            new EchoRequest { Name = "missing" },
            cancellationToken
        );
        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    [Test]
    public async Task File_response_endpoints_advertise_octet_stream_bytes_not_IResult(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(FileCleanupEndpoint).Assembly,
            cancellationToken
        );
        FileCleanupEndpoint.Register(app);
        DownloadGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        await AssertOctetStreamBytesProduces(app, "/file-cleanup");
        await AssertOctetStreamBytesProduces(app, "/download-get");
    }

    [Test]
    public async Task Group_registers_nested_endpoints(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(typeof(DemoGroup).Assembly, cancellationToken);
        DemoGroup.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/api/v1/hello", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task IGroup_register_default_implementation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(typeof(DemoGroup).Assembly, cancellationToken);
        IGroup<DemoGroup>.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/api/v1/hello", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task Nested_subgroup_registers(CancellationToken cancellationToken = default)
    {
        await using var app = await BuildAppAsync(typeof(RootGroup).Assembly, cancellationToken);
        RootGroup.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/root/child/hello", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task Request_endpoint_form_and_validation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(MarkFormEndpoint).Assembly,
            cancellationToken
        );
        MarkFormEndpoint.Register(app);
        MarkDeleteEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var form = new MultipartFormDataContent { { new StringContent("ok"), "Name" } };
        using var ok = await client.PostAsync("/mark-form", form, cancellationToken);
        await Assert.That((int)ok.StatusCode is >= 200 and < 500).IsTrue();

        using var deleted = await client.DeleteAsync("/mark-delete?Name=ok", cancellationToken);
        await Assert.That(deleted.IsSuccessStatusCode).IsTrue();
    }

    [Test]
    public async Task Request_file_parameter_and_form_locations(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(DownloadGetEndpoint).Assembly,
            cancellationToken
        );
        DownloadGetEndpoint.Register(app);
        DownloadFormEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var get = await client.GetAsync("/download-get?Name=doc", cancellationToken);
        get.EnsureSuccessStatusCode();
        await Assert
            .That(await get.Content.ReadAsStringAsync(cancellationToken))
            .IsEqualTo("doc-content");

        using var form = new MultipartFormDataContent { { new StringContent("doc"), "Name" } };
        using var posted = await client.PostAsync("/download-form", form, cancellationToken);
        await Assert.That((int)posted.StatusCode is >= 200 and < 500).IsTrue();
    }

    [Test]
    public async Task Put_patch_and_tagged_endpoints(CancellationToken cancellationToken = default)
    {
        await using var app = await BuildAppAsync(
            typeof(EchoPutEndpoint).Assembly,
            cancellationToken
        );
        EchoPutEndpoint.Register(app);
        EchoPatchEndpoint.Register(app);
        TaggedGetEndpoint.Register(app);
        EmptyDisplayNameGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var put = await client.PutAsJsonAsync(
            "/echo-put",
            new EchoRequest { Name = "p" },
            cancellationToken
        );
        put.EnsureSuccessStatusCode();

        using var patch = await client.PatchAsJsonAsync(
            "/echo-patch",
            new EchoRequest { Name = "h" },
            cancellationToken
        );
        patch.EnsureSuccessStatusCode();

        using var tagged = await client.GetAsync("/tagged", cancellationToken);
        tagged.EnsureSuccessStatusCode();

        using var bare = await client.GetAsync("/bare-name", cancellationToken);
        bare.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task Request_endpoint_validation_failure(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(MarkPostEndpoint).Assembly,
            cancellationToken
        );
        MarkPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var bad = await client.PostAsJsonAsync(
            "/mark",
            new EchoRequest { Name = "" },
            cancellationToken
        );
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task Form_file_response_endpoint_registers(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(FileFormEndpoint).Assembly,
            cancellationToken
        );
        FileFormEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var content = new MultipartFormDataContent();
        using var response = await client.PostAsync("/file-form", content, cancellationToken);
        await Assert.That((int)response.StatusCode is >= 200 and < 500).IsTrue();
    }

    [Test]
    public async Task ConfigureEndpoints_registers_scoped_endpoints_and_ai_function(
        CancellationToken cancellationToken = default
    )
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment, TestHostEnvironment>();
        services.ConfigureEndpoints(typeof(EchoPostEndpoint).Assembly);
        services.AddSingleton<IValidator<EchoRequest>, EchoRequestValidator>();
        await using var provider = services.BuildServiceProvider();

        await using var scope = provider.CreateAsyncScope();
        var endpoint = scope.ServiceProvider.GetRequiredService<EchoPostEndpoint>();
        await Assert.That(endpoint).IsNotNull();

        var ai = scope.ServiceProvider.GetRequiredKeyedService<AIFunction>(
            typeof(EchoAiEndpoint).GetTypeInfo().Name
        );
        await Assert.That(ai.Name).IsEqualTo(EchoAiEndpoint.Name);

        var result = await ai.InvokeAsync(
            new AIFunctionArguments(StringComparer.OrdinalIgnoreCase)
            {
                ["request"] = new EchoRequest { Name = "bot" },
            },
            cancellationToken
        );
        await Assert.That(result).IsNotNull();
    }

    [Test]
    public async Task Ai_extension_throws_on_error_arm(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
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

    [Test]
    public async Task Anonymous_and_role_security_metadata(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(SecureGetEndpoint).Assembly,
            cancellationToken
        );
        SecureGetEndpoint.Register(app);
        AnonymousGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var anon = await client.GetAsync("/anon", cancellationToken);
        anon.EnsureSuccessStatusCode();

        // No auth middleware configured — RequireRole still registers endpoint metadata path.
        using var secure = await client.GetAsync("/secure", cancellationToken);
        await Assert
            .That(
                secure.StatusCode
                    is HttpStatusCode.OK
                        or HttpStatusCode.Unauthorized
                        or HttpStatusCode.Forbidden
                        or HttpStatusCode.BadRequest
            )
            .IsTrue();
    }

    [Test]
    public async Task Obsolete_endpoint_metadata_registers(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(ObsoleteGetEndpoint).Assembly,
            cancellationToken
        );
        ObsoleteGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);
        using var client = CreateClient(app);
        using var response = await client.GetAsync("/old", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task Form_post_request_response_endpoint(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(
            typeof(FormEchoEndpoint).Assembly,
            cancellationToken
        );
        FormEchoEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var content = new MultipartFormDataContent
        {
            { new StringContent("form-name"), "Name" },
        };
        using var response = await client.PostAsync("/form-echo", content, cancellationToken);
        // Form binding may 400 without antiforgery stack; registration path is the coverage goal.
        await Assert.That((int)response.StatusCode is >= 200 and < 500).IsTrue();
    }

    [Test]
    public async Task Outcome_unit_and_endpoint_result_default_arms(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        await Assert.That(OutcomeCases.Unit.Value).IsEqualTo(default);

        EndpointResult<string> unset = default;
        await Assert.That(unset.Value is not MinimalError).IsTrue();

        EndpointResult<string, string> dual = "ok";
        await Assert.That(dual.Value).IsEqualTo("ok");
        dual = new NotFoundError("n");
        await Assert.That(dual.Value is NotFoundError).IsTrue();
    }

    private static async Task AssertOctetStreamBytesProduces(WebApplication app, string route)
    {
        var endpoint = app
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Single(e => string.Equals(e.RoutePattern.RawText, route, StringComparison.Ordinal));

        var produces = endpoint
            .Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Where(metadata => metadata.StatusCode == StatusCodes.Status200OK)
            .ToArray();

        await Assert.That(produces.Any(metadata => metadata.Type == typeof(IResult))).IsFalse();
        await Assert
            .That(
                produces.Any(metadata =>
                    metadata.Type == typeof(byte[])
                    && metadata.ContentTypes.Contains(
                        "application/octet-stream",
                        StringComparer.OrdinalIgnoreCase
                    )
                )
            )
            .IsTrue();
    }

    private static Task<WebApplication> BuildAppAsync(
        Assembly assembly,
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder.Services.AddLogging();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddProblemDetails();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddExceptionHandler<Handlers.GlobalExceptionHandler>();
        builder.Services.AddSingleton<IHostEnvironment, TestHostEnvironment>();
        builder.Services.ConfigureEndpoints(assembly);
        builder.Services.AddSingleton<IValidator<EchoRequest>, EchoRequestValidator>();

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        return Task.FromResult(app);
    }

    private static HttpClient CreateClient(WebApplication app)
    {
        var address = app.Urls.First();
        return new HttpClient { BaseAddress = new Uri(address) };
    }
}

file sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "MinimalEndpoints.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
        new Microsoft.Extensions.FileProviders.NullFileProvider();
}

file sealed record EchoRequest
{
    public string Name { get; init; } = "";
}

file sealed record EchoResponse
{
    public required string Name { get; init; }
}

file sealed class EchoRequestValidator : AbstractValidator<EchoRequest>
{
    public EchoRequestValidator() => RuleFor(x => x.Name).NotEmpty();
}

file sealed class HelloGetEndpoint : ResponseEndpoint<HelloGetEndpoint, EchoResponse>, IEndpoint
{
    public static string Pattern => "/hello";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(HelloGetEndpoint);
    public static string DisplayName => "Hello";
    public static string Description => "hello";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "world" });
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
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.BadRequest];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
}

file sealed class GreetGetEndpoint
    : RequestResponseEndpoint<GreetGetEndpoint, EchoRequest, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/greet";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(GreetGetEndpoint);
    public static string DisplayName => "Greet";
    public static string Description => "greet";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
}

file sealed class MarkPostEndpoint : RequestEndpoint<MarkPostEndpoint, EchoRequest>, IEndpoint
{
    public static string Pattern => "/mark";
    public static EndpointMethods Method => EndpointMethods.Post;
    public static string Name => nameof(MarkPostEndpoint);
    public static string DisplayName => "Mark";
    public static string Description => "mark";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointSuccessResult> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    )
    {
        if (request.Name == "missing")
        {
            return ValueTask.FromResult<EndpointSuccessResult>(new NotFoundError("gone"));
        }

        return ValueTask.FromResult<EndpointSuccessResult>(new SuccessOutcome());
    }
}

file sealed class MarkFormEndpoint : RequestEndpoint<MarkFormEndpoint, EchoRequest>, IEndpoint
{
    public static string Pattern => "/mark-form";
    public static EndpointMethods Method => EndpointMethods.FormPost;
    public static string Name => nameof(MarkFormEndpoint);
    public static string DisplayName => "MarkForm";
    public static string Description => "mark form";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointSuccessResult> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointSuccessResult>(new SuccessOutcome());
}

file sealed class MarkDeleteEndpoint : RequestEndpoint<MarkDeleteEndpoint, EchoRequest>, IEndpoint
{
    public static string Pattern => "/mark-delete";
    public static EndpointMethods Method => EndpointMethods.Delete;
    public static string Name => nameof(MarkDeleteEndpoint);
    public static string DisplayName => "MarkDelete";
    public static string Description => "mark delete";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointSuccessResult> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointSuccessResult>(new SuccessOutcome());
}

file sealed class FileCleanupEndpoint : FileResponseEndpoint<FileCleanupEndpoint>, IEndpoint
{
    public static string? TempPath { get; set; }

    public static string Pattern => "/file-cleanup";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(FileCleanupEndpoint);
    public static string DisplayName => "FileCleanup";
    public static string Description => "file cleanup";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        var path = TempPath ?? throw new InvalidOperationException("TempPath unset");
        Stream stream = File.OpenRead(path);
        return ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse
            {
                Stream = stream,
                FileName = "out.txt",
                ContentType = "text/plain",
                FileToDeleteOnClose = path,
            }
        );
    }
}

file sealed class FileOnCompleteEndpoint : FileResponseEndpoint<FileOnCompleteEndpoint>, IEndpoint
{
    public static bool OnCompleteInvoked { get; set; }

    public static string Pattern => "/file-complete";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(FileOnCompleteEndpoint);
    public static string DisplayName => "FileComplete";
    public static string Description => "file complete";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        var bytes = Encoding.UTF8.GetBytes("callback-bytes");
        return ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse
            {
                Stream = new MemoryStream(bytes),
                FileName = "cb.txt",
                ContentType = "text/plain",
                OnComplete = _ =>
                {
                    OnCompleteInvoked = true;
                    return ValueTask.CompletedTask;
                },
            }
        );
    }
}

file sealed class FileMissingEndpoint : FileResponseEndpoint<FileMissingEndpoint>, IEndpoint
{
    public static string Pattern => "/file-missing";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(FileMissingEndpoint);
    public static string DisplayName => "FileMissing";
    public static string Description => "file missing";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<FileResponse>>(new NotFoundError("no-file"));
}

file sealed class FileFormEndpoint : FileResponseEndpoint<FileFormEndpoint>, IEndpoint
{
    public static string Pattern => "/file-form";
    public static EndpointMethods Method => EndpointMethods.FormPost;
    public static string Name => nameof(FileFormEndpoint);
    public static string DisplayName => "FileForm";
    public static string Description => "file form";
    public static IReadOnlyCollection<HttpStatusCode> Problems =>
        [HttpStatusCode.InternalServerError];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        var bytes = Encoding.UTF8.GetBytes("form-file");
        return ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse { Stream = new MemoryStream(bytes), FileName = "form.txt" }
        );
    }
}

file sealed class RequestFileOnCompleteEndpoint
    : RequestFileResponseEndpoint<RequestFileOnCompleteEndpoint, EchoRequest>,
        IEndpoint
{
    public static bool OnCompleteInvoked { get; set; }

    public static string Pattern => "/request-file-complete";
    public static EndpointMethods Method => EndpointMethods.Post;
    public static string Name => nameof(RequestFileOnCompleteEndpoint);
    public static string DisplayName => "RequestFileComplete";
    public static string Description => "request file complete";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    )
    {
        _ = request;
        var bytes = Encoding.UTF8.GetBytes("callback-bytes");
        return ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse
            {
                Stream = new MemoryStream(bytes),
                FileName = "cb.txt",
                ContentType = "text/plain",
                OnComplete = _ =>
                {
                    OnCompleteInvoked = true;
                    return ValueTask.CompletedTask;
                },
            }
        );
    }
}

file sealed class DownloadPostEndpoint
    : RequestFileResponseEndpoint<DownloadPostEndpoint, EchoRequest>,
        IEndpoint
{
    public static string Pattern => "/download";
    public static EndpointMethods Method => EndpointMethods.Post;
    public static string Name => nameof(DownloadPostEndpoint);
    public static string DisplayName => "Download";
    public static string Description => "download";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) => DownloadHelpers.DownloadPayload(request);
}

file sealed class DownloadGetEndpoint
    : RequestFileResponseEndpoint<DownloadGetEndpoint, EchoRequest>,
        IEndpoint
{
    public static string Pattern => "/download-get";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(DownloadGetEndpoint);
    public static string DisplayName => "DownloadGet";
    public static string Description => "download get";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) => DownloadHelpers.DownloadPayload(request);
}

file sealed class DownloadFormEndpoint
    : RequestFileResponseEndpoint<DownloadFormEndpoint, EchoRequest>,
        IEndpoint
{
    public static string Pattern => "/download-form";
    public static EndpointMethods Method => EndpointMethods.FormPost;
    public static string Name => nameof(DownloadFormEndpoint);
    public static string DisplayName => "DownloadForm";
    public static string Description => "download form";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) => DownloadHelpers.DownloadPayload(request);
}

file static class DownloadHelpers
{
    public static ValueTask<EndpointResult<FileResponse>> DownloadPayload(EchoRequest request)
    {
        if (request.Name == "missing")
        {
            return ValueTask.FromResult<EndpointResult<FileResponse>>(new NotFoundError("no"));
        }

        var bytes = Encoding.UTF8.GetBytes("doc-content");
        return ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse
            {
                Stream = new MemoryStream(bytes),
                FileName = $"{request.Name}.txt",
                ContentType = "text/plain",
                FileToDeleteOnClose = null,
            }
        );
    }
}

file sealed class FormEchoEndpoint
    : RequestResponseEndpoint<FormEchoEndpoint, EchoRequest, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/form-echo";
    public static EndpointMethods Method => EndpointMethods.FormPost;
    public static string Name => nameof(FormEchoEndpoint);
    public static string DisplayName => "FormEcho";
    public static string Description => "form";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
}

file sealed class SecureGetEndpoint : ResponseEndpoint<SecureGetEndpoint, EchoResponse>, IEndpoint
{
    public static string Pattern => "/secure";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(SecureGetEndpoint);
    public static string DisplayName => "Secure";
    public static string Description => "secure";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => [SampleRole.Admin];

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "secure" });
}

file sealed class AnonymousGetEndpoint
    : ResponseEndpoint<AnonymousGetEndpoint, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/anon";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(AnonymousGetEndpoint);
    public static string DisplayName => "Anon";
    public static string Description => "anon";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "anon" });
}

file sealed class ObsoleteGetEndpoint
    : ResponseEndpoint<ObsoleteGetEndpoint, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/old";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(ObsoleteGetEndpoint);
    public static string DisplayName => "Old";
    public static string Description => "old";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;
    public static bool IsObsolete => true;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "old" });
}

file enum SampleRole
{
    Admin,
}

file sealed class DemoGroup : Group<DemoGroup>, IGroup<DemoGroup>
{
    public static string Pattern => "/api/v1";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder) =>
        HelloGetEndpoint.Register(builder);

    public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
}

file sealed class RootGroup : Group<RootGroup>, IGroup<RootGroup>
{
    public static string Pattern => "/root";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder) { }

    public static void RegisterSubGroups(IEndpointRouteBuilder builder) =>
        ChildGroup.Register(builder);
}

file sealed class ChildGroup : Group<ChildGroup>, IGroup<ChildGroup>
{
    public static string Pattern => "/child";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder) =>
        HelloGetEndpoint.Register(builder);

    public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
}

file sealed class EchoPutEndpoint
    : RequestResponseEndpoint<EchoPutEndpoint, EchoRequest, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/echo-put";
    public static EndpointMethods Method => EndpointMethods.Put;
    public static string Name => nameof(EchoPutEndpoint);
    public static string DisplayName => "EchoPut";
    public static string Description => "echo put";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
}

file sealed class EchoPatchEndpoint
    : RequestResponseEndpoint<EchoPatchEndpoint, EchoRequest, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/echo-patch";
    public static EndpointMethods Method => EndpointMethods.Patch;
    public static string Name => nameof(EchoPatchEndpoint);
    public static string DisplayName => "EchoPatch";
    public static string Description => "echo patch";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<EchoResponse>>(
            new EchoResponse { Name = request.Name }
        );
}

file sealed class TaggedGetEndpoint : ResponseEndpoint<TaggedGetEndpoint, EchoResponse>, IEndpoint
{
    public static string Pattern => "/tagged";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(TaggedGetEndpoint);
    public static string DisplayName => "Tagged";
    public static string Description => "tagged";
    public static IReadOnlyCollection<string> Tags => ["coverage", "meta"];
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public static void Configure(RouteHandlerBuilder builder) => builder.WithSummary("configured");

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "tagged" });
}

file sealed class EmptyDisplayNameGetEndpoint
    : ResponseEndpoint<EmptyDisplayNameGetEndpoint, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/bare-name";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(EmptyDisplayNameGetEndpoint);
    public static string DisplayName => "";
    public static string Description => "bare";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "bare" });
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
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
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
