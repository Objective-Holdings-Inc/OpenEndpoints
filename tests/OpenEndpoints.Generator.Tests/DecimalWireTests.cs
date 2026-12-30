// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// OpenEndpoints-archive#46 with OpenTransport.NET-archive#180 (spec P81): a C# <c>decimal</c> is the <c>decimal128</c> slot in
/// the generated codecs, nullable and in lists, in a REST body. The codec behaviour (exact write,
/// scale kept, range refusals) is pinned over HTTP by the AOT smoke.
/// </summary>
public sealed class DecimalWireTests
{
    [Test]
    public async Task A_rest_body_with_decimal_members_gets_codecs_and_compiles_clean()
    {
        var source =
            Snippets.Usings
            + """

                using System.Runtime.Serialization;

                namespace Probe;

                [DataContract]
                public sealed record Quote
                {
                    [DataMember] public required decimal Amount { get; init; }
                    [DataMember] public decimal? Discount { get; init; }
                    [DataMember] public required IReadOnlyList<decimal> Tiers { get; init; }
                }

                public sealed class EchoQuote : RequestResponseEndpoint<EchoQuote, Quote, Quote>, IEndpoint
                {
                    public static string Pattern => "/quotes";
                    public static EndpointMethods Method => EndpointMethods.Post;
                    public static string Name => "EchoQuote";
                    public static string DisplayName => "Echo quote";
                    public static string Description => "Echoes a quote.";
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                    public static IReadOnlyCollection<Enum>? Roles => null;
                    public override ValueTask<EndpointResult<Quote>> HandleAsync(Quote request, CancellationToken cancellationToken) =>
                        throw new NotSupportedException();
                }
                """;
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsRuntime"] = "true";

        var (run, output) = CompilationHost.RunAndCompile(source, properties);

        await Assert
            .That(string.Join("\n", run.Diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert
            .That(
                output
                    .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
                    .Select(static d => d.ToString())
                    .ToArray()
            )
            .IsEmpty();
        await Assert
            .That(
                run.Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("Quote", StringComparison.Ordinal)
                    )
            )
            .IsTrue();
    }
}
