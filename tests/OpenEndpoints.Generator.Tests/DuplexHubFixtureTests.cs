using System.Reflection;
using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// Pins the emitter against the spec fixture <c>conformance/catalog/duplex-hub.catalog.json</c>
/// (issue #41): the fixture stands in for a producer-emitted catalog, so it must hold nothing the
/// emitter does not write for the equivalent hub. The comparison is key by key, arrays in order.
/// </summary>
public sealed class DuplexHubFixtureTests
{
    private const string Hub = """
        using System.Runtime.Serialization;

        namespace Probe;

        public enum AppRoles { User }

        [DataContract]
        public enum ConnectorKind
        {
            [EnumMember] Mail = 0,
            [EnumMember] Calendar = 1,
            [EnumMember] Storage = 2,
        }

        [DataContract]
        public enum AccountState
        {
            [EnumMember] Pending = 0,
            [EnumMember] Connected = 1,
            [EnumMember] Expired = 2,
            [EnumMember] Failed = 3,
        }

        [DataContract]
        public sealed record AccountSummary
        {
            [DataMember] public required long AgeMicroseconds { get; init; }
            [DataMember] public required Guid Id { get; init; }
            [DataMember] public required ConnectorKind Kind { get; init; }
            [DataMember] public required string Label { get; init; }
            [DataMember] public required AccountState State { get; init; }
        }

        [System.ComponentModel.Description("What either side sends on the stream: both directions carry this union.")]
        [DataContract]
        [KnownType(typeof(AccountAuthorize))]
        [KnownType(typeof(AccountConnect))]
        [KnownType(typeof(AccountOpen))]
        [KnownType(typeof(AccountRefused))]
        [KnownType(typeof(AccountRemove))]
        [KnownType(typeof(AccountSnapshot))]
        public abstract record AccountStreamMessage;

        [System.ComponentModel.Description("The server asks the user to authorize an account at a URL.")]
        [DataContract]
        public sealed record AccountAuthorize : AccountStreamMessage
        {
            [DataMember] public required Guid AccountId { get; init; }
            [DataMember] public required string AuthorizeUrl { get; init; }
        }

        [System.ComponentModel.Description("The client asks to connect a new account.")]
        [DataContract]
        public sealed record AccountConnect : AccountStreamMessage
        {
            [DataMember] public required ConnectorKind Kind { get; init; }
            [DataMember] public required string Label { get; init; }
        }

        [System.ComponentModel.Description("The client opens the stream; the server answers with a snapshot.")]
        [DataContract]
        public sealed record AccountOpen : AccountStreamMessage;

        [System.ComponentModel.Description("The server refused a request of the client and keeps the stream.")]
        [DataContract]
        public sealed record AccountRefused : AccountStreamMessage
        {
            [DataMember] public Guid? AccountId { get; init; }
            [DataMember] public required string Reason { get; init; }
        }

        [System.ComponentModel.Description("The client asks to remove an account.")]
        [DataContract]
        public sealed record AccountRemove : AccountStreamMessage
        {
            [DataMember] public required Guid AccountId { get; init; }
        }

        [System.ComponentModel.Description("The server sends every account of the caller.")]
        [DataContract]
        public sealed record AccountSnapshot : AccountStreamMessage
        {
            [DataMember] public required IReadOnlyList<AccountSummary> Accounts { get; init; }
        }

        public sealed class AccountsService : ICatalogService
        {
            public static string Id => "accounts";
            public static string Pattern => "v1";
            public static string Mount => "accounts/.well-known/accounts";
            public static IReadOnlyCollection<Enum>? Roles => null;
            public static string Description =>
                "Stands in for a catalog that a producer emits: one service, one hub and one duplex operation.";
            public static void RegisterHubs()
            {
                ConnectorsHub.Register();
            }
        }

        public sealed class ConnectorsHub : Hub<ConnectorsHub>, IHub
        {
            public static string Id => "connectors";
            public static string Pattern => "connectors";
            public static IReadOnlyCollection<Enum>? Roles => [AppRoles.User];

            public sealed class StreamOperation : IHubOperation<AccountStreamMessage, AccountStreamMessage>
            {
                public static string Name => "Stream";
                public static string Pattern => "stream";
                public static OperationShapes Shape => OperationShapes.Duplex;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems =>
                    [HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden];
            }
        }
        """;

    [Test]
    public async Task TheEmittedServicesAreTheSpecFixtureKeyByKey()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        using var emitted = Emit();

        var differences = Differences(
            fixture.RootElement.GetProperty("services"u8),
            emitted.RootElement.GetProperty("services"u8),
            "services"
        );

        await Assert.That(string.Join("\n", differences)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheEmittedFormatIsTheSpecFixtures()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        using var emitted = Emit();

        var differences = Differences(
            fixture.RootElement.GetProperty("format"u8),
            emitted.RootElement.GetProperty("format"u8),
            "format"
        );

        await Assert.That(string.Join("\n", differences)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ADifferentFixtureFormatIsCaught()
    {
        using var emitted = Emit();
        using var wrong = JsonDocument.Parse("\"9.9\"");

        var differences = Differences(
            wrong.RootElement,
            emitted.RootElement.GetProperty("format"u8),
            "format"
        );

        await Assert.That(differences).Contains("format: fixture \"9.9\", emitted \"1.0\"");
    }

    [Test]
    public async Task TheEmittedTypesAreTheSpecFixtureKeyByKey()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        using var emitted = Emit();

        var differences = Differences(
            fixture.RootElement.GetProperty("types"u8),
            emitted.RootElement.GetProperty("types"u8),
            "types"
        );

        await Assert.That(string.Join("\n", differences)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ADeliberatelyWrongFixtureCopyIsCaught()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        using var emitted = Emit();
        var wrong = fixture
            .RootElement.GetProperty("services"u8)
            .GetRawText()
            .Replace("\"pattern\": \"stream\"", "\"pattern\": \"Stream\"", StringComparison.Ordinal)
            .Replace(
                "\"websocket\", \"webtransport\"",
                "\"webtransport\", \"websocket\"",
                StringComparison.Ordinal
            );
        using var wrongCopy = JsonDocument.Parse(wrong);

        var differences = Differences(
            wrongCopy.RootElement,
            emitted.RootElement.GetProperty("services"u8),
            "services"
        );

        await Assert
            .That(differences)
            .Contains(
                "services[0].hubs[0].operations[0].pattern: fixture \"Stream\", emitted \"stream\""
            );
        await Assert
            .That(
                differences.Any(static d => d.Contains(".transports[0]", StringComparison.Ordinal))
            )
            .IsTrue();
    }

    private static JsonDocument Emit()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            CompilationHost.CatalogOptions("Duplex hub API", "1.0"),
            Snippets.Usings + Hub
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

    private static List<string> Differences(JsonElement fixture, JsonElement emitted, string at)
    {
        var differences = new List<string>();
        Compare(fixture, emitted, at, differences);
        return differences;
    }

    private static void Compare(
        JsonElement fixture,
        JsonElement emitted,
        string at,
        List<string> differences
    )
    {
        if (fixture.ValueKind != emitted.ValueKind)
        {
            differences.Add(
                $"{at}: fixture {fixture.GetRawText()}, emitted {emitted.GetRawText()}"
            );
            return;
        }

        switch (fixture.ValueKind)
        {
            case JsonValueKind.Object:
                var keys = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var property in fixture.EnumerateObject())
                {
                    keys.Add(property.Name);
                }

                foreach (var property in emitted.EnumerateObject())
                {
                    keys.Add(property.Name);
                }

                foreach (var key in keys)
                {
                    var inFixture = fixture.TryGetProperty(key, out var f);
                    var inEmitted = emitted.TryGetProperty(key, out var e);
                    if (inFixture && inEmitted)
                    {
                        Compare(f, e, at + "." + key, differences);
                    }
                    else
                    {
                        differences.Add(
                            inFixture
                                ? $"{at}.{key}: only in the fixture"
                                : $"{at}.{key}: only emitted ({e.GetRawText()})"
                        );
                    }
                }

                break;
            case JsonValueKind.Array:
                var a = fixture.EnumerateArray().ToArray();
                var b = emitted.EnumerateArray().ToArray();
                if (a.Length != b.Length)
                {
                    differences.Add($"{at}: fixture has {a.Length} items, emitted {b.Length}");
                }

                for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
                {
                    Compare(a[i], b[i], $"{at}[{i}]", differences);
                }

                break;
            default:
                if (fixture.GetRawText() != emitted.GetRawText())
                {
                    differences.Add(
                        $"{at}: fixture {fixture.GetRawText()}, emitted {emitted.GetRawText()}"
                    );
                }

                break;
        }
    }

    // The spec checkout the test project resolved (OPENTRANSPORT_SPEC, else a sibling folder).
    private static string FixturePath()
    {
        var root = typeof(DuplexHubFixtureTests)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(static a => a.Key == "OpenTransportSpec")
            ?.Value;
        if (string.IsNullOrEmpty(root))
        {
            throw new InvalidOperationException(
                "The spec repository was not found: set OPENTRANSPORT_SPEC to its path."
            );
        }

        var path = Path.Combine(root, "conformance", "catalog", "duplex-hub.catalog.json");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"{root} has no conformance/catalog/duplex-hub.catalog.json: set OPENTRANSPORT_SPEC to a spec checkout that holds it."
            );
        }

        return path;
    }
}
