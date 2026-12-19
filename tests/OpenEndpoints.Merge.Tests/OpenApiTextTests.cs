using System.Globalization;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// The texts of an OpenAPI source that the merge reads as strings (<c>openapi</c>, a tag
/// <c>name</c> and <c>description</c>, an <c>operationId</c>) and the route hint
/// (<c>x-openendpoints-route</c>): a value of another JSON type is a diagnostic, never an exception
/// and never read as absent.
/// </summary>
public sealed class OpenApiTextTests
{
    [Test]
    [Arguments("5", "found 5")]
    [Arguments("null", "found null")]
    [Arguments("[\"3.2.0\"]", "found [\"3.2.0\"]")]
    [Arguments("\"3.1.0\"", "found '3.1.0'")]
    public async Task An_openapi_member_that_is_not_the_floor_text_is_a_version_refusal(
        string openapi,
        string found
    )
    {
        var result = Merge(Document(openapi: openapi));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.VersionFloor);
        await Assert.That(refusal.Location).IsEqualTo("/openapi");
        await Assert.That(refusal.Message).Contains(found);
    }

    [Test]
    [Arguments("{\"name\":5}", "/tags/0/name")]
    [Arguments("{\"name\":null}", "/tags/0/name")]
    [Arguments("{\"name\":\"orders\",\"description\":5}", "/tags/0/description")]
    public async Task A_tag_text_that_is_not_a_string_is_refused(string tag, string location)
    {
        var result = Merge(Document(tags: "[" + tag + "]"));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo(location);
    }

    [Test]
    [Arguments("5")]
    [Arguments("null")]
    [Arguments("{}")]
    public async Task An_operation_id_that_is_not_a_string_is_refused(string operationId)
    {
        var result = Merge(Document(operationId: operationId));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo("/paths/~1items/get/operationId");
    }

    [Test]
    [Arguments("5", "/x-openendpoints-route")]
    [Arguments("[]", "/x-openendpoints-route")]
    [Arguments("{\"protocols\":[1]}", "/x-openendpoints-route/protocols")]
    [Arguments("{\"protocols\":[null]}", "/x-openendpoints-route/protocols")]
    [Arguments("{\"hosts\":\"a.example.test\"}", "/x-openendpoints-route/hosts")]
    [Arguments("{\"policies\":{}}", "/x-openendpoints-route/policies")]
    [Arguments("{\"timeouts\":5}", "/x-openendpoints-route/timeouts")]
    [Arguments(
        "{\"timeouts\":{\"requestMicroseconds\":\"5\"}}",
        "/x-openendpoints-route/timeouts/requestMicroseconds"
    )]
    [Arguments(
        "{\"timeouts\":{\"idleMicroseconds\":1.5}}",
        "/x-openendpoints-route/timeouts/idleMicroseconds"
    )]
    [Arguments(
        "{\"timeouts\":{\"idleMicroseconds\":null}}",
        "/x-openendpoints-route/timeouts/idleMicroseconds"
    )]
    [Arguments("{\"limits\":[]}", "/x-openendpoints-route/limits")]
    [Arguments(
        "{\"limits\":{\"maxRequestBodyBytes\":9223372036854775808}}",
        "/x-openendpoints-route/limits/maxRequestBodyBytes"
    )]
    public async Task A_route_hint_of_another_form_is_refused(string hint, string location)
    {
        var result = Merge(Document(hint: hint));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo(location);
    }

    [Test]
    public async Task A_route_hint_of_the_documented_form_is_kept()
    {
        var result = Merge(
            Document(
                hint: """
                {"protocols":["http2"],"hosts":["a.example.test"],"policies":["p"],
                 "timeouts":{"requestMicroseconds":5,"idleMicroseconds":6},
                 "limits":{"maxRequestBodyBytes":7}}
                """
            )
        );

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(result.WriteOpenApiUtf8())).IsTrue();
        var service = result.RouteTable!.Services.Single();
        await Assert.That(service.RequestMicroseconds).IsEqualTo(5);
        await Assert.That(service.IdleMicroseconds).IsEqualTo(6);
    }

    // Finding 1: JsonNode.Parse produces JsonElement-backed JsonValues; TryGetInt64 must check
    // ValueKind == Number so strings/booleans are refused with OEM1004 instead of throwing.
    [Test]
    [Arguments("""{"timeouts":{"requestMicroseconds":"5"}}""")]
    [Arguments("""{"timeouts":{"requestMicroseconds":true}}""")]
    public async Task A_route_hint_parsed_with_JsonNode_Parse_refuses_non_number_timeouts_without_throwing(
        string hint
    )
    {
        var json = $$"""
            {
              "openapi": "3.2.0",
              "info": { "title": "orders", "version": "1.0.0" },
              "paths": { "/items": { "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } } } },
              "x-openendpoints-route": {{hint}}
            }
            """;
        var input = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenApi,
            Document = JsonNode.Parse(json)!,
        };

        var result = Merge(input);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert
            .That(refusal.Location)
            .IsEqualTo("/x-openendpoints-route/timeouts/requestMicroseconds");
    }

    // Finding 1 & 11: MergeConfiguration.Parse with JsonNode.Parse must refuse non-number ints
    // and out-of-range maxNestingDepth with OEM0003 instead of throwing InvalidOperationException.
    [Test]
    [Arguments(
        """{"title":"t","version":"1.0","documents":[{"serviceId":"s","kind":"openapi","path":"a.json","order":"1"}]}""",
        "/documents/0/order"
    )]
    [Arguments(
        """{"title":"t","version":"1.0","maxDocumentBytes":true,"documents":[]}""",
        "/maxDocumentBytes"
    )]
    [Arguments(
        """{"title":"t","version":"1.0","maxNestingDepth":0,"documents":[]}""",
        "/maxNestingDepth"
    )]
    [Arguments(
        """{"title":"t","version":"1.0","maxNestingDepth":1001,"documents":[]}""",
        "/maxNestingDepth"
    )]
    public async Task MergeConfiguration_Parse_refuses_non_number_ints_and_excessive_nesting_depth(
        string configJson,
        string location
    )
    {
        var node = JsonNode.Parse(configJson)!;
        var ex = await Assert
            .That(() => MergeConfiguration.Parse(node, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(ex.Diagnostic.Location).IsEqualTo(location);
    }

    // Finding 2: MergeConfiguration.Parse validates routeHints before FromExtension (OEM0003),
    // and public RouteHints.FromExtension never throws or coerces null entries into "".
    [Test]
    [Arguments("5", "/documents/0/routeHints")]
    [Arguments("{\"protocols\":[1]}", "/documents/0/routeHints/protocols")]
    [Arguments("{\"protocols\":[null]}", "/documents/0/routeHints/protocols")]
    [Arguments(
        "{\"timeouts\":{\"requestMicroseconds\":0}}",
        "/documents/0/routeHints/timeouts/requestMicroseconds"
    )]
    public async Task MergeConfiguration_Parse_refuses_invalid_routeHints_with_OEM0003(
        string routeHintsJson,
        string location
    )
    {
        var configJson = $$"""
            {
              "title": "t",
              "version": "1.0",
              "documents": [
                { "serviceId": "s", "kind": "openapi", "path": "a.json", "routeHints": {{routeHintsJson}} }
              ]
            }
            """;
        var node = JsonNode.Parse(configJson)!;
        var ex = await Assert
            .That(() => MergeConfiguration.Parse(node, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(ex.Diagnostic.Location).IsEqualTo(location);
    }

    [Test]
    public async Task RouteHints_FromExtension_does_not_throw_or_coerce_null_entries()
    {
        var hints = RouteHints.FromExtension(
            JsonNode.Parse("""{"protocols":[1],"hosts":[null],"policies":["ok"]}"""u8)
        );
        await Assert.That(hints).IsNotNull();
        await Assert.That(hints!.Protocols).IsNull();
        await Assert.That(hints.Hosts).IsNull();
        await Assert.That(hints.Policies).IsNotNull();
        await Assert.That(hints.Policies!.Count).IsEqualTo(1);
    }

    // Finding 10: Timeouts and maxRequestBodyBytes must be >= 1, and timeouts <= long.MaxValue / 10.
    [Test]
    [Arguments(
        """{"timeouts":{"requestMicroseconds":0}}""",
        "/x-openendpoints-route/timeouts/requestMicroseconds"
    )]
    [Arguments(
        """{"timeouts":{"requestMicroseconds":-5}}""",
        "/x-openendpoints-route/timeouts/requestMicroseconds"
    )]
    [Arguments(
        """{"timeouts":{"requestMicroseconds":922337203685477581}}""",
        "/x-openendpoints-route/timeouts/requestMicroseconds"
    )]
    [Arguments(
        """{"timeouts":{"idleMicroseconds":0}}""",
        "/x-openendpoints-route/timeouts/idleMicroseconds"
    )]
    [Arguments(
        """{"timeouts":{"idleMicroseconds":922337203685477581}}""",
        "/x-openendpoints-route/timeouts/idleMicroseconds"
    )]
    [Arguments(
        """{"limits":{"maxRequestBodyBytes":0}}""",
        "/x-openendpoints-route/limits/maxRequestBodyBytes"
    )]
    [Arguments(
        """{"limits":{"maxRequestBodyBytes":-1}}""",
        "/x-openendpoints-route/limits/maxRequestBodyBytes"
    )]
    public async Task A_route_hint_with_non_positive_or_overflowing_limits_is_refused(
        string hint,
        string location
    )
    {
        var result = Merge(Document(hint: hint));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo(location);
    }

    // Finding 6 & R2 Nit 4: Unescaped/unbounded openapi string is escaped and cut; control/bidi
    // characters within the first 64 chars appear as \uXXXX escapes.
    [Test]
    public async Task An_untrusted_openapi_string_is_escaped_and_bounded_in_OEM1001()
    {
        var evil = "\"bad\\n\\u202e" + new string('9', 500) + "\"";
        var result = Merge(Document(openapi: evil));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.VersionFloor);
        await Assert.That(refusal.Message.Length).IsLessThan(200);
        await Assert.That(refusal.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(refusal.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        await Assert.That(refusal.Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(refusal.Message).Contains("\\u202e", StringComparison.Ordinal);
    }

    // Finding 7: OpenApiTexts.Check caps refusals at 100 plus a closing OEM1004 at /.
    [Test]
    public async Task OpenApiTexts_caps_refusals_at_100_and_counts_the_rest()
    {
        var tags = "[" + string.Join(',', Enumerable.Repeat("""{"name":5}""", 150)) + "]";
        var result = Merge(Document(tags: tags));

        await Assert.That(result.Succeeded).IsFalse();
        var refusals = result
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.InvalidJson)
            .ToArray();
        await Assert.That(refusals.Length).IsEqualTo(101);
        await Assert.That(refusals[^1].Location).IsEqualTo("/");
        await Assert
            .That(refusals[^1].Message)
            .IsEqualTo("50 further refusals of this document are not listed.");
    }

    // Finding 8: MergeEngine runs OpenApiTexts.Check on OpenApi returned by custom IApiDocumentKind.
    [Test]
    public async Task Custom_document_kind_returning_non_string_openapi_texts_is_refused()
    {
        var engine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new CustomOpenApiKind()]
        );
        var input = SampleDocuments.FromJson(
            "custom",
            "custom-oa",
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "custom", "version": "1.0.0" },
              "tags": [{ "name": 5 }],
              "paths": { "/x": { "get": { "operationId": "GetX", "responses": { "200": { "description": "ok" } } } } }
            }
            """
        );

        var result = engine.Merge([input]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo("/tags/0/name");
    }

    // Finding 14: x-openendpoints-service in untrusted components cannot spoof SourceA on conflict
    // (nor crash when present as a schema object sibling), and a non-schema string entry in
    // components.schemas is refused up front with OEM1004.
    [Test]
    public async Task Component_conflict_does_not_trust_spoofed_x_openendpoints_service()
    {
        var alpha = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "alpha", "version": "1.0.0" },
              "paths": { "/a": { "get": { "operationId": "GetA", "responses": { "200": { "description": "ok" } } } } },
              "components": {
                "x-openendpoints-service": "spoofed",
                "schemas": {
                  "x-openendpoints-service": { "type": "string" },
                  "Item": { "type": "object", "x-openendpoints-service": "spoofed", "properties": { "id": { "type": "string" } } }
                }
              }
            }
            """
        );
        var beta = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "beta", "version": "1.0.0" },
              "paths": { "/b": { "get": { "operationId": "GetB", "responses": { "200": { "description": "ok" } } } } },
              "components": {
                "schemas": {
                  "Item": { "type": "object", "properties": { "id": { "type": "integer" } } }
                }
              }
            }
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([alpha, beta]);

        await Assert.That(result.Succeeded).IsFalse();
        var conflict = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.ComponentConflict
        );
        await Assert.That(conflict.SourceA).IsEqualTo("alpha");
        await Assert.That(conflict.SourceB).IsEqualTo("beta");

        var stringSpoof = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "alpha", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "x-openendpoints-service": "spoofed"
                }
              }
            }
            """
        );
        var stringSpoofResult = Merge(stringSpoof);
        await Assert.That(stringSpoofResult.Succeeded).IsFalse();
        await Assert
            .That(
                stringSpoofResult.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidJson
                    && d.Location == "/components/schemas/x-openendpoints-service"
                )
            )
            .IsTrue();
    }

    // R2 Should 5: Pre-constructed RouteHints on MergeInput or custom IApiDocumentKind are
    // validated in MergeEngine, and custom IApiDocumentKind OpenApi documents check the 3.2 floor.
    [Test]
    public async Task MergeEngine_validates_preconstructed_RouteHints_and_custom_kind_version_floor()
    {
        var badInputHints = SampleDocuments.OpenApi("orders", "/items", operationId: "GetItems");
        badInputHints = new MergeInput
        {
            ServiceId = badInputHints.ServiceId,
            Kind = badInputHints.Kind,
            Document = badInputHints.Document,
            RouteHints = new RouteHints { RequestMicroseconds = 0 },
        };
        var inputHintsResult = Merge(badInputHints);
        await Assert.That(inputHintsResult.Succeeded).IsFalse();
        await Assert
            .That(
                inputHintsResult.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidConfig
                    && d.Location == "/routeHints/timeouts/requestMicroseconds"
                )
            )
            .IsTrue();

        var customEngine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new CustomOpenApiKind(new RouteHints { MaxRequestBodyBytes = -1 })]
        );
        var customVersionInput = SampleDocuments.FromJson(
            "custom",
            "custom-oa",
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "custom", "version": "1.0.0" },
              "paths": { "/x": { "get": { "operationId": "GetX", "responses": { "200": { "description": "ok" } } } } }
            }
            """
        );
        var customResult = customEngine.Merge([customVersionInput]);
        await Assert.That(customResult.Succeeded).IsFalse();
        await Assert
            .That(customResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.VersionFloor))
            .IsTrue();
        await Assert
            .That(
                customResult.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidJson
                    && d.Location == "/x-openendpoints-route/limits/maxRequestBodyBytes"
                )
            )
            .IsTrue();
    }

    // R3 Should 1: Custom plugin returning valid OpenAPI 3.2 WITH "x-openendpoints-route": {}
    // and divergent out-of-range result.RouteHints must still fail with OEM1004.
    [Test]
    public async Task Custom_plugin_with_valid_extension_and_out_of_range_RouteHints_is_refused()
    {
        var customEngine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds:
            [
                new CustomOpenApiKind(new RouteHints { RequestMicroseconds = long.MaxValue }),
            ]
        );
        var input = SampleDocuments.FromJson(
            "custom",
            "custom-oa",
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "custom", "version": "1.0.0" },
              "x-openendpoints-route": {},
              "paths": { "/x": { "get": { "operationId": "GetX", "responses": { "200": { "description": "ok" } } } } }
            }
            """
        );

        var result = customEngine.Merge([input]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert
            .That(refusal.Location)
            .IsEqualTo("/x-openendpoints-route/timeouts/requestMicroseconds");
    }

    // R3 Should 3: Over-deep programmatic OpenAPI JsonNode is refused with OEM1009 before DeepClone
    // via MergeEngine.Merge(IReadOnlyList<MergeInput>), OpenApiDocumentKind.Normalize, and custom plugins.
    [Test]
    public async Task Deeply_nested_OpenAPI_JsonNode_is_refused_with_OEM1009_on_all_paths()
    {
        var deepDoc = BuildDeepOpenApi(depth: 20_000);

        var engineResult = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = deepDoc,
            },
        ]);
        await Assert.That(engineResult.Succeeded).IsFalse();
        await Assert
            .That(
                engineResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep)
            )
            .IsTrue();

        var kindResult = new OpenEndpoints.Merge.OpenApi.OpenApiDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Root = deepDoc,
            },
            SampleDocuments.Options()
        );
        await Assert.That(kindResult.OpenApi).IsNull();
        await Assert
            .That(kindResult.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep))
            .IsTrue();

        var customEngine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new ReturningDeepOpenApiKind(deepDoc)]
        );
        var customResult = customEngine.Merge([
            SampleDocuments.FromJson(
                "custom",
                "deep-oa",
                """{"openapi":"3.2.0","info":{"title":"c","version":"1.0"},"paths":{}}"""
            ),
        ]);
        await Assert.That(customResult.Succeeded).IsFalse();
        await Assert
            .That(
                customResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep)
            )
            .IsTrue();
    }

    // R3 Nit 3: OpenApiTexts caps path pointer tokens at 64 chars pre-escape.
    [Test]
    public async Task OpenApiTexts_caps_long_path_pointer_token_at_64_chars()
    {
        var longPath = "/p" + new string('a', 200);
        var doc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject
            {
                [longPath] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["operationId"] = 5,
                        ["responses"] = new JsonObject
                        {
                            ["200"] = new JsonObject { ["description"] = "ok" },
                        },
                    },
                },
            },
        };
        var result = Merge(
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = doc,
            }
        );

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location.Length).IsLessThan(110);
        await Assert.That(refusal.Location).Contains("...", StringComparison.Ordinal);
    }

    // R4 Finding 1: MergeEngine.Merge(IApiDocumentSource) guards deeply nested and non-scalar
    // document.Root BEFORE invoking kind.Normalize so custom plugins never receive unguarded trees.
    [Test]
    public async Task Merge_IApiDocumentSource_guards_deep_and_non_scalar_root_before_plugin_Normalize()
    {
        var plugin = new FailingIfCalledKind();
        var engine = new MergeEngine(SampleDocuments.Options(), extraKinds: [plugin]);

        var deepResult = engine.Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "deep-svc",
                    Kind = plugin.Kind,
                    Root = BuildDeepOpenApi(depth: 20_000),
                },
            ])
        );
        await Assert.That(plugin.Calls).IsEqualTo(0);
        await Assert.That(deepResult.Succeeded).IsFalse();
        await Assert
            .That(deepResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep))
            .IsTrue();

        var customDoc = BuildOpenApiWithNonScalarValue();
        var customResult = engine.Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "custom-svc",
                    Kind = plugin.Kind,
                    Root = customDoc,
                },
            ])
        );
        await Assert.That(plugin.Calls).IsEqualTo(0);
        await Assert.That(customResult.Succeeded).IsFalse();
        await Assert
            .That(customResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();

        var undefDoc = BuildOpenApiWithUndefinedElement();
        var undefResult = engine.Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "undef-svc",
                    Kind = plugin.Kind,
                    Root = undefDoc,
                },
            ])
        );
        await Assert.That(plugin.Calls).IsEqualTo(0);
        await Assert.That(undefResult.Succeeded).IsFalse();
        await Assert
            .That(undefResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();
    }

    // R4 Finding 1 & R5 N2: Non-scalar JsonValue (JsonValueCustomized<object>, composite-element
    // wrapper, and Undefined JsonElement) is refused with OEM1004 before DeepClone across
    // Merge(inputs), OpenApiDocumentKind.Normalize, and custom plugin result.OpenApi.
    [Test]
    public async Task Non_scalar_JsonValue_is_refused_with_OEM1004_on_all_OpenApi_paths()
    {
        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        using var objDoc = System.Text.Json.JsonDocument.Parse("""{"k":"v"}""");
        using var arrDoc = System.Text.Json.JsonDocument.Parse("[1,2]");
        var elTypeInfo = resolverOptions.GetTypeInfo<System.Text.Json.JsonElement>();
        await Assert
            .That(() => JsonValue.Create(objDoc.RootElement.Clone(), elTypeInfo))
            .Throws<InvalidOperationException>();
        await Assert
            .That(() => JsonValue.Create(arrDoc.RootElement.Clone(), elTypeInfo))
            .Throws<InvalidOperationException>();

        foreach (
            var badDoc in new[]
            {
                BuildOpenApiWithNonScalarValue(),
                BuildOpenApiWithCompositeElementWrapper(
                    objDoc.RootElement.Clone(),
                    arrDoc.RootElement.Clone()
                ),
                BuildOpenApiWithUndefinedElement(),
            }
        )
        {
            var inputResult = Merge(
                new MergeInput
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenApi,
                    Document = badDoc,
                }
            );
            await Assert.That(inputResult.Succeeded).IsFalse();
            await Assert
                .That(
                    inputResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson)
                )
                .IsTrue();

            var kindResult = new OpenEndpoints.Merge.OpenApi.OpenApiDocumentKind().Normalize(
                new SourceDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenApi,
                    Root = badDoc,
                },
                SampleDocuments.Options()
            );
            await Assert.That(kindResult.OpenApi).IsNull();
            await Assert
                .That(kindResult.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();

            var pluginEngine = new MergeEngine(
                SampleDocuments.Options(),
                extraKinds: [new ReturningDeepOpenApiKind(badDoc)]
            );
            var pluginResult = pluginEngine.Merge([
                SampleDocuments.FromJson(
                    "custom",
                    "deep-oa",
                    """{"openapi":"3.2.0","info":{"title":"c","version":"1.0"},"paths":{}}"""
                ),
            ]);
            await Assert.That(pluginResult.Succeeded).IsFalse();
            await Assert
                .That(
                    pluginResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson)
                )
                .IsTrue();
        }
    }

    // R4 Finding 2: Exact 1,000 container depth is accepted and serializes via WriteOpenApiUtf8();
    // 1,001 container depth is refused with OEM1009 (1-based container depth matching Utf8JsonWriter).
    [Test]
    public async Task Exact_1000_container_depth_succeeds_and_serializes_while_1001_is_refused()
    {
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = MergeConfiguration.MAX_NESTING_DEPTH,
        };
        // root (1) + x-deep chain of 999 containers = 1,000 containers with scalar leaf inside.
        var okDoc = BuildOpenApiWithContainerDepth(1000, withScalarLeaf: true);
        var okResult = new MergeEngine(options).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = okDoc,
            },
        ]);
        await Assert.That(okResult.Succeeded).IsTrue();
        var bytes = okResult.WriteOpenApiUtf8();
        await Assert.That(bytes.Length).IsGreaterThan(0);

        // root (1) + x-deep chain of 1,000 containers (empty 1,001st container) -> refused with OEM1009.
        var deepDoc = BuildOpenApiWithContainerDepth(1001, withScalarLeaf: false);
        var deepResult = new MergeEngine(options).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = deepDoc,
            },
        ]);
        await Assert.That(deepResult.Succeeded).IsFalse();
        await Assert
            .That(deepResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep))
            .IsTrue();
    }

    // R4 Finding 2: OpenApiMerger.PushSecurityDown refuses root security whose container depth
    // would exceed MaxNestingDepth once pushed under /paths/{p}/{m}/security (+4 containers).
    [Test]
    public async Task PushSecurityDown_refuses_root_security_that_would_exceed_MaxNestingDepth()
    {
        var maxOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = MergeConfiguration.MAX_NESTING_DEPTH,
        };

        // root (1) + security (997) = 998 <= 1000 on input, but 4 + 997 = 1001 > 1000 when pushed.
        var tooDeepSec = BuildOpenApiWithRootSecurity(
            securityContainerDepth: 997,
            opHasSecurity: false
        );
        var refused = new MergeEngine(maxOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = tooDeepSec,
            },
        ]);
        await Assert.That(refused.Succeeded).IsFalse();
        var diag = refused.Report.Diagnostics.Single(static d => d.Code == OemCodes.NestingTooDeep);
        await Assert.That(diag.Location).IsEqualTo("/security");
        await Assert.That(diag.Message).Contains("1000", StringComparison.Ordinal);

        // root (1) + security (996) = 997 <= 1000 on input, and 4 + 996 = 1000 <= 1000 when pushed.
        var exactSec = BuildOpenApiWithRootSecurity(
            securityContainerDepth: 996,
            opHasSecurity: false
        );
        var accepted = new MergeEngine(maxOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = exactSec,
            },
        ]);
        await Assert.That(accepted.Succeeded).IsTrue();
        var bytes = accepted.WriteOpenApiUtf8();
        await Assert.That(bytes.Length).IsGreaterThan(0);

        // When every operation already defines security, PushSecurityDown only removes root security.
        var tightOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 10,
        };
        var unusedDeepSec = BuildOpenApiWithRootSecurity(
            securityContainerDepth: 7,
            opHasSecurity: true
        );
        var skippedPush = new MergeEngine(tightOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = unusedDeepSec,
            },
        ]);
        await Assert.That(skippedPush.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(skippedPush.WriteOpenApiUtf8())).IsTrue();

        // MaxNestingDepth <= 4 cannot hold any pushed security array (minimum depth 5).
        var tinyOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 4,
        };
        var minimalSec = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = new JsonArray(),
            ["paths"] = new JsonObject
            {
                ["/items"] = new JsonObject
                {
                    ["get"] = new JsonObject(),
                    ["post"] = new JsonObject(),
                },
            },
        };
        var tinyRefused = new MergeEngine(tinyOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = minimalSec,
            },
        ]);
        await Assert.That(tinyRefused.Succeeded).IsFalse();
        var tinyDiag = tinyRefused.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.NestingTooDeep
        );
        await Assert.That(tinyDiag.Location).IsEqualTo("/security");
    }

    // R5 S3 & N2: OpenApiMerger.PushSecurityDown bounds quadratic cloning expansion against
    // MaxDocumentBytes, emitting ONE OEM1008 at /security across multiple operations, and succeeds
    // when all operations already define security.
    [Test]
    public async Task PushSecurityDown_refuses_quadratic_expansion_exceeding_MaxDocumentBytes()
    {
        var tightOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 1500,
        };

        var bigSecurity = new JsonArray(
            new JsonObject { ["oauth"] = new JsonArray(new string('s', 400)) }
        );
        var paths = new JsonObject();
        for (var i = 0; i < 6; i++)
        {
            paths["/op" + i] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "Get" + i,
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var doc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = bigSecurity,
            ["paths"] = paths,
        };
        var refused = new MergeEngine(tightOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = doc,
            },
        ]);
        await Assert.That(refused.Succeeded).IsFalse();
        var diag = refused.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(diag.Location).IsEqualTo("/security");
        await Assert.That(diag.SourceA).IsEqualTo("orders");

        // When every operation already defines security, root security is dropped without cloning.
        var coveredPaths = new JsonObject();
        for (var i = 0; i < 6; i++)
        {
            coveredPaths["/op" + i] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "Get" + i,
                    ["security"] = new JsonArray(),
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var coveredDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = bigSecurity.DeepClone(),
            ["paths"] = coveredPaths,
        };
        var accepted = new MergeEngine(tightOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = coveredDoc,
            },
        ]);
        await Assert.That(accepted.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(accepted.WriteOpenApiUtf8())).IsTrue();

        // R6 B1: Indented nesting blowup, JavaScriptEncoder.Default escaping blowup, and CLR scalar
        // formatting (Guid/bool) in root security are all charged accurately against MaxDocumentBytes.
        var nested500 = BuildOpenApiWithRootSecurity(
            securityContainerDepth: 500,
            opHasSecurity: false
        );
        var indentedBudget = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = MergeConfiguration.MAX_NESTING_DEPTH,
            MaxDocumentBytes = 100_000,
        };
        var indentedRefused = new MergeEngine(indentedBudget).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = nested500,
            },
        ]);
        await Assert.That(indentedRefused.Succeeded).IsFalse();
        var indentedDiag = indentedRefused.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(indentedDiag.Location).IsEqualTo("/security");

        var angleBracketJson = $$"""
            {
              "openapi": "3.2.0",
              "info": { "title": "orders", "version": "1.0.0" },
              "security": [{ "oauth": ["{{new string('<', 200)}}"] }],
              "paths": {
                "/items": {
                  "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } },
                  "post": { "operationId": "CreateItem", "responses": { "201": { "description": "created" } } }
                }
              }
            }
            """;
        foreach (
            var escapingDoc in new[]
            {
                (JsonObject)JsonNode.Parse(angleBracketJson)!,
                new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
                    ["security"] = new JsonArray(
                        new JsonObject { ["oauth"] = new JsonArray(new string('<', 200)) }
                    ),
                    ["paths"] = new JsonObject
                    {
                        ["/items"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["operationId"] = "GetItems",
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                            ["post"] = new JsonObject
                            {
                                ["operationId"] = "CreateItem",
                                ["responses"] = new JsonObject
                                {
                                    ["201"] = new JsonObject { ["description"] = "created" },
                                },
                            },
                        },
                    },
                },
            }
        )
        {
            var escapeRefused = new MergeEngine(tightOptions).Merge([
                new MergeInput
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenApi,
                    Document = escapingDoc,
                },
            ]);
            await Assert.That(escapeRefused.Succeeded).IsFalse();
            var escapeDiag = escapeRefused.Report.Diagnostics.Single(static d =>
                d.Code == OemCodes.DocumentTooLarge
            );
            await Assert.That(escapeDiag.Location).IsEqualTo("/security");
        }

        var guidArray = new JsonArray();
        for (var i = 0; i < 20; i++)
        {
            guidArray.Add(JsonValue.Create(Guid.Empty));
        }

        guidArray.Add(JsonValue.Create(false));
        var scalarDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = new JsonArray(new JsonObject { ["g"] = guidArray }),
            ["paths"] = new JsonObject
            {
                ["/items"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["operationId"] = "GetItems",
                        ["responses"] = new JsonObject
                        {
                            ["200"] = new JsonObject { ["description"] = "ok" },
                        },
                    },
                    ["post"] = new JsonObject
                    {
                        ["operationId"] = "CreateItem",
                        ["responses"] = new JsonObject
                        {
                            ["201"] = new JsonObject { ["description"] = "created" },
                        },
                    },
                },
            },
        };
        var scalarRefused = new MergeEngine(tightOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = scalarDoc,
            },
        ]);
        await Assert.That(scalarRefused.Succeeded).IsFalse();
        var scalarDiag = scalarRefused.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(scalarDiag.Location).IsEqualTo("/security");
    }

    // R7 Should #1, #2, #3: Exact TimeSpan.MinValue (28B) and DateTimeOffset +00:00 (40B) budgets,
    // exact 22B header boundary for root "security": [], and post-MergeComponents PushSecurityDown
    // ordering under SchemaConflictPolicy.Prefix.
    [Test]
    public async Task PushSecurityDown_enforces_exact_scalar_header_and_post_rewrite_budgets()
    {
        // R7 Should #1a: 100 TimeSpan.MinValue entries across 100 ops (100 * 4032 > 350_000, while
        // the old 18B estimate yielded 100 * 3032 = 303_200 <= 350_000).
        var tsArray = new JsonArray();
        for (var i = 0; i < 100; i++)
        {
            tsArray.Add(JsonValue.Create(TimeSpan.MinValue));
        }

        var hundredPaths = new JsonObject();
        for (var i = 0; i < 100; i++)
        {
            hundredPaths["/op" + i] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "Get" + i,
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var tsDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = tsArray,
            ["paths"] = hundredPaths,
        };
        var tsOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 350_000,
        };
        var tsResult = new MergeEngine(tsOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = tsDoc,
            },
        ]);
        await Assert.That(tsResult.Succeeded).IsFalse();
        var tsDiag = tsResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(tsDiag.Location).IsEqualTo("/security");

        // R7 Should #1b: 100 DateTimeOffset (+00:00 -> \u002B00:00, up to 40B) across 100 ops
        // (100 * 5232 > 480_000, while the old 35B estimate yielded 100 * 4732 = 473_200 <= 480_000).
        var dtoArray = new JsonArray();
        var utcOffset = new DateTimeOffset(2026, 12, 17, 12, 34, 56, 789, TimeSpan.Zero);
        for (var i = 0; i < 100; i++)
        {
            dtoArray.Add(JsonValue.Create(utcOffset));
        }

        var dtoDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = dtoArray,
            ["paths"] = hundredPaths.DeepClone(),
        };
        var dtoOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 480_000,
        };
        var dtoResult = new MergeEngine(dtoOptions).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = dtoDoc,
            },
        ]);
        await Assert.That(dtoResult.Succeeded).IsFalse();
        var dtoDiag = dtoResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(dtoDiag.Location).IsEqualTo("/security");

        // R7 Should #2: Exact 24B header + 2B "[]" = 26B per op boundary across 10 ops (depth 5 components.pathItems).
        var tenPathItems = new JsonObject();
        for (var i = 0; i < 10; i++)
        {
            tenPathItems["P" + i] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "Op" + i,
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var emptySecDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = new JsonArray(),
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["pathItems"] = tenPathItems },
        };
        var boundaryRefused = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 25 * 10,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = emptySecDoc,
            },
        ]);
        await Assert.That(boundaryRefused.Succeeded).IsFalse();
        var boundaryDiag = boundaryRefused.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(boundaryDiag.Location).IsEqualTo("/security");

        var boundaryAccepted = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 26 * 10,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = emptySecDoc,
            },
        ]);
        await Assert.That(boundaryAccepted.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(boundaryAccepted.WriteOpenApiUtf8()))
            .IsTrue();

        // R7 Should #3: Under SchemaConflictPolicy.Prefix, MergeComponents rewrites "$ref" in
        // root security BEFORE PushSecurityDown checks the budget (102B/op pre-rewrite + 18B key rename = 222B <= 230B,
        // 120B/op post-rewrite > 115B across 2 ops at MaxDocumentBytes = 230).
        var svcA = new MergeInput
        {
            ServiceId = "svc-a",
            Order = 0,
            Kind = DocumentKindNames.OpenApi,
            Document = (JsonObject)
                JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "svc-a", "version": "1.0.0" },
                      "paths": {
                        "/a": {
                          "get": { "operationId": "GetA", "responses": { "200": { "description": "ok" } } }
                        }
                      },
                      "components": {
                        "schemas": {
                          "A": { "type": "string" }
                        }
                      }
                    }
                    """u8
                )!,
        };
        var svcB = new MergeInput
        {
            ServiceId = "long-prefix-service-b",
            Order = 1,
            Kind = DocumentKindNames.OpenApi,
            Document = (JsonObject)
                JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "svc-b", "version": "1.0.0" },
                      "security": [{ "$ref": "#/components/schemas/A" }],
                      "paths": {
                        "/b": {
                          "get": { "operationId": "GetB", "responses": { "200": { "description": "ok" } } },
                          "post": { "operationId": "PostB", "responses": { "201": { "description": "created" } } }
                        }
                      },
                      "components": {
                        "schemas": {
                          "A": { "type": "integer" }
                        }
                      }
                    }
                    """u8
                )!,
        };
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
            MaxDocumentBytes = 230,
        };
        var prefixResult = new MergeEngine(prefixOptions).Merge([svcA, svcB]);
        await Assert.That(prefixResult.Succeeded).IsFalse();
        var prefixDiag = prefixResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DocumentTooLarge
        );
        await Assert.That(prefixDiag.Location).IsEqualTo("/security");
        await Assert.That(prefixDiag.SourceA).IsEqualTo("long-prefix-service-b");
    }

    // R6 S1: Non-array security at root or operation is refused with OEM1004; [] stays valid.
    [Test]
    public async Task Non_array_security_at_root_or_operation_is_refused_with_OEM1004()
    {
        foreach (var badJson in new[] { "{}", "null", "\"bearer\"" })
        {
            var rootBad = SampleDocuments.FromJson(
                "orders",
                DocumentKindNames.OpenApi,
                $$"""
                {
                  "openapi": "3.2.0",
                  "info": { "title": "orders", "version": "1.0.0" },
                  "security": {{badJson}},
                  "paths": {
                    "/items": {
                      "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } }
                    }
                  }
                }
                """
            );
            var rootResult = Merge(rootBad);
            await Assert.That(rootResult.Succeeded).IsFalse();
            var rootDiag = rootResult.Report.Diagnostics.Single(static d =>
                d.Code == OemCodes.InvalidJson
            );
            await Assert.That(rootDiag.Location).IsEqualTo("/security");

            var opBad = SampleDocuments.FromJson(
                "orders",
                DocumentKindNames.OpenApi,
                $$"""
                {
                  "openapi": "3.2.0",
                  "info": { "title": "orders", "version": "1.0.0" },
                  "paths": {
                    "/items": {
                      "get": {
                        "operationId": "GetItems",
                        "security": {{badJson}},
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  }
                }
                """
            );
            var opResult = Merge(opBad);
            await Assert.That(opResult.Succeeded).IsFalse();
            var opDiag = opResult.Report.Diagnostics.Single(static d =>
                d.Code == OemCodes.InvalidJson
            );
            await Assert.That(opDiag.Location).IsEqualTo("/paths/~1items/get/security");
        }

        var emptyValid = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "orders", "version": "1.0.0" },
              "security": [],
              "paths": {
                "/items": {
                  "get": {
                    "operationId": "GetItems",
                    "security": [],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """
        );
        var validResult = Merge(emptyValid);
        await Assert.That(validResult.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(validResult.WriteOpenApiUtf8())).IsTrue();
    }

    // R6 N1: Multi-MB JsonElement openapi version checks prefix without full materialization and
    // preserves "..." when truncated at a 64-char surrogate boundary.
    [Test]
    public async Task Multi_MB_JsonElement_openapi_version_handles_prefix_and_surrogate_cut()
    {
        // "3.1." (4) + 60 'a's = 64 chars, then surrogate pair straddling index 64/65.
        var badVersionJson =
            "{\"openapi\":\"3.1."
            + new string('a', 60)
            + "\\uD83D\\uDE00"
            + new string('a', 2_000_000)
            + "\",\"info\":{\"title\":\"orders\",\"version\":\"1.0.0\"},\"paths\":{}}";
        var badDoc = (JsonObject)JsonNode.Parse(badVersionJson)!;
        var badResult = Merge(
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = badDoc,
            }
        );
        await Assert.That(badResult.Succeeded).IsFalse();
        var diag = badResult.Report.Diagnostics.Single(static d => d.Code == OemCodes.VersionFloor);
        await Assert.That(diag.Location).IsEqualTo("/openapi");
        await Assert.That(diag.Message).Contains("...'.", StringComparison.Ordinal);

        var okVersionJson =
            "{\"openapi\":\"3.2."
            + new string('0', 2_000_000)
            + "\",\"info\":{\"title\":\"orders\",\"version\":\"1.0.0\"},\"paths\":{}}";
        var okDoc = (JsonObject)JsonNode.Parse(okVersionJson)!;
        var okResult = Merge(
            new MergeInput
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenApi,
                Document = okDoc,
            }
        );
        await Assert.That(okResult.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(okResult.WriteOpenApiUtf8())).IsTrue();
    }

    // R5 S1 & S2: Non-finite IEEE floats (double.NaN, float.PositiveInfinity, Half.NaN, and
    // boxed JsonValueCustomized<object>(double.NaN)) and unsealed Uri subclasses (relative and
    // absolute) are refused with OEM1004 across all OpenAPI merge paths.
    [Test]
    public async Task Non_finite_floats_and_custom_Uri_subclasses_are_refused_with_OEM1004()
    {
        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        var objTypeInfo = resolverOptions.GetTypeInfo<object>();
        var uriTypeInfo = resolverOptions.GetTypeInfo<Uri>();

        Func<JsonNode?>[] badValueFactories =
        [
            static () => JsonValue.Create(double.NaN),
            static () => JsonValue.Create(float.PositiveInfinity),
            static () => JsonValue.Create(Half.NaN),
            () => JsonValue.Create<object>(double.NaN, objTypeInfo),
            () =>
                JsonValue.Create<Uri>(
                    new CustomUri("https://example.com/a", UriKind.Absolute),
                    uriTypeInfo
                ),
            () =>
                JsonValue.Create<Uri>(
                    new CustomUri("/relative/path", UriKind.Relative),
                    uriTypeInfo
                ),
        ];

        foreach (var makeBadVal in badValueFactories)
        {
            var doc = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["x-bad"] = makeBadVal(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Item"] = new JsonObject
                        {
                            ["type"] = "number",
                            ["default"] = makeBadVal(),
                        },
                    },
                },
            };

            var inputResult = Merge(
                new MergeInput
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenApi,
                    Document = doc,
                }
            );
            await Assert.That(inputResult.Succeeded).IsFalse();
            await Assert
                .That(
                    inputResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson)
                )
                .IsTrue();

            var plugin = new FailingIfCalledKind();
            var sourceEngine = new MergeEngine(SampleDocuments.Options(), extraKinds: [plugin]);
            var sourceResult = sourceEngine.Merge(
                new LoadedDocumentSource([
                    new SourceDocument
                    {
                        ServiceId = "orders",
                        Kind = plugin.Kind,
                        Root = doc,
                    },
                ])
            );
            await Assert.That(plugin.Calls).IsEqualTo(0);
            await Assert.That(sourceResult.Succeeded).IsFalse();
            await Assert
                .That(
                    sourceResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson)
                )
                .IsTrue();

            var kindResult = new OpenEndpoints.Merge.OpenApi.OpenApiDocumentKind().Normalize(
                new SourceDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenApi,
                    Root = doc,
                },
                SampleDocuments.Options()
            );
            await Assert.That(kindResult.OpenApi).IsNull();
            await Assert
                .That(kindResult.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();

            var returningEngine = new MergeEngine(
                SampleDocuments.Options(),
                extraKinds: [new ReturningDeepOpenApiKind(doc)]
            );
            var returningResult = returningEngine.Merge([
                SampleDocuments.FromJson(
                    "custom",
                    "deep-oa",
                    """{"openapi":"3.2.0","info":{"title":"c","version":"1.0"},"paths":{}}"""
                ),
            ]);
            await Assert.That(returningResult.Succeeded).IsFalse();
            await Assert
                .That(
                    returningResult.Report.Diagnostics.Any(static d =>
                        d.Code == OemCodes.InvalidJson
                    )
                )
                .IsTrue();
        }
    }

    private static JsonObject BuildOpenApiWithContainerDepth(
        int totalContainers,
        bool withScalarLeaf
    )
    {
        // root is container 1; build (totalContainers - 1) nested JsonObjects under "x-deep".
        var leaf = withScalarLeaf ? new JsonObject { ["v"] = 1 } : new JsonObject();
        var current = leaf;
        for (var i = 2; i < totalContainers; i++)
        {
            current = new JsonObject { ["n"] = current };
        }

        return new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-deep"] = current,
        };
    }

    private static JsonObject BuildOpenApiWithRootSecurity(
        int securityContainerDepth,
        bool opHasSecurity
    )
    {
        // securityContainerDepth >= 1: outermost JsonArray is depth 1; nest (depth - 1) arrays inside.
        var current = new JsonArray();
        for (var i = 1; i < securityContainerDepth; i++)
        {
            current = new JsonArray(current);
        }

        var operation = new JsonObject
        {
            ["operationId"] = "GetItems",
            ["responses"] = new JsonObject { ["200"] = new JsonObject { ["description"] = "ok" } },
        };
        var postOperation = new JsonObject
        {
            ["operationId"] = "CreateItem",
            ["responses"] = new JsonObject
            {
                ["201"] = new JsonObject { ["description"] = "created" },
            },
        };
        if (opHasSecurity)
        {
            operation["security"] = new JsonArray();
            postOperation["security"] = new JsonArray();
        }

        return new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["security"] = current,
            ["paths"] = new JsonObject
            {
                ["/items"] = new JsonObject { ["get"] = operation, ["post"] = postOperation },
            },
        };
    }

    private static JsonObject BuildOpenApiWithNonScalarValue()
    {
        var nested = (object)1;
        for (var i = 0; i < 200; i++)
        {
            nested = new[] { nested };
        }

        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            MaxDepth = 256,
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        return new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-bad"] = JsonValue.Create(nested, resolverOptions.GetTypeInfo<object>()),
        };
    }

    private static JsonObject BuildOpenApiWithCompositeElementWrapper(
        System.Text.Json.JsonElement objEl,
        System.Text.Json.JsonElement arrEl
    )
    {
        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        return new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-bad-obj"] = JsonValue.Create<object>(
                new ElementBox(objEl),
                resolverOptions.GetTypeInfo<object>()
            ),
            ["x-bad-arr"] = JsonValue.Create<object>(
                new ElementBox(arrEl),
                resolverOptions.GetTypeInfo<object>()
            ),
        };
    }

    private sealed record ElementBox(System.Text.Json.JsonElement Element);

    private sealed class CustomUri(string uri, UriKind kind) : Uri(uri, kind);

    private static JsonObject BuildOpenApiWithUndefinedElement() =>
        new()
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-bad"] = JsonValue.Create(default(System.Text.Json.JsonElement)),
        };

    private sealed class FailingIfCalledKind : IApiDocumentKind
    {
        public int Calls { get; private set; }

        public string Kind => "never-called";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options)
        {
            Calls++;
            throw new InvalidOperationException("Plugin Normalize must not be called.");
        }
    }

    private static JsonObject BuildDeepOpenApi(int depth)
    {
        var nested = new JsonObject();
        var cursor = nested;
        for (var i = 0; i < depth; i++)
        {
            var next = new JsonObject();
            cursor["x"] = next;
            cursor = next;
        }

        return new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-deep"] = nested,
        };
    }

    private sealed class ReturningDeepOpenApiKind(JsonObject deepDoc) : IApiDocumentKind
    {
        public string Kind => "deep-oa";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = deepDoc,
                MountPrefix = "/" + source.ServiceId,
                Destination = source.ServiceId,
                StripPrefix = true,
            };
    }

    private sealed class CustomOpenApiKind(RouteHints? routeHints = null) : IApiDocumentKind
    {
        public string Kind => "custom-oa";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = (JsonObject)source.Root.DeepClone(),
                MountPrefix = "/" + source.ServiceId,
                Destination = source.ServiceId,
                StripPrefix = true,
                RouteHints = routeHints,
            };
    }

    // R9 Blocker #2 & Nit #3 (updated R12 Blocker A): OpenApiMerger caps component conflicts,
    // bounds Diff, caches canonical signatures, and bounds valid long OAS 3.2 component keys.
    [Test]
    public async Task OpenApi_component_conflicts_cap_diagnostics_bound_diffs_and_escape_keys()
    {
        var longKey = "A_LongKey-" + new string('K', 200);
        var bigPad = new string('z', 64_000);
        var alphaSchemas = new JsonObject
        {
            [longKey] = new JsonObject { ["type"] = "string", ["description"] = bigPad },
        };
        var betaSchemas = new JsonObject { [longKey] = new JsonObject { ["type"] = "integer" } };
        for (var i = 0; i < 120; i++)
        {
            var key = "Schema" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            alphaSchemas[key] = new JsonObject { ["type"] = "string" };
            betaSchemas[key] = new JsonObject { ["type"] = "integer" };
        }

        var alpha = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "alpha", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = alphaSchemas },
            },
        };
        var beta = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "beta", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = betaSchemas },
            },
        };

        var result = new MergeEngine(SampleDocuments.Options()).Merge([alpha, beta]);

        await Assert.That(result.Succeeded).IsFalse();
        var conflicts = result
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.ComponentConflict)
            .ToArray();
        await Assert.That(conflicts.Length).IsEqualTo(101);
        var longConflict = conflicts[0];
        await Assert.That(longConflict.Location.Length).IsLessThan(120);
        await Assert.That(longConflict.Location).Contains("...", StringComparison.Ordinal);
        await Assert.That(longConflict.Message.Length).IsLessThan(200);
        await Assert.That(longConflict.Message).Contains("...", StringComparison.Ordinal);
        await Assert.That(longConflict.Diff).IsNotNull();
        await Assert.That(longConflict.Diff!.Length).IsLessThanOrEqualTo(259);
        await Assert.That(longConflict.Diff).Contains("...", StringComparison.Ordinal);
        await Assert.That(longConflict.Diff).Contains("\nB: ", StringComparison.Ordinal);
    }

    // R10 Blocker #2: RefRewriter walks iteratively with on-demand target lookup and lazy bounded
    // pointers, avoiding quadratic pointer allocations on deep large-key trees and capping errors.
    [Test]
    public async Task RefRewriter_avoids_quadratic_pointer_allocations_and_caps_bounded_errors()
    {
        var keyBody = new string('k', 16_000);
        var current = (JsonNode)new JsonObject { ["leaf"] = 1 };
        for (var i = 0; i < 200; i++)
        {
            current = new JsonObject
            {
                [
                    "k"
                        + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "_"
                        + keyBody
                ] = current,
            };
        }

        var deepDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "deep", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-deep"] = current,
        };
        var diags = new List<MergeDiagnostic>();

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        RefRewriter.CollectAndValidate(deepDoc, "deep", diags);
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        await Assert.That(diags.Count).IsEqualTo(0);
        await Assert.That(allocatedBytes).IsLessThan(50_000_000L);

        // 150 missing refs with evil target -> capped at 101 and bounded/escaped.
        var evilTarget = "#/components/schemas/Bad\n\u202e" + new string('X', 200);
        var badSchemas = new JsonObject();
        for (var i = 0; i < 150; i++)
        {
            badSchemas["S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = evilTarget };
        }

        var missingDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "m", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["schemas"] = badSchemas },
        };
        var missingDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(missingDoc, "m", missingDiags);

        var missing = missingDiags.Where(static d => d.Code == OemCodes.MissingRefTarget).ToArray();
        await Assert.That(missing.Length).IsEqualTo(101);
        await Assert.That(missing[0].Message.Length).IsLessThan(200);
        await Assert.That(missing[0].Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(missing[0].Message).Contains("\\u202e", StringComparison.Ordinal);
        await Assert.That(missing[0].Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(missing[0].Message.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
    }

    // R10 Blocker #2: Iterative RefRewriter handles a 25,000-node acyclic $ref chain without stack overflow.
    [Test]
    public async Task RefRewriter_25000_flat_ref_chain_does_not_stack_overflow()
    {
        const int COUNT = 25_000;
        var schemas = new JsonObject { ["Leaf"] = new JsonObject { ["type"] = "string" } };
        for (var i = 0; i < COUNT; i++)
        {
            var next =
                i == COUNT - 1
                    ? "Leaf"
                    : "S" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            schemas["S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = "#/components/schemas/" + next };
        }

        var doc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "chain", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["schemas"] = schemas },
        };
        var diags = new List<MergeDiagnostic>();

        RefRewriter.CollectAndValidate(doc, "chain", diags);

        await Assert.That(diags.Count).IsEqualTo(0);
    }

    // R10 Should #2: MergeEngine.Merge(IApiDocumentSource) strips custom converters from
    // document.Root before handing it to a custom IApiDocumentKind plugin.
    [Test]
    public async Task Merge_IApiDocumentSource_strips_custom_converters_for_custom_plugin()
    {
        var customOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new ThrowingOpenApiIntConverter() },
        };
        var doc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "custom", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["x-count"] = JsonValue.Create(7, customOptions.GetTypeInfo<int>()),
        };

        var engine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new CustomOpenApiKind()]
        );
        var result = engine.Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "custom",
                    Kind = "custom-oa",
                    Root = doc,
                },
            ])
        );

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(result.WriteOpenApiUtf8())).IsTrue();
    }

    // R10 Nit #2 & Nit #4: securitySchemes conflicts cap at 101 (OEM1103) and untouched
    // OpenApiMerger diagnostics bound/escape untrusted keys and URLs.
    [Test]
    public async Task OpenApi_security_schemes_cap_and_other_diagnostics_bound_and_escape_text()
    {
        var alphaSchemes = new JsonObject();
        var betaSchemes = new JsonObject();
        for (var i = 0; i < 120; i++)
        {
            var key = "Scheme" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            alphaSchemes[key] = new JsonObject { ["type"] = "http", ["scheme"] = "bearer" };
            betaSchemes[key] = new JsonObject { ["type"] = "http", ["scheme"] = "basic" };
        }

        var evil = "Bad\n\u202e" + new string('X', 200);
        var evilUrl =
            "https://example.test/Bad\u202e" + new string('X', 200) + "?api_key=supersecret#frag";
        var alpha = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["tags"] = new JsonArray(
                    new JsonObject { ["name"] = evil, ["description"] = "first" }
                ),
                ["paths"] = new JsonObject
                {
                    ["/" + evil] = new JsonObject
                    {
                        ["servers"] = new JsonArray(new JsonObject { ["url"] = evilUrl }),
                        ["get"] = new JsonObject
                        {
                            ["operationId"] = evil,
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject { ["description"] = "ok" },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject { ["securitySchemes"] = alphaSchemes },
                ["x-" + evil] = "one",
            },
        };
        var beta = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["tags"] = new JsonArray(
                    new JsonObject { ["name"] = evil, ["description"] = "second" }
                ),
                ["paths"] = new JsonObject
                {
                    ["/" + evil] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["operationId"] = evil,
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject { ["description"] = "ok" },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject { ["securitySchemes"] = betaSchemes },
                ["x-" + evil] = "two",
            },
        };

        var result = new MergeEngine(SampleDocuments.Options()).Merge([alpha, beta]);

        await Assert
            .That(
                result.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.SecuritySchemeConflict
                )
            )
            .IsEqualTo(101);

        var serverKeptDiag = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.AbsoluteServerKept
        );
        await Assert.That(serverKeptDiag.Location.Length).IsLessThan(150);
        await Assert
            .That(serverKeptDiag.Location.Contains('\n', StringComparison.Ordinal))
            .IsFalse();
        await Assert
            .That(serverKeptDiag.Location.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(serverKeptDiag.Message.Length).IsLessThan(220);
        await Assert.That(serverKeptDiag.Message).Contains("\\u202e", StringComparison.Ordinal);
        await Assert
            .That(serverKeptDiag.Message.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
        await Assert
            .That(serverKeptDiag.Message.Contains("supersecret", StringComparison.Ordinal))
            .IsFalse();
        await Assert
            .That(serverKeptDiag.Message.Contains("frag", StringComparison.Ordinal))
            .IsFalse();

        var checkedCodes = new[]
        {
            OemCodes.DuplicatePathMethod,
            OemCodes.TagDescriptionMismatch,
            OemCodes.OperationIdConflict,
            OemCodes.RootExtensionDropped,
        };
        foreach (var code in checkedCodes)
        {
            var diag = result.Report.Diagnostics.Single(d => d.Code == code);
            await Assert.That(diag.Location.Length).IsLessThan(150);
            await Assert.That(diag.Location.Contains('\n', StringComparison.Ordinal)).IsFalse();
            await Assert.That(diag.Location.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
            await Assert.That(diag.Message.Length).IsLessThan(220);
            await Assert.That(diag.Message).Contains("\\u000a", StringComparison.Ordinal);
            await Assert.That(diag.Message).Contains("\\u202e", StringComparison.Ordinal);
            await Assert.That(diag.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
            await Assert.That(diag.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        }

        // Dedicated WebhookConflict check: two "alpha" docs declaring webhooks[evil].
        var webhookDoc1 = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["webhooks"] = new JsonObject { [evil] = new JsonObject() },
            },
        };
        var webhookDoc2 = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["webhooks"] = new JsonObject { [evil] = new JsonObject() },
            },
        };
        var webhookResult = new MergeEngine(SampleDocuments.Options()).Merge([
            webhookDoc1,
            webhookDoc2,
        ]);
        var webhookDiag = webhookResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.WebhookConflict
        );
        await Assert.That(webhookDiag.Location.Length).IsLessThan(150);
        await Assert.That(webhookDiag.Location.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(webhookDiag.Location.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(webhookDiag.Message.Length).IsLessThan(220);
        await Assert.That(webhookDiag.Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(webhookDiag.Message).Contains("\\u202e", StringComparison.Ordinal);
    }

    // R11 Blocker #1, Blocker #2, Quality Should #2 & Security Should #5: RefRewriter avoids
    // quadratic FormatExactPointer under /components, enforces strict RFC 6901 unescaping and array
    // index rules, and caps ExternalRef and RefCycle diagnostics.
    [Test]
    public async Task RefRewriter_uses_node_identity_strict_unescaping_and_caps_external_and_cycle_refs()
    {
        // Blocker #1: 100-level ~/\/-heavy ancestors under /components/schemas containing 500 refs.
        var leafContainer = new JsonObject();
        var mappingObj = new JsonObject();
        for (var i = 0; i < 250; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            leafContainer["r" + tag] = new JsonObject { ["$ref"] = "#/components/schemas/Target" };
            mappingObj["m" + tag] = "#/components/schemas/Missing" + tag;
        }

        leafContainer["discriminator"] = new JsonObject { ["mapping"] = mappingObj };
        var nested = (JsonNode)leafContainer;
        var heavyKey = new string('~', 4_000) + "/";
        for (var i = 0; i < 100; i++)
        {
            nested = new JsonObject
            {
                [heavyKey + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = nested,
            };
        }

        var deepCompDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "deep", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Target"] = new JsonObject { ["type"] = "string" },
                    ["Deep"] = nested,
                },
            },
        };
        var deepDiags = new List<MergeDiagnostic>();
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        RefRewriter.CollectAndValidate(deepCompDoc, "deep", deepDiags);
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        await Assert.That(allocatedBytes).IsLessThan(80_000_000L);
        await Assert
            .That(deepDiags.Count(static d => d.Code == OemCodes.MissingRefTarget))
            .IsEqualTo(101);

        // Blocker #2 + Quality Should #2: strict RFC 6901 unescaping & array indices.
        var strictSchemas = new JsonObject
        {
            ["A~/B"] = new JsonObject { ["type"] = "string" },
            ["Bad~2"] = new JsonObject { ["type"] = "string" },
            ["Trail~"] = new JsonObject { ["type"] = "string" },
            ["Arr"] = new JsonObject { ["enum"] = new JsonArray("one", "two") },
            ["OkEscaped"] = new JsonObject { ["$ref"] = "#/components/schemas/A~0~1B" },
            ["OkArray"] = new JsonObject { ["$ref"] = "#/components/schemas/Arr/enum/0" },
            ["BadOrder"] = new JsonObject { ["$ref"] = "#/components/schemas/A~01B" },
            ["BadLeadingZero"] = new JsonObject { ["$ref"] = "#/components/schemas/Arr/enum/00" },
            ["BadNegative"] = new JsonObject { ["$ref"] = "#/components/schemas/Arr/enum/-1" },
            ["BadOutOfRange"] = new JsonObject { ["$ref"] = "#/components/schemas/Arr/enum/99" },
            ["BadTilde2"] = new JsonObject { ["$ref"] = "#/components/schemas/Bad~2" },
            ["BadTrailingTilde"] = new JsonObject { ["$ref"] = "#/components/schemas/Trail~" },
        };
        var strictDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "strict", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["schemas"] = strictSchemas },
        };
        var strictDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(strictDoc, "strict", strictDiags);

        var missingLocs = strictDiags
            .Where(static d => d.Code == OemCodes.MissingRefTarget)
            .Select(static d => d.Location)
            .ToArray();
        await Assert.That(missingLocs.Length).IsEqualTo(6);
        await Assert.That(missingLocs.Contains("/components/schemas/OkEscaped/$ref")).IsFalse();
        await Assert.That(missingLocs.Contains("/components/schemas/OkArray/$ref")).IsFalse();
        await Assert.That(missingLocs.Contains("/components/schemas/BadOrder/$ref")).IsTrue();
        await Assert.That(missingLocs.Contains("/components/schemas/BadLeadingZero/$ref")).IsTrue();
        await Assert.That(missingLocs.Contains("/components/schemas/BadNegative/$ref")).IsTrue();
        await Assert.That(missingLocs.Contains("/components/schemas/BadOutOfRange/$ref")).IsTrue();
        await Assert.That(missingLocs.Contains("/components/schemas/BadTilde2/$ref")).IsTrue();
        await Assert
            .That(missingLocs.Contains("/components/schemas/BadTrailingTilde/$ref"))
            .IsTrue();

        // ExternalRef and RefCycle caps (150 each -> 101 diagnostics each).
        var capSchemas = new JsonObject();
        for (var i = 0; i < 150; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            capSchemas["Ext" + tag] = new JsonObject { ["$ref"] = "https://example.test/" + tag };
            capSchemas["Cyc" + tag] = new JsonObject
            {
                ["$ref"] = "#/components/schemas/Cyc" + tag,
            };
        }

        var capDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "caps", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["schemas"] = capSchemas },
        };
        var capDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(capDoc, "caps", capDiags);
        await Assert
            .That(capDiags.Count(static d => d.Code == OemCodes.ExternalRef))
            .IsEqualTo(101);
        await Assert.That(capDiags.Count(static d => d.Code == OemCodes.RefCycle)).IsEqualTo(101);
    }

    // R11 Blocker #3: OnSchemaConflict = Prefix refuses silently overwriting an existing qualified
    // component owned by another service, and rewrites internal $refs inside newly inserted clones.
    [Test]
    public async Task Prefix_schema_conflict_refuses_overwrite_and_rewrites_inserted_clones()
    {
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };

        // Part A: alpha owns BetaB and B; beta defines conflicting B whose qualified name is BetaB.
        var alphaOverwrite = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject { ["type"] = "string" },
                        ["B"] = new JsonObject { ["type"] = "string" },
                        ["BetaB"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                    },
                },
            },
        };
        var betaOverwrite = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["B"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var overwriteResult = new MergeEngine(prefixOptions).Merge([alphaOverwrite, betaOverwrite]);
        await Assert.That(overwriteResult.Succeeded).IsFalse();
        await Assert
            .That(
                overwriteResult.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.ComponentConflict
                )
            )
            .IsTrue();

        // Part B: beta's Wrapper (inserted before/alongside Shared) references beta's renamed Shared.
        var alphaRewrite = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Shared"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        };
        var betaRewrite = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Wrapper"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["s"] = new JsonObject { ["$ref"] = "#/components/schemas/Shared" },
                            },
                        },
                        ["Shared"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var rewriteResult = new MergeEngine(prefixOptions).Merge([alphaRewrite, betaRewrite]);
        await Assert.That(rewriteResult.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(rewriteResult.WriteOpenApiUtf8()))
            .IsTrue();
        var wrapperRef = rewriteResult.OpenApi!["components"]!["schemas"]!["Wrapper"]![
            "properties"
        ]!["s"]!["$ref"]!.GetValue<string>();
        await Assert.That(wrapperRef).IsEqualTo("#/components/schemas/BetaShared");
    }

    // R11 Should #1, Should #5 & Nit #4 (updated R12 Security Nit #5): Remaining 7 OpenApiMerger
    // diagnostic sites are capped with accurate Warning/Error summary severity, UnknownKind bounds
    // untrusted ids/kinds, empty/whitespace servers are refused, non-lowercase HTTP methods emit
    // IdGrammar, and x-openendpoints-entities is skipped by MergeRootExtensions.
    [Test]
    public async Task OpenApiMerger_caps_remaining_diagnostics_bounds_unknown_kind_and_handles_edge_cases()
    {
        var loopbackPaths = new JsonObject();
        var absPaths = new JsonObject();
        var dupPathsA = new JsonObject();
        var dupPathsB = new JsonObject();
        var tagsA = new JsonArray();
        var tagsB = new JsonArray();
        var hooksA = new JsonObject();
        var hooksB = new JsonObject();
        var rootA = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["x-same"] = new JsonObject { ["a"] = 1, ["b"] = 2 },
            ["x-only-a"] = "only-a",
            ["x-openendpoints-entities"] = new JsonArray("ignored"),
        };
        var rootB = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
            ["x-same"] = new JsonObject { ["b"] = 2, ["a"] = 1 },
            ["x-only-b"] = "only-b",
        };
        for (var i = 0; i < 120; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            loopbackPaths["/lb" + tag] = new JsonObject
            {
                ["servers"] = new JsonArray(
                    new JsonObject { ["url"] = "http://127.0.0.1/s" + tag }
                ),
            };
            absPaths["/abs" + tag] = new JsonObject
            {
                ["servers"] = new JsonArray(
                    new JsonObject { ["url"] = "https://api.example.test/s" + tag }
                ),
            };
            dupPathsA["/p" + tag] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "op" + tag,
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
            dupPathsB["/p" + tag] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "op" + tag,
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
            tagsA.Add(new JsonObject { ["name"] = "t" + tag, ["description"] = "one" });
            tagsB.Add(new JsonObject { ["name"] = "t" + tag, ["description"] = "two" });
            hooksA["h" + tag] = new JsonObject();
            hooksB["h" + tag] = new JsonObject();
            rootA["x-diff-" + tag] = "a";
            rootB["x-diff-" + tag] = "b";
        }

        rootA["paths"] = dupPathsA;
        rootB["paths"] = dupPathsB;
        rootA["tags"] = tagsA;
        rootB["tags"] = tagsB;

        var capResult = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = rootA,
            },
            new MergeInput
            {
                ServiceId = "beta",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = rootB,
            },
        ]);
        await Assert
            .That(
                capResult.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DuplicatePathMethod
                )
            )
            .IsEqualTo(101);
        await Assert
            .That(
                capResult.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.OperationIdConflict
                )
            )
            .IsEqualTo(101);

        var tagDiags = capResult
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.TagDescriptionMismatch)
            .ToArray();
        await Assert.That(tagDiags.Length).IsEqualTo(101);
        await Assert.That(tagDiags[^1].Severity).IsEqualTo(MergeSeverity.Warning);

        var extDiags = capResult
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.RootExtensionDropped)
            .ToArray();
        await Assert.That(extDiags.Length).IsEqualTo(101);
        await Assert.That(extDiags[^1].Severity).IsEqualTo(MergeSeverity.Warning);
        await Assert
            .That(
                extDiags.Any(static d =>
                    d.Message.Contains("x-openendpoints-entities", StringComparison.Ordinal)
                )
            )
            .IsFalse();
        await Assert
            .That(extDiags.Any(static d => d.Message.Contains("x-same", StringComparison.Ordinal)))
            .IsFalse();

        // AbsoluteServerKept (Warning summary) + BakedLoopback (Error summary) caps.
        var absResult = Merge(
            new MergeInput
            {
                ServiceId = "abs",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "abs", ["version"] = "1.0.0" },
                    ["paths"] = absPaths,
                },
            }
        );
        var absDiags = absResult
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.AbsoluteServerKept)
            .ToArray();
        await Assert.That(absDiags.Length).IsEqualTo(101);
        await Assert.That(absDiags[^1].Severity).IsEqualTo(MergeSeverity.Warning);
        await Assert.That(absResult.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(absResult.WriteOpenApiUtf8())).IsTrue();

        var lbResult = Merge(
            new MergeInput
            {
                ServiceId = "lb",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "lb", ["version"] = "1.0.0" },
                    ["paths"] = loopbackPaths,
                },
            }
        );
        await Assert
            .That(lbResult.Report.Diagnostics.Count(static d => d.Code == OemCodes.BakedLoopback))
            .IsEqualTo(101);

        // WebhookConflict cap (120 duplicates -> 101).
        var hookCapResult = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["webhooks"] = hooksA,
                },
            },
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["webhooks"] = hooksB,
                },
            },
        ]);
        await Assert
            .That(
                hookCapResult.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.WebhookConflict
                )
            )
            .IsEqualTo(101);

        // Case-insensitive method collision alone (GET vs get).
        var caseMethodResult = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/items"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
            new MergeInput
            {
                ServiceId = "beta",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/items"] = new JsonObject
                        {
                            ["GET"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        // Non-lowercase HTTP method ("GET") is refused with IdGrammar per OAS 3.2.
        await Assert
            .That(caseMethodResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
            .IsTrue();

        // UnknownKind bounds and escapes ServiceId and Kind.
        var evilId = "Svc\n\u202e" + new string('S', 200);
        var evilKind = "Kind\n\u202e" + new string('K', 200);
        var unknownResult = Merge(
            new MergeInput
            {
                ServiceId = evilId,
                Kind = evilKind,
                Document = new JsonObject(),
            }
        );
        var unknownDiag = unknownResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.UnknownKind
        );
        await Assert.That(unknownDiag.Message.Length).IsLessThan(300);
        await Assert.That(unknownDiag.Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(unknownDiag.Message).Contains("\\u202e", StringComparison.Ordinal);
        await Assert.That(unknownDiag.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(unknownDiag.Message.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();

        // Empty/whitespace server in options.Servers emits OEM1117 without throwing.
        var wsServerResult = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                Servers = ["   "],
            }
        ).Merge([SampleDocuments.OpenApi("orders", "/items", operationId: "GetItems")]);
        await Assert.That(wsServerResult.Succeeded).IsFalse();
        await Assert
            .That(
                wsServerResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback)
            )
            .IsTrue();
    }

    // R12 Security Blocker A & Nit #3: OAS 3.2 §4.8.7 component key grammar, strict known-map
    // IsComponentRef, deep prefix Rewrite, securitySchemes rewriting, and discriminator-only mapping.
    [Test]
    public async Task Round12_component_key_grammar_strict_component_ref_deep_prefix_rewrite_and_securitySchemes()
    {
        // 1. Invalid component keys refused with capped, bounded/escaped IdGrammar and skipped.
        var evilKey = "Bad\n\u202e" + new string('K', 200);
        var badKeySchemas = new JsonObject
        {
            ["$ref"] = new JsonObject { ["type"] = "string" },
            ["A~B"] = new JsonObject { ["type"] = "string" },
            ["A/B"] = new JsonObject { ["type"] = "string" },
            [evilKey] = new JsonObject { ["type"] = "string" },
        };
        for (var i = 0; i < 120; i++)
        {
            badKeySchemas["Bad/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["type"] = "string" };
        }

        var badKeyResult = Merge(
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = badKeySchemas,
                        ["securitySchemes"] = new JsonObject
                        {
                            ["Bad$Scheme"] = new JsonObject
                            {
                                ["type"] = "http",
                                ["scheme"] = "bearer",
                            },
                        },
                    },
                },
            }
        );
        await Assert.That(badKeyResult.Succeeded).IsFalse();
        var keyDiags = badKeyResult
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.IdGrammar)
            .ToArray();
        await Assert.That(keyDiags.Length).IsEqualTo(101);
        var evilDiag = keyDiags.Single(static d =>
            d.Message.Contains("\\u000a", StringComparison.Ordinal)
        );
        await Assert.That(evilDiag.Location.Length).IsLessThan(120);
        await Assert.That(evilDiag.Location).Contains("\\u202e", StringComparison.Ordinal);
        await Assert.That(evilDiag.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(evilDiag.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

        // 2. Strict IsComponentRef: unknown map x-shared and bare #/components/schemas refused.
        var unknownMapDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["x-shared"] = new JsonObject { ["T"] = new JsonObject { ["type"] = "string" } },
                ["schemas"] = new JsonObject
                {
                    ["UseExtMap"] = new JsonObject { ["$ref"] = "#/components/x-shared/T" },
                    ["UseBareMap"] = new JsonObject { ["$ref"] = "#/components/schemas" },
                    ["UseEmptyEntry"] = new JsonObject { ["$ref"] = "#/components/schemas/" },
                },
            },
        };
        var mapRefDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(unknownMapDoc, "alpha", mapRefDiags);
        await Assert
            .That(mapRefDiags.Count(static d => d.Code == OemCodes.ExternalRef))
            .IsEqualTo(3);

        // 3. Deep prefix Rewrite (#/components/schemas/X/properties/p -> BetaX/properties/p; XY untouched).
        var deepNode = new JsonObject
        {
            ["deep"] = new JsonObject { ["$ref"] = "#/components/schemas/X/properties/p" },
            ["exact"] = new JsonObject { ["$ref"] = "#/components/schemas/X" },
            ["sibling"] = new JsonObject { ["$ref"] = "#/components/schemas/XY" },
        };
        RefRewriter.Rewrite(
            deepNode,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["#/components/schemas/X"] = "#/components/schemas/BetaX",
            }
        );
        await Assert
            .That(deepNode["deep"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaX/properties/p");
        await Assert
            .That(deepNode["exact"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaX");
        await Assert
            .That(deepNode["sibling"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/XY");

        // 4. securitySchemes entry referencing a renamed schema is rewritten under Prefix.
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };
        var secAlpha = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Meta"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        };
        var secBeta = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Meta"] = new JsonObject { ["type"] = "integer" },
                    },
                    ["securitySchemes"] = new JsonObject
                    {
                        ["BetaAuth"] = new JsonObject
                        {
                            ["type"] = "http",
                            ["scheme"] = "bearer",
                            ["x-meta"] = new JsonObject { ["$ref"] = "#/components/schemas/Meta" },
                        },
                    },
                },
            },
        };
        var secMerged = new MergeEngine(prefixOptions).Merge([secAlpha, secBeta]);
        await Assert.That(secMerged.Succeeded).IsTrue();
        var secMetaRef = secMerged.OpenApi!["components"]!["securitySchemes"]!["BetaAuth"]![
            "x-meta"
        ]!["$ref"]!.GetValue<string>();
        await Assert.That(secMetaRef).IsEqualTo("#/components/schemas/BetaMeta");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(secMerged.WriteOpenApiUtf8())).IsTrue();

        // 5. Security Nit #3: properties.mapping is accepted (not treated as discriminator.mapping),
        // while discriminator.mapping is still validated and rewritten.
        var propMappingDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Payload"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["mapping"] = new JsonObject { ["type"] = "string" },
                        },
                    },
                },
            },
        };
        var propMappingDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(propMappingDoc, "alpha", propMappingDiags);
        await Assert.That(propMappingDiags.Count).IsEqualTo(0);
    }

    // R12 Security Blocker B & Quality Should #2: Leaves-first topological Prefix dedupe prevents
    // silent rebinding of X -> Y across services, updates gamma reuse & diffs, and deduplicates
    // structurally equal existingQualified without OEM1102.
    [Test]
    public async Task Round12_leaves_first_topological_prefix_dedupe_and_gamma_reuse()
    {
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };

        // (a) alpha: X -> Y(string); beta: X -> Y(integer) -> BetaX must point to BetaY.
        var alpha = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/alpha",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/a"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["$ref"] = "#/components/schemas/X",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["X"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["y"] = new JsonObject { ["$ref"] = "#/components/schemas/Y" },
                            },
                        },
                        ["Y"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        };
        var beta = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/beta",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/b"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["$ref"] = "#/components/schemas/X",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["X"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["y"] = new JsonObject { ["$ref"] = "#/components/schemas/Y" },
                            },
                        },
                        ["Y"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };

        var abResult = new MergeEngine(prefixOptions).Merge([alpha, beta]);
        await Assert.That(abResult.Succeeded).IsTrue();
        var abSchemas = abResult.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert.That(abSchemas.ContainsKey("BetaY")).IsTrue();
        await Assert.That(abSchemas.ContainsKey("BetaX")).IsTrue();
        await Assert
            .That(abSchemas["X"]!["properties"]!["y"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/Y");
        await Assert
            .That(abSchemas["BetaX"]!["properties"]!["y"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaY");
        var betaPathRef = abResult.OpenApi!["paths"]!["/beta/b"]!["get"]!["responses"]!["200"]![
            "content"
        ]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>();
        await Assert.That(betaPathRef).IsEqualTo("#/components/schemas/BetaX");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(abResult.WriteOpenApiUtf8())).IsTrue();

        // (b) Third service gamma declaring Wrapper -> BetaShared deduplicates onto Wrapper (no GammaWrapper),
        // and a conflicting Wrapper diff reflects BetaShared.
        var alphaShared = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Shared"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        };
        var betaWrapper = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Wrapper"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["s"] = new JsonObject { ["$ref"] = "#/components/schemas/Shared" },
                            },
                        },
                        ["Shared"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var gammaSame = new MergeInput
        {
            ServiceId = "gamma",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "g", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["BetaShared"] = new JsonObject { ["type"] = "integer" },
                        ["Wrapper"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["s"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/BetaShared",
                                },
                            },
                        },
                    },
                },
            },
        };
        var gammaDedupeResult = new MergeEngine(prefixOptions).Merge([
            alphaShared,
            betaWrapper,
            gammaSame,
        ]);
        await Assert.That(gammaDedupeResult.Succeeded).IsTrue();
        var gammaSchemas = gammaDedupeResult.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert.That(gammaSchemas.ContainsKey("Wrapper")).IsTrue();
        await Assert.That(gammaSchemas.ContainsKey("GammaWrapper")).IsFalse();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(gammaDedupeResult.WriteOpenApiUtf8()))
            .IsTrue();

        // Conflicting Wrapper in gamma colliding with an already-existing GammaWrapper -> diff shows BetaShared.
        var betaWrapperAndGammaCollision = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Wrapper"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["s"] = new JsonObject { ["$ref"] = "#/components/schemas/Shared" },
                            },
                        },
                        ["GammaWrapper"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["s"] = new JsonObject { ["$ref"] = "#/components/schemas/Shared" },
                            },
                        },
                        ["Shared"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var gammaConflict = new MergeInput
        {
            ServiceId = "gamma",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "g", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Wrapper"] = new JsonObject { ["type"] = "boolean" },
                    },
                },
            },
        };
        var gammaConflictResult = new MergeEngine(prefixOptions).Merge([
            alphaShared,
            betaWrapperAndGammaCollision,
            gammaConflict,
        ]);
        await Assert.That(gammaConflictResult.Succeeded).IsFalse();
        var wrapperConflict = gammaConflictResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.ComponentConflict
        );
        await Assert.That(wrapperConflict.Diff!).Contains("BetaShared", StringComparison.Ordinal);

        // (c) Structurally-equal existingQualified deduplicates cleanly with 0 OEM1102 and rewrites beta $ref.
        var alphaQualified = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["B"] = new JsonObject { ["type"] = "string" },
                        ["BetaB"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var betaQualified = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/beta",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/b"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["$ref"] = "#/components/schemas/B",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["B"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var qualResult = new MergeEngine(prefixOptions).Merge([alphaQualified, betaQualified]);
        await Assert.That(qualResult.Succeeded).IsTrue();
        await Assert
            .That(
                qualResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.ComponentConflict)
            )
            .IsFalse();
        var qualRef = qualResult.OpenApi!["paths"]!["/beta/b"]!["get"]!["responses"]!["200"]![
            "content"
        ]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>();
        await Assert.That(qualRef).IsEqualTo("#/components/schemas/BetaB");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(qualResult.WriteOpenApiUtf8())).IsTrue();
    }

    // R12 Quality Nit #1 & Security Nit #5: DiagnosticCap uses -es pluralization for s/ch/sh/x/z,
    // and non-lowercase HTTP methods on a path item are refused with capped IdGrammar.
    [Test]
    public async Task Round12_pluralization_and_strict_lowercase_http_methods()
    {
        var loopbackPaths = new JsonObject();
        var tagsA = new JsonArray();
        var tagsB = new JsonArray();
        var upperPaths = new JsonObject();
        for (var i = 0; i < 105; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            loopbackPaths["/lb" + tag] = new JsonObject
            {
                ["servers"] = new JsonArray(
                    new JsonObject { ["url"] = "http://127.0.0.1/s" + tag }
                ),
            };
            tagsA.Add(new JsonObject { ["name"] = "t" + tag, ["description"] = "one" });
            tagsB.Add(new JsonObject { ["name"] = "t" + tag, ["description"] = "two" });
            upperPaths["/u" + tag] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
                ["GET"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "dup" },
                    },
                },
            };
        }

        var lbResult = Merge(
            new MergeInput
            {
                ServiceId = "lb",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "lb", ["version"] = "1.0.0" },
                    ["paths"] = loopbackPaths,
                },
            }
        );
        var lbSummary = lbResult
            .Report.Diagnostics.Last(static d => d.Code == OemCodes.BakedLoopback)
            .Message;
        await Assert
            .That(lbSummary)
            .Contains("forbidden server addresses", StringComparison.Ordinal);

        var tagResult = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["tags"] = tagsA,
                },
            },
            new MergeInput
            {
                ServiceId = "beta",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["tags"] = tagsB,
                },
            },
        ]);
        var tagSummary = tagResult
            .Report.Diagnostics.Last(static d => d.Code == OemCodes.TagDescriptionMismatch)
            .Message;
        await Assert
            .That(tagSummary)
            .Contains("tag description mismatches", StringComparison.Ordinal);

        var upperResult = Merge(
            new MergeInput
            {
                ServiceId = "upper",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "u", ["version"] = "1.0.0" },
                    ["paths"] = upperPaths,
                },
            }
        );
        await Assert.That(upperResult.Succeeded).IsFalse();
        var methodDiags = upperResult
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.IdGrammar)
            .ToArray();
        await Assert.That(methodDiags.Length).IsEqualTo(101);
        await Assert
            .That(methodDiags[^1].Message)
            .Contains("invalid HTTP methods", StringComparison.Ordinal);
    }

    // R13 Quality Blocker #1, Security Blocker #1, Security Should #1 & Quality Should #1:
    // Iterative Tarjan SCC + condensed DAG + monotone O(V+E) worklist + single-pass simultaneous
    // rewrite, post-QualifyName validation, and full 11-component-map coverage.
    [Test]
    public async Task Round13_cyclic_scc_prefix_dedupe_qualify_validation_and_11_maps()
    {
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };

        // 1. Self-recursive conflicting Node under Prefix + gamma dedupe + alpha pre-owning BetaNode.
        var alphaNode = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Node"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/Node",
                                },
                                ["v"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                    },
                },
            },
        };
        var betaNode = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/beta",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/n"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["$ref"] = "#/components/schemas/Node",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Node"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/Node",
                                },
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var gammaNode = new MergeInput
        {
            ServiceId = "gamma",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "g", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["BetaNode"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/BetaNode",
                                },
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };

        var selfRecResult = new MergeEngine(prefixOptions).Merge([alphaNode, betaNode, gammaNode]);
        await Assert.That(selfRecResult.Succeeded).IsTrue();
        var selfSchemas = selfRecResult.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert
            .That(selfSchemas["BetaNode"]!["properties"]!["next"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaNode");
        await Assert.That(selfSchemas.ContainsKey("GammaBetaNode")).IsFalse();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(selfRecResult.WriteOpenApiUtf8()))
            .IsTrue();

        // Alpha pre-owning matching BetaNode -> BetaNode dedupes cleanly; mismatched BetaNode -> Node emits OEM1102.
        var alphaWithMatchingBetaNode = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Node"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/Node",
                                },
                                ["v"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                        ["BetaNode"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/BetaNode",
                                },
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var matchSelfQual = new MergeEngine(prefixOptions).Merge([
            alphaWithMatchingBetaNode,
            betaNode,
        ]);
        await Assert.That(matchSelfQual.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(matchSelfQual.WriteOpenApiUtf8()))
            .IsTrue();

        var alphaWithMismatchedBetaNode = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Node"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/Node",
                                },
                                ["v"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                        ["BetaNode"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["next"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/Node",
                                },
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var mismatchSelfQual = new MergeEngine(prefixOptions).Merge([
            alphaWithMismatchedBetaNode,
            betaNode,
        ]);
        await Assert.That(mismatchSelfQual.Succeeded).IsFalse();
        await Assert
            .That(
                mismatchSelfQual.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.ComponentConflict
                )
            )
            .IsTrue();

        // 2. Mutually property-recursive A <-> B under Prefix where A matches alpha.A and B differs.
        var alphaMutual = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["b"] = new JsonObject { ["$ref"] = "#/components/schemas/B" },
                            },
                        },
                        ["B"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["a"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                                ["v"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                    },
                },
            },
        };
        var betaMutual = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/beta",
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/a"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["$ref"] = "#/components/schemas/A",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["b"] = new JsonObject { ["$ref"] = "#/components/schemas/B" },
                            },
                        },
                        ["B"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["a"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var mutualResult = new MergeEngine(prefixOptions).Merge([alphaMutual, betaMutual]);
        await Assert.That(mutualResult.Succeeded).IsTrue();
        var mutualSchemas = mutualResult.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert
            .That(mutualSchemas["BetaA"]!["properties"]!["b"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaB");
        await Assert
            .That(mutualSchemas["BetaB"]!["properties"]!["a"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaA");
        var betaMutualPathRef = mutualResult.OpenApi!["paths"]!["/beta/a"]!["get"]!["responses"]![
            "200"
        ]!["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>();
        await Assert.That(betaMutualPathRef).IsEqualTo("#/components/schemas/BetaA");
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(mutualResult.WriteOpenApiUtf8()))
            .IsTrue();

        // Alpha pre-owning matching BetaA <-> BetaB dedupes cleanly.
        var alphaMutualPreOwned = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["b"] = new JsonObject { ["$ref"] = "#/components/schemas/B" },
                            },
                        },
                        ["B"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["a"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                                ["v"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                        ["BetaA"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["b"] = new JsonObject { ["$ref"] = "#/components/schemas/BetaB" },
                            },
                        },
                        ["BetaB"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["a"] = new JsonObject { ["$ref"] = "#/components/schemas/BetaA" },
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var mutualPreOwnedResult = new MergeEngine(prefixOptions).Merge([
            alphaMutualPreOwned,
            betaMutual,
        ]);
        await Assert.That(mutualPreOwnedResult.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(mutualPreOwnedResult.WriteOpenApiUtf8()))
            .IsTrue();

        // 3. Transitive double-rewrite trap: alpha has A(integer); beta has A(x->BetaA) <-> BetaA(y->A).
        var alphaTrap = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var betaTrap = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["x"] = new JsonObject { ["$ref"] = "#/components/schemas/BetaA" },
                            },
                        },
                        ["BetaA"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["y"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                            },
                        },
                    },
                },
            },
        };
        var trapResult = new MergeEngine(prefixOptions).Merge([alphaTrap, betaTrap]);
        await Assert.That(trapResult.Succeeded).IsTrue();
        var trapSchemas = trapResult.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert
            .That(trapSchemas["BetaA"]!["properties"]!["x"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaBetaA");
        await Assert
            .That(trapSchemas["BetaBetaA"]!["properties"]!["y"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaA");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(trapResult.WriteOpenApiUtf8())).IsTrue();

        // 4. securitySchemes.Auth -> responses.R <-> schemas.Meta where Meta differs under Prefix -> OEM1103.
        var alphaSecChain = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["securitySchemes"] = new JsonObject
                    {
                        ["Auth"] = new JsonObject
                        {
                            ["type"] = "http",
                            ["scheme"] = "bearer",
                            ["x-r"] = new JsonObject { ["$ref"] = "#/components/responses/R" },
                        },
                    },
                    ["responses"] = new JsonObject
                    {
                        ["R"] = new JsonObject
                        {
                            ["description"] = "ok",
                            ["content"] = new JsonObject
                            {
                                ["application/json"] = new JsonObject
                                {
                                    ["schema"] = new JsonObject
                                    {
                                        ["$ref"] = "#/components/schemas/Meta",
                                    },
                                },
                            },
                        },
                    },
                    ["schemas"] = new JsonObject
                    {
                        ["Meta"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["x-resp"] = new JsonObject { ["$ref"] = "#/components/responses/R" },
                            ["properties"] = new JsonObject
                            {
                                ["v"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                    },
                },
            },
        };
        var betaSecChain = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["securitySchemes"] = new JsonObject
                    {
                        ["Auth"] = new JsonObject
                        {
                            ["type"] = "http",
                            ["scheme"] = "bearer",
                            ["x-r"] = new JsonObject { ["$ref"] = "#/components/responses/R" },
                        },
                    },
                    ["responses"] = new JsonObject
                    {
                        ["R"] = new JsonObject
                        {
                            ["description"] = "ok",
                            ["content"] = new JsonObject
                            {
                                ["application/json"] = new JsonObject
                                {
                                    ["schema"] = new JsonObject
                                    {
                                        ["$ref"] = "#/components/schemas/Meta",
                                    },
                                },
                            },
                        },
                    },
                    ["schemas"] = new JsonObject
                    {
                        ["Meta"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["x-resp"] = new JsonObject { ["$ref"] = "#/components/responses/R" },
                            ["properties"] = new JsonObject
                            {
                                ["v"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var secChainResult = new MergeEngine(prefixOptions).Merge([alphaSecChain, betaSecChain]);
        await Assert.That(secChainResult.Succeeded).IsFalse();
        await Assert
            .That(
                secChainResult.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.SecuritySchemeConflict
                )
            )
            .IsTrue();

        // 5. QualifyName validation: evil/xp & a$b -> OEM1109; "---" -> OEM1102 (no crash/loop).
        foreach (var badSvcId in new[] { "evil/xp", "a$b" })
        {
            var badQualRes = new MergeEngine(prefixOptions).Merge([
                new MergeInput
                {
                    ServiceId = "alpha",
                    Kind = DocumentKindNames.OpenApi,
                    Order = 1,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = new JsonObject
                        {
                            ["schemas"] = new JsonObject
                            {
                                ["Foo"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                    },
                },
                new MergeInput
                {
                    ServiceId = badSvcId,
                    Kind = DocumentKindNames.OpenApi,
                    Order = 2,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = new JsonObject
                        {
                            ["schemas"] = new JsonObject
                            {
                                ["Foo"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            ]);
            await Assert.That(badQualRes.Succeeded).IsFalse();
            await Assert
                .That(badQualRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
                .IsTrue();
        }

        var dashSvcRes = new MergeEngine(prefixOptions).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            ["Foo"] = new JsonObject { ["type"] = "string" },
                        },
                    },
                },
            },
            new MergeInput
            {
                ServiceId = "---",
                Kind = DocumentKindNames.OpenApi,
                Order = 2,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "d", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            ["Foo"] = new JsonObject { ["type"] = "integer" },
                        },
                    },
                },
            },
        ]);
        await Assert.That(dashSvcRes.Succeeded).IsFalse();
        await Assert
            .That(
                dashSvcRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.ComponentConflict)
            )
            .IsTrue();

        // 6. All 11 OAS 3.2 component maps: invalid key -> OEM1109, valid key + $ref, conflict handling.
        var allMaps = new[]
        {
            "schemas",
            "responses",
            "parameters",
            "examples",
            "requestBodies",
            "headers",
            "links",
            "callbacks",
            "pathItems",
            "mediaTypes",
            "securitySchemes",
        };
        foreach (var mapName in allMaps)
        {
            // Invalid key in each map -> OEM1109.
            var badMapRes = Merge(
                new MergeInput
                {
                    ServiceId = "alpha",
                    Kind = DocumentKindNames.OpenApi,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = new JsonObject
                        {
                            [mapName] = new JsonObject
                            {
                                ["Bad/Key"] =
                                    mapName == "callbacks"
                                        ? new JsonObject()
                                        : new JsonObject { ["description"] = "bad" },
                            },
                        },
                    },
                }
            );
            await Assert.That(badMapRes.Succeeded).IsFalse();
            await Assert
                .That(badMapRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
                .IsTrue();

            // Valid key + conflict under Prefix (securitySchemes -> OEM1103; other 10 -> prefix + rewrite + OAS 3.2 valid).
            var (alphaEntry, betaEntry) = mapName switch
            {
                "securitySchemes" => (
                    new JsonObject { ["type"] = "http", ["scheme"] = "bearer" },
                    new JsonObject { ["type"] = "http", ["scheme"] = "basic" }
                ),
                "schemas" => (
                    new JsonObject { ["type"] = "string" },
                    new JsonObject { ["type"] = "integer" }
                ),
                "parameters" => (
                    new JsonObject
                    {
                        ["name"] = "p1",
                        ["in"] = "query",
                        ["schema"] = new JsonObject { ["type"] = "string" },
                    },
                    new JsonObject
                    {
                        ["name"] = "p2",
                        ["in"] = "query",
                        ["schema"] = new JsonObject { ["type"] = "integer" },
                    }
                ),
                "headers" => (
                    new JsonObject
                    {
                        ["description"] = "one",
                        ["schema"] = new JsonObject { ["type"] = "string" },
                    },
                    new JsonObject
                    {
                        ["description"] = "two",
                        ["schema"] = new JsonObject { ["type"] = "integer" },
                    }
                ),
                "links" => (
                    new JsonObject { ["operationId"] = "opOne" },
                    new JsonObject { ["operationId"] = "opTwo" }
                ),
                "examples" => (
                    new JsonObject { ["summary"] = "one" },
                    new JsonObject { ["summary"] = "two" }
                ),
                "requestBodies" => (
                    new JsonObject
                    {
                        ["content"] = new JsonObject
                        {
                            ["application/json"] = new JsonObject
                            {
                                ["schema"] = new JsonObject { ["type"] = "string" },
                            },
                        },
                    },
                    new JsonObject
                    {
                        ["content"] = new JsonObject
                        {
                            ["application/json"] = new JsonObject
                            {
                                ["schema"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    }
                ),
                "callbacks" => (
                    new JsonObject
                    {
                        ["{$request.body#/url}"] = new JsonObject
                        {
                            ["post"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "one" },
                                },
                            },
                        },
                    },
                    new JsonObject
                    {
                        ["{$request.body#/url}"] = new JsonObject
                        {
                            ["post"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "two" },
                                },
                            },
                        },
                    }
                ),
                "pathItems" => (
                    new JsonObject { ["summary"] = "one" },
                    new JsonObject { ["summary"] = "two" }
                ),
                "mediaTypes" => (
                    new JsonObject { ["schema"] = new JsonObject { ["type"] = "string" } },
                    new JsonObject { ["schema"] = new JsonObject { ["type"] = "integer" } }
                ),
                _ => (
                    new JsonObject { ["description"] = "one" },
                    new JsonObject { ["description"] = "two" }
                ),
            };
            var refStr = "#/components/" + mapName + "/Entry";
            var betaComponents = new JsonObject
            {
                [mapName] = new JsonObject { ["Entry"] = betaEntry },
            };
            var holderSchema = new JsonObject
            {
                ["type"] = "object",
                ["x-ref"] = new JsonObject { ["$ref"] = refStr },
            };
            if (mapName == "schemas")
            {
                betaComponents["schemas"]!.AsObject()["Holder"] = holderSchema;
            }
            else
            {
                betaComponents["schemas"] = new JsonObject { ["Holder"] = holderSchema };
            }

            var mapConflictRes = new MergeEngine(prefixOptions).Merge([
                new MergeInput
                {
                    ServiceId = "alpha",
                    Kind = DocumentKindNames.OpenApi,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = new JsonObject
                        {
                            [mapName] = new JsonObject { ["Entry"] = alphaEntry },
                        },
                    },
                },
                new MergeInput
                {
                    ServiceId = "beta",
                    Kind = DocumentKindNames.OpenApi,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = betaComponents,
                    },
                },
            ]);
            if (mapName == "securitySchemes")
            {
                await Assert.That(mapConflictRes.Succeeded).IsFalse();
                await Assert
                    .That(
                        mapConflictRes.Report.Diagnostics.Any(static d =>
                            d.Code == OemCodes.SecuritySchemeConflict
                        )
                    )
                    .IsTrue();
            }
            else
            {
                await Assert.That(mapConflictRes.Succeeded).IsTrue();
                var rewritten = mapConflictRes.OpenApi!["components"]!["schemas"]!["Holder"]![
                    "x-ref"
                ]!["$ref"]!.GetValue<string>();
                await Assert.That(rewritten).IsEqualTo("#/components/" + mapName + "/BetaEntry");
                await Assert
                    .That(SchemaFiles.OpenApi32().IsValid(mapConflictRes.WriteOpenApiUtf8()))
                    .IsTrue();
            }
        }
    }

    // R13 Security Should #2 & Quality Should #1: RefRewriter discriminator state across key maps
    // (properties.discriminator, properties.properties.discriminator, components.schemas.properties.discriminator)
    // and direct EntityLinker.Link(assumeAcyclic: true vs false).
    [Test]
    public async Task Round13_ref_rewriter_discriminator_nesting_and_entity_linker_assume_acyclic()
    {
        // 1. properties.discriminator.mapping is a schema property named "discriminator", NOT OAS discriminator -> 0 diags.
        var propDiscDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Model"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["discriminator"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["mapping"] = new JsonObject
                                {
                                    ["k"] = "https://example.test/not-a-ref",
                                },
                            },
                        },
                    },
                },
            },
        };
        var propDiscDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(propDiscDoc, "alpha", propDiscDiags);
        await Assert.That(propDiscDiags.Count).IsEqualTo(0);

        // 2. properties.properties.discriminator.mapping, properties.discriminator.discriminator.mapping,
        // and components.schemas.properties.discriminator.mapping ARE real OAS discriminators -> OEM1007 on external URL.
        var nestedDiscDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Container"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["properties"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["discriminator"] = new JsonObject
                                {
                                    ["propertyName"] = "kind",
                                    ["mapping"] = new JsonObject
                                    {
                                        ["ext1"] = "https://evil.test/1",
                                    },
                                },
                            },
                            ["discriminator"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["discriminator"] = new JsonObject
                                {
                                    ["propertyName"] = "kind",
                                    ["mapping"] = new JsonObject
                                    {
                                        ["ext2"] = "https://evil.test/2",
                                    },
                                },
                            },
                        },
                    },
                    ["properties"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["discriminator"] = new JsonObject
                        {
                            ["propertyName"] = "kind",
                            ["mapping"] = new JsonObject { ["ext3"] = "https://evil.test/3" },
                        },
                    },
                },
            },
        };
        var nestedDiscDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(nestedDiscDoc, "alpha", nestedDiscDiags);
        await Assert
            .That(nestedDiscDiags.Count(static d => d.Code == OemCodes.ExternalRef))
            .IsEqualTo(3);

        // 3. Prefixed component $refs inside properties.properties.discriminator.mapping and
        // components.schemas.properties.discriminator.mapping are tracked and rewritten under Prefix.
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };
        var discAlpha = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Item"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        };
        var discBeta = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Item"] = new JsonObject { ["type"] = "integer" },
                        ["Container"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["properties"] = new JsonObject
                                {
                                    ["type"] = "object",
                                    ["discriminator"] = new JsonObject
                                    {
                                        ["propertyName"] = "kind",
                                        ["mapping"] = new JsonObject
                                        {
                                            ["i"] = "#/components/schemas/Item",
                                        },
                                    },
                                },
                            },
                        },
                        ["properties"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["discriminator"] = new JsonObject
                            {
                                ["propertyName"] = "kind",
                                ["mapping"] = new JsonObject
                                {
                                    ["i"] = "#/components/schemas/Item",
                                },
                            },
                        },
                    },
                },
            },
        };
        var discMerged = new MergeEngine(prefixOptions).Merge([discAlpha, discBeta]);
        await Assert.That(discMerged.Succeeded).IsTrue();
        var mergedSchemas = discMerged.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert
            .That(
                mergedSchemas["Container"]!["properties"]!["properties"]!["discriminator"]![
                    "mapping"
                ]!["i"]!.GetValue<string>()
            )
            .IsEqualTo("#/components/schemas/BetaItem");
        await Assert
            .That(
                mergedSchemas["properties"]!["discriminator"]!["mapping"]!["i"]!.GetValue<string>()
            )
            .IsEqualTo("#/components/schemas/BetaItem");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(discMerged.WriteOpenApiUtf8())).IsTrue();

        // 4. Direct EntityLinker.Link with assumeAcyclic: false (handles cycle safely) vs true (acyclic).
        var cyclicOpenApi = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["A"] = new JsonObject { ["$ref"] = "#/components/schemas/B" },
                    ["B"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                },
            },
        };
        var cyclicCatalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0" },
            ["types"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "A",
                    ["entry"] = "object",
                    ["members"] = new JsonArray(),
                }
            ),
            ["services"] = new JsonArray(),
        };
        var cycDiags = new List<MergeDiagnostic>();
        _ = OpenEndpoints.Merge.CrossKind.EntityLinker.Link(
            cyclicOpenApi,
            cyclicCatalog,
            cycDiags,
            assumeAcyclic: false
        );
        await Assert
            .That(cycDiags.Any(static d => d.Code == OemCodes.EntityShapeConflict))
            .IsTrue();

        var acyclicOpenApi = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["A"] = new JsonObject { ["$ref"] = "#/components/schemas/B" },
                    ["B"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject(),
                    },
                },
            },
        };
        var acycDiags = new List<MergeDiagnostic>();
        var acycLinks = OpenEndpoints.Merge.CrossKind.EntityLinker.Link(
            acyclicOpenApi,
            cyclicCatalog,
            acycDiags,
            assumeAcyclic: true
        );
        await Assert.That(acycDiags.Count).IsEqualTo(0);
        await Assert.That(acycLinks.Count).IsEqualTo(1);
    }

    // R14 Security Blocker B1 & Security Should S1: discriminator.mapping["$ref"] is rewritten
    // once (no double-rewrite, no duplicate ExternalRef diagnostics), and OAS 3.2
    // discriminator.defaultMapping is validated, dependency-tracked, and rewritten.
    [Test]
    public async Task Round14_discriminator_mapping_dollar_ref_and_defaultMapping()
    {
        var prefixOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };

        // 1. B1 acyclic: beta's Union has discriminator.mapping["$ref"] = "#/components/schemas/A",
        // while beta's A -> BetaA and BetaA -> BetaBetaA (via alpha owning A + BetaA or cyclic).
        // Acyclic case: alpha owns A(string) and BetaA(boolean); beta owns A(integer) + BetaA(number) + Union.
        // Simpler transitive case: alpha owns A(string); beta owns A(integer) + BetaA(boolean) + Union.
        // Wait: to have BOTH A->BetaA AND BetaA->BetaBetaA in rename, alpha owns A(string) & BetaA(string),
        // beta owns A(integer) & BetaA(number) & Union with mapping["$ref"] -> A.
        var alphaAcyclicB1 = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject { ["A"] = new JsonObject { ["type"] = "string" } },
                },
            },
        };
        var betaAcyclicB1 = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject { ["type"] = "integer" },
                        ["Union"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["discriminator"] = new JsonObject
                            {
                                ["propertyName"] = "kind",
                                ["mapping"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/A",
                                },
                            },
                        },
                    },
                },
            },
        };
        var acyclicB1Result = new MergeEngine(prefixOptions).Merge([alphaAcyclicB1, betaAcyclicB1]);
        await Assert.That(acyclicB1Result.Succeeded).IsTrue();
        await Assert
            .That(
                acyclicB1Result.OpenApi!["components"]!["schemas"]!["Union"]!["discriminator"]![
                    "mapping"
                ]!["$ref"]!.GetValue<string>()
            )
            .IsEqualTo("#/components/schemas/BetaA");
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(acyclicB1Result.WriteOpenApiUtf8()))
            .IsTrue();

        // Direct RefRewriter.Rewrite check with transitive map { A -> BetaA, BetaA -> BetaBetaA }:
        var mappingDollarRefNode = new JsonObject
        {
            ["type"] = "object",
            ["discriminator"] = new JsonObject
            {
                ["propertyName"] = "kind",
                ["mapping"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
            },
        };
        RefRewriter.Rewrite(
            mappingDollarRefNode,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["#/components/schemas/A"] = "#/components/schemas/BetaA",
                ["#/components/schemas/BetaA"] = "#/components/schemas/BetaBetaA",
            }
        );
        await Assert
            .That(mappingDollarRefNode["discriminator"]!["mapping"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaA");

        // 2. B1 cyclic merge: alpha has A(integer); beta has A(x->BetaA) <-> BetaA(y->A) + Union mapping["$ref"]->A.
        var alphaCycB1 = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject { ["type"] = "integer" },
                    },
                },
            },
        };
        var betaCycB1 = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["x"] = new JsonObject { ["$ref"] = "#/components/schemas/BetaA" },
                            },
                        },
                        ["BetaA"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["y"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
                            },
                        },
                        ["Union"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["discriminator"] = new JsonObject
                            {
                                ["propertyName"] = "kind",
                                ["mapping"] = new JsonObject
                                {
                                    ["$ref"] = "#/components/schemas/A",
                                },
                            },
                        },
                    },
                },
            },
        };
        var cycB1Result = new MergeEngine(prefixOptions).Merge([alphaCycB1, betaCycB1]);
        await Assert.That(cycB1Result.Succeeded).IsTrue();
        await Assert
            .That(
                cycB1Result.OpenApi!["components"]!["schemas"]!["Union"]!["discriminator"]![
                    "mapping"
                ]!["$ref"]!.GetValue<string>()
            )
            .IsEqualTo("#/components/schemas/BetaA");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(cycB1Result.WriteOpenApiUtf8())).IsTrue();

        // 3. B1 duplicate validation: external URL in discriminator.mapping["$ref"] emits EXACTLY 1 OEM1007.
        var extMapDollarRefDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Union"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["discriminator"] = new JsonObject
                        {
                            ["propertyName"] = "kind",
                            ["mapping"] = new JsonObject { ["$ref"] = "https://evil.test/x" },
                        },
                    },
                },
            },
        };
        var extMapDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(extMapDollarRefDoc, "alpha", extMapDiags);
        await Assert
            .That(extMapDiags.Count(static d => d.Code == OemCodes.ExternalRef))
            .IsEqualTo(1);

        // 3b. R15 Quality Nit #2: nested container inside discriminator.mapping is still walked for both validation and rewriting.
        var nestedMappingDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Ok"] = new JsonObject { ["type"] = "string" },
                    ["Union"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["discriminator"] = new JsonObject
                        {
                            ["propertyName"] = "kind",
                            ["mapping"] = new JsonObject
                            {
                                ["$ref"] = "#/components/schemas/Ok",
                                ["x-ext"] = new JsonObject
                                {
                                    ["$ref"] = "https://evil.test/nested",
                                },
                            },
                        },
                    },
                },
            },
        };
        var nestedMappingDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(nestedMappingDoc, "alpha", nestedMappingDiags);
        await Assert
            .That(nestedMappingDiags.Count(static d => d.Code == OemCodes.ExternalRef))
            .IsEqualTo(1);
        var nestedRewriteDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Ok"] = new JsonObject { ["type"] = "string" },
                    ["Union"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["discriminator"] = new JsonObject
                        {
                            ["propertyName"] = "kind",
                            ["mapping"] = new JsonObject
                            {
                                ["$ref"] = "#/components/schemas/Ok",
                                ["x-ext"] = new JsonObject { ["$ref"] = "#/components/schemas/Ok" },
                            },
                        },
                    },
                },
            },
        };
        RefRewriter.Rewrite(
            nestedRewriteDoc,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["#/components/schemas/Ok"] = "#/components/schemas/AlphaOk",
            }
        );
        await Assert
            .That(
                nestedRewriteDoc["components"]!["schemas"]!["Union"]!["discriminator"]!["mapping"]![
                    "x-ext"
                ]!["$ref"]!.GetValue<string>()
            )
            .IsEqualTo("#/components/schemas/AlphaOk");

        // 4. S1: discriminator.defaultMapping external URL -> OEM1007, missing target -> OEM1011.
        var defBadDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["ExtDef"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["discriminator"] = new JsonObject
                        {
                            ["propertyName"] = "kind",
                            ["defaultMapping"] = "https://evil.test/default",
                        },
                    },
                    ["MissDef"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["discriminator"] = new JsonObject
                        {
                            ["propertyName"] = "kind",
                            ["defaultMapping"] = "#/components/schemas/Missing",
                        },
                    },
                },
            },
        };
        var defBadDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(defBadDoc, "alpha", defBadDiags);
        await Assert
            .That(defBadDiags.Count(static d => d.Code == OemCodes.ExternalRef))
            .IsEqualTo(1);
        await Assert
            .That(defBadDiags.Count(static d => d.Code == OemCodes.MissingRefTarget))
            .IsEqualTo(1);

        // 5. S1: conflicting Fallback under Prefix where alpha & beta both define Pet with
        // discriminator.defaultMapping -> Fallback -> BetaPet.discriminator.defaultMapping == BetaFallback.
        var alphaDef = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Fallback"] = new JsonObject { ["type"] = "string" },
                        ["Pet"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["discriminator"] = new JsonObject
                            {
                                ["propertyName"] = "kind",
                                ["defaultMapping"] = "#/components/schemas/Fallback",
                            },
                        },
                    },
                },
            },
        };
        var betaDef = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["Fallback"] = new JsonObject { ["type"] = "integer" },
                        ["Pet"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["discriminator"] = new JsonObject
                            {
                                ["propertyName"] = "kind",
                                ["defaultMapping"] = "#/components/schemas/Fallback",
                            },
                        },
                    },
                },
            },
        };
        var defMerged = new MergeEngine(prefixOptions).Merge([alphaDef, betaDef]);
        await Assert.That(defMerged.Succeeded).IsTrue();
        var defSchemas = defMerged.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert.That(defSchemas.ContainsKey("BetaFallback")).IsTrue();
        await Assert.That(defSchemas.ContainsKey("BetaPet")).IsTrue();
        await Assert
            .That(defSchemas["BetaPet"]!["discriminator"]!["defaultMapping"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaFallback");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(defMerged.WriteOpenApiUtf8())).IsTrue();
    }

    // R14 Security Blocker B2: Non-object components / components.<map> refused with OEM1004,
    // and RefRewriter.TryResolvePointer disallows JsonArray resolution in #/components/<map>/<entry>
    // while preserving suffix array indexing (#/components/schemas/Foo/allOf/0).
    [Test]
    public async Task Round14_non_object_components_and_array_pointer_refusal()
    {
        // 1. Standalone non-object components and component maps -> OEM1004.
        JsonNode[] badComponentsNodes =
        [
            new JsonArray(),
            JsonValue.Create("bad")!,
            new JsonObject { ["schemas"] = new JsonArray(new JsonObject { ["type"] = "integer" }) },
            new JsonObject
            {
                ["securitySchemes"] = new JsonArray(
                    new JsonObject { ["type"] = "http", ["scheme"] = "basic" }
                ),
            },
        ];
        foreach (var badComp in badComponentsNodes)
        {
            var res = Merge(
                new MergeInput
                {
                    ServiceId = "alpha",
                    Kind = DocumentKindNames.OpenApi,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = badComp,
                    },
                }
            );
            await Assert.That(res.Succeeded).IsFalse();
            await Assert
                .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();
        }

        // 2. Colliding with alpha["0"]: beta has components.schemas = [{"type":"integer"}] -> OEM1004.
        var alphaZero = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject { ["0"] = new JsonObject { ["type"] = "string" } },
                },
            },
        };
        var betaArraySchemas = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/x"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["$ref"] = "#/components/schemas/0",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonArray(new JsonObject { ["type"] = "integer" }),
                },
            },
        };
        var collideRes = new MergeEngine(SampleDocuments.Options()).Merge([
            alphaZero,
            betaArraySchemas,
        ]);
        await Assert.That(collideRes.Succeeded).IsFalse();
        await Assert
            .That(collideRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();

        // 3. Standalone RefRewriter refuses #/components/schemas/0 on JsonArray map (OEM1011),
        // while allowing suffix array indexing #/components/schemas/Foo/allOf/0 (0 diagnostics).
        var arrayMapDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject
            {
                ["/x"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["responses"] = new JsonObject
                        {
                            ["200"] = new JsonObject
                            {
                                ["description"] = "ok",
                                ["content"] = new JsonObject
                                {
                                    ["application/json"] = new JsonObject
                                    {
                                        ["schema"] = new JsonObject
                                        {
                                            ["$ref"] = "#/components/schemas/0",
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonArray(new JsonObject { ["type"] = "integer" }),
            },
        };
        var arrDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(arrayMapDoc, "alpha", arrDiags);
        await Assert
            .That(arrDiags.Count(static d => d.Code == OemCodes.MissingRefTarget))
            .IsEqualTo(1);

        var suffixArrDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["Foo"] = new JsonObject
                    {
                        ["allOf"] = new JsonArray(new JsonObject { ["type"] = "string" }),
                    },
                    ["UseSuffix"] = new JsonObject
                    {
                        ["$ref"] = "#/components/schemas/Foo/allOf/0",
                    },
                },
            },
        };
        var suffixDiags = new List<MergeDiagnostic>();
        RefRewriter.CollectAndValidate(suffixArrDoc, "alpha", suffixDiags);
        await Assert.That(suffixDiags.Count).IsEqualTo(0);
    }

    // R15 Security Should S1 & Security Nit N2:
    // Refuse null entries inside components.<map> (preventing silent securitySchemes/schema drop),
    // preserve valid OAS 3.2 boolean schemas (true/false), and refuse non-array servers on path items and operations.
    [Test]
    public async Task Round15_null_component_entries_and_non_array_path_or_operation_servers()
    {
        // S1a: components: null and components.schemas: null -> OEM1004.
        var nullComponents = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": null
            }
            """
        );
        var nullCompRes = Merge(nullComponents);
        await Assert.That(nullCompRes.Succeeded).IsFalse();
        await Assert
            .That(nullCompRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();

        var nullSchemas = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": { "schemas": null }
            }
            """
        );
        var nullSchemasRes = Merge(nullSchemas);
        await Assert.That(nullSchemasRes.Succeeded).IsFalse();
        await Assert
            .That(nullSchemasRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();

        // S1b: cross-service components.securitySchemes.ApiKey: null must be refused with OEM1004 (never silently dropped).
        var alphaSec = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {
                "/a": {
                  "get": {
                    "operationId": "GetA",
                    "security": [{ "ApiKey": [] }],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "securitySchemes": {
                  "ApiKey": { "type": "apiKey", "name": "X-Api-Key", "in": "header" }
                }
              }
            }
            """,
            order: 1
        );
        var betaNullSec = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "paths": {
                "/b": {
                  "get": {
                    "operationId": "GetB",
                    "security": [{ "ApiKey": [] }],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "securitySchemes": {
                  "ApiKey": null
                }
              }
            }
            """,
            order: 2
        );
        var nullSecRes = new MergeEngine(SampleDocuments.Options()).Merge([alphaSec, betaNullSec]);
        await Assert.That(nullSecRes.Succeeded).IsFalse();
        await Assert
            .That(
                nullSecRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidJson
                    && d.Location == "/components/securitySchemes/ApiKey"
                )
            )
            .IsTrue();

        // S1c: OAS 3.2 boolean schemas (true / false) remain valid and accepted.
        var boolSchema = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Any": true,
                  "Nothing": false
                }
              }
            }
            """
        );
        var boolRes = Merge(boolSchema);
        await Assert.That(boolRes.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(boolRes.WriteOpenApiUtf8())).IsTrue();

        // N2: non-array servers (object, string, null) on path item and on operation -> OEM1004.
        string[] badServers = ["{}", "\"https://example.test\"", "null"];
        foreach (var bad in badServers)
        {
            var pathBadServers = SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                $$"""
                {
                  "openapi": "3.2.0",
                  "info": { "title": "a", "version": "1.0.0" },
                  "paths": {
                    "/items": {
                      "servers": {{bad}},
                      "get": {
                        "operationId": "GetItems",
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  }
                }
                """
            );
            var pathRes = Merge(pathBadServers);
            await Assert.That(pathRes.Succeeded).IsFalse();
            await Assert
                .That(
                    pathRes.Report.Diagnostics.Any(static d =>
                        d.Code == OemCodes.InvalidJson && d.Location == "/paths/~1items/servers"
                    )
                )
                .IsTrue();

            var opBadServers = SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                $$"""
                {
                  "openapi": "3.2.0",
                  "info": { "title": "a", "version": "1.0.0" },
                  "paths": {
                    "/items": {
                      "get": {
                        "operationId": "GetItems",
                        "servers": {{bad}},
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  }
                }
                """
            );
            var opRes = Merge(opBadServers);
            await Assert.That(opRes.Succeeded).IsFalse();
            await Assert
                .That(
                    opRes.Report.Diagnostics.Any(static d =>
                        d.Code == OemCodes.InvalidJson && d.Location == "/paths/~1items/get/servers"
                    )
                )
                .IsTrue();
        }
    }

    // R16 Security Blocker B1 & Security Should S1:
    // Cover components.pathItems, webhooks, and OAS 3.2 additionalOperations in OpenApiTexts.Check,
    // DropSourceServers, and two-phase PushSecurityDown, and reject non-null invalid component
    // entries and malformed paths/webhooks/operations with OEM1004.
    [Test]
    public async Task Round16_pathItems_webhooks_additionalOperations_and_strict_containers()
    {
        // B1a: Single-service root security pushed down to components.pathItems, webhooks, and additionalOperations.
        var singleSec = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "security": [{ "ApiKey": [] }],
              "paths": {
                "/items": {
                  "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } },
                  "additionalOperations": {
                    "PURGE": { "operationId": "PurgeItems", "responses": { "204": { "description": "purged" } } }
                  }
                },
                "x-ext": "ok"
              },
              "webhooks": {
                "onAdmin": {
                  "post": { "operationId": "OnAdmin", "responses": { "200": { "description": "ok" } } }
                }
              },
              "components": {
                "securitySchemes": {
                  "ApiKey": { "type": "apiKey", "name": "X-Api-Key", "in": "header" }
                },
                "pathItems": {
                  "Admin": {
                    "get": { "operationId": "GetAdmin", "responses": { "200": { "description": "ok" } } },
                    "additionalOperations": {
                      "LOCK": { "operationId": "LockAdmin", "responses": { "200": { "description": "ok" } } }
                    }
                  }
                }
              }
            }
            """
        );
        var singleRes = Merge(singleSec);
        await Assert.That(singleRes.Succeeded).IsTrue();
        await Assert.That(singleRes.OpenApi!.ContainsKey("security")).IsFalse();
        await Assert
            .That(
                singleRes.OpenApi["components"]!["pathItems"]!["Admin"]!["get"]!["security"]![0]![
                    "ApiKey"
                ]
            )
            .IsNotNull();
        await Assert
            .That(
                singleRes.OpenApi["components"]!["pathItems"]!["Admin"]!["additionalOperations"]![
                    "LOCK"
                ]!["security"]![0]!["ApiKey"]
            )
            .IsNotNull();
        await Assert
            .That(
                singleRes.OpenApi["webhooks"]!["alpha.onAdmin"]!["post"]!["security"]![0]!["ApiKey"]
            )
            .IsNotNull();
        await Assert
            .That(
                singleRes.OpenApi["paths"]!["/alpha/items"]!["additionalOperations"]!["PURGE"]![
                    "security"
                ]![0]!["ApiKey"]
            )
            .IsNotNull();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(singleRes.WriteOpenApiUtf8())).IsTrue();

        // B1b: Two services with identical components.pathItems.Shared and differing root security.
        var alphaShared = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "security": [{ "Bearer": [] }],
              "paths": {
                "/a": { "$ref": "#/components/pathItems/Shared" }
              },
              "components": {
                "securitySchemes": {
                  "Bearer": { "type": "http", "scheme": "bearer" }
                },
                "pathItems": {
                  "Shared": {
                    "get": { "operationId": "GetShared", "responses": { "200": { "description": "ok" } } }
                  }
                }
              }
            }
            """,
            order: 1
        );
        var betaShared = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "ApiKey": [] }],
              "paths": {
                "/b": { "$ref": "#/components/pathItems/Shared" }
              },
              "components": {
                "securitySchemes": {
                  "ApiKey": { "type": "apiKey", "name": "X-Api-Key", "in": "header" }
                },
                "pathItems": {
                  "Shared": {
                    "get": { "operationId": "GetShared", "responses": { "200": { "description": "ok" } } }
                  }
                }
              }
            }
            """,
            order: 2
        );
        var conflictRes = new MergeEngine(SampleDocuments.Options()).Merge([
            alphaShared,
            betaShared,
        ]);
        await Assert.That(conflictRes.Succeeded).IsFalse();
        await Assert
            .That(
                conflictRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.ComponentConflict
                    && d.Location == "/components/pathItems/Shared"
                )
            )
            .IsTrue();

        var prefixOptsErrOp = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
        };
        var separatedOpConflictRes = new MergeEngine(prefixOptsErrOp).Merge([
            alphaShared,
            betaShared,
        ]);
        await Assert.That(separatedOpConflictRes.Succeeded).IsFalse();
        await Assert
            .That(
                separatedOpConflictRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.OperationIdConflict
                    && d.Location == "/components/pathItems/BetaShared/get/operationId"
                )
            )
            .IsTrue();

        var prefixOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
            OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
        };
        var separatedRes = new MergeEngine(prefixOpts).Merge([alphaShared, betaShared]);
        await Assert.That(separatedRes.Succeeded).IsTrue();
        await Assert
            .That(
                separatedRes.OpenApi!["components"]!["pathItems"]!["Shared"]!["get"]!["security"]![
                    0
                ]!["Bearer"]
            )
            .IsNotNull();
        await Assert
            .That(
                separatedRes.OpenApi["components"]!["pathItems"]!["BetaShared"]!["get"]![
                    "security"
                ]![0]!["ApiKey"]
            )
            .IsNotNull();
        await Assert
            .That(
                separatedRes.OpenApi["components"]!["pathItems"]!["BetaShared"]!["get"]![
                    "operationId"
                ]!.GetValue<string>()
            )
            .IsEqualTo("beta_GetShared");
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(separatedRes.WriteOpenApiUtf8()))
            .IsTrue();

        // B1b-budget: Prefix expansion of $ref inside root security pushed into components.pathItems
        // triggers OEM1008 inside MergeComponents when the rewritten security exceeds perOpBudget.
        var piBudgetA = SampleDocuments.FromJson(
            "svc-a",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": { "schemas": { "A": { "type": "string" } } }
            }
            """,
            order: 0
        );
        var piBudgetB = SampleDocuments.FromJson(
            "long-prefix-service-b",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "$ref": "#/components/schemas/A" }],
              "paths": {},
              "components": {
                "schemas": { "A": { "type": "integer" } },
                "pathItems": {
                  "P1": { "get": { "operationId": "GetP1", "responses": { "200": { "description": "ok" } } } },
                  "P2": { "get": { "operationId": "GetP2", "responses": { "200": { "description": "ok" } } } }
                }
              }
            }
            """,
            order: 1
        );
        var piBudgetRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 250,
            }
        ).Merge([piBudgetA, piBudgetB]);
        await Assert.That(piBudgetRes.Succeeded).IsFalse();
        await Assert
            .That(
                piBudgetRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.DocumentTooLarge && d.Location == "/security"
                )
            )
            .IsTrue();

        // B1c: Loopback servers inside components.pathItems, webhooks, and additionalOperations -> OEM1117.
        string[] loopbackPayloads =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"pathItems":{"P":{"servers":[{"url":"http://127.0.0.1:8080"}]}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"webhooks":{"h":{"post":{"servers":[{"url":"http://localhost:9000"}],"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/p":{"additionalOperations":{"PURGE":{"servers":[{"url":"http://api.localhost:8080"}],"responses":{"200":{"description":"ok"}}}}}}}""",
        ];
        foreach (var payload in loopbackPayloads)
        {
            var lbRes = Merge(
                SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload)
            );
            await Assert.That(lbRes.Succeeded).IsFalse();
            await Assert
                .That(lbRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback))
                .IsTrue();
        }

        // B1d & S1: Non-array servers/security, non-string operationId, non-object additionalOperations,
        // invalid component entries, and malformed paths/webhooks/operations -> OEM1004.
        string[] malformedPayloads =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"pathItems":{"P":{"servers":{}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"webhooks":{"h":{"post":{"security":{},"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/p":{"additionalOperations":{"PURGE":{"operationId":123,"responses":{"200":{"description":"ok"}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/p":{"additionalOperations":[]}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/p":{"additionalOperations":{"PURGE":null}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"securitySchemes":{"ApiKey":true}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"schemas":{"Bad":123}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":[]}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"webhooks":[]}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"webhooks":{"a":null}}""",
        ];
        foreach (var payload in malformedPayloads)
        {
            var badRes = Merge(
                SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload)
            );
            await Assert.That(badRes.Succeeded).IsFalse();
            await Assert
                .That(badRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();
        }

        // S1: two-service paths["/a"].get: null on shared mount prefix -> OEM1004 (never silent skip).
        var alphaNullOp = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 1,
            Document = (JsonObject)
                JsonNode.Parse(
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"get":{"operationId":"GetA","responses":{"200":{"description":"ok"}}}}}}"""u8
                )!,
        };
        var betaNullOp = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 2,
            Document = (JsonObject)
                JsonNode.Parse(
                    """{"openapi":"3.2.0","info":{"title":"b","version":"1.0.0"},"paths":{"/a":{"get":null}}}"""u8
                )!,
        };
        var nullOpRes = new MergeEngine(SampleDocuments.Options()).Merge([alphaNullOp, betaNullOp]);
        await Assert.That(nullOpRes.Succeeded).IsFalse();
        await Assert
            .That(nullOpRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();
    }

    // R17 B1, B2, S1, S2, S3, Quality #2, Quality #3 & N1:
    // Skip paths["x-*"], O(1) incremental security push budget, iterative components.callbacks &
    // inline operation.callbacks, uppercase HTTP methods across all Path Items, additionalOperations
    // stamping/merging/RouteTable + committed component operationIds, strict tags validation,
    // and case-insensitive HTTP:// loopback detection.
    [Test]
    public async Task Round17_paths_extensions_callbacks_additionalOperations_operationIds_and_tags()
    {
        // B1: Object-valued paths["x-*"] skipped everywhere (no throw, absent from OpenApi/RouteTable/PathCounts).
        var extPathDoc = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "security": [{ "ApiKey": [] }],
              "paths": {
                "/items": {
                  "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } }
                },
                "x-ext": {
                  "get": { "operationId": 123, "responses": { "200": { "description": "ok" } } }
                },
                "x-admin": {
                  "servers": [{ "url": "http://127.0.0.1:8080" }],
                  "get": { "operationId": "GetAdmin", "responses": { "200": { "description": "ok" } } }
                }
              },
              "components": {
                "securitySchemes": {
                  "ApiKey": { "type": "apiKey", "name": "X-Api-Key", "in": "header" }
                }
              }
            }
            """
        );
        var extPathRes = Merge(extPathDoc);
        await Assert.That(extPathRes.Succeeded).IsTrue();
        var mergedPaths = extPathRes.OpenApi!["paths"]!.AsObject();
        await Assert.That(mergedPaths.ContainsKey("/alpha/x-ext")).IsFalse();
        await Assert.That(mergedPaths.ContainsKey("/alpha/x-admin")).IsFalse();
        await Assert.That(mergedPaths.ContainsKey("x-ext")).IsFalse();
        await Assert.That(mergedPaths.ContainsKey("x-admin")).IsFalse();
        await Assert
            .That(
                extPathRes.RouteTable!.Routes.Any(static r =>
                    r.Path.Contains("x-admin", StringComparison.Ordinal)
                    || r.Path.Contains("x-ext", StringComparison.Ordinal)
                )
            )
            .IsFalse();
        await Assert.That(extPathRes.Report.PathCounts["alpha"]).IsEqualTo(1);
        await Assert.That(SchemaFiles.OpenApi32().IsValid(extPathRes.WriteOpenApiUtf8())).IsTrue();

        // B2: Alternating schemas + pathItems under Prefix with no $ref in root security succeeds fast.
        var altSchemasA = new JsonObject();
        var altSchemasB = new JsonObject();
        var altPathsB = new JsonObject();
        for (var i = 0; i < 40; i++)
        {
            var idx = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            altSchemasA["S" + idx] = new JsonObject { ["type"] = "string" };
            altSchemasB["S" + idx] = new JsonObject { ["type"] = "integer" };
            altPathsB["P" + idx] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "GetP" + idx,
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var altRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Order = 0,
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject { ["schemas"] = altSchemasA },
                },
            },
            new MergeInput
            {
                ServiceId = "beta",
                Order = 1,
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["security"] = new JsonArray(new JsonObject { ["ApiKey"] = new JsonArray() }),
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["securitySchemes"] = new JsonObject
                        {
                            ["ApiKey"] = new JsonObject
                            {
                                ["type"] = "apiKey",
                                ["name"] = "X-Api-Key",
                                ["in"] = "header",
                            },
                        },
                        ["schemas"] = altSchemasB,
                        ["pathItems"] = altPathsB,
                    },
                },
            },
        ]);
        await Assert.That(altRes.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(altRes.WriteOpenApiUtf8())).IsTrue();

        // S1a: components.callbacks + inline operation.callbacks + nested callback receive pushed root security.
        var cbSecDoc = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "security": [{ "ApiKey": [] }],
              "paths": {
                "/subscribe": {
                  "post": {
                    "operationId": "Subscribe",
                    "callbacks": {
                      "onEvent": {
                        "{$request.body#/callbackUrl}": {
                          "post": {
                            "operationId": "OnInlineEvent",
                            "callbacks": {
                              "onAck": {
                                "{$request.body#/ackUrl}": {
                                  "post": {
                                    "operationId": "OnNestedAck",
                                    "responses": { "200": { "description": "ok" } }
                                  }
                                }
                              }
                            },
                            "responses": { "200": { "description": "ok" } }
                          }
                        }
                      }
                    },
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "securitySchemes": {
                  "ApiKey": { "type": "apiKey", "name": "X-Api-Key", "in": "header" }
                },
                "callbacks": {
                  "OnCompEvent": {
                    "{$request.body#/url}": {
                      "post": {
                        "operationId": "OnCompEventOp",
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  }
                }
              }
            }
            """
        );
        var cbSecRes = Merge(cbSecDoc);
        await Assert.That(cbSecRes.Succeeded).IsTrue();
        await Assert.That(cbSecRes.OpenApi!.ContainsKey("security")).IsFalse();
        await Assert
            .That(
                cbSecRes.OpenApi["components"]!["callbacks"]!["OnCompEvent"]![
                    "{$request.body#/url}"
                ]!["post"]!["security"]![0]!["ApiKey"]
            )
            .IsNotNull();
        var inlineOp = cbSecRes.OpenApi["paths"]!["/alpha/subscribe"]!["post"]!["callbacks"]![
            "onEvent"
        ]!["{$request.body#/callbackUrl}"]!["post"]!;
        await Assert.That(inlineOp["security"]![0]!["ApiKey"]).IsNotNull();
        await Assert
            .That(
                inlineOp["callbacks"]!["onAck"]!["{$request.body#/ackUrl}"]!["post"]!["security"]![
                    0
                ]!["ApiKey"]
            )
            .IsNotNull();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(cbSecRes.WriteOpenApiUtf8())).IsTrue();

        // S1b: Two services with identical components.callbacks.OnEvent and differing root security.
        var alphaCb = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "security": [{ "Bearer": [] }],
              "paths": {},
              "components": {
                "securitySchemes": { "Bearer": { "type": "http", "scheme": "bearer" } },
                "callbacks": {
                  "OnEvent": {
                    "{$request.body#/url}": {
                      "post": { "operationId": "OnEvent", "responses": { "200": { "description": "ok" } } }
                    }
                  }
                }
              }
            }
            """,
            order: 1
        );
        var betaCb = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "ApiKey": [] }],
              "paths": {},
              "components": {
                "securitySchemes": { "ApiKey": { "type": "apiKey", "name": "X-Api-Key", "in": "header" } },
                "callbacks": {
                  "OnEvent": {
                    "{$request.body#/url}": {
                      "post": { "operationId": "OnEvent", "responses": { "200": { "description": "ok" } } }
                    }
                  }
                }
              }
            }
            """,
            order: 2
        );
        var cbConflictRes = new MergeEngine(SampleDocuments.Options()).Merge([alphaCb, betaCb]);
        await Assert.That(cbConflictRes.Succeeded).IsFalse();
        await Assert
            .That(
                cbConflictRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.ComponentConflict
                    && d.Location == "/components/callbacks/OnEvent"
                )
            )
            .IsTrue();

        var cbSepRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
            }
        ).Merge([alphaCb, betaCb]);
        await Assert.That(cbSepRes.Succeeded).IsTrue();
        await Assert
            .That(
                cbSepRes.OpenApi!["components"]!["callbacks"]!["BetaOnEvent"]![
                    "{$request.body#/url}"
                ]!["post"]!["security"]![0]!["ApiKey"]
            )
            .IsNotNull();
        await Assert
            .That(
                cbSepRes.OpenApi["components"]!["callbacks"]!["BetaOnEvent"]![
                    "{$request.body#/url}"
                ]!["post"]!["operationId"]!.GetValue<string>()
            )
            .IsEqualTo("beta_OnEvent");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(cbSepRes.WriteOpenApiUtf8())).IsTrue();

        // S1c & N1: Loopback servers in callbacks and uppercase HTTP:// in path servers -> OEM1117.
        string[] r17Loopbacks =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"callbacks":{"Cb":{"{$url}":{"servers":[{"url":"http://127.0.0.1:8080"}]}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"{$url}":{"post":{"servers":[{"url":"http://localhost:9000"}],"responses":{"200":{"description":"ok"}}}}}},"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"servers":[{"url":"HTTP://127.0.0.1:8080"}],"get":{"operationId":"GetA","responses":{"200":{"description":"ok"}}}}}}""",
        ];
        foreach (var payload in r17Loopbacks)
        {
            var lbRes = Merge(
                SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload)
            );
            await Assert.That(lbRes.Succeeded).IsFalse();
            await Assert
                .That(lbRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback))
                .IsTrue();
        }

        // S1d & Quality #3: Malformed callbacks and malformed tags/tags[i] -> OEM1004.
        string[] r17Malformed =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":[],"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":null},"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"{$url}":123}},"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"callbacks":{"Cb":{"{$url}":{"post":{"security":{},"responses":{"200":{"description":"ok"}}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"callbacks":{"Cb":{"{$url}":{"post":{"operationId":123,"responses":{"200":{"description":"ok"}}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"tags":{}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"tags":null}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"tags":[1]}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"tags":[null]}""",
        ];
        foreach (var payload in r17Malformed)
        {
            var badRes = Merge(
                SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload)
            );
            await Assert.That(badRes.Succeeded).IsFalse();
            await Assert
                .That(badRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();
        }

        // S2: Uppercase HTTP methods across webhooks, components.pathItems, components.callbacks, inline callbacks -> OEM1109.
        string[] uppercaseMethodPayloads =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"webhooks":{"h":{"POST":{"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"pathItems":{"P":{"GET":{"responses":{"200":{"description":"ok"}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"callbacks":{"Cb":{"{$url}":{"DELETE":{"responses":{"200":{"description":"ok"}}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"{$url}":{"PUT":{"responses":{"200":{"description":"ok"}}}}}},"responses":{"200":{"description":"ok"}}}}}}""",
        ];
        foreach (var payload in uppercaseMethodPayloads)
        {
            var upRes = Merge(
                SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload)
            );
            await Assert.That(upRes.Succeeded).IsFalse();
            await Assert
                .That(upRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
                .IsTrue();
        }

        // S3 & Quality #2: additionalOperations merging, DuplicatePathMethod (OEM1101), x-openendpoints-service,
        // RouteTableBuilder (method case, operationId, x-roles), and deduplicated components.pathItems (no false OEM1104).
        var addA = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 1,
            Document = (JsonObject)
                JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "a", "version": "1.0.0" },
                      "paths": {
                        "/a": {
                          "additionalOperations": {
                            "PURGE": { "operationId": "PurgeA", "x-roles": ["admin"], "responses": { "204": { "description": "ok" } } }
                          }
                        }
                      },
                      "components": {
                        "pathItems": {
                          "Identical": {
                            "get": { "operationId": "SameOp", "responses": { "200": { "description": "ok" } } }
                          }
                        }
                      }
                    }
                    """u8
                )!,
        };
        var addBNonCollide = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 2,
            Document = (JsonObject)
                JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "b", "version": "1.0.0" },
                      "paths": {
                        "/a": {
                          "additionalOperations": {
                            "LOCK": { "operationId": "LockA", "x-roles": ["editor"], "responses": { "200": { "description": "ok" } } }
                          }
                        }
                      },
                      "components": {
                        "pathItems": {
                          "Identical": {
                            "get": { "operationId": "SameOp", "responses": { "200": { "description": "ok" } } }
                          }
                        }
                      }
                    }
                    """u8
                )!,
        };
        var addOkRes = new MergeEngine(SampleDocuments.Options()).Merge([addA, addBNonCollide]);
        await Assert.That(addOkRes.Succeeded).IsTrue();
        await Assert
            .That(
                addOkRes.OpenApi!["paths"]!["/a"]!["additionalOperations"]!["LOCK"]![
                    "x-openendpoints-service"
                ]!.GetValue<string>()
            )
            .IsEqualTo("beta");
        var addRoute = addOkRes.RouteTable!.Routes.Single(static r => r.Path == "/a");
        await Assert.That(addRoute.Methods.Contains("PURGE")).IsTrue();
        await Assert.That(addRoute.Methods.Contains("LOCK")).IsTrue();
        await Assert.That(addRoute.OperationId).IsEqualTo("PurgeA");
        await Assert.That(addRoute.Roles!).Contains("admin");
        await Assert.That(addRoute.Roles!).Contains("editor");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(addOkRes.WriteOpenApiUtf8())).IsTrue();

        var addBCollide = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 2,
            Document = (JsonObject)
                JsonNode.Parse(
                    """
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "b", "version": "1.0.0" },
                      "paths": {
                        "/a": {
                          "additionalOperations": {
                            "PURGE": { "operationId": "PurgeB", "responses": { "204": { "description": "ok" } } }
                          }
                        }
                      }
                    }
                    """u8
                )!,
        };
        var addDupRes = new MergeEngine(SampleDocuments.Options()).Merge([addA, addBCollide]);
        await Assert.That(addDupRes.Succeeded).IsFalse();
        await Assert
            .That(
                addDupRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.DuplicatePathMethod
                    && d.Location == "/paths/~1a/additionalOperations/PURGE"
                )
            )
            .IsTrue();

        // S3: Duplicate operationId across webhooks and inline callbacks -> OEM1104.
        var opDupA = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {
                "/a": {
                  "post": {
                    "operationId": "DoA",
                    "callbacks": {
                      "cb": {
                        "{$url}": {
                          "post": { "operationId": "DupCbOp", "responses": { "200": { "description": "ok" } } }
                        }
                      }
                    },
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "webhooks": {
                "h": { "post": { "operationId": "DupHookOp", "responses": { "200": { "description": "ok" } } } }
              }
            }
            """,
            order: 1
        );
        var opDupB = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "paths": {
                "/b": {
                  "additionalOperations": {
                    "PURGE": { "operationId": "DupCbOp", "responses": { "200": { "description": "ok" } } }
                  }
                }
              },
              "webhooks": {
                "h": { "post": { "operationId": "DupHookOp", "responses": { "200": { "description": "ok" } } } }
              }
            }
            """,
            order: 2
        );
        var opDupRes = new MergeEngine(SampleDocuments.Options()).Merge([opDupA, opDupB]);
        await Assert.That(opDupRes.Succeeded).IsFalse();
        await Assert
            .That(
                opDupRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.OperationIdConflict
                )
            )
            .IsEqualTo(2);
    }

    // R18 B1, B2, S1/Q-S1, S2, S3, S6, N1, N2 & Q-N1:
    // additionalOperations token/standard-method grammar (OEM1109), Path Item & Callback $ref target
    // restriction (OEM1007/OEM1004), Callback Reference Object sibling refusal (OEM1004), slashless
    // non-x- paths key refusal (OEM1004), 240-deep nested callbacks with bounded PathPointer (<=259),
    // S6 componentOps==0 + RefRewriter cumulative byte-growth budget (OEM1008), 3-service OEM1101
    // colliding operation SourceA, and Round-17 boundary/refresh gaps.
    [Test]
    public async Task Round18_additionalOperations_refs_callbacks_paths_pointers_budget_and_owner()
    {
        // B1: additionalOperations rejects standard HTTP methods (any case) and invalid RFC 9110 tokens with OEM1109.
        string[] badAddMethods = ["GET", "post", "QuErY", "BAD METHOD", "A\\nB", ""];
        foreach (var badMethod in badAddMethods)
        {
            var badAddRes = Merge(
                SampleDocuments.FromJson(
                    "alpha",
                    DocumentKindNames.OpenApi,
                    $$"""
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "a", "version": "1.0.0" },
                      "paths": {
                        "/items": {
                          "additionalOperations": {
                            "{{badMethod}}": { "operationId": "Op", "responses": { "200": { "description": "ok" } } }
                          }
                        }
                      }
                    }
                    """
                )
            );
            await Assert.That(badAddRes.Succeeded).IsFalse();
            await Assert
                .That(badAddRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
                .IsTrue();
        }

        // B1 valid non-standard RFC 9110 token accepted.
        var goodAddRes = Merge(
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """
                {
                  "openapi": "3.2.0",
                  "info": { "title": "a", "version": "1.0.0" },
                  "paths": {
                    "/items": {
                      "additionalOperations": {
                        "X-CUSTOM+1": { "operationId": "CustomOp", "responses": { "200": { "description": "ok" } } }
                      }
                    }
                  }
                }
                """
            )
        );
        await Assert.That(goodAddRes.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(goodAddRes.WriteOpenApiUtf8())).IsTrue();

        // B2: Cross-section & suffixed $ref on Path Item & Callback -> OEM1007; non-string $ref -> OEM1004.
        string[] badRefTargets =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"$ref":"#/components/schemas/Foo"}},"components":{"schemas":{"Foo":{"type":"object"}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"$ref":"#/components/pathItems/P/get"}},"components":{"pathItems":{"P":{"get":{"responses":{"200":{"description":"ok"}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"$ref":"#/components/schemas/Foo"}},"responses":{"200":{"description":"ok"}}}}},"components":{"schemas":{"Foo":{"type":"object"}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"callbacks":{"Target":{"{$url}":{"post":{"responses":{"200":{"description":"ok"}}}}},"Bad":{"$ref":"#/components/callbacks/Target/{$url}"}}}}""",
        ];
        foreach (var payload in badRefTargets)
        {
            var res = Merge(SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload));
            await Assert.That(res.Succeeded).IsFalse();
            await Assert
                .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.ExternalRef))
                .IsTrue();
        }

        string[] nonStringRefs =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"$ref":123}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"$ref":123}},"responses":{"200":{"description":"ok"}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"callbacks":{"Bad":{"$ref":null}}}}""",
        ];
        foreach (var payload in nonStringRefs)
        {
            var res = Merge(SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload));
            await Assert.That(res.Succeeded).IsFalse();
            await Assert
                .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();
        }

        // S3: Callback Reference Object accepts valid summary/description and refuses non-string summary or extra siblings.
        var validCbRefRes = Merge(
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """
                {
                  "openapi": "3.2.0",
                  "info": { "title": "a", "version": "1.0.0" },
                  "paths": {
                    "/a": {
                      "post": {
                        "operationId": "DoA",
                        "callbacks": {
                          "cb": {
                            "$ref": "#/components/callbacks/OnEvent",
                            "summary": "Event callback",
                            "description": "Triggered on event"
                          }
                        },
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  },
                  "components": {
                    "callbacks": {
                      "OnEvent": {
                        "{$request.body#/url}": {
                          "post": { "operationId": "OnEventOp", "responses": { "200": { "description": "ok" } } }
                        }
                      }
                    }
                  }
                }
                """
            )
        );
        await Assert.That(validCbRefRes.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(validCbRefRes.WriteOpenApiUtf8()))
            .IsTrue();

        string[] badCbRefSiblings =
        [
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"$ref":"#/components/callbacks/OnEvent","summary":123}},"responses":{"200":{"description":"ok"}}}}},"components":{"callbacks":{"OnEvent":{"{$url}":{"post":{"responses":{"200":{"description":"ok"}}}}}}}}""",
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"post":{"callbacks":{"cb":{"$ref":"#/components/callbacks/OnEvent","{$url}":{"post":{"responses":{"200":{"description":"ok"}}}}}},"responses":{"200":{"description":"ok"}}}}},"components":{"callbacks":{"OnEvent":{"{$url}":{"post":{"responses":{"200":{"description":"ok"}}}}}}}}""",
        ];
        foreach (var payload in badCbRefSiblings)
        {
            var res = Merge(SampleDocuments.FromJson("alpha", DocumentKindNames.OpenApi, payload));
            await Assert.That(res.Succeeded).IsFalse();
            await Assert
                .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();
        }

        // S2: Non-extension paths key without leading '/' -> OEM1004.
        var slashlessRes = Merge(
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """
                {
                  "openapi": "3.2.0",
                  "info": { "title": "a", "version": "1.0.0" },
                  "paths": {
                    "items": {
                      "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } }
                    }
                  }
                }
                """
            )
        );
        await Assert.That(slashlessRes.Succeeded).IsFalse();
        await Assert
            .That(
                slashlessRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidJson && d.Location == "/paths/items"
                )
            )
            .IsTrue();

        // Q-S1 + S1 + Q-N1: 240 nested inline operation.callbacks (MaxNestingDepth = 1000) succeeds
        // without stack overflow, AND nested OEM1004/OEM1109 diagnostics with \n/\u202e keys keep
        // Location <= 259 and escaped Message bounded.
        static JsonObject BuildDeepCallbacksDoc(
            int depth,
            bool injectMalformed,
            bool injectBadMethod
        )
        {
            var leafOp = new JsonObject
            {
                ["operationId"] = "Leaf",
                ["responses"] = new JsonObject
                {
                    ["200"] = new JsonObject { ["description"] = "ok" },
                },
            };
            if (injectMalformed)
            {
                leafOp["security"] = new JsonObject();
            }

            var currentPathItem = new JsonObject { ["post"] = leafOp };
            if (injectBadMethod)
            {
                currentPathItem["GET"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                };
            }

            for (var i = depth - 1; i >= 0; i--)
            {
                var cbName = injectMalformed || injectBadMethod ? "cb\n\u202e" + i : "cb" + i;
                var parentOp = new JsonObject
                {
                    ["operationId"] = "Op" + i,
                    ["callbacks"] = new JsonObject
                    {
                        [cbName] = new JsonObject { ["{$url}"] = currentPathItem },
                    },
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                };
                currentPathItem = new JsonObject { ["post"] = parentOp };
            }

            return new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "deep", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject { ["/root"] = currentPathItem },
            };
        }

        var deepOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = MergeConfiguration.MAX_NESTING_DEPTH,
        };
        var deepValidRes = new MergeEngine(deepOpts).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = BuildDeepCallbacksDoc(
                    240,
                    injectMalformed: false,
                    injectBadMethod: false
                ),
            },
        ]);
        await Assert.That(deepValidRes.Succeeded).IsTrue();

        var deepOem1004Res = new MergeEngine(deepOpts).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = BuildDeepCallbacksDoc(
                    240,
                    injectMalformed: true,
                    injectBadMethod: false
                ),
            },
        ]);
        await Assert.That(deepOem1004Res.Succeeded).IsFalse();
        var deep1004 = deepOem1004Res.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidJson
        );
        await Assert.That(deep1004.Location.Length).IsLessThanOrEqualTo(259);
        await Assert.That(deep1004.Location.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(deep1004.Location.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(deep1004.Location.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

        var deepOem1109Res = new MergeEngine(deepOpts).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = BuildDeepCallbacksDoc(
                    240,
                    injectMalformed: false,
                    injectBadMethod: true
                ),
            },
        ]);
        await Assert.That(deepOem1109Res.Succeeded).IsFalse();
        var deep1109 = deepOem1109Res.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.IdGrammar
        );
        await Assert.That(deep1109.Location.Length).IsLessThanOrEqualTo(259);
        await Assert.That(deep1109.Location.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(deep1109.Message.Length).IsLessThanOrEqualTo(350);
        await Assert.That(deep1109.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(deep1109.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

        // S6: Cumulative RefRewriter.Rewrite UTF-8 byte-growth budget across many suffixed $refs -> OEM1008.
        var manyRefsProps = new JsonObject();
        for (var i = 0; i < 60; i++)
        {
            manyRefsProps["p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = "#/components/schemas/A/properties/x" };
        }

        var s6SvcA = SampleDocuments.FromJson(
            "svc-a",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"schemas":{"A":{"type":"object","properties":{"x":{"type":"string"}}}}}}""",
            order: 0
        );
        var s6SvcB = new MergeInput
        {
            ServiceId = "very-long-service-prefix-for-growth-test-beta",
            Order = 1,
            Kind = DocumentKindNames.OpenApi,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject
                {
                    ["/b"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["operationId"] = "GetB",
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject
                                {
                                    ["description"] = "ok",
                                    ["content"] = new JsonObject
                                    {
                                        ["application/json"] = new JsonObject
                                        {
                                            ["schema"] = new JsonObject
                                            {
                                                ["type"] = "object",
                                                ["properties"] = manyRefsProps,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        ["A"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["x"] = new JsonObject { ["type"] = "integer" },
                            },
                        },
                    },
                },
            },
        };
        var s6Res = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 500,
            }
        ).Merge([s6SvcA, s6SvcB]);
        await Assert.That(s6Res.Succeeded).IsFalse();
        await Assert
            .That(s6Res.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge))
            .IsEqualTo(1);

        // N1: 3-service shared mount OEM1101 reports colliding operation owner (beta), not path-item owner (alpha).
        var n1Alpha = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 1,
            Document = (JsonObject)
                JsonNode.Parse(
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/shared":{"get":{"operationId":"GetA","responses":{"200":{"description":"ok"}}}}}}"""u8
                )!,
        };
        var n1Beta = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 2,
            Document = (JsonObject)
                JsonNode.Parse(
                    """{"openapi":"3.2.0","info":{"title":"b","version":"1.0.0"},"paths":{"/shared":{"post":{"operationId":"PostB","responses":{"200":{"description":"ok"}}},"additionalOperations":{"LOCK":{"operationId":"LockB","responses":{"200":{"description":"ok"}}}}}}}"""u8
                )!,
        };
        var n1Gamma = new MergeInput
        {
            ServiceId = "gamma",
            Kind = DocumentKindNames.OpenApi,
            MountPrefix = "/",
            Order = 3,
            Document = (JsonObject)
                JsonNode.Parse(
                    """{"openapi":"3.2.0","info":{"title":"g","version":"1.0.0"},"paths":{"/shared":{"post":{"operationId":"PostG","responses":{"200":{"description":"ok"}}},"additionalOperations":{"LOCK":{"operationId":"LockG","responses":{"200":{"description":"ok"}}}}}}}"""u8
                )!,
        };
        var n1Res = new MergeEngine(SampleDocuments.Options()).Merge([n1Alpha, n1Beta, n1Gamma]);
        await Assert.That(n1Res.Succeeded).IsFalse();
        var postDup = n1Res.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicatePathMethod && d.Location == "/paths/~1shared/post"
        );
        await Assert.That(postDup.SourceA).IsEqualTo("beta");
        await Assert.That(postDup.SourceB).IsEqualTo("gamma");
        var lockDup = n1Res.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicatePathMethod
            && d.Location == "/paths/~1shared/additionalOperations/LOCK"
        );
        await Assert.That(lockDup.SourceA).IsEqualTo("beta");
        await Assert.That(lockDup.SourceB).IsEqualTo("gamma");

        // N2a: Backslash in CLR-string rootSecurity charges 2B (not 6B) on exact perOpBudget boundary.
        // At depth 5 (components.pathItems): header (24B) + array (26B) + obj (30B) + key "a\\b" (4+4=8B) + value [] (2B) = 90B.
        var bsDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
            ["security"] = new JsonArray(new JsonObject { ["a\\b"] = new JsonArray() }),
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["pathItems"] = new JsonObject
                {
                    ["P"] = new JsonObject
                    {
                        ["get"] = new JsonObject
                        {
                            ["operationId"] = "GetP",
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject { ["description"] = "ok" },
                            },
                        },
                    },
                },
            },
        };
        var bsPass = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 90,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = bsDoc,
            },
        ]);
        await Assert.That(bsPass.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(bsPass.WriteOpenApiUtf8())).IsTrue();
        var bsFail = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 89,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = bsDoc,
            },
        ]);
        await Assert.That(bsFail.Succeeded).IsFalse();
        await Assert
            .That(bsFail.Report.Diagnostics.Any(static d => d.Code == OemCodes.DocumentTooLarge))
            .IsTrue();

        // N2b: RecordRename multi-ref cyclic-SCC overflow -> single OEM1008 at /security + skips PushedComponents.
        var cycA = SampleDocuments.FromJson(
            "svc-a",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "b": { "$ref": "#/components/schemas/B" } } },
                  "B": { "type": "object", "properties": { "a": { "$ref": "#/components/schemas/A" } } }
                }
              }
            }
            """,
            order: 0
        );
        var cycB = SampleDocuments.FromJson(
            "long-prefix-service-b",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "$ref": "#/components/schemas/A" }, { "$ref": "#/components/schemas/B" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "b": { "$ref": "#/components/schemas/B" }, "x": { "type": "integer" } } },
                  "B": { "type": "object", "properties": { "a": { "$ref": "#/components/schemas/A" } } }
                },
                "pathItems": {
                  "P1": { "get": { "operationId": "GetP1", "responses": { "200": { "description": "ok" } } } },
                  "P2": { "get": { "operationId": "GetP2", "responses": { "200": { "description": "ok" } } } },
                  "P3": { "get": { "operationId": "GetP3", "responses": { "200": { "description": "ok" } } } }
                }
              }
            }
            """,
            order: 1
        );
        var cycBudgetRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 669,
            }
        ).Merge([cycA, cycB]);
        await Assert.That(cycBudgetRes.Succeeded).IsFalse();
        var cycSecDiags = cycBudgetRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.DocumentTooLarge)
            .ToArray();
        await Assert.That(cycSecDiags.Length).IsEqualTo(1);
        await Assert.That(cycSecDiags[0].Location).IsEqualTo("/security");

        // N2c: ComponentOwner signature refresh under OnOperationIdConflict=Prefix + OnSchemaConflict=Error
        // + third service colliding with alpha_SameOp.
        var compA = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"pathItems":{"Shared":{"get":{"operationId":"SameOp","responses":{"200":{"description":"ok"}}}}}}}""",
            order: 1
        );
        var compB = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"b","version":"1.0.0"},"paths":{},"components":{"pathItems":{"Shared":{"get":{"operationId":"alpha_SameOp","responses":{"200":{"description":"ok"}}}}}}}""",
            order: 2
        );
        var refreshRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Error,
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
            }
        ).Merge([compA, compB]);
        await Assert.That(refreshRes.Succeeded).IsTrue();
        await Assert
            .That(
                refreshRes.OpenApi!["components"]!["pathItems"]!["Shared"]!["get"]![
                    "operationId"
                ]!.GetValue<string>()
            )
            .IsEqualTo("alpha_SameOp");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(refreshRes.WriteOpenApiUtf8())).IsTrue();
    }

    [Test]
    public async Task Round19_rewrite_budget_scaling_path_ref_collisions_and_security_push()
    {
        // B2: 3,000 conflicting prefixed schemas referencing each other must stay linear and succeed.
        var schemasA = new JsonObject();
        var schemasB = new JsonObject();
        for (var i = 0; i < 3000; i++)
        {
            var name = "S" + i.ToString(CultureInfo.InvariantCulture);
            schemasA[name] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["a"] = new JsonObject { ["type"] = "string" } },
            };
            var propsB = new JsonObject { ["b"] = new JsonObject { ["type"] = "integer" } };
            if (i > 0)
            {
                propsB["prev"] = new JsonObject
                {
                    ["$ref"] =
                        "#/components/schemas/S" + (i - 1).ToString(CultureInfo.InvariantCulture),
                };
            }

            schemasB[name] = new JsonObject { ["type"] = "object", ["properties"] = propsB };
        }

        var scaleA = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Order = 0,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = schemasA },
            },
        };
        var scaleB = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Order = 1,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = schemasB },
            },
        };
        var scaleRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
            }
        ).Merge([scaleA, scaleB]);
        await Assert.That(scaleRes.Succeeded).IsTrue();
        var mergedSchemas = scaleRes.OpenApi!["components"]!["schemas"]!.AsObject();
        await Assert.That(mergedSchemas.Count).IsEqualTo(6000);
        await Assert
            .That(mergedSchemas["BetaS2999"]!["properties"]!["prev"]!["$ref"]!.GetValue<string>())
            .IsEqualTo("#/components/schemas/BetaS2998");

        // S3: 120-deep callback with relative/empty servers must not wastefully format deep pointers,
        // and a schema-depth-compatible callback (10-deep, < Corvus 64-depth reader cap) validates against OpenAPI 3.2.
        static JsonObject BuildNestedCallbacks(int levels)
        {
            var leafOp = new JsonObject
            {
                ["operationId"] = "LeafOp",
                ["servers"] = new JsonArray(new JsonObject { ["url"] = "/relative-leaf" }),
                ["responses"] = new JsonObject
                {
                    ["200"] = new JsonObject { ["description"] = "ok" },
                },
            };
            var currentPathItem = new JsonObject
            {
                ["servers"] = new JsonArray(),
                ["post"] = leafOp,
            };
            for (var depth = 0; depth < levels; depth++)
            {
                var cbKey = "cb" + depth.ToString(CultureInfo.InvariantCulture);
                var op = new JsonObject
                {
                    ["operationId"] = "Op" + depth.ToString(CultureInfo.InvariantCulture),
                    ["servers"] = new JsonArray(new JsonObject { ["url"] = "/rel" }),
                    ["callbacks"] = new JsonObject
                    {
                        [cbKey] = new JsonObject { ["{$request.body#/url}"] = currentPathItem },
                    },
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                };
                currentPathItem = new JsonObject { ["servers"] = new JsonArray(), ["post"] = op };
            }

            return new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject { ["/root"] = currentPathItem },
            };
        }

        var deepCbRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxNestingDepth = 1000,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = BuildNestedCallbacks(120),
            },
        ]);
        await Assert.That(deepCbRes.Succeeded).IsTrue();
        await Assert.That(deepCbRes.Report.Diagnostics).IsEmpty();
        var shallowCbRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = BuildNestedCallbacks(10),
            },
        ]);
        await Assert.That(shallowCbRes.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(shallowCbRes.WriteOpenApiUtf8()))
            .IsTrue();

        // S5: Path item $ref vs inline, inline vs $ref, and $ref vs $ref must all emit OEM1101.
        const string REF_PATH_DOC = """
            {
              "openapi": "3.2.0",
              "info": { "title": "ref", "version": "1.0.0" },
              "paths": {
                "/shared": { "$ref": "#/components/pathItems/SharedItem" }
              },
              "components": {
                "pathItems": {
                  "SharedItem": {
                    "get": {
                      "operationId": "RefGet",
                      "responses": { "200": { "description": "ok" } }
                    }
                  }
                }
              }
            }
            """;
        const string INLINE_PATH_DOC = """
            {
              "openapi": "3.2.0",
              "info": { "title": "inline", "version": "1.0.0" },
              "paths": {
                "/shared": {
                  "post": {
                    "operationId": "InlinePost",
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """;
        var refPairs = new (string Name, string DocA, string DocB)[]
        {
            ("ref-vs-inline", REF_PATH_DOC, INLINE_PATH_DOC),
            ("inline-vs-ref", INLINE_PATH_DOC, REF_PATH_DOC),
            ("ref-vs-ref", REF_PATH_DOC, REF_PATH_DOC),
        };
        foreach (var (_, docA, docB) in refPairs)
        {
            var refCollision = new MergeEngine(
                new MergeOptions
                {
                    Title = "t",
                    Version = "1.0.0",
                    OnSchemaConflict = SchemaConflictPolicy.Prefix,
                    OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
                }
            ).Merge([
                SampleDocuments.FromJson(
                    "alpha",
                    DocumentKindNames.OpenApi,
                    docA,
                    mount: "",
                    order: 0
                ),
                SampleDocuments.FromJson(
                    "beta",
                    DocumentKindNames.OpenApi,
                    docB,
                    mount: "",
                    order: 1
                ),
            ]);
            await Assert.That(refCollision.Succeeded).IsFalse();
            var dup = refCollision.Report.Diagnostics.SingleOrDefault(static d =>
                d.Code == OemCodes.DuplicatePathMethod
            );
            await Assert.That(dup).IsNotNull();
            await Assert.That(dup!.Location).IsEqualTo("/paths/~1shared");
            await Assert.That(dup.SourceA).IsEqualTo("alpha");
            await Assert.That(dup.SourceB).IsEqualTo("beta");
        }

        // Q-N2 + S-N1: RewriteBudget overflow during MergeSingletonComponent (site 2) halts SCC
        // processing immediately (subsequent securitySchemes SCC is not merged) and aborts FinishSecurityPush.
        var rbSingleA = SampleDocuments.FromJson(
            "a",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Base": { "type": "string" }
                },
                "securitySchemes": {
                  "ZLater": { "type": "http", "scheme": "basic" }
                }
              }
            }
            """,
            order: 0
        );
        var rbSingleB = SampleDocuments.FromJson(
            "very-long-prefix-for-service-beta-overflow",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "api": [] }],
              "paths": {
                "/p": {
                  "get": {
                    "operationId": "GetP",
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Base": { "type": "integer" },
                  "Middle": {
                    "type": "object",
                    "properties": {
                      "r1": { "$ref": "#/components/schemas/Base" },
                      "r2": { "$ref": "#/components/schemas/Base" },
                      "r3": { "$ref": "#/components/schemas/Base" },
                      "r4": { "$ref": "#/components/schemas/Base" },
                      "r5": { "$ref": "#/components/schemas/Base" },
                      "r6": { "$ref": "#/components/schemas/Base" }
                    }
                  }
                },
                "securitySchemes": {
                  "ZLater": { "type": "http", "scheme": "bearer" }
                }
              }
            }
            """,
            order: 1
        );
        var rbSingleOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
            MaxDocumentBytes = 200,
        };
        var rbSingleRes = new MergeEngine(rbSingleOpts).Merge([rbSingleA, rbSingleB]);
        await Assert.That(rbSingleRes.Succeeded).IsFalse();
        var rbSingleLarge = rbSingleRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.DocumentTooLarge)
            .ToArray();
        await Assert.That(rbSingleLarge.Length).IsEqualTo(1);
        await Assert.That(rbSingleLarge[0].Location).IsEqualTo("/");
        await Assert
            .That(
                rbSingleRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.SecuritySchemeConflict
                )
            )
            .IsFalse();
        var directDiags = new List<MergeDiagnostic>();
        var directMerged = OpenApi.OpenApiMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "a",
                    Kind = DocumentKindNames.OpenApi,
                    OpenApi = (JsonObject)JsonTree.Clone(rbSingleA.Document)!,
                    MountPrefix = "/a",
                    Destination = "a",
                },
                new NormalizedDocument
                {
                    ServiceId = "very-long-prefix-for-service-beta-overflow",
                    Kind = DocumentKindNames.OpenApi,
                    OpenApi = (JsonObject)JsonTree.Clone(rbSingleB.Document)!,
                    MountPrefix = "/very-long-prefix-for-service-beta-overflow",
                    Destination = "very-long-prefix-for-service-beta-overflow",
                },
            ],
            rbSingleOpts,
            directDiags
        );
        await Assert
            .That(
                directMerged!["paths"]!
                    .AsObject()
                    .ContainsKey("/very-long-prefix-for-service-beta-overflow/p")
            )
            .IsFalse();

        // Q-N2 + S-N1: RewriteBudget overflow during MergeCyclicScc (site 4) halts SCC loop &
        // aborts FinishSecurityPush.
        var rbCycA = SampleDocuments.FromJson(
            "a",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "C1": { "type": "object", "properties": { "c2": { "$ref": "#/components/schemas/C2" } } },
                  "C2": { "type": "object", "properties": { "c1": { "$ref": "#/components/schemas/C1" } } }
                },
                "securitySchemes": {
                  "ZLater": { "type": "http", "scheme": "basic" }
                }
              }
            }
            """,
            order: 0
        );
        var rbCycB = SampleDocuments.FromJson(
            "very-long-prefix-for-cyclic-service-beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "api": [] }],
              "paths": {
                "/p": {
                  "get": {
                    "operationId": "GetP",
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "C1": {
                    "type": "object",
                    "properties": {
                      "c2a": { "$ref": "#/components/schemas/C2" },
                      "c2b": { "$ref": "#/components/schemas/C2" },
                      "c2c": { "$ref": "#/components/schemas/C2" },
                      "c2d": { "$ref": "#/components/schemas/C2" },
                      "c2e": { "$ref": "#/components/schemas/C2" },
                      "c2f": { "$ref": "#/components/schemas/C2" }
                    }
                  },
                  "C2": { "type": "object", "properties": { "c1": { "$ref": "#/components/schemas/C1" } } }
                },
                "securitySchemes": {
                  "ZLater": { "type": "http", "scheme": "bearer" }
                }
              }
            }
            """,
            order: 1
        );
        var rbCycOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
            MaxDocumentBytes = 200,
        };
        var rbCycRes = new MergeEngine(rbCycOpts).Merge([rbCycA, rbCycB]);
        await Assert.That(rbCycRes.Succeeded).IsFalse();
        var rbCycLarge = rbCycRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.DocumentTooLarge)
            .ToArray();
        await Assert.That(rbCycLarge.Length).IsEqualTo(1);
        await Assert.That(rbCycLarge[0].Location).IsEqualTo("/");
        await Assert
            .That(
                rbCycRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.SecuritySchemeConflict
                )
            )
            .IsFalse();
        var directCycDiags = new List<MergeDiagnostic>();
        var directCycMerged = OpenApi.OpenApiMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "a",
                    Kind = DocumentKindNames.OpenApi,
                    OpenApi = (JsonObject)JsonTree.Clone(rbCycA.Document)!,
                    MountPrefix = "/a",
                    Destination = "a",
                },
                new NormalizedDocument
                {
                    ServiceId = "very-long-prefix-for-cyclic-service-beta",
                    Kind = DocumentKindNames.OpenApi,
                    OpenApi = (JsonObject)JsonTree.Clone(rbCycB.Document)!,
                    MountPrefix = "/very-long-prefix-for-cyclic-service-beta",
                    Destination = "very-long-prefix-for-cyclic-service-beta",
                },
            ],
            rbCycOpts,
            directCycDiags
        );
        await Assert
            .That(
                directCycMerged!["paths"]!
                    .AsObject()
                    .ContainsKey("/very-long-prefix-for-cyclic-service-beta/p")
            )
            .IsFalse();

        // S-N2: True componentOps == 0 && pathsAndWebhookOps > 0 RecordRename overflow -> OEM1008 at /security.
        var pathOnlySecA = SampleDocuments.FromJson(
            "svc-a",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": { "schemas": { "A": { "type": "string" } } }
            }
            """,
            order: 0
        );
        var pathOnlySecB = SampleDocuments.FromJson(
            "long-prefix-service-b",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "$ref": "#/components/schemas/A" }],
              "paths": {
                "/p1": { "get": { "operationId": "GetP1", "responses": { "200": { "description": "ok" } } } },
                "/p2": { "get": { "operationId": "GetP2", "responses": { "200": { "description": "ok" } } } }
              },
              "components": { "schemas": { "A": { "type": "integer" } } }
            }
            """,
            order: 1
        );
        var pathOnlySecRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 230,
            }
        ).Merge([pathOnlySecA, pathOnlySecB]);
        await Assert.That(pathOnlySecRes.Succeeded).IsFalse();
        var pathOnlyDiags = pathOnlySecRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.DocumentTooLarge)
            .ToArray();
        await Assert.That(pathOnlyDiags.Length).IsEqualTo(1);
        await Assert.That(pathOnlyDiags[0].Location).IsEqualTo("/security");

        // S-N2: 3rd colliding service on alpha_SameOp under OnOperationIdConflict=Prefix + OnSchemaConflict=Error.
        var thirdA = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{},"components":{"pathItems":{"Shared":{"get":{"operationId":"SameOp","responses":{"200":{"description":"ok"}}}}}}}""",
            order: 1
        );
        var thirdB = SampleDocuments.FromJson(
            "beta",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"b","version":"1.0.0"},"paths":{},"components":{"pathItems":{"Shared":{"get":{"operationId":"alpha_SameOp","responses":{"200":{"description":"ok"}}}}}}}""",
            order: 2
        );
        var thirdC = SampleDocuments.FromJson(
            "gamma",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"c","version":"1.0.0"},"paths":{"/c":{"get":{"operationId":"alpha_SameOp","responses":{"200":{"description":"ok"}}}}}}""",
            order: 3
        );
        var thirdRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Error,
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
            }
        ).Merge([thirdA, thirdB, thirdC]);
        await Assert.That(thirdRes.Succeeded).IsTrue();
        await Assert
            .That(
                thirdRes.OpenApi!["components"]!["pathItems"]!["Shared"]!["get"]![
                    "operationId"
                ]!.GetValue<string>()
            )
            .IsEqualTo("alpha_SameOp");
        await Assert
            .That(
                thirdRes.OpenApi!["paths"]!["/gamma/c"]!["get"]!["operationId"]!.GetValue<string>()
            )
            .IsEqualTo("gamma_alpha_SameOp");
        await Assert.That(SchemaFiles.OpenApi32().IsValid(thirdRes.WriteOpenApiUtf8())).IsTrue();

        // Refresh proof: third service colliding on components.pathItems.Shared with un-prefixed SameOp -> OEM1102.
        var thirdCompConflict = SampleDocuments.FromJson(
            "gamma",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"c","version":"1.0.0"},"paths":{},"components":{"pathItems":{"Shared":{"get":{"operationId":"SameOp","responses":{"200":{"description":"ok"}}}}}}}""",
            order: 3
        );
        var thirdCompRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Error,
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
            }
        ).Merge([thirdA, thirdB, thirdCompConflict]);
        await Assert.That(thirdCompRes.Succeeded).IsFalse();
        await Assert
            .That(
                thirdCompRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.ComponentConflict
                )
            )
            .IsTrue();

        // True post-prefix OEM1104 collision: alpha + "sub_SameOp" vs alpha_sub + "SameOp" -> both "alpha_sub_SameOp".
        var postPrefixA = SampleDocuments.FromJson(
            "alpha",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"get":{"operationId":"sub_SameOp","responses":{"200":{"description":"ok"}}}}}}""",
            order: 1
        );
        var postPrefixB = SampleDocuments.FromJson(
            "alpha_sub",
            DocumentKindNames.OpenApi,
            """{"openapi":"3.2.0","info":{"title":"b","version":"1.0.0"},"paths":{"/b":{"get":{"operationId":"SameOp","responses":{"200":{"description":"ok"}}}}}}""",
            order: 2
        );
        var postPrefixRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
            }
        ).Merge([postPrefixA, postPrefixB]);
        await Assert.That(postPrefixRes.Succeeded).IsFalse();
        var opCollision = postPrefixRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.OperationIdConflict
        );
        await Assert.That(opCollision.SourceA).IsEqualTo("alpha");
        await Assert.That(opCollision.SourceB).IsEqualTo("alpha_sub");
    }

    [Test]
    public async Task Round20_prefix_amplification_cyclic_seed_and_pointer_bounds()
    {
        // Q-S1: MergeCyclicScc Step 1 seedClone (site 3) RewriteBudget overflow -> single OEM1008,
        // no later OEM1103, and remaining stages on the overflowing document are skipped.
        var seedA = SampleDocuments.FromJson(
            "a",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "a", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Base": { "type": "string" },
                  "C1": { "type": "object", "properties": { "c2": { "$ref": "#/components/schemas/C2" } } },
                  "C2": { "type": "object", "properties": { "c1": { "$ref": "#/components/schemas/C1" } } }
                },
                "securitySchemes": {
                  "ZLater": { "type": "http", "scheme": "basic" }
                }
              }
            }
            """,
            order: 0
        );
        var seedB = SampleDocuments.FromJson(
            "very-long-prefix-for-cyclic-seed-service-beta",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1.0.0" },
              "security": [{ "api": [] }],
              "paths": {
                "/p": {
                  "get": {
                    "operationId": "GetP",
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Base": { "type": "integer" },
                  "C1": {
                    "type": "object",
                    "properties": {
                      "c2": { "$ref": "#/components/schemas/C2" },
                      "b1": { "$ref": "#/components/schemas/Base" },
                      "b2": { "$ref": "#/components/schemas/Base" },
                      "b3": { "$ref": "#/components/schemas/Base" },
                      "b4": { "$ref": "#/components/schemas/Base" },
                      "b5": { "$ref": "#/components/schemas/Base" },
                      "b6": { "$ref": "#/components/schemas/Base" }
                    }
                  },
                  "C2": { "type": "object", "properties": { "c1": { "$ref": "#/components/schemas/C1" } } }
                },
                "securitySchemes": {
                  "ZLater": { "type": "http", "scheme": "bearer" }
                }
              }
            }
            """,
            order: 1
        );
        var seedOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            OnSchemaConflict = SchemaConflictPolicy.Prefix,
            MaxDocumentBytes = 240,
        };
        var seedRes = new MergeEngine(seedOpts).Merge([seedA, seedB]);
        await Assert.That(seedRes.Succeeded).IsFalse();
        var seedLarge = seedRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.DocumentTooLarge)
            .ToArray();
        await Assert.That(seedLarge.Length).IsEqualTo(1);
        await Assert.That(seedLarge[0].Location).IsEqualTo("/");
        await Assert
            .That(
                seedRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.SecuritySchemeConflict
                )
            )
            .IsFalse();
        var directSeedDiags = new List<MergeDiagnostic>();
        var directSeedMerged = OpenApi.OpenApiMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "a",
                    Kind = DocumentKindNames.OpenApi,
                    OpenApi = (JsonObject)JsonTree.Clone(seedA.Document)!,
                    MountPrefix = "/a",
                    Destination = "a",
                },
                new NormalizedDocument
                {
                    ServiceId = "very-long-prefix-for-cyclic-seed-service-beta",
                    Kind = DocumentKindNames.OpenApi,
                    OpenApi = (JsonObject)JsonTree.Clone(seedB.Document)!,
                    MountPrefix = "/very-long-prefix-for-cyclic-seed-service-beta",
                    Destination = "very-long-prefix-for-cyclic-seed-service-beta",
                },
            ],
            seedOpts,
            directSeedDiags
        );
        await Assert
            .That(
                directSeedMerged!["paths"]!
                    .AsObject()
                    .ContainsKey("/very-long-prefix-for-cyclic-seed-service-beta/p")
            )
            .IsFalse();

        // S2: Prefix amplification via unreferenced conflicting schemas, webhooks, paths, and operationIds -> OEM1008.
        var longSvc = new string('s', 60);
        var unrefSchemasA = new JsonObject();
        var unrefSchemasB = new JsonObject();
        for (var i = 0; i < 6; i++)
        {
            var k = "U" + i.ToString(CultureInfo.InvariantCulture);
            unrefSchemasA[k] = new JsonObject { ["type"] = "string" };
            unrefSchemasB[k] = new JsonObject { ["type"] = "integer" };
        }

        var unrefSchemaRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 200,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = DocumentKindNames.OpenApi,
                Order = 0,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject { ["schemas"] = unrefSchemasA },
                },
            },
            new MergeInput
            {
                ServiceId = longSvc,
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject { ["schemas"] = unrefSchemasB },
                },
            },
        ]);
        await Assert.That(unrefSchemaRes.Succeeded).IsFalse();
        await Assert
            .That(
                unrefSchemaRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        var webhooksObj = new JsonObject();
        for (var i = 0; i < 6; i++)
        {
            webhooksObj["w" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject
            {
                ["post"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var webhookAmpRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 200,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = longSvc,
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "w", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["webhooks"] = webhooksObj,
                },
            },
        ]);
        await Assert.That(webhookAmpRes.Succeeded).IsFalse();
        await Assert
            .That(
                webhookAmpRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        var pathsObj = new JsonObject();
        for (var i = 0; i < 6; i++)
        {
            pathsObj["/p" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var pathAmpRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 200,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = longSvc,
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/" + longSvc,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "p", ["version"] = "1.0.0" },
                    ["paths"] = pathsObj,
                },
            },
        ]);
        await Assert.That(pathAmpRes.Succeeded).IsFalse();
        await Assert
            .That(
                pathAmpRes.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        var opPathsObj = new JsonObject();
        for (var i = 0; i < 6; i++)
        {
            opPathsObj["/o" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "Op" + i.ToString(CultureInfo.InvariantCulture),
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var opAmpRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
                MaxDocumentBytes = 200,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = longSvc,
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "o", ["version"] = "1.0.0" },
                    ["paths"] = opPathsObj,
                },
            },
        ]);
        await Assert.That(opAmpRes.Succeeded).IsFalse();
        await Assert
            .That(
                opAmpRes.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        // Q-S2: PrefixPathsAndStamp (method + additionalOperations) and MergeWebhooks bound Location <= 259.
        var ctrlPath = "/" + new string('\n', 80);
        var ctrlPathDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject
            {
                [ctrlPath] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["responses"] = new JsonObject
                        {
                            ["200"] = new JsonObject { ["description"] = "ok" },
                        },
                    },
                    ["additionalOperations"] = new JsonObject
                    {
                        ["COPY"] = new JsonObject
                        {
                            ["responses"] = new JsonObject
                            {
                                ["200"] = new JsonObject { ["description"] = "ok" },
                            },
                        },
                    },
                },
            },
            ["webhooks"] = new JsonObject
            {
                [new string('\n', 80)] = new JsonObject
                {
                    ["post"] = new JsonObject
                    {
                        ["responses"] = new JsonObject
                        {
                            ["200"] = new JsonObject { ["description"] = "ok" },
                        },
                    },
                },
            },
        };
        var ctrlRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Order = 0,
                Document = (JsonObject)JsonTree.Clone(ctrlPathDoc)!,
            },
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Order = 1,
                Document = (JsonObject)JsonTree.Clone(ctrlPathDoc)!,
            },
        ]);
        await Assert.That(ctrlRes.Succeeded).IsFalse();
        var dupPathDiags = ctrlRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.DuplicatePathMethod)
            .ToArray();
        await Assert.That(dupPathDiags.Length).IsEqualTo(2);
        foreach (var d in dupPathDiags)
        {
            await Assert.That(d.Location.Length).IsLessThanOrEqualTo(259);
        }

        var webhookDiag = ctrlRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.WebhookConflict
        );
        await Assert.That(webhookDiag.Location.Length).IsLessThanOrEqualTo(259);
    }

    [Test]
    public async Task Round21_tags_routes_qualify_escape_and_diagnostic_bounds()
    {
        // B2: MergeTags parent stamping charges RewriteBudget -> OEM1008.
        var longTagSvc = new string('t', 60);
        var tagsArray = new JsonArray();
        for (var i = 0; i < 5; i++)
        {
            tagsArray.Add(
                new JsonObject { ["name"] = "tag" + i.ToString(CultureInfo.InvariantCulture) }
            );
        }

        var tagAmpRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 200,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = longTagSvc,
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "t", ["version"] = "1.0.0" },
                    ["tags"] = tagsArray,
                    ["paths"] = new JsonObject(),
                },
            },
        ]);
        await Assert.That(tagAmpRes.Succeeded).IsFalse();
        await Assert
            .That(
                tagAmpRes.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        // B3: RouteTableBuilder enforces MaxDocumentBytes on REST paths (with large Hosts/Destination) -> OEM1008.
        var restPaths = new JsonObject();
        for (var i = 0; i < 4; i++)
        {
            restPaths["/r" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var restRouteAmp = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 400,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "svc",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Destination = new string('d', 80),
                RouteHints = new RouteHints { Hosts = [new string('h', 80) + ".example"] },
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "r", ["version"] = "1.0.0" },
                    ["paths"] = restPaths,
                },
            },
        ]);
        await Assert.That(restRouteAmp.Succeeded).IsFalse();
        await Assert
            .That(
                restRouteAmp.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        // B3: RouteTableBuilder enforces MaxDocumentBytes on catalog mounts (with large Hosts/Destination) -> OEM1008.
        var catMountsAmp = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 400,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "svc",
                Kind = DocumentKindNames.OpenTransport,
                Destination = new string('d', 80),
                RouteHints = new RouteHints { Hosts = [new string('h', 80) + ".example"] },
                Document = StrictJsonParser.Parse(
                    """
                    {
                      "format": "1.0",
                      "info": { "title": "c", "version": "1.0.0" },
                      "types": [],
                      "services": [
                        {
                          "id": "svc-a",
                          "mount": "m1",
                          "hubs": [],
                          "operations": []
                        },
                        {
                          "id": "svc-b",
                          "mount": "m2",
                          "hubs": [],
                          "operations": []
                        },
                        {
                          "id": "svc-c",
                          "mount": "m3",
                          "hubs": [],
                          "operations": []
                        }
                      ]
                    }
                    """u8,
                    MergeOptions.Default,
                    "svc"
                ),
            },
        ]);
        await Assert.That(catMountsAmp.Succeeded).IsFalse();
        await Assert
            .That(
                catMountsAmp.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        // S1: Singleton & cyclic "{ServiceId}_*" component renames are charged (IsAlreadyUnderscorePrefixed removed),
        // and separator-only ServiceId ("---") does not overcharge.
        var longSvc = new string('p', 60);
        var underA = new JsonObject();
        var underB = new JsonObject();
        for (var i = 0; i < 5; i++)
        {
            var key = longSvc + "_S" + i.ToString(CultureInfo.InvariantCulture);
            underA[key] = new JsonObject { ["type"] = "string" };
            underB[key] = new JsonObject { ["type"] = "integer" };
        }

        var underSingleRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 200,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = DocumentKindNames.OpenApi,
                Order = 0,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject { ["schemas"] = underA },
                },
            },
            new MergeInput
            {
                ServiceId = longSvc,
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject { ["schemas"] = underB },
                },
            },
        ]);
        await Assert.That(underSingleRes.Succeeded).IsFalse();
        await Assert
            .That(
                underSingleRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        var cycKey1 = longSvc + "_C1";
        var cycKey2 = longSvc + "_C2";
        var underCycRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 100,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = DocumentKindNames.OpenApi,
                Order = 0,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            [cycKey1] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["c2"] = new JsonObject
                                    {
                                        ["$ref"] = "#/components/schemas/" + cycKey2,
                                    },
                                },
                            },
                            [cycKey2] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["c1"] = new JsonObject
                                    {
                                        ["$ref"] = "#/components/schemas/" + cycKey1,
                                    },
                                },
                            },
                        },
                    },
                },
            },
            new MergeInput
            {
                ServiceId = longSvc,
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            [cycKey1] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["c2"] = new JsonObject
                                    {
                                        ["$ref"] = "#/components/schemas/" + cycKey2,
                                    },
                                    ["extra"] = new JsonObject { ["type"] = "integer" },
                                },
                            },
                            [cycKey2] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["c1"] = new JsonObject
                                    {
                                        ["$ref"] = "#/components/schemas/" + cycKey1,
                                    },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(underCycRes.Succeeded).IsFalse();
        await Assert
            .That(
                underCycRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        var sepOnlyRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 20,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = DocumentKindNames.OpenApi,
                Order = 0,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            ["Item"] = new JsonObject { ["type"] = "string" },
                        },
                    },
                },
            },
            new MergeInput
            {
                ServiceId = new string('-', 30),
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            ["Item"] = new JsonObject { ["type"] = "integer" },
                        },
                    },
                },
            },
        ]);
        await Assert.That(sepOnlyRes.Succeeded).IsFalse();
        await Assert
            .That(
                sepOnlyRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsFalse();
        await Assert
            .That(
                sepOnlyRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.ComponentConflict)
            )
            .IsTrue();

        var validSimpleRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "clean",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/ok"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["operationId"] = "GetOk",
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(validSimpleRes.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(validSimpleRes.WriteOpenApiUtf8()))
            .IsTrue();

        // S2: 6x JavaScriptEncoder-escaped ServiceId amplification ('<' -> \u003C) triggers OEM1008.
        var escSvc = new string('<', 60);
        var escAmpRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 300,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = escSvc,
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "e", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/p"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(escAmpRes.Succeeded).IsFalse();
        await Assert
            .That(
                escAmpRes.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        // S3: Huge ServiceId is bounded <= 259 in both MergeDiagnostic.SourceA and MergeReport.ToJson().
        var hugeSvc = new string('\n', 500) + new string('x', 500);
        var hugeSvcRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = hugeSvc,
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.0.0",
                    ["info"] = new JsonObject { ["title"] = "h", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                },
            },
        ]);
        await Assert.That(hugeSvcRes.Succeeded).IsFalse();
        var hugeDiag = hugeSvcRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.VersionFloor
        );
        await Assert.That(hugeDiag.SourceA!.Length).IsLessThanOrEqualTo(259);
        var reportJson = hugeSvcRes.Report.ToJson();
        var jsonSourceA = reportJson["diagnostics"]![0]!["sourceA"]!.GetValue<string>();
        await Assert.That(jsonSourceA.Length).IsLessThanOrEqualTo(259);
        await Assert.That(jsonSourceA.Contains('\n', StringComparison.Ordinal)).IsFalse();

        // S4: Post-escape Location <= 259 on 80+ \u202e/\n chars across component keys, tags, root extensions, catalog keys.
        var evilKey = new string('\u202e', 80);
        var evilBoundsA = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Order = 0,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                ["tags"] = new JsonArray(
                    new JsonObject { ["name"] = evilKey, ["description"] = "one" }
                ),
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject
                {
                    ["schemas"] = new JsonObject
                    {
                        [evilKey] = new JsonObject { ["type"] = "string" },
                    },
                },
                ["x-" + evilKey] = "v1",
            },
        };
        var evilBoundsB = new MergeInput
        {
            ServiceId = "beta",
            Kind = DocumentKindNames.OpenApi,
            Order = 1,
            Document = new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                ["tags"] = new JsonArray(
                    new JsonObject { ["name"] = evilKey, ["description"] = "two" }
                ),
                ["paths"] = new JsonObject(),
                ["x-" + evilKey] = "v2",
            },
        };
        var evilBoundsRes = new MergeEngine(SampleDocuments.Options()).Merge([
            evilBoundsA,
            evilBoundsB,
        ]);
        await Assert.That(evilBoundsRes.Succeeded).IsFalse();
        foreach (var d in evilBoundsRes.Report.Diagnostics)
        {
            await Assert.That(d.Location.Length).IsLessThanOrEqualTo(259);
            await Assert.That(d.Location.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        }

        var evilCatKeyRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "cat",
                Kind = DocumentKindNames.OpenTransport,
                Document = new JsonObject
                {
                    ["format"] = "1.0",
                    ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0.0" },
                    ["types"] = new JsonArray(),
                    ["services"] = new JsonArray(),
                    [evilKey] = 1,
                },
            },
        ]);
        await Assert.That(evilCatKeyRes.Succeeded).IsFalse();
        foreach (var d in evilCatKeyRes.Report.Diagnostics)
        {
            await Assert.That(d.Location.Length).IsLessThanOrEqualTo(259);
            await Assert.That(d.Location.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        }
    }

    [Test]
    public async Task Round22_route_overhead_cache_delta_pointer_escapes_and_unified_budget()
    {
        // B1: Repeated empty-string Hosts on REST paths and catalog mounts charge per-host + base overhead -> OEM1008.
        var emptyHosts = Enumerable.Repeat("", 60).ToArray();
        var b1Rest = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 500,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                RouteHints = new RouteHints { Hosts = emptyHosts },
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/a"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(b1Rest.Succeeded).IsFalse();
        await Assert
            .That(b1Rest.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge))
            .IsEqualTo(1);

        var b1Cat = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 500,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenTransport,
                RouteHints = new RouteHints { Hosts = emptyHosts },
                Document = StrictJsonParser.Parse(
                    """
                    {
                      "format": "1.0",
                      "info": { "title": "c", "version": "1.0.0" },
                      "types": [],
                      "services": [
                        { "id": "svc-a", "mount": "m1", "hubs": [], "operations": [] }
                      ]
                    }
                    """u8,
                    MergeOptions.Default,
                    "s"
                ),
            },
        ]);
        await Assert.That(b1Cat.Succeeded).IsFalse();
        await Assert
            .That(b1Cat.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge))
            .IsEqualTo(1);

        // B2: CacheDelta double-clamping cancellation (K=200 full cancellation & K=170 partial clamping -> OEM1008).
        foreach (var (keyLen, svcLen, refCount) in new[] { (200, 20, 12), (170, 30, 10) })
        {
            var baseKey = new string('a', keyLen);
            var svcB = new string('b', svcLen);
            var refProps = new JsonObject();
            for (var i = 0; i < refCount; i++)
            {
                refProps["r" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject
                {
                    ["$ref"] = "#/components/schemas/" + baseKey,
                };
            }

            var b2Res = new MergeEngine(
                new MergeOptions
                {
                    Title = "t",
                    Version = "1.0.0",
                    OnSchemaConflict = SchemaConflictPolicy.Prefix,
                    MaxDocumentBytes = 200,
                }
            ).Merge([
                new MergeInput
                {
                    ServiceId = "a",
                    Kind = DocumentKindNames.OpenApi,
                    Order = 0,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = new JsonObject
                        {
                            ["schemas"] = new JsonObject
                            {
                                [baseKey] = new JsonObject { ["type"] = "string" },
                            },
                        },
                    },
                },
                new MergeInput
                {
                    ServiceId = svcB,
                    Kind = DocumentKindNames.OpenApi,
                    Order = 1,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject(),
                        ["components"] = new JsonObject
                        {
                            ["schemas"] = new JsonObject
                            {
                                [baseKey] = new JsonObject { ["type"] = "integer" },
                                ["Holder"] = new JsonObject
                                {
                                    ["type"] = "object",
                                    ["properties"] = refProps,
                                },
                            },
                        },
                    },
                },
            ]);
            await Assert.That(b2Res.Succeeded).IsFalse();
            await Assert
                .That(
                    b2Res.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
                )
                .IsEqualTo(1);
        }

        // Q-S2/N3: PathPointer and FormatPath never split \uXXXX or ~0/~1 mid-sequence.
        var prefix253 = "/" + new string('p', 251) + "/";
        var ptrBidi = new JsonTree.PathPointer(null, prefix253, "\u202eabc").Format();
        await Assert.That(ptrBidi.Length).IsLessThanOrEqualTo(259);
        await Assert.That(ptrBidi.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        var ptrBidiBody = ptrBidi[..^3];
        await Assert.That(ptrBidiBody.Contains("\\u", StringComparison.Ordinal)).IsFalse();
        await Assert.That(ptrBidiBody.EndsWith('\\', StringComparison.Ordinal)).IsFalse();

        var prefix255 = "/" + new string('p', 253) + "/";
        var ptrTilde = new JsonTree.PathPointer(null, prefix255, "~abc").Format();
        await Assert.That(ptrTilde.Length).IsLessThanOrEqualTo(259);
        await Assert.That(ptrTilde.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(ptrTilde[..^3].EndsWith('~', StringComparison.Ordinal)).IsFalse();

        var pathBidi = new List<(string? Key, int Index)>
        {
            (new string('a', 60), -1),
            (new string('b', 60), -1),
            (new string('c', 60), -1),
            (new string('d', 60), -1),
            (new string('e', 8), -1),
            ("\u202eabc", -1),
        };
        var fmtBidi = DiagnosticText.FormatPath(pathBidi);
        await Assert.That(fmtBidi.Length).IsLessThanOrEqualTo(259);
        await Assert.That(fmtBidi.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(fmtBidi[..^3].Contains("\\u", StringComparison.Ordinal)).IsFalse();

        var pathTilde = new List<(string? Key, int Index)>
        {
            (new string('a', 60), -1),
            (new string('b', 60), -1),
            (new string('c', 60), -1),
            (new string('d', 60), -1),
            (new string('e', 10), -1),
            ("~abc", -1),
        };
        var fmtTilde = DiagnosticText.FormatPath(pathTilde);
        await Assert.That(fmtTilde.Length).IsLessThanOrEqualTo(259);
        await Assert.That(fmtTilde.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(fmtTilde[..^3].EndsWith('~', StringComparison.Ordinal)).IsFalse();

        // N4: Unified SecurityPush + RewriteBudget envelope prevents 2 * maxDocBytes.
        // Security push across 2 ops = ~160B (<= 260 alone); 2 tags with 40-char svcId = ~120B (<= 260 alone);
        // combined = ~280B > 260B -> single OEM1008.
        var unifiedSvc = new string('u', 40);
        var unifiedRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 260,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = unifiedSvc,
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "u", ["version"] = "1.0.0" },
                    ["security"] = new JsonArray(new JsonObject { ["api"] = new JsonArray() }),
                    ["tags"] = new JsonArray(
                        new JsonObject { ["name"] = "t1" },
                        new JsonObject { ["name"] = "t2" },
                        new JsonObject { ["name"] = "t3" }
                    ),
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["pathItems"] = new JsonObject
                        {
                            ["P1"] = new JsonObject
                            {
                                ["get"] = new JsonObject
                                {
                                    ["operationId"] = "Op1",
                                    ["responses"] = new JsonObject
                                    {
                                        ["200"] = new JsonObject { ["description"] = "ok" },
                                    },
                                },
                            },
                            ["P2"] = new JsonObject
                            {
                                ["get"] = new JsonObject
                                {
                                    ["operationId"] = "Op2",
                                    ["responses"] = new JsonObject
                                    {
                                        ["200"] = new JsonObject { ["description"] = "ok" },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(unifiedRes.Succeeded).IsFalse();
        await Assert
            .That(
                unifiedRes.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);
    }

    // R23 Security Should #1, Security Should #4, Security Nit #1:
    // - RouteTableBuilder charges exact catalog mount bases (153/146/158), saturating timeouts, and REST
    //   methods/operationId/roles.
    // - OpenApiMerger charges empty {} operation expansion in PrepareSecurityPush/ExceedsSecurityPushBudget
    //   (12 + 4*depth) and PrefixPathsAndStamp (45/49 + escapedServiceIdBytes).
    // - RecordRename avoids double-charging RewriteBudget for componentOps already rewritten by RefRewriter.
    [Test]
    public async Task Round23_route_table_exact_budget_empty_op_expansion_and_record_rename_no_double_charge()
    {
        // S1a: Catalog mount base shortfall (1 service -> webtransport + websocket mounts: 314 > 290).
        var mountShortfall = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 290,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenTransport,
                Document = StrictJsonParser.Parse(
                    """
                    {
                      "format": "1.0",
                      "info": { "title": "c", "version": "1.0.0" },
                      "types": [],
                      "services": [
                        { "id": "svc-a", "mount": "m1", "hubs": [], "operations": [] }
                      ]
                    }
                    """u8,
                    MergeOptions.Default,
                    "s"
                ),
            },
        ]);
        await Assert.That(mountShortfall.Succeeded).IsFalse();
        await Assert
            .That(
                mountShortfall.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        // S1b: REST timeouts amplification (100 empty-op routes with max timeouts: old 12590 <= 13000, new 25490 > 13000).
        var timeoutPaths = new JsonObject();
        for (var i = 0; i < 100; i++)
        {
            timeoutPaths["/p" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject();
        }

        var timeoutRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 13_000,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenApi,
                RouteHints = new RouteHints
                {
                    RequestMicroseconds = RouteHints.MAX_TIMEOUT_MICROSECONDS,
                    IdleMicroseconds = RouteHints.MAX_TIMEOUT_MICROSECONDS,
                },
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                    ["paths"] = timeoutPaths,
                },
            },
        ]);
        await Assert.That(timeoutRes.Succeeded).IsFalse();
        await Assert
            .That(
                timeoutRes.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        // S1c: REST methods, operationId, and deduplicated roles are folded into RouteTableBuilder's budget.
        var restFieldsRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 250,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/a"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["operationId"] = new string('o', 100),
                                ["x-roles"] = new JsonArray(
                                    new string('r', 100),
                                    new string('r', 100)
                                ),
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(restFieldsRes.Succeeded).IsFalse();
        await Assert
            .That(
                restFieldsRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        // S4a: Deep empty callback {} operations (61 hops + 100 empty additionalOperations at depth 249):
        // old header 14 + 2*249 = 512 -> 51400 <= 75000; new empty header 12 + 4*249 = 1008 -> 101000 > 75000.
        var leafAdditional = new JsonObject();
        for (var i = 0; i < 100; i++)
        {
            leafAdditional["M" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject();
        }

        var currentPathItem = new JsonObject { ["additionalOperations"] = leafAdditional };
        for (var hop = 0; hop < 61; hop++)
        {
            currentPathItem = new JsonObject
            {
                ["post"] = new JsonObject
                {
                    ["security"] = new JsonArray(),
                    ["callbacks"] = new JsonObject
                    {
                        ["c"] = new JsonObject { ["{$request.body#/u}"] = currentPathItem },
                    },
                },
            };
        }

        var deepEmptySecRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 75_000,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                    ["security"] = new JsonArray(),
                    ["paths"] = new JsonObject { ["/p"] = currentPathItem },
                },
            },
        ]);
        await Assert.That(deepEmptySecRes.Succeeded).IsFalse();
        await Assert
            .That(
                deepEmptySecRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge && d.Location == "/security"
                )
            )
            .IsEqualTo(1);

        // S4b: PrefixPathsAndStamp charges 49 + escapedServiceIdBytes for empty additionalOperations
        // (100 empty additionalOperations: old 4242 <= 4600, new 5042 > 4600).
        var stampAdditional = new JsonObject();
        for (var i = 0; i < 100; i++)
        {
            stampAdditional["M" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject();
        }

        var emptyStampRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 4_600,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenApi,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/p"] = new JsonObject { ["additionalOperations"] = stampAdditional },
                    },
                },
            },
        ]);
        await Assert.That(emptyStampRes.Succeeded).IsFalse();
        await Assert
            .That(
                emptyStampRes.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsEqualTo(1);

        // N1: RecordRename does not double-charge RewriteBudget for componentOps already rewritten by RefRewriter
        // (MaxDocumentBytes = 1350, 10 components.pathItems: actual 1336 <= 1350; old double-charge 1516 > 1350).
        var compPathItems = new JsonObject();
        for (var i = 0; i < 10; i++)
        {
            compPathItems["P" + i.ToString(CultureInfo.InvariantCulture)] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject { ["description"] = "ok" },
                    },
                },
            };
        }

        var noDoubleChargeRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
                MaxDocumentBytes = 1_350,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Order = 0,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            ["S"] = new JsonObject { ["type"] = "string" },
                        },
                    },
                },
            },
            new MergeInput
            {
                ServiceId = "long-svc-b-prefix",
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["security"] = new JsonArray(
                        new JsonObject { ["$ref"] = "#/components/schemas/S" }
                    ),
                    ["paths"] = new JsonObject(),
                    ["components"] = new JsonObject
                    {
                        ["schemas"] = new JsonObject
                        {
                            ["S"] = new JsonObject { ["type"] = "integer" },
                        },
                        ["pathItems"] = compPathItems,
                    },
                },
            },
        ]);
        await Assert.That(noDoubleChargeRes.Succeeded).IsTrue();
        await Assert
            .That(
                noDoubleChargeRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.DocumentTooLarge
                )
            )
            .IsFalse();
    }

    // R24 Security Nit #2 & Nit #3:
    // - RouteTableBuilder charges +2 bytes on the first route for `"routes": []` -> `"routes": [\n    {...}\n  ]`.
    // - OpenApiMerger.CombinePath treats slash-only prefixes ("//", "///") identically to "/".
    [Test]
    public async Task Round24_route_table_first_route_array_expansion_and_slash_only_mount_prefix()
    {
        // N2a: 1-catalog / 1-mount ("m1", ServiceId="s"): websocket GET is 4 bytes shorter than
        // CONNECT, so 153+146 + first-route 2 + service/destination/path bytes = 314 > 312 -> OEM1008.
        var catAt316 = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 312,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenTransport,
                Document = StrictJsonParser.Parse(
                    """
                    {
                      "format": "1.0",
                      "info": { "title": "c", "version": "1.0.0" },
                      "types": [],
                      "services": [
                        { "id": "svc-a", "mount": "m1", "hubs": [], "operations": [] }
                      ]
                    }
                    """u8,
                    MergeOptions.Default,
                    "s"
                ),
            },
        ]);
        await Assert.That(catAt316.Succeeded).IsFalse();
        await Assert
            .That(
                catAt316.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        // N2b: Single empty REST path "/a" (ServiceId="s", MountPrefix="/"): 120+1+1+2+2 = 126 > 124 -> OEM1008.
        var restAt124 = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                MaxDocumentBytes = 124,
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "s",
                Kind = DocumentKindNames.OpenApi,
                MountPrefix = "/",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject { ["/a"] = new JsonObject() },
                },
            },
        ]);
        await Assert.That(restAt124.Succeeded).IsFalse();
        await Assert
            .That(
                restAt124.Report.Diagnostics.Count(static d => d.Code == OemCodes.DocumentTooLarge)
            )
            .IsEqualTo(1);

        // N3: Slash-only prefixes ("//", "///") normalize to "/" and collide with "/" via OEM1101.
        foreach (var slashPrefix in new[] { "//", "///" })
        {
            var singleSlash = new MergeEngine(SampleDocuments.Options()).Merge([
                new MergeInput
                {
                    ServiceId = "s",
                    Kind = DocumentKindNames.OpenApi,
                    MountPrefix = slashPrefix,
                    Document = new JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new JsonObject { ["title"] = "s", ["version"] = "1.0.0" },
                        ["paths"] = new JsonObject
                        {
                            ["/users"] = new JsonObject
                            {
                                ["get"] = new JsonObject
                                {
                                    ["responses"] = new JsonObject
                                    {
                                        ["200"] = new JsonObject { ["description"] = "ok" },
                                    },
                                },
                            },
                        },
                    },
                },
            ]);
            await Assert.That(singleSlash.Succeeded).IsTrue();
            var mergedPaths = singleSlash.OpenApi!["paths"]!.AsObject();
            await Assert.That(mergedPaths.ContainsKey("/users")).IsTrue();
            await Assert.That(mergedPaths.ContainsKey("//users")).IsFalse();
        }

        var collideRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = DocumentKindNames.OpenApi,
                Order = 0,
                MountPrefix = "/",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/users"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
            new MergeInput
            {
                ServiceId = "b",
                Kind = DocumentKindNames.OpenApi,
                Order = 1,
                MountPrefix = "//",
                Document = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0.0" },
                    ["paths"] = new JsonObject
                    {
                        ["/users"] = new JsonObject
                        {
                            ["get"] = new JsonObject
                            {
                                ["responses"] = new JsonObject
                                {
                                    ["200"] = new JsonObject { ["description"] = "ok" },
                                },
                            },
                        },
                    },
                },
            },
        ]);
        await Assert.That(collideRes.Succeeded).IsFalse();
        await Assert
            .That(
                collideRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.DuplicatePathMethod
                )
            )
            .IsTrue();
    }

    private sealed class ThrowingOpenApiIntConverter
        : System.Text.Json.Serialization.JsonConverter<int>
    {
        public override int Read(
            ref System.Text.Json.Utf8JsonReader reader,
            Type typeToConvert,
            System.Text.Json.JsonSerializerOptions options
        ) => throw new NotSupportedException();

        public override void Write(
            System.Text.Json.Utf8JsonWriter writer,
            int value,
            System.Text.Json.JsonSerializerOptions options
        ) => throw new InvalidOperationException("Custom converter Write must not be called.");
    }

    private static MergeResult Merge(MergeInput input) =>
        new MergeEngine(SampleDocuments.Options()).Merge([input]);

    private static MergeInput Document(
        string openapi = "\"3.2.0\"",
        string tags = "[]",
        string operationId = "\"GetItems\"",
        string? hint = null
    )
    {
        var hintMember = hint is null ? "" : ", \"x-openendpoints-route\": " + hint;
        return SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            $$"""
            {
              "openapi": {{openapi}},
              "info": { "title": "orders", "version": "1.0.0" },
              "tags": {{tags}},
              "paths": {
                "/items": {
                  "get": {
                    "operationId": {{operationId}},
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
              {{hintMember}}
            }
            """
        );
    }
}
