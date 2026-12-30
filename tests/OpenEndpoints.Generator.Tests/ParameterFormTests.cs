// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// A route, query or header value has one form: the one the document gives its parameter, which is
/// the form the generated binder reads. For an integer enum the document lists the member values,
/// and the binder accepts exactly those value texts; a string enum (JsonStringEnumConverter) is
/// documented and bound by name; scalars are bound with the strict wire text reader of their kind.
/// </summary>
public sealed class ParameterFormTests
{
    private const string Source = """

        namespace Probe;

        public enum Tone : sbyte { Low = -1, Mid = 0, High = 4 }

        [Flags]
        public enum Bits { None = 0, A = 1, B = 2 }

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public enum Mode { Fast, Slow }

        public sealed record ToneQuery
        {
            public required Tone Tone { get; init; }
            public Bits? Bits { get; init; }
            public Mode? Mode { get; init; }
            public decimal? Amount { get; init; }
            public DateTimeOffset? At { get; init; }
            public DateOnly? On { get; init; }
            public bool? Flag { get; init; }
            public Guid? Id { get; init; }
            public int? Count { get; init; }
        }

        public sealed record ToneDto
        {
            public required string Name { get; init; }
        }

        public sealed class GetTone : RequestResponseEndpoint<GetTone, ToneQuery, ToneDto>, IEndpoint
        {
            public static string Pattern => "/tones/{tone}";
            public static EndpointMethods Method => EndpointMethods.Get;
            public static string Name => "GetTone";
            public static string DisplayName => "Get tone";
            public static string Description => "Gets a tone.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<ToneDto>> HandleAsync(ToneQuery request, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }
        """;

    [Test]
    public async Task Every_parameter_is_documented_in_the_form_its_binder_reads()
    {
        var source =
            Snippets.Usings
            + Source
                .Replace(
                    "public sealed record ToneDto",
                    "[System.Runtime.Serialization.DataContract]\npublic sealed record ToneDto",
                    StringComparison.Ordinal
                )
                .Replace(
                    "public required string Name { get; init; }",
                    "[System.Runtime.Serialization.DataMember] public required string Name { get; init; }",
                    StringComparison.Ordinal
                );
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
        var generated = run.Results[0].GeneratedSources;
        var binder = generated
            .Single(static s => s.HintName == "OpenEndpointsRegistration.g.cs")
            .SourceText.ToString();
        var documentSource = generated
            .Single(static s => s.HintName == "OpenEndpointsDocument.g.cs")
            .SourceText.ToString();
        var json = documentSource[
            (
                documentSource.IndexOf("\"\"\"\n", StringComparison.Ordinal) + 4
            )..documentSource.LastIndexOf("\n\"\"\"", StringComparison.Ordinal)
        ];
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var parameters = root.GetProperty("paths"u8)
            .GetProperty("/tones/{tone}"u8)
            .GetProperty("get"u8)
            .GetProperty("parameters"u8)
            .EnumerateArray()
            .ToDictionary(
                static p => p.GetProperty("name"u8).GetString()!,
                static p => p.GetProperty("schema"u8)
            );

        // integer enums: the documented values are exactly the texts the binder accepts
        foreach (var (name, type) in new[] { ("tone", "Tone"), ("bits", "Bits") })
        {
            var schema = Component(root, parameters[name]);
            await Assert.That(schema.GetProperty("type"u8).GetString()).IsEqualTo("integer");
            var documented = string.Join(
                ", ",
                schema
                    .GetProperty("enum"u8)
                    .EnumerateArray()
                    .Select(static v => "\"" + v.GetRawText() + "\"")
            );
            await Assert.That(binder).Contains($"TryEnumValue<global::Probe.{type}>(");
            await Assert.That(binder).Contains("[" + documented + "]");
        }

        await Assert
            .That(Values(Component(root, parameters["tone"]).GetProperty("enum"u8)))
            .IsEqualTo("-1,0,4");

        // a string enum: documented and bound by name
        var mode = Component(root, parameters["mode"]);
        await Assert.That(mode.GetProperty("type"u8).GetString()).IsEqualTo("string");
        await Assert.That(Values(mode.GetProperty("enum"u8))).IsEqualTo("\"Fast\",\"Slow\"");
        await Assert.That(binder).Contains("TryEnum<global::Probe.Mode>(");

        // scalars: the reader of the documented kind
        foreach (
            var (name, format, reader) in new[]
            {
                ("amount", "decimal128", "TryDecimal("),
                ("at", "date-time", "WireTimes.ParseDateTime"),
                ("on", "date", "WireTimes.ParseDate"),
                ("id", "uuid", "TryUuid("),
                ("count", "int32", "JsonNumbers.ParseInt32"),
            }
        )
        {
            await Assert.That(Text(parameters[name], "format")).IsEqualTo(format);
            await Assert.That(binder).Contains(reader);
        }

        await Assert.That(Text(parameters["flag"], "type")).Contains("boolean");
        await Assert.That(binder).Contains("TryBoolean(");
        await Assert.That(binder).DoesNotContain("TryParse<");
    }

    private static JsonElement Component(JsonElement root, JsonElement schema)
    {
        if (schema.TryGetProperty("anyOf"u8, out var anyOf))
        {
            schema = anyOf.EnumerateArray().First(static s => s.TryGetProperty("$ref"u8, out _));
        }

        var reference = schema.GetProperty("$ref"u8).GetString()!;
        return root.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty(reference[(reference.LastIndexOf('/', StringComparison.Ordinal) + 1)..]);
    }

    private static string Values(JsonElement array) =>
        string.Join(",", array.EnumerateArray().Select(static v => v.GetRawText()));

    private static string Text(JsonElement schema, string keyword) =>
        schema.TryGetProperty(keyword, out var value) ? value.GetRawText().Trim('"') : "(none)";
}
