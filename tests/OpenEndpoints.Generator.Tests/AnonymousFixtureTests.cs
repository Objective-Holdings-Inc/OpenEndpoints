// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// Pins the emitter against the spec fixture <c>conformance/catalog/anonymous.catalog.json</c>
/// (issue OpenEndpoints-archive#51, OT-CAT-120 and OT-CAT-121, C32): the hubs and the service
/// members the emitter writes for the equivalent contract equal the fixture key by key. The
/// fixture's own operations of a service (Health, Ping, Register, Status) and per-operation
/// role overrides (account/Settings) have no authoring surface here, so they are not compared.
/// </summary>
public sealed class AnonymousFixtureTests
{
    private const string FixtureName = "anonymous.catalog.json";

    private static readonly string[] ServiceKeys =
    [
        "id",
        "pattern",
        "mount",
        "security",
        "description",
        "hubs",
    ];

    private const string Contract = """
        using System.Runtime.Serialization;

        namespace Probe;

        public enum AppRoles { User }

        [DataContract]
        public sealed record Ack;

        [DataContract]
        public sealed record Tick
        {
            [DataMember] public required long Count { get; init; }
        }

        public sealed class MembersService : ICatalogService
        {
            public static string Id => "members";
            public static string Pattern => "members";
            public static string Mount => "members/.well-known/members";
            public static IReadOnlyCollection<Enum>? Roles => [AppRoles.User];
            public static string Description => "A service with a role gate. Its hub 'welcome' overrides the gate with an empty roles array (deny-all, so 'Whoami' denies all) and marks 'Hello' anonymous (roles: null); its hub 'account' inherits the service's role gate and includes 'Settings' with sorted roles ['Admin', 'User']; its own operation 'Health' sets roles: null directly inside the role-gated service.";
            public static void RegisterHubs()
            {
                AccountHub.Register();
                WelcomeHub.Register();
            }
        }

        public sealed class AccountHub : Hub<AccountHub>, IHub
        {
            public static string Id => "account";
            public static string Pattern => "account";
            public static IReadOnlyCollection<Enum>? Roles => null;

            public sealed class ProfileOperation : IHubOperation<Ack, Ack>
            {
                public static string Name => "Profile";
                public static string Pattern => "profile";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden];
            }
        }

        public sealed class WelcomeHub : Hub<WelcomeHub>, IHub
        {
            public static string Id => "welcome";
            public static string Pattern => "welcome";
            public static IReadOnlyCollection<Enum>? Roles => [];

            public sealed class HelloOperation : IHubOperation<Ack, Ack>
            {
                public static string Name => "Hello";
                public static string Pattern => "hello";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static bool IsAnonymous => true;
            }

            public sealed class WhoamiOperation : IHubOperation<Ack, Ack>
            {
                public static string Name => "Whoami";
                public static string Pattern => "whoami";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.Unauthorized];
            }
        }

        public sealed class PublicService : ICatalogService
        {
            public static string Id => "public";
            public static string Pattern => "public";
            public static string Mount => "public/.well-known/public";
            public static IReadOnlyCollection<Enum>? Roles => null;
            public static string Description => "A service omitting security (defaults to empty roles, deny-all): anonymous operations (roles: null) of every callable shape, a REST-only one, and unmarked operations that inherit deny-all.";
            public static void RegisterHubs()
            {
                LobbyHub.Register();
            }
        }

        public sealed class LobbyHub : Hub<LobbyHub>, IHub
        {
            public static string Id => "lobby";
            public static string Pattern => "lobby";
            public static IReadOnlyCollection<Enum>? Roles => null;

            public sealed class ChatOperation : IHubOperation<Tick, Tick>
            {
                public static string Name => "Chat";
                public static string Pattern => "chat";
                public static OperationShapes Shape => OperationShapes.Duplex;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static bool IsAnonymous => true;
            }

            public sealed class NotifyOperation : IHubOperation<Ack, Tick>
            {
                public static string Name => "Notify";
                public static string Pattern => "notify";
                public static OperationShapes Shape => OperationShapes.Push;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            }

            public sealed class UploadOperation : IHubOperation<Tick, Ack>
            {
                public static string Name => "Upload";
                public static string Pattern => "upload";
                public static OperationShapes Shape => OperationShapes.ClientStream;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static bool IsAnonymous => true;
            }

            public sealed class WatchOperation : IHubOperation<Ack, Tick>
            {
                public static string Name => "Watch";
                public static string Pattern => "watch";
                public static OperationShapes Shape => OperationShapes.ServerStream;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static bool IsAnonymous => true;
            }
        }
        """;

    [Test]
    public async Task TheEmittedHubsAndServiceMembersAreTheSpecFixtureKeyByKey()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(SpecFixture.Path(FixtureName)));
        using var emitted = Emit();

        var differences = ServiceDifferences(
            fixture.RootElement.GetProperty("services"u8),
            emitted.RootElement.GetProperty("services"u8)
        );

        await Assert.That(string.Join("\n", differences)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheEmittedTypesAreTheirSpecFixtureTypes()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(SpecFixture.Path(FixtureName)));
        using var emitted = Emit();

        var differences = new List<string>();
        foreach (var type in emitted.RootElement.GetProperty("types"u8).EnumerateArray())
        {
            var name = type.GetProperty("name"u8).GetString()!;
            var expected = fixture
                .RootElement.GetProperty("types"u8)
                .EnumerateArray()
                .Single(t => t.GetProperty("name"u8).ValueEquals(name));
            differences.AddRange(SpecFixture.Differences(expected, type, "types." + name));
        }

        await Assert.That(string.Join("\n", differences)).IsEqualTo(string.Empty);
    }

    // The one fixture type the contract above does not write: SignUp is the request of Register,
    // an operation of the service itself (issue OpenEndpoints-archive#54), which has no authoring surface here.
    [Test]
    public async Task TheFixtureTypesTheEmitterDoesNotWriteAreExactlySignUp()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(SpecFixture.Path(FixtureName)));
        using var emitted = Emit();

        var written = emitted
            .RootElement.GetProperty("types"u8)
            .EnumerateArray()
            .Select(static t => t.GetProperty("name"u8).GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        var missing = fixture
            .RootElement.GetProperty("types"u8)
            .EnumerateArray()
            .Select(static t => t.GetProperty("name"u8).GetString()!)
            .Where(name => !written.Contains(name))
            .ToArray();

        await Assert.That(missing).IsEquivalentTo(new[] { "SignUp" });
    }

    [Test]
    public async Task TheEmittedServicesCarryNoOperationsOfTheirOwn()
    {
        using var emitted = Emit();

        foreach (var service in emitted.RootElement.GetProperty("services"u8).EnumerateArray())
        {
            await Assert.That(service.GetProperty("operations"u8).GetArrayLength()).IsEqualTo(0);
        }
    }

    [Test]
    public async Task TheEmittedCatalogPassesTheCatalogCheck()
    {
        using var emitted = Emit();

        var findings = new OpenTransport.Validation.CatalogChecker().Check(
            emitted.RootElement.GetRawText()
        );

        await Assert
            .That(
                string.Join(
                    "\n",
                    findings.Select(static f => f.Code + " " + f.Path + " " + f.Message)
                )
            )
            .IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ADroppedMarkerInTheFixtureCopyIsCaught()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(SpecFixture.Path(FixtureName)));
        using var emitted = Emit();
        var wrong = fixture
            .RootElement.GetProperty("services"u8)
            .GetRawText()
            .Replace(", \"security\": { \"roles\": null }", string.Empty, StringComparison.Ordinal);
        using var wrongCopy = JsonDocument.Parse(wrong);

        var differences = ServiceDifferences(
            wrongCopy.RootElement,
            emitted.RootElement.GetProperty("services"u8)
        );

        await Assert
            .That(
                differences.Any(static d =>
                    d.StartsWith(
                        "services[0].hubs[1].operations[0].security: only emitted",
                        StringComparison.Ordinal
                    )
                )
            )
            .IsTrue();
    }

    private static List<string> ServiceDifferences(JsonElement fixture, JsonElement emitted)
    {
        var differences = new List<string>();
        var count = fixture.GetArrayLength();
        if (emitted.GetArrayLength() != count)
        {
            differences.Add(
                $"services: fixture has {count} items, emitted {emitted.GetArrayLength()}"
            );
            return differences;
        }

        for (var i = 0; i < count; i++)
        {
            foreach (var key in ServiceKeys)
            {
                var inFixture = fixture[i].TryGetProperty(key, out var f);
                var inEmitted = emitted[i].TryGetProperty(key, out var e);
                if (inFixture && inEmitted)
                {
                    if (key == "hubs")
                    {
                        differences.AddRange(HubDifferences(f, e, $"services[{i}].hubs"));
                    }
                    else
                    {
                        differences.AddRange(SpecFixture.Differences(f, e, $"services[{i}].{key}"));
                    }
                }
                else if (inFixture != inEmitted)
                {
                    differences.Add(
                        inFixture
                            ? $"services[{i}].{key}: only in the fixture"
                            : $"services[{i}].{key}: only emitted ({e.GetRawText()})"
                    );
                }
            }
        }

        return differences;
    }

    private static List<string> HubDifferences(
        JsonElement fixtureHubs,
        JsonElement emittedHubs,
        string path
    )
    {
        var differences = new List<string>();
        var count = fixtureHubs.GetArrayLength();
        if (emittedHubs.GetArrayLength() != count)
        {
            differences.Add(
                $"{path}: fixture has {count} items, emitted {emittedHubs.GetArrayLength()}"
            );
            return differences;
        }

        for (var i = 0; i < count; i++)
        {
            var fHub = fixtureHubs[i];
            var eHub = emittedHubs[i];
            foreach (var prop in fHub.EnumerateObject())
            {
                if (prop.Name == "operations")
                {
                    // Skip fixture operations with per-operation security.roles arrays (e.g.
                    // account/Settings), which have no IHubOperation authoring surface yet.
                    var fOps = prop
                        .Value.EnumerateArray()
                        .Where(static op =>
                            !(
                                op.TryGetProperty("security"u8, out var sec)
                                && sec.TryGetProperty("roles"u8, out var roles)
                                && roles.ValueKind == JsonValueKind.Array
                            )
                        )
                        .ToArray();
                    var eOps = eHub.GetProperty("operations"u8).EnumerateArray().ToArray();
                    if (fOps.Length != eOps.Length)
                    {
                        differences.Add(
                            $"{path}[{i}].operations: fixture has {fOps.Length} items, emitted {eOps.Length}"
                        );
                    }
                    else
                    {
                        for (var j = 0; j < fOps.Length; j++)
                        {
                            differences.AddRange(
                                SpecFixture.Differences(
                                    fOps[j],
                                    eOps[j],
                                    $"{path}[{i}].operations[{j}]"
                                )
                            );
                        }
                    }
                }
                else if (eHub.TryGetProperty(prop.Name, out var eVal))
                {
                    differences.AddRange(
                        SpecFixture.Differences(prop.Value, eVal, $"{path}[{i}].{prop.Name}")
                    );
                }
                else
                {
                    differences.Add($"{path}[{i}].{prop.Name}: only in the fixture");
                }
            }

            foreach (var prop in eHub.EnumerateObject())
            {
                if (!fHub.TryGetProperty(prop.Name, out _))
                {
                    differences.Add(
                        $"{path}[{i}].{prop.Name}: only emitted ({prop.Value.GetRawText()})"
                    );
                }
            }
        }

        return differences;
    }

    private static JsonDocument Emit()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            CompilationHost.CatalogOptions("Anonymous operations", "1.0"),
            Snippets.Usings + Contract
        );
        if (json is null)
        {
            throw new InvalidOperationException(
                "The emitter wrote no catalog: "
                    + string.Join("; ", diagnostics.Select(static d => d.ToString()))
            );
        }

        return JsonDocument.Parse(json);
    }
}
