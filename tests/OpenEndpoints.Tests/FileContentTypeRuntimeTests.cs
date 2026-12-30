// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Models;
using OpenEndpoints.Runtime;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class FileContentTypeRuntimeTests
{
    [Test]
    public async Task Default_file_endpoints_advertise_and_serve_octet_stream(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        DefaultFileEndpoint.Register(app);
        DefaultRequestFileEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        await AssertProducesMediaType(app, "/default-file", "application/octet-stream");
        await AssertProducesMediaType(app, "/default-request-file", "application/octet-stream");

        using var client = CreateClient(app);
        using var fileResponse = await client.GetAsync("/default-file", cancellationToken);
        fileResponse.EnsureSuccessStatusCode();
        await Assert
            .That(fileResponse.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/octet-stream");

        using var requestFileResponse = await client.GetAsync(
            "/default-request-file?name=report",
            cancellationToken
        );
        requestFileResponse.EnsureSuccessStatusCode();
        await Assert
            .That(requestFileResponse.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/octet-stream");
    }

    [Test]
    public async Task Custom_file_endpoints_advertise_and_serve_configured_content_type(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        PdfFileEndpoint.Register(app);
        PdfRequestFileEndpoint.Register(app);
        PdfOverrideResponseEndpoint.Register(app);
        await app.StartAsync(cancellationToken);

        await AssertProducesMediaType(app, "/pdf-file", "application/pdf");
        await AssertProducesMediaType(app, "/pdf-request-file", "application/pdf");
        await AssertProducesMediaType(app, "/pdf-override", "application/pdf");

        using var client = CreateClient(app);
        using var pdf = await client.GetAsync("/pdf-file", cancellationToken);
        pdf.EnsureSuccessStatusCode();
        await Assert.That(pdf.Content.Headers.ContentType?.MediaType).IsEqualTo("application/pdf");

        using var reqPdf = await client.GetAsync(
            "/pdf-request-file?name=invoice",
            cancellationToken
        );
        reqPdf.EnsureSuccessStatusCode();
        await Assert
            .That(reqPdf.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/pdf");

        using var overridden = await client.GetAsync("/pdf-override", cancellationToken);
        overridden.EnsureSuccessStatusCode();
        await Assert
            .That(overridden.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("text/plain");
    }

    [Test]
    public async Task Generated_file_handler_uses_endpoint_content_type_and_allows_override(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        app.MapGet(
            "/generated-pdf",
            async (HttpContext context, PdfFileEndpoint endpoint) =>
            {
                var result = await endpoint.HandleAsync(context.RequestAborted);
                await GeneratedHandlers.WriteFileAsync<PdfFileEndpoint>(context, result);
            }
        );
        app.MapGet(
            "/generated-pdf-override",
            async (HttpContext context, PdfOverrideResponseEndpoint endpoint) =>
            {
                var result = await endpoint.HandleAsync(context.RequestAborted);
                await GeneratedHandlers.WriteFileAsync<PdfOverrideResponseEndpoint>(
                    context,
                    result
                );
            }
        );
        await app.StartAsync(cancellationToken);

        using var client = CreateClient(app);
        using var pdf = await client.GetAsync("/generated-pdf", cancellationToken);
        pdf.EnsureSuccessStatusCode();
        await Assert.That(pdf.Content.Headers.ContentType?.MediaType).IsEqualTo("application/pdf");

        using var overridden = await client.GetAsync("/generated-pdf-override", cancellationToken);
        overridden.EnsureSuccessStatusCode();
        await Assert
            .That(overridden.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("text/plain");
    }

    [Test]
    public async Task Invalid_content_type_fails_at_registration(
        CancellationToken cancellationToken = default
    )
    {
        await using var app = await BuildAppAsync(cancellationToken);
        await Assert.That(() => InvalidFileEndpoint.Register(app)).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("application/pdf\r\nX-Injected: 1")]
    [Arguments("application/pdf\n")]
    [Arguments("pdf")]
    [Arguments("application/")]
    [Arguments("/pdf")]
    [Arguments("a/b/c")]
    [Arguments("text/plain; charset=utf-8")]
    [Arguments("*/*")]
    [Arguments("application/*")]
    [Arguments("*/json")]
    public async Task Validate_file_content_type_rejects_invalid_values(string? contentType)
    {
        await Assert
            .That(() => RegistrationExtensions.ValidateFileContentType(contentType))
            .Throws<ArgumentException>();
    }

    private static async Task AssertProducesMediaType(
        WebApplication app,
        string route,
        string expectedMediaType
    )
    {
        var endpoint = app
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Single(e => string.Equals(e.RoutePattern.RawText, route, StringComparison.Ordinal));

        var produces = endpoint
            .Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Where(metadata => metadata.StatusCode == StatusCodes.Status200OK)
            .ToArray();

        await Assert
            .That(
                produces.Any(metadata =>
                    metadata.Type == typeof(byte[])
                    && metadata.ContentTypes.Contains(
                        expectedMediaType,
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
        builder.Services.AddSingleton<IHostEnvironment, FileContentTypeHostEnvironment>();
        builder.Services.AddOpenEndpointsCore();
        builder.Services.AddScoped<DefaultFileEndpoint>();
        builder.Services.AddScoped<DefaultRequestFileEndpoint>();
        builder.Services.AddScoped<PdfFileEndpoint>();
        builder.Services.AddScoped<PdfRequestFileEndpoint>();
        builder.Services.AddScoped<PdfOverrideResponseEndpoint>();
        builder.Services.AddScoped<InvalidFileEndpoint>();

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        return Task.FromResult(app);
    }

    private static HttpClient CreateClient(WebApplication app) =>
        new() { BaseAddress = new Uri(app.Urls.First()) };
}

file sealed class FileContentTypeHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "OpenEndpoints.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

file sealed class FileQuery
{
    public string? Name { get; set; }
}

file sealed class DefaultFileEndpoint : FileResponseEndpoint<DefaultFileEndpoint>, IEndpoint
{
    public static string Pattern => "/default-file";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(DefaultFileEndpoint);
    public static string DisplayName => "DefaultFile";
    public static string Description => "Default file content type.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse { Stream = new MemoryStream("ok"u8.ToArray()), FileName = "out.bin" }
        );
}

file sealed class DefaultRequestFileEndpoint
    : RequestFileResponseEndpoint<DefaultRequestFileEndpoint, FileQuery>,
        IEndpoint
{
    public static string Pattern => "/default-request-file";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(DefaultRequestFileEndpoint);
    public static string DisplayName => "DefaultRequestFile";
    public static string Description => "Default request file content type.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        FileQuery request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse { Stream = new MemoryStream("ok"u8.ToArray()), FileName = "out.bin" }
        );
}

file sealed class PdfFileEndpoint : FileResponseEndpoint<PdfFileEndpoint>, IEndpoint
{
    public static string Pattern => "/pdf-file";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(PdfFileEndpoint);
    public static string DisplayName => "PdfFile";
    public static string Description => "PDF file content type.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;
    public static string ContentType => "application/pdf";

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse { Stream = new MemoryStream("%PDF"u8.ToArray()), FileName = "doc.pdf" }
        );
}

file sealed class PdfRequestFileEndpoint
    : RequestFileResponseEndpoint<PdfRequestFileEndpoint, FileQuery>,
        IEndpoint
{
    public static string Pattern => "/pdf-request-file";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(PdfRequestFileEndpoint);
    public static string DisplayName => "PdfRequestFile";
    public static string Description => "PDF request file content type.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;
    public static string ContentType => "application/pdf";

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        FileQuery request,
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse { Stream = new MemoryStream("%PDF"u8.ToArray()), FileName = "doc.pdf" }
        );
}

file sealed class PdfOverrideResponseEndpoint
    : FileResponseEndpoint<PdfOverrideResponseEndpoint>,
        IEndpoint
{
    public static string Pattern => "/pdf-override";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(PdfOverrideResponseEndpoint);
    public static string DisplayName => "PdfOverride";
    public static string Description => "Response content type overrides endpoint default.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;
    public static string ContentType => "application/pdf";

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse
            {
                Stream = new MemoryStream("text"u8.ToArray()),
                ContentType = "text/plain",
                FileName = "note.txt",
            }
        );
}

file sealed class InvalidFileEndpoint : FileResponseEndpoint<InvalidFileEndpoint>, IEndpoint
{
    public static string Pattern => "/invalid-file";
    public static EndpointMethods Method => EndpointMethods.Get;
    public static string Name => nameof(InvalidFileEndpoint);
    public static string DisplayName => "InvalidFile";
    public static string Description => "Invalid file content type.";
    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    public static IReadOnlyCollection<Enum>? Roles => null;
    public static string ContentType => "application/pdf\r\nX-Injected: 1";

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) => throw new NotSupportedException();
}
