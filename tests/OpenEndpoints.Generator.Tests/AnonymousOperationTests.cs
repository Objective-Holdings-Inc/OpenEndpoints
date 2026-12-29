// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// The anonymous-operation marker (spec catalog.md OT-CAT-120, C32): the emitter writes
/// <c>security: { "roles": null }</c> on an operation the contract marks with <c>IsAnonymous</c>
/// and on nothing else, refuses at generation time what OT-CAT-120 refuses (<c>OE0035</c>,
/// <c>OE0036</c>), and enforces OpenEndpoints' fail-closed restriction refusing
/// <c>IsAnonymous => true</c> under non-empty effective <c>Roles</c> (<c>OE0037</c>).
/// </summary>
public sealed class AnonymousOperationTests
{
    private const string AppRoles = "public enum AppRoles { User }";

    private const string Anonymous = "public static bool IsAnonymous => true;";

    private const string RestTransports = """["rest", "websocket", "webtransport"]""";

    // A second, unmarked operation of the same hub: the marker is per operation.
    private const string PlainOperation = """
        public sealed class PlainOperation : IHubOperation<Message, Message>
        {
            public static string Name => "Plain";
            public static string Pattern => "plain";
            public static OperationShapes Shape => OperationShapes.Unary;
            public static EndpointMethods Method => EndpointMethods.Post;
            public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }
        """;

    private static readonly string AnonymousPlainOperation = PlainOperation.Replace(
        "Problems => [];",
        "Problems => [];\n    " + Anonymous,
        StringComparison.Ordinal
    );

    [Test]
    public async Task A_marked_operation_carries_security_anonymous_true_and_an_unmarked_one_nothing()
    {
        var operations = await EmitOperations(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                chatMembers: Anonymous,
                extraOps: PlainOperation
            )
        );

        var chat = operations.Single(static o => (string?)o["name"] == "Chat");
        await Assert.That(chat["security"]!.ToJsonString()).IsEqualTo("""{"roles":null}""");
        var plain = operations.Single(static o => (string?)o["name"] == "Plain");
        await Assert.That(plain.ContainsKey("security")).IsFalse();
    }

    [Test]
    public async Task Anonymity_is_never_inferred_from_null_roles_or_a_false_marker()
    {
        var unmarked = await EmitOperations(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                serviceRoles: "null",
                hubRoles: "null"
            )
        );
        await Assert.That(unmarked.Any(static o => o.ContainsKey("security"))).IsFalse();

        var marked = await EmitOperations(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                chatMembers: "public static bool IsAnonymous => false;"
            )
        );
        await Assert.That(marked.Any(static o => o.ContainsKey("security"))).IsFalse();
    }

    [Test]
    public async Task Roles_lifted_with_an_empty_hub_array_allow_the_marker_under_a_gated_service()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                extraTypes: AppRoles,
                serviceRoles: "[AppRoles.User]",
                hubRoles: "[]",
                chatMembers: Anonymous
            )
        );

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        var service = JsonNode.Parse(json!)!["services"]![0]!;
        await Assert.That(service["security"]!.ToJsonString()).IsEqualTo("""{"roles":["User"]}""");
        var hub = service["hubs"]![0]!;
        await Assert.That(hub["security"]!.ToJsonString()).IsEqualTo("""{"roles":[]}""");
        await Assert
            .That(hub["operations"]![0]!["security"]!.ToJsonString())
            .IsEqualTo("""{"roles":null}""");
    }

    [Test]
    public async Task Emitted_roles_are_sorted_in_ascending_utf8_byte_order()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                extraTypes: "public enum AppRoles { User, Admin }",
                serviceRoles: "[AppRoles.User, AppRoles.Admin]",
                hubRoles: "[AppRoles.User, AppRoles.Admin]"
            )
        );

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        var findings = new OpenTransport.Validation.CatalogChecker().Check(json!);
        await Assert
            .That(
                string.Join(
                    "\n",
                    findings.Select(static f => f.Code + " " + f.Path + " " + f.Message)
                )
            )
            .IsEqualTo(string.Empty);

        var service = JsonNode.Parse(json!)!["services"]![0]!;
        await Assert
            .That(service["security"]!.ToJsonString())
            .IsEqualTo("""{"roles":["Admin","User"]}""");
        var hub = service["hubs"]![0]!;
        await Assert
            .That(hub["security"]!.ToJsonString())
            .IsEqualTo("""{"roles":["Admin","User"]}""");
    }

    [Test]
    public async Task A_push_marked_anonymous_is_OE0035_and_no_catalog_is_written()
    {
        var ids = await Refused(
            Snippets.ChatHub(shape: "OperationShapes.Push", chatMembers: Anonymous)
        );

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0035" });
    }

    [Test]
    public async Task The_push_message_names_the_operation_and_the_rule()
    {
        var (_, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(shape: "OperationShapes.Push", chatMembers: Anonymous)
        );

        await Assert
            .That(
                diagnostics
                    .Single(static d => d.Id == "OE0035")
                    .GetMessage(CultureInfo.InvariantCulture)
            )
            .IsEqualTo(
                "anonymous-on-push: 'ChatOperation' is a push operation and cannot be anonymous; OT-CAT-120: the server calls a push and no client does"
            );
    }

    [Test]
    public async Task An_operation_of_a_record_hub_marked_anonymous_is_OE0036()
    {
        var ids = await Refused(Snippets.RecordHub(openMembers: Anonymous));

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0036" });
    }

    [Test]
    public async Task A_push_of_a_record_hub_marked_anonymous_reports_both_codes()
    {
        var pushOperation = """
            public sealed class PingOperation : IHubOperation<NotePatch, Note>
            {
                public static string Name => "Ping";
                public static string Pattern => "ping";
                public static OperationShapes Shape => OperationShapes.Push;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static bool IsAnonymous => true;
            }
            """;

        var ids = await Refused(Snippets.RecordHub(extraOps: pushOperation));

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0035", "OE0036" });
    }

    [Test]
    [Arguments("[AppRoles.User]", "null")]
    [Arguments("null", "[AppRoles.User]")]
    [Arguments("[AppRoles.User]", "[AppRoles.User]")]
    public async Task An_anonymous_operation_with_effective_roles_is_OE0037(
        string serviceRoles,
        string hubRoles
    )
    {
        var source = Snippets.ChatHub(
            shape: "OperationShapes.Unary",
            transports: RestTransports,
            extraTypes: AppRoles,
            serviceRoles: serviceRoles,
            hubRoles: hubRoles,
            chatMembers: Anonymous
        );

        await Assert.That(await Refused(source)).IsEquivalentTo(new[] { "OE0037" });
        var (_, diagnostics, _) = CompilationHost.ComposeCatalog(source);
        await Assert
            .That(
                diagnostics
                    .Single(static d => d.Id == "OE0037")
                    .GetMessage(CultureInfo.InvariantCulture)
            )
            .IsEqualTo(
                "anonymous-with-roles: 'ChatOperation' is anonymous but its effective Roles are [User]; OpenEndpoints refuses IsAnonymous => true under non-empty effective Roles, so the Roles of the hub (else of the service) must be null or empty"
            );
    }

    // Spec refusal case anonymous-on-record.other-operation: not the Open operation, a plain
    // unary operation of the record hub.
    [Test]
    public async Task A_plain_operation_of_a_record_hub_marked_anonymous_is_OE0036()
    {
        var other = """
            public sealed class ListOperation : IHubOperation<NotePatch, Note>
            {
                public static string Name => "List";
                public static string Pattern => "list";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static bool IsAnonymous => true;
            }
            """;

        var ids = await Refused(Snippets.RecordHub(extraOps: other));

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0036" });
    }

    // OpenEndpoints fail-closed restriction (OE0037): every anonymous operation under a non-empty
    // role gate is refused, each at its own location.
    [Test]
    public async Task Every_anonymous_operation_under_a_role_gate_is_OE0037_at_its_own_location()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                extraTypes: AppRoles,
                serviceRoles: "[AppRoles.User]",
                chatMembers: Anonymous,
                extraOps: AnonymousPlainOperation
            )
        );

        await Assert.That(json).IsNull();
        var refused = diagnostics.Where(static d => d.Id == "OE0037").ToArray();
        await Assert.That(refused.Length).IsEqualTo(2);
        await Assert
            .That(refused.Select(static d => d.Location.SourceSpan.Start).Distinct().Count())
            .IsEqualTo(2);
    }

    // The marker is read from the operation type's own constant property only: an inherited
    // member or an explicit interface implementation would make the catalog disagree with
    // `T.IsAnonymous`, so each is OE0031 (the spec: nobody resolves an inheritance to learn who
    // may call an operation).
    [Test]
    public async Task A_marker_inherited_from_a_base_class_is_OE0031_and_no_catalog_is_written()
    {
        var inherited = """
            public sealed class InheritedOperation : AnonymousBase, IHubOperation<Message, Message>
            {
                public static string Name => "Inherited";
                public static string Pattern => "inherited";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            }
            """;

        var ids = await Refused(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                extraTypes: "public abstract class AnonymousBase { public static bool IsAnonymous => true; }",
                extraOps: inherited
            )
        );

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0031" });
    }

    // A member named IsAnonymous that cannot be the marker (a field, a constant, an instance
    // member, a method) would read as true in C# while the catalog said nothing: each is OE0031.
    [Test]
    [Arguments("public const bool IsAnonymous = true;")]
    [Arguments("public bool IsAnonymous => true;")]
    [Arguments("public static bool IsAnonymous() => true;")]
    public async Task An_own_member_named_IsAnonymous_that_is_not_a_static_property_is_OE0031(
        string member
    )
    {
        var ids = await Refused(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                chatMembers: member
            )
        );

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0031" });
    }

    [Test]
    [Arguments("public const bool IsAnonymous = true;")]
    [Arguments("public bool IsAnonymous => true;")]
    [Arguments("public static bool IsAnonymous() => true;")]
    public async Task A_base_class_member_named_IsAnonymous_that_is_not_a_static_property_is_OE0031(
        string member
    )
    {
        var derived = """
            public sealed class DerivedOperation : AnonymousBase, IHubOperation<Message, Message>
            {
                public static string Name => "Derived";
                public static string Pattern => "derived";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            }
            """;

        var ids = await Refused(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                extraTypes: "public abstract class AnonymousBase { " + member + " }",
                extraOps: derived
            )
        );

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0031" });
    }

    // Only the interface of OpenEndpoints.Interfaces carries the marker: a look-alike interface
    // of the same name, implemented explicitly, says nothing about the operation.
    [Test]
    public async Task An_IsAnonymous_of_a_look_alike_interface_is_not_the_marker()
    {
        var lookAlike = """
            public sealed class LookAlikeOperation : IHubOperation<Message, Message>, Other.IHubOperation
            {
                public static string Name => "LookAlike";
                public static string Pattern => "look-alike";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                static bool Other.IHubOperation.IsAnonymous => true;
            }
            """;

        var operations = await EmitOperations(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                extraTypes: "public static class Other { public interface IHubOperation { static virtual bool IsAnonymous => false; } }",
                extraOps: lookAlike
            )
        );

        var operation = operations.Single(static o => (string?)o["name"] == "LookAlike");
        await Assert.That(operation.ContainsKey("security")).IsFalse();
    }

    [Test]
    public async Task A_marker_implemented_explicitly_is_OE0031_and_no_catalog_is_written()
    {
        var ids = await Refused(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                chatMembers: "static bool IHubOperation.IsAnonymous => true;"
            )
        );

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0031" });
    }

    [Test]
    public async Task A_marker_that_is_not_a_constant_is_OE0031_and_no_catalog_is_written()
    {
        var ids = await Refused(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: RestTransports,
                chatMembers: "public static bool IsAnonymous => Environment.TickCount > 0;"
            )
        );

        await Assert.That(ids).IsEquivalentTo(new[] { "OE0031" });
    }

    private static async Task<List<JsonObject>> EmitOperations(string source)
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        var findings = new OpenTransport.Validation.CatalogChecker().Check(json!);
        await Assert
            .That(
                string.Join(
                    "\n",
                    findings.Select(static f => f.Code + " " + f.Path + " " + f.Message)
                )
            )
            .IsEqualTo(string.Empty);
        return JsonNode.Parse(json!)!["services"]![0]!["hubs"]![0]!["operations"]!
            .AsArray()
            .Select(static o => o!.AsObject())
            .ToList();
    }

    // The ids of the diagnostics of a source that writes no catalog; the generator run must report
    // each of them and must not emit OpenEndpointsCatalog.g.cs.
    private static async Task<string[]> Refused(string source)
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);
        await Assert.That(json).IsNull();

        var result = CompilationHost.RunGenerator(source, CompilationHost.CatalogProperties());
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s => s.HintName == "OpenEndpointsCatalog.g.cs")
            )
            .IsFalse();
        var composed = diagnostics.Select(static d => d.Id).Order(StringComparer.Ordinal).ToArray();
        foreach (var id in composed)
        {
            await Assert.That(result.Diagnostics.Any(d => d.Id == id)).IsTrue();
        }

        return composed;
    }
}
