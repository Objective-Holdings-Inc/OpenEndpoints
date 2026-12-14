// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Generator;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// The mount grammar of OT-CAT-070 exists twice: in the generator, which refuses a mount at compile
/// time, and in the merge reader, which refuses it in a catalog it is given. The same cases run
/// through both, so one cannot accept what the other refuses.
/// </summary>
public sealed class MountGrammarParityTests
{
    [Test]
    [Arguments("chat")]
    [Arguments("a/.well-known/ot")]
    [Arguments(".well-known/ot")]
    [Arguments("a.b/c_d-e")]
    [Arguments("Main/Session")]
    [Arguments("0/1")]
    [Arguments("")]
    [Arguments("/chat")]
    [Arguments("chat/")]
    [Arguments("a//b")]
    [Arguments("a/..b")]
    [Arguments("a/.")]
    [Arguments(".")]
    [Arguments("..")]
    [Arguments("a b")]
    [Arguments("a\n")]
    [Arguments("a/b\n")]
    [Arguments("{id}")]
    [Arguments("{**catch-all}")]
    [Arguments("https://host/path")]
    [Arguments("-a")]
    [Arguments("_a")]
    [Arguments("a/\u0661")]
    [Arguments("\u00e9")]
    public async Task The_generator_and_the_merge_reader_judge_a_mount_alike(string mount)
    {
        var generatorAccepts = CatalogIds.IsMountPattern(mount);

        var catalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "t", ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = "chat",
                    ["mount"] = mount,
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(),
                }
            ),
        };
        var result = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                Servers = ["https://api.example.test"],
            }
        ).Merge([
            new MergeInput
            {
                ServiceId = "chat",
                Kind = DocumentKindNames.OpenTransport,
                Document = catalog,
            },
        ]);
        var readerAccepts = !result.Report.Diagnostics.Any(static d =>
            d.Code == OemCodes.InvalidMount
        );

        await Assert.That(readerAccepts).IsEqualTo(generatorAccepts);
    }
}
