// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// OpenEndpoints-archive#46 with OpenTransport.NET-archive#180 (spec P81): a C# <c>decimal</c> is the <c>decimal128</c> slot in
/// the catalog and in the generated codecs, nullable and in lists, in a hub operation's request and
/// response and in a REST body. The codec behaviour (exact write, scale kept, range refusals) is
/// pinned over HTTP by the AOT smoke.
/// </summary>
public sealed class DecimalWireTests
{
    private const string Hub = """
        using System.Runtime.Serialization;

        namespace Probe;

        [DataContract]
        public sealed record Quote
        {
            [DataMember] public required decimal Amount { get; init; }
            [DataMember] public decimal? Discount { get; init; }
            [DataMember] public required IReadOnlyList<decimal> Tiers { get; init; }
        }

        [DataContract]
        public sealed record QuoteRequest
        {
            [DataMember] public required decimal Budget { get; init; }
        }

        public sealed class PricingService : ICatalogService
        {
            public static string Id => "pricing";
            public static string Pattern => "v1";
            public static string Mount => "pricing/.well-known/pricing";
            public static IReadOnlyCollection<Enum>? Roles => null;
            public static void RegisterHubs()
            {
                QuotesHub.Register();
            }
        }

        public sealed class QuotesHub : Hub<QuotesHub>, IHub
        {
            public static string Id => "quotes";
            public static string Pattern => "quotes";
            public static IReadOnlyCollection<Enum>? Roles => null;

            public sealed class PriceOperation : IHubOperation<QuoteRequest, Quote>
            {
                public static string Name => "Price";
                public static string Pattern => "price";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.BadRequest];
            }
        }
        """;

    [Test]
    public async Task A_decimal_member_is_the_decimal128_slot_of_the_catalog()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            CompilationHost.CatalogOptions("Pricing", "1.0"),
            Snippets.Usings + Hub
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        using var catalog = JsonDocument.Parse(json!);
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in catalog.RootElement.GetProperty("types"u8).EnumerateArray())
        {
            foreach (var member in type.GetProperty("members"u8).EnumerateArray())
            {
                members[
                    type.GetProperty("name"u8).GetString()
                        + "."
                        + member.GetProperty("name"u8).GetString()
                ] = member.GetProperty("type"u8).GetString()!;
            }
        }

        await Assert.That(members["Quote.amount"]).IsEqualTo("decimal128");
        await Assert.That(members["Quote.discount"]).IsEqualTo("nullable<decimal128>");
        await Assert.That(members["Quote.tiers"]).IsEqualTo("list<decimal128>");
        await Assert.That(members["QuoteRequest.budget"]).IsEqualTo("decimal128");
        var operation = catalog
            .RootElement.GetProperty("services"u8)[0]
            .GetProperty("hubs"u8)[0]
            .GetProperty("operations"u8)[0];
        await Assert.That(operation.GetProperty("request"u8).GetString()).IsEqualTo("QuoteRequest");
        await Assert.That(operation.GetProperty("response"u8).GetString()).IsEqualTo("Quote");
    }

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
