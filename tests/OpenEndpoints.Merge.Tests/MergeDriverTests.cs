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
        var documents = Path.Combine(FindRepoRoot(), "samples", "Sample.Gateway", "documents");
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

    private static string FindRepoRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "OpenEndpoints.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("OpenEndpoints.slnx was not found.");
    }
}
