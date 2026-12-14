// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// S6: with <c>OpenEndpointsRuntime</c> on, the generator writes the codecs, one request delegate
/// per endpoint and the AddOpenEndpoints / MapOpenEndpoints pair, and the output compiles clean.
/// </summary>
public sealed class RuntimeEmissionTests
{
    private const string Contracts = """
        using System;
        using System.Collections.Generic;
        using System.Net;
        using System.Runtime.Serialization;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Http;
        using Microsoft.AspNetCore.Mvc;
        using Microsoft.AspNetCore.Routing;
        using OpenEndpoints;
        using OpenEndpoints.Endpoints;
        using OpenEndpoints.Enums;
        using OpenEndpoints.Interfaces;
        using OpenEndpoints.Models;

        namespace Probe;

        [DataContract]
        public sealed record Item
        {
            [DataMember] public required Guid Id { get; init; }
            [DataMember] public required string Name { get; init; }
        }

        [DataContract]
        public sealed record NewItem
        {
            [DataMember] public required string Name { get; init; }
        }

        public enum Shade { Light, Dark }

        public sealed record ItemQuery
        {
            public required Guid Id { get; init; }
            public int? Page { get; init; }
            public Shade? Shade { get; init; }
            [FromHeader(Name = "X-Tenant")] public string? Tenant { get; init; }
        }

        public sealed record Upload
        {
            public required string Name { get; init; }
            public IFormFile? File { get; init; }
        }

        public sealed class Root : Group<Root>, IGroup<Root>
        {
            public static string Pattern => "/items";
            public static void RegisterEndpoints(IEndpointRouteBuilder builder)
            {
                CreateItem.Register(builder);
            }
            public static void RegisterSubGroups(IEndpointRouteBuilder builder)
            {
                One.Register(builder);
            }
        }

        public sealed class One : Group<One>, IGroup<One>
        {
            public static string Pattern => "/{id:guid}";
            public static void RegisterEndpoints(IEndpointRouteBuilder builder)
            {
                GetItem.Register(builder);
                DeleteItem.Register(builder);
                Download.Register(builder);
            }
            public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
        }

        public sealed class CreateItem : RequestResponseEndpoint<CreateItem, NewItem, Item>, IEndpoint
        {
            public static string Pattern => "";
            public static EndpointMethods Method => EndpointMethods.Post;
            public static string Name => "CreateItem";
            public static string DisplayName => "Create";
            public static string Description => "Creates.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<Item>> HandleAsync(NewItem request, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        public sealed class GetItem : RequestResponseEndpoint<GetItem, ItemQuery, Item>, IEndpoint
        {
            public static string Pattern => "";
            public static EndpointMethods Method => EndpointMethods.Get;
            public static string Name => "GetItem";
            public static string DisplayName => "Get";
            public static string Description => "Gets.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<Item>> HandleAsync(ItemQuery request, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        public sealed class DeleteItem : RequestEndpoint<DeleteItem, ItemQuery>, IEndpoint
        {
            public static string Pattern => "";
            public static EndpointMethods Method => EndpointMethods.Delete;
            public static string Name => "DeleteItem";
            public static string DisplayName => "Delete";
            public static string Description => "Deletes.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointSuccessResult> HandleAsync(ItemQuery request, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        public sealed class Download : RequestFileResponseEndpoint<Download, ItemQuery>, IEndpoint
        {
            public static string Pattern => "/file";
            public static EndpointMethods Method => EndpointMethods.Get;
            public static string Name => "Download";
            public static string DisplayName => "Download";
            public static string Description => "Downloads.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<FileResponse>> HandleAsync(ItemQuery request, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        public sealed class Uploads : RequestResponseEndpoint<Uploads, Upload, Item>, IEndpoint
        {
            public static string Pattern => "/uploads";
            public static EndpointMethods Method => EndpointMethods.FormPost;
            public static string Name => "Uploads";
            public static string DisplayName => "Upload";
            public static string Description => "Uploads.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<Item>> HandleAsync(Upload request, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        public sealed class Health : ResponseEndpoint<Health, Item>, IEndpoint
        {
            public static string Pattern => "/health";
            public static EndpointMethods Method => EndpointMethods.Get;
            public static string Name => "Health";
            public static string DisplayName => "Health";
            public static string Description => "Health.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<Item>> HandleAsync(CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }
        """;

    private static Dictionary<string, string> Properties()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsRuntime"] = "true";
        return properties;
    }

    [Test]
    public async Task EveryEndpointKindGetsAHandlerAndTheOutputCompilesClean()
    {
        var (run, output) = CompilationHost.RunAndCompile(Contracts, Properties());

        await Assert.That(run.Diagnostics.Length).IsEqualTo(0);
        var registration = run.Results[0]
            .GeneratedSources.Single(static s => s.HintName == "OpenEndpointsRegistration.g.cs")
            .SourceText.ToString();
        foreach (
            var expected in new[]
            {
                "AddOpenEndpoints(",
                "MapOpenEndpoints(",
                "MapOpenEndpointsDocument(",
                "IGroup<global::Probe.Root>.Register(endpoints);",
                "global::Probe.Uploads.Register(endpoints);",
                "global::Probe.Health.Register(endpoints);",
                "ReadJsonAsync<global::Probe.NewItem>",
                "RouteValues[\"id\"]",
                "Headers[\"X-Tenant\"]",
                "Query[\"page\"]",
                "TryEnumValue<global::Probe.Shade>",
                "form.Files.GetFile(\"file\")",
                "WriteFileAsync<global::Probe.Download>",
            }
        )
        {
            await Assert.That(registration).Contains(expected);
        }

        await Assert.That(registration).DoesNotContain("typeof(");
        await Assert.That(registration).DoesNotContain("GetType(");
        var problems = output
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .Select(static d => d.ToString())
            .ToArray();
        await Assert.That(problems).IsEmpty();
    }

    [Test]
    public async Task EverySourceTheGeneratorWritesCarriesTheLicenseHeaderAfterTheBanner()
    {
        var (run, _) = CompilationHost.RunAndCompile(Contracts, Properties());

        // The codec sources ("OpenEndpoints." + a hint name of the OpenTransport serialization core) are that
        // core's output: the header on them comes from the OpenTransport.NET license change, not from this generator.
        var own = run.Results[0]
            .GeneratedSources.Where(static s =>
                !s.HintName.StartsWith("OpenEndpoints.", StringComparison.Ordinal)
            )
            .ToArray();

        await Assert.That(own.Length).IsGreaterThanOrEqualTo(3);
        foreach (var source in own)
        {
            await Assert
                .That(source.SourceText.ToString())
                .StartsWith("// <auto-generated/>\n" + DocumentEmitter.LicenseHeader + "\n");
        }
    }

    [Test]
    [Arguments("List<int>?")]
    [Arguments("DateTime?")]
    [Arguments("TimeSpan?")]
    [Arguments("char?")]
    [Arguments("Uri?")]
    public async Task AMemberThatCannotBeBoundIsOE0301(string type)
    {
        var source = Contracts.Replace(
            "public int? Page { get; init; }",
            "public " + type + " Page { get; init; }",
            StringComparison.Ordinal
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties());

        await Assert.That(run.Diagnostics.Select(static d => d.Id)).Contains("OE0301");
    }

    [Test]
    public async Task ARequestWithoutAParameterlessConstructorIsOE0302()
    {
        var source = Contracts.Replace(
            "public sealed record Upload\n{",
            "public sealed record Upload(int Size)\n{",
            StringComparison.Ordinal
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties());

        await Assert.That(run.Diagnostics.Select(static d => d.Id)).Contains("OE0302");
    }

    [Test]
    public async Task ABodyWithoutAContractIsTheCodecDiagnostic()
    {
        var source = Contracts.Replace(
            "[DataContract]\npublic sealed record NewItem",
            "public sealed record NewItem",
            StringComparison.Ordinal
        );

        var (run, _) = CompilationHost.RunAndCompile(source, Properties());

        await Assert
            .That(run.Diagnostics.Any(static d => d.Id.StartsWith("OTS", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task WithTheRuntimeOffNothingIsWritten()
    {
        var (run, _) = CompilationHost.RunAndCompile(Contracts, CompilationHost.Defaults());

        await Assert
            .That(
                run.Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName == "OpenEndpointsRegistration.g.cs"
                    )
            )
            .IsFalse();
    }
}
