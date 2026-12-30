// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class FileContentTypeTests
{
    [Test]
    [Arguments("Get", "200")]
    [Arguments("Post", "202")]
    public async Task File_response_defaults_to_octet_stream(string method, string status)
    {
        var source = FileEndpointSource(method, contentTypeMember: "");
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await OpenApi32ValidationTests.AssertValid(json!);
        AssertFileMediaType(
            json!,
            "/file",
            method.ToLowerInvariant(),
            status,
            "application/octet-stream"
        );
    }

    [Test]
    public async Task Request_file_response_defaults_to_octet_stream_with_202()
    {
        var source = RequestFileEndpointSource("Post", contentTypeMember: "");
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await OpenApi32ValidationTests.AssertValid(json!);
        AssertFileMediaType(json!, "/file", "post", "202", "application/octet-stream");
    }

    [Test]
    [Arguments("Get", "200")]
    [Arguments("Post", "202")]
    public async Task File_response_supports_custom_content_type(string method, string status)
    {
        var source = FileEndpointSource(
            method,
            contentTypeMember: "public static string ContentType => \"application/pdf\";"
        );
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await OpenApi32ValidationTests.AssertValid(json!);
        AssertFileMediaType(json!, "/file", method.ToLowerInvariant(), status, "application/pdf");

        var (run, output) = CompilationHost.RunAndCompile(source, RuntimeProperties());
        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
        await Assert
            .That(output.Count(static d => d.Severity >= DiagnosticSeverity.Warning))
            .IsEqualTo(0);
    }

    [Test]
    public async Task Request_file_response_supports_custom_content_type_with_202()
    {
        var source = RequestFileEndpointSource(
            "Post",
            contentTypeMember: "public static string ContentType => \"application/pdf\";"
        );
        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await OpenApi32ValidationTests.AssertValid(json!);
        AssertFileMediaType(json!, "/file", "post", "202", "application/pdf");

        var (run, output) = CompilationHost.RunAndCompile(source, RuntimeProperties());
        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
        await Assert
            .That(output.Count(static d => d.Severity >= DiagnosticSeverity.Warning))
            .IsEqualTo(0);
    }

    [Test]
    public async Task Non_constant_content_type_reports_OE0040()
    {
        var source = FileEndpointSource(
            "Get",
            contentTypeMember: "public static string ContentType => DateTime.UtcNow.ToString();"
        );
        var (_, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0040")).IsTrue();
    }

    [Test]
    [Arguments("\"\"")]
    [Arguments("\"   \"")]
    [Arguments("\"application/pdf\\r\\nX-Injected: 1\"")]
    [Arguments("\"application/pdf\\n\"")]
    [Arguments("\"pdf\"")]
    [Arguments("\"application/\"")]
    [Arguments("\"/pdf\"")]
    [Arguments("\"a/b/c\"")]
    [Arguments("\"text/plain; charset=utf-8\"")]
    [Arguments("\"*/*\"")]
    [Arguments("\"application/*\"")]
    [Arguments("\"*/json\"")]
    [Arguments("null!")]
    public async Task Invalid_content_type_reports_OE0040(string expression)
    {
        var source = FileEndpointSource(
            "Get",
            contentTypeMember: "public static string ContentType => " + expression + ";"
        );
        var (_, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0040")).IsTrue();
    }

    [Test]
    public async Task Non_file_endpoint_with_content_type_member_succeeds_without_OE0040()
    {
        var source =
            Snippets.Usings
            + "\nusing System.Runtime.Serialization;"
            + """

                namespace Probe;

                [DataContract]
                public sealed record PingResponse
                {
                    [DataMember]
                    public required string Value { get; init; }
                }

                public sealed class Ping : ResponseEndpoint<Ping, PingResponse>, IEndpoint
                {
                    public static string Pattern => "/ping";
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static string Name => "Ping";
                    public static string DisplayName => "Ping";
                    public static string Description => "Pings.";
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                    public static IReadOnlyCollection<Enum>? Roles => null;
                    public static string ContentType => "application/*";
                    public override ValueTask<EndpointResult<PingResponse>> HandleAsync(
                        CancellationToken cancellationToken
                    ) => throw new NotSupportedException();
                }
                """;

        var (json, diagnostics, _) = CompilationHost.Compose(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await OpenApi32ValidationTests.AssertValid(json!);
    }

    [Test]
    public async Task Inherited_content_type_from_intermediate_base_is_emitted_and_validated()
    {
        var validSource =
            Snippets.Usings
            + """

                namespace Probe;

                public abstract class PdfFileEndpointBase<TEndpoint>
                    : FileResponseEndpoint<TEndpoint>
                    where TEndpoint : PdfFileEndpointBase<TEndpoint>, IEndpoint
                {
                    public static string ContentType => "application/pdf";
                }

                public sealed class Download : PdfFileEndpointBase<Download>, IEndpoint
                {
                    public static string Pattern => "/file";
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static string Name => "Download";
                    public static string DisplayName => "Download";
                    public static string Description => "Downloads a file.";
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                    public static IReadOnlyCollection<Enum>? Roles => null;
                    public override ValueTask<EndpointResult<OpenEndpoints.Models.FileResponse>> HandleAsync(
                        CancellationToken cancellationToken
                    ) => throw new NotSupportedException();
                }
                """;

        var (json, diagnostics, _) = CompilationHost.Compose(validSource);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await OpenApi32ValidationTests.AssertValid(json!);
        AssertFileMediaType(json!, "/file", "get", "200", "application/pdf");

        var invalidSource = validSource.Replace(
            "\"application/pdf\"",
            "\"application/*\"",
            StringComparison.Ordinal
        );
        var (_, invalidDiagnostics, _) = CompilationHost.Compose(invalidSource);
        await Assert.That(invalidDiagnostics.Any(static d => d.Id == "OE0040")).IsTrue();
    }

    private static Dictionary<string, string> RuntimeProperties()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsRuntime"] = "true";
        return properties;
    }

    private static void AssertFileMediaType(
        string json,
        string path,
        string method,
        string status,
        string expectedMediaType
    )
    {
        using var document = JsonDocument.Parse(json);
        var content = document
            .RootElement.GetProperty("paths"u8)
            .GetProperty(path)
            .GetProperty(method)
            .GetProperty("responses"u8)
            .GetProperty(status)
            .GetProperty("content"u8);
        if (!content.TryGetProperty(expectedMediaType, out var media))
        {
            throw new InvalidOperationException(
                "Expected response media type '" + expectedMediaType + "' was missing."
            );
        }

        var format = media.GetProperty("schema"u8).GetProperty("format"u8).GetString();
        if (!string.Equals(format, "binary", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Expected binary schema format, found '" + format + "'."
            );
        }
    }

    private static string FileEndpointSource(string method, string contentTypeMember) =>
        Snippets.Usings
        + $$"""

            namespace Probe;

            public sealed class Download : FileResponseEndpoint<Download>, IEndpoint
            {
                public static string Pattern => "/file";
                public static EndpointMethods Method => EndpointMethods.{{method}};
                public static string Name => "Download";
                public static string DisplayName => "Download";
                public static string Description => "Downloads a file.";
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static IReadOnlyCollection<Enum>? Roles => null;
                {{contentTypeMember}}
                public override ValueTask<EndpointResult<OpenEndpoints.Models.FileResponse>> HandleAsync(
                    CancellationToken cancellationToken
                ) => throw new NotSupportedException();
            }
            """;

    private static string RequestFileEndpointSource(string method, string contentTypeMember) =>
        Snippets.Usings
        + "\nusing System.Runtime.Serialization;"
        + $$"""

            namespace Probe;

            [DataContract]
            public sealed record FileQuery
            {
                [DataMember]
                public required string Id { get; init; }
            }

            public sealed class Download
                : RequestFileResponseEndpoint<Download, FileQuery>, IEndpoint
            {
                public static string Pattern => "/file";
                public static EndpointMethods Method => EndpointMethods.{{method}};
                public static string Name => "Download";
                public static string DisplayName => "Download";
                public static string Description => "Downloads a file.";
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static IReadOnlyCollection<Enum>? Roles => null;
                {{contentTypeMember}}
                public override ValueTask<EndpointResult<OpenEndpoints.Models.FileResponse>> HandleAsync(
                    FileQuery request,
                    CancellationToken cancellationToken
                ) => throw new NotSupportedException();
            }
            """;
}
