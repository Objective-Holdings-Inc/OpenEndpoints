// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// An operation of a hub that lists no <c>rest</c> has no REST route (OT-CAT-061): the generated
/// <c>MapOpenEndpoints()</c> maps its composed path to the 405 <c>not-allowed</c> answer of
/// OT-SES-800, and the OpenAPI document does not name it.
/// </summary>
public sealed class SessionOnlyHubRuntimeTests
{
    private static readonly string Source = Snippets.ChatHub(
        shape: "OperationShapes.Unary",
        transports: """["websocket", "webtransport"]""",
        extraOps: Snippets.SessionOnlyAndRestOperations
    );

    private static Dictionary<string, string> Properties(bool catalog)
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsRuntime"] = "true";
        properties["build_property.OpenEndpointsCatalog"] = catalog ? "true" : "false";
        return properties;
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task The_composed_path_of_every_operation_without_rest_answers_405_and_the_others_are_not_mapped(
        bool catalog
    )
    {
        var (run, output) = CompilationHost.RunAndCompile(Source, Properties(catalog));

        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
        var registration = run.Results[0]
            .GeneratedSources.Single(static s => s.HintName == "OpenEndpointsRegistration.g.cs")
            .SourceText.ToString();
        var mapped = registration
            .Split('\n')
            .Where(static l => l.Contains("MapNotAllowed(", StringComparison.Ordinal))
            .Select(static l => l.Trim())
            .ToArray();
        await Assert
            .That(mapped)
            .IsEquivalentTo(
                new[]
                {
                    "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/messages/client\");",
                    "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/messages/client/{**_rest}\");",
                    "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/messages/chat/{id}\");",
                    "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/messages/collect\");",
                    "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/messages/follow\");",
                    "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/messages/watch\");",
                }
            );
        var problems = output
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .Select(static d => d.ToString())
            .ToArray();
        await Assert.That(problems).IsEmpty();
    }

    private const string RestEndpoint = """
        [DataContract]
        public sealed record Ping
        {
            [DataMember]
            public required string Name { get; init; }
        }

        public sealed class PingEndpoint : ResponseEndpoint<PingEndpoint, Ping>, IEndpoint
        {
            public static string Pattern => "PATTERN";
            public static EndpointMethods Method => EndpointMethods.Get;
            public static string Name => "Ping";
            public static string DisplayName => "Ping";
            public static string Description => "Ping.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<Ping>> HandleAsync(CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }
        """;

    [Test]
    public async Task The_openapi_document_names_the_rest_endpoint_and_not_an_operation_without_rest()
    {
        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: """["websocket", "webtransport"]""",
            extraTypes: RestEndpoint.Replace("PATTERN", "/v1/ping", StringComparison.Ordinal)
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        var document = run.Results[0]
            .GeneratedSources.Single(static s => s.HintName == "OpenEndpointsDocument.g.cs")
            .SourceText.ToString();
        await Assert.That(document).Contains("/v1/ping");
        await Assert.That(document).DoesNotContain("/v1/messages");
    }

    [Test]
    [Arguments("/v1/messages/chat/{other}", "\"chat\"", "follow")]
    [Arguments("/V1/Messages/CHAT/{x:guid}", "\"chat\"", "follow")]
    [Arguments("/v1/messages/follow", "\"chat\"", "follow")]
    [Arguments("/V1/MESSAGES/Follow", "\"chat\"", "follow")]
    [Arguments("v1/messages/follow", "\"chat\"", "follow")]
    [Arguments("~/v1/messages/follow", "\"chat\"", "follow")]
    [Arguments("/v1/messages/follow/", "\"chat\"", "follow")]
    [Arguments("/v1/ping", "\"v1/messages/follow\"", "follow")]
    [Arguments("/v1/ping", "\"v1/messages/x\"", "x-ws")]
    public async Task A_route_another_route_takes_is_OE0038(
        string endpointPattern,
        string mount,
        string followPattern
    )
    {
        var extraOps = Snippets.SessionOnlyAndRestOperations.Replace(
            "\"follow\"",
            "\"" + followPattern + "\"",
            StringComparison.Ordinal
        );

        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: """["websocket", "webtransport"]""",
            extraTypes: RestEndpoint.Replace("PATTERN", endpointPattern, StringComparison.Ordinal),
            extraOps: extraOps,
            serviceMount: mount
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        await Assert.That(run.Diagnostics.Select(static d => d.Id)).Contains("OE0038");
        await Assert
            .That(
                run.Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName == "OpenEndpointsRegistration.g.cs"
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task Two_operations_on_one_composed_path_are_OE0038()
    {
        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: """["websocket", "webtransport"]""",
            extraOps: Snippets.SessionOnlyAndRestOperations.Replace(
                "\"collect\"",
                "\"FOLLOW\"",
                StringComparison.Ordinal
            )
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        await Assert.That(run.Diagnostics.Count(static d => d.Id == "OE0038")).IsEqualTo(1);
    }

    [Test]
    public async Task A_route_beside_the_route_of_another_endpoint_is_not_a_collision()
    {
        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: """["websocket", "webtransport"]""",
            extraTypes: RestEndpoint.Replace(
                "PATTERN",
                "/v1/messages/other",
                StringComparison.Ordinal
            )
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
    }

    [Test]
    [Arguments("/v1/messages/client")]
    [Arguments("/v1/messages/client/status")]
    [Arguments("/v1/messages/client/a/b")]
    public async Task An_endpoint_inside_the_client_channel_subtree_is_OE0038(
        string endpointPattern
    )
    {
        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: """["websocket", "webtransport"]""",
            extraTypes: RestEndpoint.Replace("PATTERN", endpointPattern, StringComparison.Ordinal)
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        await Assert.That(run.Diagnostics.Select(static d => d.Id)).Contains("OE0038");
    }

    [Test]
    public async Task A_hub_with_rest_route_parameter_uses_non_colliding_client_catch_all()
    {
        var source = Snippets
            .ChatHub(
                shape: "OperationShapes.Unary",
                transports: """["websocket", "webtransport"]""",
                extraOps: Snippets.SessionOnlyAndRestOperations
            )
            .Replace(
                "Pattern => \"messages\"",
                "Pattern => \"rooms/{rest}\"",
                StringComparison.Ordinal
            );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
        var registration = run.Results[0]
            .GeneratedSources.Single(static s => s.HintName == "OpenEndpointsRegistration.g.cs")
            .SourceText.ToString();
        await Assert.That(registration).Contains("/v1/rooms/{rest}/client/{**_rest}");
    }

    [Test]
    public async Task A_rest_hub_operation_inside_the_client_channel_subtree_is_OE0038()
    {
        var extraOps = Snippets.SessionOnlyAndRestOperations.Replace(
            "Pattern => \"total\"",
            "Pattern => \"client/total\"",
            StringComparison.Ordinal
        );
        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: """["websocket", "webtransport"]""",
            extraOps: extraOps
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties(catalog: true));

        await Assert.That(run.Diagnostics.Select(static d => d.Id)).Contains("OE0038");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A_hub_error_is_reported_once_with_the_catalog_on_or_off(bool catalog)
    {
        var broken = Snippets.ChatHub(shape: "OperationShapes.Unary", transports: """["rest"]""");

        var (run, _) = CompilationHost.RunAndCompile(broken, Properties(catalog));

        await Assert.That(run.Diagnostics.Count(static d => d.Id == "OE0034")).IsEqualTo(1);
    }
}
