// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Merge;

namespace OpenEndpoints.Benchmarks;

internal static class BenchmarkFixtures
{
    private static readonly JsonWriterOptions CompactJson = new()
    {
        Indented = false,
        SkipValidation = false,
    };

    private static readonly IReadOnlyDictionary<string, string> DefaultGeneratorProperties =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["build_property.OpenEndpointsDocument"] = "true",
            ["build_property.OpenEndpointsDocumentTitle"] = "BenchApi",
            ["build_property.OpenEndpointsDocumentVersion"] = "1.0.0",
            ["build_property.OpenEndpointsGenericNaming"] = "underscore",
            ["build_property.OpenEndpointsCatalog"] = "false",
        };

    private static readonly Lazy<ImmutableArray<MetadataReference>> CachedMetadataReferences = new(
        BuildMetadataReferences
    );

    internal static byte[] LoadGatewayDocumentBytes() =>
        File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "documents", "orders.openapi.json")
        );

    internal static MergeInput[] LoadGatewayMergeInputs() =>
        [
            LoadInput("orders", "openapi", "orders.openapi.json"),
            LoadInput("notes", "opentransport", "notes.catalog.json"),
        ];

    internal static byte[] CreateStaticDocumentPayload(int approximateBytes)
    {
        var builder = new StringBuilder(Math.Max(approximateBytes + 128, 256));
        builder.Append(
            """{"openapi":"3.2.0","info":{"title":"BenchDoc","version":"1.0.0"},"paths":{"/ping":{"get":{"operationId":"Ping","responses":{"200":{"description":"ok"}}}}},"x-pad":"""
        );
        builder.Append('"');
        var paddingLength = Math.Max(0, approximateBytes - builder.Length - 2);
        builder.Append('a', paddingLength);
        builder.Append("\"}");
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    internal static RequestDelegate CreateStaticDocumentHandler(byte[] document)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapOpenEndpointsDocument("/openapi.json", document);
        return ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(static source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single()
            .RequestDelegate!;
    }

    internal static MergeInput[] CreateScaledMergeInputs(int serviceCount, int pathsPerService)
    {
        var inputs = new MergeInput[serviceCount];
        for (var serviceIndex = 0; serviceIndex < serviceCount; serviceIndex++)
        {
            var serviceId = string.Create(CultureInfo.InvariantCulture, $"svc-{serviceIndex:D2}");
            var document = BuildOpenApiDocument(serviceIndex, serviceId, pathsPerService);
            inputs[serviceIndex] = new MergeInput
            {
                ServiceId = serviceId,
                Kind = "openapi",
                Document = document,
                Order = serviceIndex,
            };
        }

        return inputs;
    }

    internal static CSharpCompilation CreateGeneratorCompilation(
        int endpointCount,
        int helperRevision,
        out SyntaxTree helperTree
    )
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var endpointsSource = BuildEndpointsSource(endpointCount);
        var endpointsTree = CSharpSyntaxTree.ParseText(
            endpointsSource,
            parseOptions,
            path: "Endpoints.cs"
        );
        helperTree = CreateHelperSyntaxTree(helperRevision, parseOptions);

        return CSharpCompilation.Create(
            "OpenEndpoints.Benchmarks.Synthetic",
            [endpointsTree, helperTree],
            CachedMetadataReferences.Value,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable
            )
        );
    }

    internal static SyntaxTree CreateHelperSyntaxTree(
        int revision,
        CSharpParseOptions parseOptions
    ) =>
        CSharpSyntaxTree.ParseText(
            $$"""
            namespace SyntheticBench;

            internal static class UnrelatedHelper
            {
                internal const int REVISION = {{revision.ToString(CultureInfo.InvariantCulture)}};

                internal static int Next(int value) => value + REVISION;
            }
            """,
            parseOptions,
            path: "UnrelatedHelper.cs"
        );

    internal static AnalyzerConfigOptionsProvider CreateGeneratorOptionsProvider() =>
        new DictionaryAnalyzerConfigOptionsProvider(DefaultGeneratorProperties);

    private static MergeInput LoadInput(string serviceId, string kind, string fileName) =>
        new()
        {
            ServiceId = serviceId,
            Kind = kind,
            Document = JsonNode.Parse(
                File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "documents", fileName))
            )!,
        };

    private static JsonNode BuildOpenApiDocument(
        int serviceIndex,
        string serviceId,
        int pathsPerService
    )
    {
        var schemaName = string.Create(CultureInfo.InvariantCulture, $"Svc{serviceIndex:D2}Item");
        var schemaRef = string.Create(
            CultureInfo.InvariantCulture,
            $"#/components/schemas/{schemaName}"
        );

        using var buffer = new MemoryStream(pathsPerService * 220 + 512);
        using (var writer = new Utf8JsonWriter(buffer, CompactJson))
        {
            writer.WriteStartObject();
            writer.WriteString("openapi", "3.2.0");

            writer.WriteStartObject("info");
            writer.WriteString("title", serviceId);
            writer.WriteString("version", "1.0.0");
            writer.WriteEndObject();

            writer.WriteStartObject("paths");
            for (var pathIndex = 0; pathIndex < pathsPerService; pathIndex++)
            {
                var route = string.Create(CultureInfo.InvariantCulture, $"/r{pathIndex:D3}");
                var operationId = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Svc{serviceIndex:D2}Op{pathIndex:D3}"
                );
                writer.WriteStartObject(route);
                writer.WriteStartObject("get");
                writer.WriteString("operationId", operationId);
                writer.WriteStartObject("responses");
                writer.WriteStartObject("200");
                writer.WriteString("description", "ok");
                writer.WriteStartObject("content");
                writer.WriteStartObject("application/json");
                writer.WriteStartObject("schema");
                writer.WriteString("$ref", schemaRef);
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndObject();

            writer.WriteStartObject("components");
            writer.WriteStartObject("schemas");

            writer.WriteStartObject(schemaName);
            writer.WriteString("type", "object");
            writer.WriteStartObject("properties");
            writer.WriteStartObject("id");
            writer.WriteString("type", "string");
            writer.WriteString("format", "uuid");
            writer.WriteEndObject();
            writer.WriteStartObject("envelope");
            writer.WriteString("$ref", "#/components/schemas/SharedEnvelope");
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();

            writer.WriteStartObject("SharedEnvelope");
            writer.WriteString("type", "object");
            writer.WriteStartObject("properties");
            writer.WriteStartObject("traceId");
            writer.WriteString("type", "string");
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();

            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return JsonNode.Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))!;
    }

    private static string BuildEndpointsSource(int endpointCount)
    {
        var builder = new StringBuilder(endpointCount * 768 + 512);
        builder.AppendLine(
            """
            using System;
            using System.Collections.Generic;
            using System.Net;
            using System.Threading;
            using System.Threading.Tasks;
            using OpenEndpoints;
            using OpenEndpoints.Endpoints;
            using OpenEndpoints.Enums;
            using OpenEndpoints.Interfaces;

            namespace SyntheticBench;

            public sealed record SharedMeta
            {
                public required string TraceId { get; init; }
                public required int Version { get; init; }
            }
            """
        );

        for (var i = 0; i < endpointCount; i++)
        {
            var id = i.ToString("D3", CultureInfo.InvariantCulture);
            builder.AppendLine(
                $$"""

                public sealed record ItemResponse{{id}}
                {
                    public required string Id { get; init; }
                    public required SharedMeta Meta { get; init; }
                }

                public sealed class GetItem{{id}}Endpoint
                    : ResponseEndpoint<GetItem{{id}}Endpoint, ItemResponse{{id}}>,
                        IEndpoint
                {
                    public static string Pattern => "/items/{{id}}";
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static string Name => "GetItem{{id}}";
                    public static string DisplayName => "Get Item {{id}}";
                    public static string Description => "Returns synthetic item {{id}}.";
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                    public static IReadOnlyCollection<Enum>? Roles => null;

                    public override ValueTask<EndpointResult<ItemResponse{{id}}>> HandleAsync(
                        CancellationToken cancellationToken
                    ) => throw new NotSupportedException();
                }
                """
            );
        }

        return builder.ToString();
    }

    private static ImmutableArray<MetadataReference> BuildMetadataReferences()
    {
        var references = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        foreach (var path in trusted.Split(Path.PathSeparator))
        {
            if (path.Length == 0 || !seen.Add(path))
            {
                continue;
            }

            references.Add(MetadataReference.CreateFromFile(path));
        }

        AddReference(references, seen, typeof(IEndpoint).Assembly.Location);
        AddReference(references, seen, typeof(Outcome).Assembly.Location);
        return [.. references];
    }

    private static void AddReference(
        List<MetadataReference> references,
        HashSet<string> seen,
        string path
    )
    {
        if (path.Length > 0 && seen.Add(path))
        {
            references.Add(MetadataReference.CreateFromFile(path));
        }
    }

    private sealed class DictionaryAnalyzerConfigOptionsProvider(
        IReadOnlyDictionary<string, string> values
    ) : AnalyzerConfigOptionsProvider
    {
        private sealed class DictionaryOptions(IReadOnlyDictionary<string, string> values)
            : AnalyzerConfigOptions
        {
            public override bool TryGetValue(
                string key,
                [NotNullWhen(true)] out string? value
            )
            {
                var found = values.TryGetValue(key, out var text);
                value = text;
                return found;
            }
        }

        public override AnalyzerConfigOptions GlobalOptions { get; } = new DictionaryOptions(values);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }
}
