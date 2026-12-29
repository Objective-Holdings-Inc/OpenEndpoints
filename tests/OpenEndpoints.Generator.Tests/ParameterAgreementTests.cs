// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// B1/B2: a parameter text is valid under the emitted document if and only if the generated binder
/// reads it. Each sample is checked twice: against the parameter's schema in the emitted document
/// (JSON Schema, the parameter text taken as the JSON value its type names), and by calling the
/// generated handler of the compiled probe (200 read, 422 refused).
/// </summary>
public sealed class ParameterAgreementTests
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
            public TimeOnly? Clock { get; init; }
            public DateOnly? On { get; init; }
            public bool? Flag { get; init; }
            public Guid? Id { get; init; }
            public int? Count { get; init; }
            public byte? Small { get; init; }
        }

        [System.Runtime.Serialization.DataContract]
        public sealed record ToneDto
        {
            [System.Runtime.Serialization.DataMember] public required string Name { get; init; }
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
                ValueTask.FromResult(new EndpointResult<ToneDto>(new ToneDto { Name = "ok" }));
        }
        """;

    // Samples whose verdict the document and the binder share. Parameters are read in the spec's
    // canonical text (spec/number-text.md, spec/protocol.md), not every text the OpenAPI type admits.
    // Left out on purpose, because a JSON Schema of the spec projection cannot say them (the document
    // admits them, the binder answers 422; a client must send the canonical text):
    // - integers of every width and integer enums: -0, 1.0, 1e1, 1E1, 1e2, an enum value 4.0;
    // - binary16/32/64: 1.0, -1.0, 1e3, 1.5e-3, 1E+3, 3.4028235e38, 16777217, 1e308,
    //   9007199254740993, a Half 65504 (the canonical text is 65500) and 1e5, and overflow or
    //   underflow (1e39, 1e-50, 1e309, 1e-400): `type: number/integer` cannot express the
    //   canonical-text rule at all;
    // - decimal: -0, -0.0, and a non-canonical exponent form (1e+3, 1E3);
    // - datetime: an offset +00:00 or -00:00, and offsets beyond +-14:00 (+14:01, +23:59, +05:60,
    //   +24:00, +99:99), which RFC 3339 and the pattern admit;
    // - a date or time out of range (2026-13-01).
    public static IEnumerable<Func<(string Parameter, string Text, bool Valid)>> Samples()
    {
        (string, string, bool)[] samples =
        [
            ("tone", "-1", true),
            ("tone", "4", true),
            ("tone", "High", false),
            ("tone", "+4", false),
            ("tone", "2", false),
            ("bits", "1", true),
            ("bits", "3", false),
            ("bits", "A", false),
            ("mode", "Fast", true),
            ("mode", "fast", false),
            ("mode", "0", false),
            ("amount", "1.5", true),
            ("amount", "1.50", true),
            ("amount", "-2", true),
            ("amount", "1,000", false),
            ("amount", " 1.5", false),
            ("amount", "+1.5", false),
            ("at", "2026-12-06T10:00:00.000000Z", true),
            ("at", "2026-12-06T10:00:00.000000-05:00", true),
            ("at", "2026-12-06T10:00:00Z", false),
            ("at", "2026-12-06T10:00:00.5Z", false),
            ("at", "2026-12-06T10:00:00.1234567Z", false),
            ("at", "2026-12-06 10:00:00.000000Z", false),
            ("at", "2026-12-06T10:00:00.000000Z\n", false),
            ("clock", "10:00:00.000000", true),
            ("clock", "10:00:00", false),
            ("clock", "10:00:00.5", false),
            ("clock", "10:00:00.000000Z", false),
            ("clock", "10:00:00.000000\n", false),
            ("on", "2026-12-06", true),
            ("on", "2026-12-6", false),
            ("on", "12/06/2026", false),
            ("flag", "true", true),
            ("flag", "false", true),
            ("flag", "True", false),
            ("flag", "1", false),
            ("id", "0190a5c4-8a3e-7b2c-9d10-4e5f6a7b8c9d", true),
            ("id", "0190A5C4-8A3E-7B2C-9D10-4E5F6A7B8C9D", false),
            ("id", "{0190a5c4-8a3e-7b2c-9d10-4e5f6a7b8c9d}", false),
            ("count", "1", true),
            ("count", "-12", true),
            ("count", "+1", false),
            ("count", "01", false),
            ("count", " 1", false),
            ("count", "2147483648", false),
            ("small", "255", true),
            ("small", "256", false),
            ("small", "-1", false),
        ];
        foreach (var sample in samples)
        {
            yield return () => sample;
        }
    }

    private static readonly Lazy<Probe> Compiled = new(Probe.Build);

    [Test]
    [MethodDataSource(nameof(Samples))]
    public async Task The_document_and_the_binder_give_the_same_verdict(
        string parameter,
        string text,
        bool valid
    )
    {
        var probe = Compiled.Value;

        var document = probe.DocumentAccepts(parameter, text);
        var binder = await probe.BinderAcceptsAsync(parameter, text);

        await Assert
            .That($"document {document}, binder {binder}")
            .IsEqualTo($"document {valid}, binder {valid}");
    }

    private sealed class Probe
    {
        private readonly JsonElement _document;
        private readonly MethodInfo _handler;
        private readonly IServiceProvider _services;

        // one compile per distinct constraint set: every compiled schema stays in the library's process-wide cache
        private readonly System.Collections.Concurrent.ConcurrentDictionary<
            string,
            CompiledSchema
        > _compiled = new(StringComparer.Ordinal);

        private Probe(JsonElement document, MethodInfo handler, IServiceProvider services)
        {
            _document = document;
            _handler = handler;
            _services = services;
        }

        internal static Probe Build()
        {
            var properties = CompilationHost.Defaults();
            properties["build_property.OpenEndpointsRuntime"] = "true";
            var source = Snippets.Usings + "\nusing System.Text.Json.Serialization;\n" + Source;
            var (run, output) = CompilationHost.RunGeneratorFull(source, properties);
            var errors = run
                .Diagnostics.Concat(output.GetDiagnostics())
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .ToArray();
            if (errors.Length > 0)
            {
                throw new InvalidOperationException(
                    string.Join("\n", errors.Select(static d => d.ToString()))
                );
            }

            using var image = new MemoryStream();
            var emitted = output.Emit(image);
            if (!emitted.Success)
            {
                throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));
            }

            image.Position = 0;
            var assembly = new AssemblyLoadContext("parameter-agreement").LoadFromStream(image);
            var json = (string)
                assembly
                    .GetType("OpenEndpoints.Generated.OpenEndpointsDocument")!
                    .GetField("Json", BindingFlags.NonPublic | BindingFlags.Static)!
                    .GetRawConstantValue()!;
            var handler = assembly
                .GetType("OpenEndpoints.Generated.OpenEndpointsRegistration")!
                .GetMethod("Handle0", BindingFlags.NonPublic | BindingFlags.Static)!;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IHostEnvironment>(new Environment());
            services.AddOpenEndpointsCore();
            services.AddScoped(assembly.GetType("Probe.GetTone")!);
            return new Probe(JsonElement.Parse(json), handler, services.BuildServiceProvider());
        }

        internal bool DocumentAccepts(string parameter, string text)
        {
            var schema = Resolve(
                _document
                    .GetProperty("paths"u8)
                    .GetProperty("/tones/{tone}"u8)
                    .GetProperty("get"u8)
                    .GetProperty("parameters"u8)
                    .EnumerateArray()
                    .Single(p => p.GetProperty("name"u8).GetString() == parameter)
                    .GetProperty("schema"u8)
            );
            var type =
                schema.TryGetProperty("type"u8, out var t) && t.ValueKind == JsonValueKind.String
                    ? t.GetString()
                    : null;
            JsonElement value;
            if (type is "integer" or "number" or "boolean")
            {
                // the text must be exactly one JSON number or boolean token, no surrounding space
                try
                {
                    value = JsonElement.Parse(text);
                }
                catch (JsonException)
                {
                    return false;
                }

                if (value.GetRawText() != text)
                {
                    return false;
                }
            }
            else
            {
                value = JsonElement.Parse("\"" + JsonEncodedText.Encode(text) + "\"");
            }

            if (parameter == "clock" && schema.TryGetProperty("format"u8, out _))
            {
                throw new InvalidOperationException(
                    "The 'clock' (time) parameter schema must omit 'format' (spec fe97ba5, point P111)."
                );
            }

            // OpenAPI 3.2's default dialect has the format-annotation vocabulary: `format` and the
            // x- keywords (kind, exactness, member names) annotate; type, pattern, bounds and enum
            // constrain. (The `time` slot omits `format` because RFC 3339 full-time requires an
            // offset and the spec's time pattern forbids one; spec fe97ba5, point P111.)
            var removeFormat = parameter != "clock";
            var constraints = JsonNode.Parse(schema.GetRawText())!.AsObject();
            foreach (
                var name in constraints
                    .Select(static p => p.Key)
                    .Where(k =>
                        (removeFormat && k == "format")
                        || k.StartsWith("x-", StringComparison.Ordinal)
                    )
                    .ToArray()
            )
            {
                constraints.Remove(name);
            }

            // Patterns are ECMA-262 in the validator, where `$` is the end of the text.
            var constraintsText = constraints.ToJsonString();
            return _compiled
                .GetOrAdd(constraintsText, static text => CompiledSchema.FromText(text))
                .IsValid(value);
        }

        internal async Task<bool> BinderAcceptsAsync(string parameter, string text)
        {
            await using var scope = _services.CreateAsyncScope();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Response.Body = new MemoryStream();
            context.Request.Method = "GET";
            context.Request.RouteValues["tone"] = parameter == "tone" ? text : "0";
            if (parameter != "tone")
            {
                context.Request.QueryString = QueryString.Create(parameter, text);
            }

            await (Task)_handler.Invoke(null, [context])!;
            return context.Response.StatusCode switch
            {
                200 => true,
                422 => false,
                var status => throw new InvalidOperationException(
                    $"{parameter}={text}: status {status}"
                ),
            };
        }

        // the parameter's own schema: a component reference resolved, the null branch of a nullable dropped
        private JsonElement Resolve(JsonElement schema)
        {
            if (schema.TryGetProperty("anyOf"u8, out var anyOf))
            {
                schema = anyOf
                    .EnumerateArray()
                    .First(static s =>
                        !(s.TryGetProperty("type"u8, out var t) && t.GetString() == "null")
                    );
            }

            if (schema.TryGetProperty("$ref"u8, out var reference))
            {
                var name = reference.GetString()!;
                return Resolve(
                    _document
                        .GetProperty("components"u8)
                        .GetProperty("schemas"u8)
                        .GetProperty(name[(name.LastIndexOf('/', StringComparison.Ordinal) + 1)..])
                );
            }

            if (
                schema.TryGetProperty("type"u8, out var type)
                && type.ValueKind == JsonValueKind.Array
            )
            {
                // a nullable scalar: the parameter is present, so it is the non-null type
                var node = JsonNode.Parse(schema.GetRawText())!.AsObject();
                node["type"] = type.EnumerateArray()
                    .First(static e => e.GetString() != "null")
                    .GetString();
                return JsonElement.Parse(node.ToJsonString());
            }

            return schema;
        }
    }

    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "ParameterAgreement";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
