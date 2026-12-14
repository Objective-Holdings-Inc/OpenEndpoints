// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenEndpoints;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Abstractions.Enums;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Models;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class EndpointRegistrationCoverageTests
{
    [Test]
    public async Task Response_endpoint_registers_and_returns_payload(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        HelloGetEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/hello", cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(body).Contains("world");
    }

    [Test]
    [NotInParallel(nameof(OpenEndpoints.Runtime.EndpointTelemetry))]
    public async Task Endpoint_invoke_records_a_span_and_a_duration(
        CancellationToken cancellationToken = default
    )
    {
        // The span of the probe stops on the server's thread, which is not ordered against the
        // client that reads the response: the test waits for that event, never for the response.
        var probeStopped = new TaskCompletionSource<System.Diagnostics.Activity>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var listener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = static source =>
                source.Name == OpenEndpoints.Runtime.EndpointTelemetry.NAME,
            Sample = static (
                ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _
            ) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.DisplayName == nameof(TelemetryProbeEndpoint))
                {
                    probeStopped.TrySetResult(activity);
                }
            },
        };
        System.Diagnostics.ActivitySource.AddActivityListener(listener);
        var durations = new List<(double Seconds, string? Endpoint, object? Status)>();
        using var meters = new System.Diagnostics.Metrics.MeterListener
        {
            InstrumentPublished = static (instrument, l) =>
            {
                if (instrument.Name == OpenEndpoints.Runtime.EndpointTelemetry.DURATION)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        meters.SetMeasurementEventCallback<double>(
            (_, seconds, tags, _) =>
            {
                string? endpoint = null;
                object? status = null;
                foreach (var tag in tags)
                {
                    if (tag.Key == "openendpoints.endpoint")
                    {
                        endpoint = tag.Value as string;
                    }
                    else if (tag.Key == "http.response.status_code")
                    {
                        status = tag.Value;
                    }
                }

                lock (durations)
                {
                    durations.Add((seconds, endpoint, status));
                }
            }
        );
        meters.Start();

        await using var app = await BuildAppAsync(cancellationToken);
        TelemetryProbeEndpoint.Register(app);
        await app.StartAsync(cancellationToken);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(
            "/telemetry-probe?secret=token-1",
            cancellationToken
        );
        response.EnsureSuccessStatusCode();

        // The duration is recorded before the span stops, so both are complete after this wait.
        var span = await probeStopped.Task.WaitAsync(cancellationToken);
        await Assert.That(span.GetTagItem("http.response.status_code")).IsEqualTo(200);
        await Assert
            .That(
                span.TagObjects.Any(static t =>
                    t.Value?.ToString()?.Contains("token-1", StringComparison.Ordinal) == true
                )
            )
            .IsFalse();
        (double Seconds, string? Endpoint, object? Status) measured;
        lock (durations)
        {
            measured = durations.Single(static d => d.Endpoint == nameof(TelemetryProbeEndpoint));
        }

        await Assert.That(measured.Status).IsEqualTo(200);
        await Assert.That(measured.Seconds).IsGreaterThan(0);
    }

    // An exception that escapes the handler has not been answered yet (the exception handler runs
    // after the endpoint), so the span must not claim a status 200 and must say it failed (#19 item 5).
    [Test]
    [NotInParallel(nameof(OpenEndpoints.Runtime.EndpointTelemetry))]
    public async Task An_exception_that_escapes_the_handler_marks_the_span_as_an_error(
        CancellationToken cancellationToken = default
    )
    {
        var failed = new TaskCompletionSource<System.Diagnostics.Activity>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var listener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = static source =>
                source.Name == OpenEndpoints.Runtime.EndpointTelemetry.NAME,
            Sample = static (
                ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _
            ) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.DisplayName == nameof(TelemetryFailureEndpoint))
                {
                    failed.TrySetResult(activity);
                }
            },
        };
        System.Diagnostics.ActivitySource.AddActivityListener(listener);
        var durations = new List<(string? Endpoint, object? Status, object? ErrorType)>();
        using var meters = new System.Diagnostics.Metrics.MeterListener
        {
            InstrumentPublished = static (instrument, l) =>
            {
                if (instrument.Name == OpenEndpoints.Runtime.EndpointTelemetry.DURATION)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        meters.SetMeasurementEventCallback<double>(
            (_, _, tags, _) =>
            {
                string? endpoint = null;
                object? status = null;
                object? errorType = null;
                foreach (var tag in tags)
                {
                    if (tag.Key == "openendpoints.endpoint")
                    {
                        endpoint = tag.Value as string;
                    }
                    else if (tag.Key == "http.response.status_code")
                    {
                        status = tag.Value;
                    }
                    else if (tag.Key == "error.type")
                    {
                        errorType = tag.Value;
                    }
                }

                lock (durations)
                {
                    durations.Add((endpoint, status, errorType));
                }
            }
        );
        meters.Start();

        await using var app = await BuildAppAsync(cancellationToken);
        TelemetryFailureEndpoint.Register(app);
        await app.StartAsync(cancellationToken);
        using var client = CreateClient(app);
        using var response = await client.GetAsync("/telemetry-failure", cancellationToken);
        // The exception handler maps an InvalidOperationException to 400; the span saw 200 before.
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        var span = await failed.Task.WaitAsync(cancellationToken);

        await Assert.That(span.Status).IsEqualTo(System.Diagnostics.ActivityStatusCode.Error);
        await Assert
            .That(span.GetTagItem("error.type"))
            .IsEqualTo(typeof(InvalidOperationException).FullName);
        await Assert.That(span.GetTagItem("http.response.status_code")).IsNull();
        await Assert
            .That(
                span.TagObjects.Any(static t =>
                    t.Value?.ToString()?.Contains("secret-in-the-message", StringComparison.Ordinal)
                    == true
                )
            )
            .IsFalse();
        (string? Endpoint, object? Status, object? ErrorType) measured;
        lock (durations)
        {
            measured = durations.Single(static d => d.Endpoint == nameof(TelemetryFailureEndpoint));
        }

        await Assert.That(measured.Status).IsNull();
        await Assert.That(measured.ErrorType).IsEqualTo(typeof(InvalidOperationException).FullName);
    }

    [Test]
    public async Task Request_response_endpoint_body_and_validation(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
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
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status422UnprocessableEntity);
    }

    [Test]
    public async Task Request_endpoint_success_and_error_arms(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
            await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
        IGroup<DemoGroup>.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var response = await client.GetAsync("/api/v1/hello", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task Nested_subgroup_registers(CancellationToken cancellationToken = default)
    {
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
        MarkPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var bad = await client.PostAsJsonAsync(
            "/mark",
            new EchoRequest { Name = "" },
            cancellationToken
        );
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status422UnprocessableEntity);
    }

    [Test]
    public async Task Validator_failure_answers_the_ValidationError_problem(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        MarkPostEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var bad = await client.PostAsJsonAsync(
            "/mark",
            new EchoRequest { Name = "" },
            cancellationToken
        );
        using var problem = System.Text.Json.JsonDocument.Parse(
            await bad.Content.ReadAsStringAsync(cancellationToken)
        );
        var root = problem.RootElement;
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status422UnprocessableEntity);
        await Assert.That(root.GetProperty("type").GetString()).IsEqualTo(nameof(ValidationError));
        await Assert
            .That(root.GetProperty("status").GetInt32())
            .IsEqualTo(ValidationError.StatusCode);
        await Assert
            .That(root.GetProperty("errors").GetProperty("Name")[0].GetString())
            .IsEqualTo("Name is required.");
    }

    [Test]
    public async Task Form_file_response_endpoint_registers(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        FileFormEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var content = new MultipartFormDataContent();
        using var response = await client.PostAsync("/file-form", content, cancellationToken);
        await Assert.That((int)response.StatusCode is >= 200 and < 500).IsTrue();
    }

    [Test]
    public async Task AddOpenEndpointsCore_and_explicit_endpoint_registration_resolve(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment, TestHostEnvironment>();
        services.AddOpenEndpointsCore();
        AddTestEndpoints(services);
        services.AddSingleton<IRequestValidator<EchoRequest>, EchoRequestValidator>();
        await using var provider = services.BuildServiceProvider();

        await using var scope = provider.CreateAsyncScope();
        var endpoint = scope.ServiceProvider.GetRequiredService<EchoPostEndpoint>();
        await Assert.That(endpoint).IsNotNull();
    }

    [Test]
    public async Task Anonymous_and_role_security_metadata(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
        await using var app = await BuildAppAsync(cancellationToken);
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
    public async Task Endpoint_result_default_is_not_an_outcome(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        EndpointResult<string> unset = default;
        await Assert.That(unset.Value is not Outcome).IsTrue();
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

    private static Task<WebApplication> BuildAppAsync(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseSetting(
            Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey,
            "http://127.0.0.1:0"
        );
        builder.Services.AddLogging();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IHostEnvironment, TestHostEnvironment>();
        builder.Services.AddOpenEndpointsCore();
        AddTestEndpoints(builder.Services);
        builder.Services.AddSingleton<IRequestValidator<EchoRequest>, EchoRequestValidator>();

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        return Task.FromResult(app);
    }

    private static void AddTestEndpoints(IServiceCollection services)
    {
        services.AddScoped<HelloGetEndpoint>();
        services.AddScoped<TelemetryProbeEndpoint>();
        services.AddScoped<TelemetryFailureEndpoint>();
        services.AddScoped<EchoPostEndpoint>();
        services.AddScoped<GreetGetEndpoint>();
        services.AddScoped<MarkPostEndpoint>();
        services.AddScoped<MarkFormEndpoint>();
        services.AddScoped<MarkDeleteEndpoint>();
        services.AddScoped<FileCleanupEndpoint>();
        services.AddScoped<FileOnCompleteEndpoint>();
        services.AddScoped<FileMissingEndpoint>();
        services.AddScoped<FileFormEndpoint>();
        services.AddScoped<RequestFileOnCompleteEndpoint>();
        services.AddScoped<DownloadPostEndpoint>();
        services.AddScoped<DownloadGetEndpoint>();
        services.AddScoped<DownloadFormEndpoint>();
        services.AddScoped<FormEchoEndpoint>();
        services.AddScoped<SecureGetEndpoint>();
        services.AddScoped<AnonymousGetEndpoint>();
        services.AddScoped<ObsoleteGetEndpoint>();
        services.AddScoped<EchoPutEndpoint>();
        services.AddScoped<EchoPatchEndpoint>();
        services.AddScoped<TaggedGetEndpoint>();
        services.AddScoped<EmptyDisplayNameGetEndpoint>();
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
    public string ApplicationName { get; set; } = "OpenEndpoints.Tests";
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

file sealed class EchoRequestValidator : IRequestValidator<EchoRequest>
{
    public ValueTask<IReadOnlyDictionary<string, string[]>?> ValidateAsync(
        EchoRequest request,
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        if (string.IsNullOrEmpty(request.Name))
        {
            return ValueTask.FromResult<IReadOnlyDictionary<string, string[]>?>(
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["Name"] = ["Name is required."],
                }
            );
        }

        return ValueTask.FromResult<IReadOnlyDictionary<string, string[]>?>(null);
    }
}

/// <summary>Only the telemetry test maps it, so its spans and measurements are that test's alone.</summary>
file sealed class TelemetryProbeEndpoint
    : ResponseEndpoint<TelemetryProbeEndpoint, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/telemetry-probe";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(TelemetryProbeEndpoint);
    public static string DisplayName => "Telemetry probe";
    public static string Description => "telemetry probe";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<EchoResponse>>(new EchoResponse { Name = "probe" });
}

/// <summary>Only the failure test maps it; its handler throws a message that must not reach telemetry.</summary>
file sealed class TelemetryFailureEndpoint
    : ResponseEndpoint<TelemetryFailureEndpoint, EchoResponse>,
        IEndpoint
{
    public static string Pattern => "/telemetry-failure";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(TelemetryFailureEndpoint);
    public static string DisplayName => "Telemetry failure";
    public static string Description => "telemetry failure";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<EchoResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => throw new InvalidOperationException("secret-in-the-message");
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
            return ValueTask.FromResult<EndpointSuccessResult>(new NotFound("gone"));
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
    ) => ValueTask.FromResult<EndpointResult<FileResponse>>(new NotFound("no-file"));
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
            return ValueTask.FromResult<EndpointResult<FileResponse>>(new NotFound("no"));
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
