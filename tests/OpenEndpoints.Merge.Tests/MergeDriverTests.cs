// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class MergeDriverTests
{
    [Test]
    public async Task TryParseArgs_RequiresConfigAndOut()
    {
        await Assert.That(MergeDriver.TryParseArgs(["--help"], out _, out _)).IsFalse();
        await Assert.That(MergeDriver.TryParseArgs(["--config", "a.json"], out _, out _)).IsFalse();
        await Assert
            .That(
                MergeDriver.TryParseArgs(
                    ["--config", "a.json", "--out", "out"],
                    out var config,
                    out var output
                )
            )
            .IsTrue();
        await Assert.That(config).IsEqualTo("a.json");
        await Assert.That(output).IsEqualTo("out");
    }

    [Test]
    public async Task Run_WritesMergedOutputsAndReport()
    {
        var work = Path.Combine(AppContext.BaseDirectory, "driver-work");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }

        Directory.CreateDirectory(work);
        var documents = Path.Combine(RepoRoot.Path, "samples", "Sample.Gateway", "documents");
        File.Copy(
            Path.Combine(documents, "orders.openapi.json"),
            Path.Combine(work, "orders.openapi.json")
        );
        File.Copy(
            Path.Combine(documents, "notes.catalog.json"),
            Path.Combine(work, "notes.catalog.json")
        );
        File.WriteAllText(
            Path.Combine(work, "merge.json"),
            """
            {
              "title": "Platform API",
              "version": "1.0.0",
              "servers": ["https://api.example.test"],
              "documents": [
                { "serviceId": "orders", "kind": "openapi", "path": "orders.openapi.json" },
                { "serviceId": "notes", "kind": "opentransport", "path": "notes.catalog.json" }
              ]
            }
            """
        );

        var output = Path.Combine(work, "out");
        using var stderr = new StringWriter();
        var exit = MergeDriver.Run(Path.Combine(work, "merge.json"), output, stderr);
        await Assert.That(exit).IsEqualTo(MergeDriver.ExitSuccess);
        await Assert.That(File.Exists(Path.Combine(output, MergeSession.OpenApiFileName))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(output, MergeSession.CatalogFileName))).IsTrue();
        await Assert
            .That(File.Exists(Path.Combine(output, MergeSession.RouteTableFileName)))
            .IsTrue();
        await Assert.That(File.Exists(Path.Combine(output, MergeSession.ReportFileName))).IsTrue();
        var report = File.ReadAllText(Path.Combine(output, MergeSession.ReportFileName));
        await Assert.That(report).Contains("\"hasErrors\": false", StringComparison.Ordinal);
        await Assert.That(report).Contains("\"name\": \"Item\"", StringComparison.Ordinal);
    }

    [Test]
    public async Task Run_MissingConfig_ExitsIoWithOem0002()
    {
        using var stderr = new StringWriter();
        var exit = MergeDriver.Run(
            Path.Combine(AppContext.BaseDirectory, "missing-merge.json"),
            Path.Combine(AppContext.BaseDirectory, "driver-missing-out"),
            stderr
        );
        await Assert.That(exit).IsEqualTo(MergeDriver.ExitIo);
        await Assert
            .That(stderr.ToString())
            .Contains(OemCodes.MissingFile, StringComparison.Ordinal);
    }

    [Test]
    public async Task A_config_that_cannot_be_read_is_OEM0004_and_names_no_absolute_path()
    {
        var work = Path.Combine(AppContext.BaseDirectory, "driver-locked-config");
        Directory.CreateDirectory(work);
        try
        {
            var config = Path.Combine(work, "merge.json");
            File.WriteAllText(config, "{}");
            using var stderr = new StringWriter();
            int exit;
            // An exclusive open in this process makes the read throw an IOException (the same
            // way the unreadable-file test of DiagnosticPathTests relies on).
            using (new FileStream(config, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                exit = MergeDriver.Run(config, Path.Combine(work, "out"), stderr);
            }

            await Assert.That(exit).IsEqualTo(MergeDriver.ExitIo);
            await Assert
                .That(stderr.ToString().TrimEnd())
                .IsEqualTo("OEM0004 / Config file 'merge.json' could not be read.");
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Test]
    public async Task An_output_folder_that_cannot_be_written_is_OEM0005_and_names_no_absolute_path()
    {
        var work = Path.Combine(AppContext.BaseDirectory, "driver-blocked-output");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }

        Directory.CreateDirectory(work);
        File.Copy(
            Path.Combine(
                RepoRoot.Path,
                "samples",
                "Sample.Gateway",
                "documents",
                "orders.openapi.json"
            ),
            Path.Combine(work, "orders.openapi.json")
        );
        File.WriteAllText(
            Path.Combine(work, "merge.json"),
            """
            {
              "title": "Platform API",
              "version": "1.0.0",
              "servers": ["https://api.example.test"],
              "documents": [
                { "serviceId": "orders", "kind": "openapi", "path": "orders.openapi.json" }
              ]
            }
            """
        );
        // A file where the output folder's parent should be: creating the folder fails.
        File.WriteAllText(Path.Combine(work, "blocked"), "a file");
        using var stderr = new StringWriter();

        var exit = MergeDriver.Run(
            Path.Combine(work, "merge.json"),
            Path.Combine(work, "blocked", "out"),
            stderr
        );

        await Assert.That(exit).IsEqualTo(MergeDriver.ExitIo);
        await Assert
            .That(stderr.ToString().TrimEnd())
            .IsEqualTo("OEM0005 / The merge output could not be written.");
    }

    [Test]
    public async Task Load_PathEscape_IsOem0001()
    {
        var work = Path.Combine(AppContext.BaseDirectory, "driver-escape");
        Directory.CreateDirectory(work);
        File.WriteAllText(
            Path.Combine(work, "merge.json"),
            """
            {
              "title": "Platform API",
              "version": "1.0.0",
              "allowedRoots": ["."],
              "documents": [
                { "serviceId": "orders", "kind": "openapi", "path": "../../../../etc/passwd" }
              ]
            }
            """
        );
        using var stderr = new StringWriter();
        var exit = MergeDriver.Run(
            Path.Combine(work, "merge.json"),
            Path.Combine(work, "out"),
            stderr
        );
        await Assert.That(exit).IsEqualTo(MergeDriver.ExitMergeError);
        await Assert
            .That(stderr.ToString())
            .Contains(OemCodes.PathEscape, StringComparison.Ordinal);
    }
}
