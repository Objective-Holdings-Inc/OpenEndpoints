// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Routing;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// S9: a document kind is a plug-in registered explicitly with the engine (never found by
/// scanning), and a source names its kind; a name no registered kind has is an error.
/// </summary>
public sealed class DocumentKindPluginTests
{
    [Test]
    public async Task A_registered_kind_contributes_paths_and_a_session_mount()
    {
        var input = SampleDocuments.FromJson(
            "chat",
            FakeTransportKind.Name,
            """{"fake":"1","rooms":["lobby"]}"""
        );

        var result = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new FakeTransportKind()]
        ).Merge([input]);

        var openApi = SampleDocuments.RequireOpenApi(result);
        await Assert.That(openApi["paths"]!.AsObject().ContainsKey("/chat/rooms/lobby")).IsTrue();
        var routes = result.RouteTable!.Routes;
        await Assert
            .That(
                routes.Any(static r =>
                    r.Shape == "webtransport" && r.Path == "/chat/.well-known/chat"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task An_unknown_kind_name_is_an_error_that_names_the_source_and_the_kind()
    {
        // The document is a valid OpenAPI 3.2 document: a misspelled kind must not fall back to
        // recognizing its content.
        var valid = SampleDocuments.OpenApi("orders", "/orders");
        var input = new MergeInput
        {
            ServiceId = valid.ServiceId,
            Kind = "OpenAPl",
            Document = valid.Document,
        };

        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);

        await Assert.That(result.Succeeded).IsFalse();
        var diagnostic = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.UnknownKind
        );
        await Assert.That(diagnostic.Message).Contains("'orders'");
        await Assert.That(diagnostic.Message).Contains("'OpenAPl'");
    }

    [Test]
    public async Task A_kind_registered_twice_is_refused()
    {
        await Assert
            .That(() =>
                new MergeEngine(
                    SampleDocuments.Options(),
                    extraKinds: [new FakeTransportKind(), new FakeTransportKind()]
                )
            )
            .Throws<ArgumentException>();
    }

    /// <summary>A stand-in for a transport catalog kind: one path per room and one session mount.</summary>
    private sealed class FakeTransportKind : IApiDocumentKind
    {
        internal const string Name = "fake-transport";

        public string Kind => Name;

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options)
        {
            ArgumentNullException.ThrowIfNull(source);
            var paths = new JsonObject();
            foreach (var room in source.Root["rooms"]!.AsArray())
            {
                paths["/rooms/" + room!.GetValue<string>()] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["operationId"] = "Room" + room.GetValue<string>(),
                        ["responses"] = new JsonObject
                        {
                            ["200"] = new JsonObject { ["description"] = "ok" },
                        },
                    },
                };
            }

            return new NormalizedDocument
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = new JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new JsonObject { ["title"] = "fake", ["version"] = "1" },
                    ["paths"] = paths,
                },
                MountPrefix = "/" + source.ServiceId,
                Destination = source.ServiceId,
                Mounts = [new MountContribution("webtransport", "chat/.well-known/chat")],
            };
        }
    }
}
