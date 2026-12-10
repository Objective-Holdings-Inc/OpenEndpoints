using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// The refusals of the OpenTransport catalog specification that the <c>opentransport</c> document
/// kind applies itself: <c>format</c> (OT-CAT-002), the service id grammar (OT-CAT-010), the mount
/// grammar and the one-endpoint rule (OT-CAT-070). The refusal vectors named in the comments are
/// the oracle: <c>schema.format-ends-in-a-line-feed</c>, <c>schema.format-with-a-non-ascii-digit</c>,
/// <c>invalid-name.service-id-ends-in-a-line-feed</c>, <c>invalid-pattern.mount-ends-in-a-line-feed</c>,
/// <c>invalid-pattern.mount-with-a-scheme</c> and the <c>duplicate-mount.*</c> vectors.
/// </summary>
public sealed class CatalogRefusalTests
{
    [Test]
    [Arguments("1.00")]
    [Arguments("1.000")]
    [Arguments("1.0\n")] // schema.format-ends-in-a-line-feed
    [Arguments("1.\u0660")] // schema.format-with-a-non-ascii-digit
    [Arguments("1.")]
    [Arguments("1")]
    [Arguments("1.1")]
    [Arguments("1.01")]
    [Arguments("2.0")]
    public async Task A_format_other_than_exactly_1_0_is_refused(string format)
    {
        var catalog = Catalog("orders", mount: null);
        catalog["format"] = format;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.CatalogFormat
        );
        await Assert.That(refusal.Location).IsEqualTo("/format");
    }

    [Test]
    [Arguments("main\n")] // invalid-name.service-id-ends-in-a-line-feed
    [Arguments("main\r")]
    [Arguments("\u0661main")]
    [Arguments("Main")]
    [Arguments("")]
    public async Task A_service_id_outside_the_grammar_is_refused(string id)
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["id"] = id;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
            .IsTrue();
    }

    [Test]
    [Arguments("main/session\n")] // invalid-pattern.mount-ends-in-a-line-feed
    [Arguments("https://host/path")] // invalid-pattern.mount-with-a-scheme
    [Arguments("{**catch-all}")]
    [Arguments("{id}")]
    [Arguments("/main")]
    [Arguments("main/")]
    [Arguments("main//session")]
    [Arguments("main/..session")]
    [Arguments("main session")]
    [Arguments("")]
    public async Task A_mount_that_is_not_a_relative_path_of_literal_segments_is_refused(
        string mount
    )
    {
        var result = Merge(Catalog("orders", mount));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidMount);
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task A_mount_that_is_not_a_string_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["mount"] = 7;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidMount))
            .IsTrue();
    }

    [Test]
    [Arguments("a/.well-known/ot")]
    [Arguments(".well-known/ot")]
    [Arguments("a.b/c_d-e")]
    public async Task A_mount_of_literal_segments_is_kept(string mount)
    {
        var result = Merge(Catalog("orders", mount));

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(
                result.RouteTable!.Routes.Any(r =>
                    r.Shape == "webtransport" && r.Path == "/" + mount
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("main/session", "main/session")] // duplicate-mount.two-services
    [Arguments("main/session", "MAIN/Session")] // duplicate-mount.differs-only-in-case
    [Arguments("main/session", "main/session-ws")] // duplicate-mount.ws-variant-of-another
    [Arguments("main/session-ws", "main/session")]
    public async Task Two_sources_that_claim_one_endpoint_are_refused(string first, string second)
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("orders", Catalog("orders", first)),
            Input("notes", Catalog("notes", second)),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicateMount
        );
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
        await Assert.That(refusal.SourceA).IsEqualTo("notes");
        await Assert.That(refusal.SourceB).IsEqualTo("orders");
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task A_second_source_that_repeats_a_service_and_its_mount_is_refused()
    {
        // Two sources have two destinations: the one route would reach either.
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("first", Catalog("orders", "main/session")),
            Input("second", Catalog("orders", "main/session")),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Count(static d => d.Code == OemCodes.DuplicateMount))
            .IsEqualTo(1);
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task Two_documents_of_one_service_name_with_two_destinations_cannot_share_a_mount()
    {
        var first = Input("orders", Catalog("orders", "main/session"), "http://a.example.test");
        var second = Input("orders", Catalog("orders", "main/session"), "http://b.example.test");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([first, second]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Count(static d => d.Code == OemCodes.DuplicateMount))
            .IsEqualTo(1);
    }

    [Test]
    public async Task One_service_declared_by_two_sources_without_a_mount_is_unioned()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("first", Catalog("orders", null)),
            Input("second", Catalog("orders", null)),
        ]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog!["services"]!.AsArray().Count).IsEqualTo(1);
    }

    [Test]
    public async Task Distinct_mounts_of_two_sources_are_kept()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("orders", Catalog("orders", "main/session")),
            Input("notes", Catalog("notes", "main/sessions")),
        ]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(result.RouteTable!.Routes.Count(static r => r.Shape == "webtransport"))
            .IsEqualTo(2);
    }

    private static MergeResult Merge(JsonObject catalog) =>
        new MergeEngine(SampleDocuments.Options()).Merge([Input("orders", catalog)]);

    private static MergeInput Input(
        string service,
        JsonObject catalog,
        string? destination = null
    ) =>
        new()
        {
            ServiceId = service,
            Kind = DocumentKindNames.OpenTransport,
            Document = catalog,
            Destination = destination,
        };

    // One service with no operations, so the catalog is valid for the merge unless a test spoils
    // one member.
    private static JsonObject Catalog(string service, string? mount)
    {
        var entry = new JsonObject
        {
            ["id"] = service,
            ["pattern"] = service,
            ["hubs"] = new JsonArray(),
            ["operations"] = new JsonArray(),
        };
        if (mount is not null)
        {
            entry["mount"] = mount;
        }

        return new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = service, ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = new JsonArray(entry),
        };
    }
}
