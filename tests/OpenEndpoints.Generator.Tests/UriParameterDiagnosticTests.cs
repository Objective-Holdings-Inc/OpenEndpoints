// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.

using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class UriParameterDiagnosticTests
{
    [Test]
    [Arguments("route-off", "/items/{Target}", "public required Uri Target { get; init; }", false)]
    [Arguments("route-on", "/items/{Target}", "public required Uri Target { get; init; }", true)]
    [Arguments("query-off", "/items", "public required Uri Target { get; init; }", false)]
    [Arguments("query-on", "/items", "public required Uri Target { get; init; }", true)]
    [Arguments(
        "header-off",
        "/items",
        "[FromHeader(Name = \"X-Target\")] public required Uri Target { get; init; }",
        false
    )]
    [Arguments(
        "header-on",
        "/items",
        "[FromHeader(Name = \"X-Target\")] public required Uri Target { get; init; }",
        true
    )]
    [Arguments("datetime-off", "/items", "public required DateTime Target { get; init; }", false)]
    [Arguments("timespan-off", "/items", "public required TimeSpan Target { get; init; }", false)]
    [Arguments("char-off", "/items", "public required char Target { get; init; }", false)]
    [Arguments("list-off", "/items", "public required List<string> Target { get; init; }", false)]
    public async Task Unbindable_parameter_reports_OE0301_once(
        string kind,
        string pattern,
        string member,
        bool runtimeEnabled
    )
    {
        var source = $$"""
            using System;
            using System.Collections.Generic;
            using System.Net;
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.AspNetCore.Mvc;
            using OpenEndpoints;
            using OpenEndpoints.Endpoints;
            using OpenEndpoints.Enums;
            using OpenEndpoints.Interfaces;

            namespace Sample;

            public sealed record BadRequest
            {
                {{member}}
            }

            public sealed class BadEndpoint : RequestEndpoint<BadEndpoint, BadRequest>, IEndpoint
            {
                public static string Pattern => "{{pattern}}";
                public static EndpointMethods Method => EndpointMethods.Get;
                public static string Name => "Bad";
                public static string DisplayName => "Bad";
                public static string Description => "Unbindable parameter test.";
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static IReadOnlyCollection<Enum>? Roles => null;

                public override ValueTask<EndpointSuccessResult> HandleAsync(
                    BadRequest request,
                    CancellationToken cancellationToken
                ) => throw new NotSupportedException();
            }
            """;

        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsDocument"] = "true";
        properties["build_property.OpenEndpointsRuntime"] = runtimeEnabled ? "true" : "false";

        var (run, _) = CompilationHost.RunAndCompile(source, properties);

        await Assert
            .That(run.Diagnostics.Count(static d => d.Id == "OE0301"))
            .IsEqualTo(1)
            .Because(kind);
    }

    [Test]
    public async Task Unbindable_parameter_in_endpoint_registered_by_two_groups_reports_OE0301_once()
    {
        var source = """
            using System;
            using System.Collections.Generic;
            using System.Net;
            using System.Threading;
            using System.Threading.Tasks;
            using OpenEndpoints;
            using OpenEndpoints.Endpoints;
            using OpenEndpoints.Enums;
            using OpenEndpoints.Interfaces;

            namespace Sample;

            public sealed record SharedRequest
            {
                public required Uri Target { get; init; }
            }

            public sealed class SharedEndpoint : RequestEndpoint<SharedEndpoint, SharedRequest>, IEndpoint
            {
                public static string Pattern => "/shared";
                public static EndpointMethods Method => EndpointMethods.Get;
                public static string Name => "Shared";
                public static string DisplayName => "Shared";
                public static string Description => "Shared endpoint test.";
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static IReadOnlyCollection<Enum>? Roles => null;

                public override ValueTask<EndpointSuccessResult> HandleAsync(
                    SharedRequest request,
                    CancellationToken cancellationToken
                ) => throw new NotSupportedException();
            }

            public sealed class GroupA : Group<GroupA>, IGroup<GroupA>
            {
                public static string Pattern => "/a";
                public static void RegisterEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder builder) =>
                    SharedEndpoint.Register(builder);
                public static void RegisterSubGroups(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder builder) { }
            }

            public sealed class GroupB : Group<GroupB>, IGroup<GroupB>
            {
                public static string Pattern => "/b";
                public static void RegisterEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder builder) =>
                    SharedEndpoint.Register(builder);
                public static void RegisterSubGroups(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder builder) { }
            }
            """;

        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsDocument"] = "true";
        properties["build_property.OpenEndpointsRuntime"] = "false";

        var (run, _) = CompilationHost.RunAndCompile(source, properties);

        await Assert.That(run.Diagnostics.Count(static d => d.Id == "OE0301")).IsEqualTo(1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Bindable_parameter_kinds_and_nullables_report_no_OE0301(bool runtimeEnabled)
    {
        var source = """
            using System;
            using System.Collections.Generic;
            using System.Net;
            using System.Numerics;
            using System.Threading;
            using System.Threading.Tasks;
            using OpenEndpoints;
            using OpenEndpoints.Endpoints;
            using OpenEndpoints.Enums;
            using OpenEndpoints.Interfaces;

            namespace Sample;

            public enum Color { Red, Blue }

            public sealed record GoodRequest
            {
                public required string Text { get; init; }
                public string? OptText { get; init; }
                public bool Flag { get; init; }
                public bool? OptFlag { get; init; }
                public sbyte SByteVal { get; init; }
                public sbyte? OptSByte { get; init; }
                public short ShortVal { get; init; }
                public short? OptShort { get; init; }
                public int Count { get; init; }
                public int? OptCount { get; init; }
                public long Big { get; init; }
                public long? OptBig { get; init; }
                public byte ByteVal { get; init; }
                public byte? OptByte { get; init; }
                public ushort UShortVal { get; init; }
                public ushort? OptUShort { get; init; }
                public uint UIntVal { get; init; }
                public uint? OptUInt { get; init; }
                public ulong ULongVal { get; init; }
                public ulong? OptULong { get; init; }
                public Half HalfVal { get; init; }
                public Half? OptHalf { get; init; }
                public float FloatVal { get; init; }
                public float? OptFloat { get; init; }
                public double Ratio { get; init; }
                public double? OptRatio { get; init; }
                public Int128 I128Val { get; init; }
                public Int128? OptI128 { get; init; }
                public UInt128 U128Val { get; init; }
                public UInt128? OptU128 { get; init; }
                public decimal Amount { get; init; }
                public decimal? OptAmount { get; init; }
                public Decimal128 Dec128Val { get; init; }
                public Decimal128? OptDec128 { get; init; }
                public Guid Id { get; init; }
                public Guid? OptId { get; init; }
                public DateOnly Day { get; init; }
                public DateOnly? OptDay { get; init; }
                public TimeOnly At { get; init; }
                public TimeOnly? OptAt { get; init; }
                public DateTimeOffset When { get; init; }
                public DateTimeOffset? OptWhen { get; init; }
                public Color Hue { get; init; }
                public Color? OptHue { get; init; }
            }

            public sealed class GoodEndpoint : RequestEndpoint<GoodEndpoint, GoodRequest>, IEndpoint
            {
                public static string Pattern => "/good";
                public static EndpointMethods Method => EndpointMethods.Get;
                public static string Name => "Good";
                public static string DisplayName => "Good";
                public static string Description => "All bindable kinds.";
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static IReadOnlyCollection<Enum>? Roles => null;

                public override ValueTask<EndpointSuccessResult> HandleAsync(
                    GoodRequest request,
                    CancellationToken cancellationToken
                ) => throw new NotSupportedException();
            }
            """;

        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsDocument"] = "true";
        properties["build_property.OpenEndpointsRuntime"] = runtimeEnabled ? "true" : "false";

        var (run, _) = CompilationHost.RunAndCompile(source, properties);

        await Assert.That(run.Diagnostics.Any(static d => d.Id == "OE0301")).IsFalse();
    }
}
