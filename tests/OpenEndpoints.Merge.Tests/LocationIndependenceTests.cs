using System.Text;
using System.Text.Json;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// Section G: merge output is written under the checkout and does not depend on where the checkout
/// is. Two checkouts at different paths merging at once give independent, byte-identical output
/// that names no path, host or port.
/// </summary>
public sealed class LocationIndependenceTests
{
    private static readonly string[] OutputFiles =
    [
        MergeSession.OpenApiFileName,
        MergeSession.CatalogFileName,
        MergeSession.RouteTableFileName,
        MergeSession.ReportFileName,
    ];

    [Test]
    public async Task Merge_in_two_checkouts_at_once_is_independent_and_byte_identical()
    {
        var scratch = NewScratch();
        try
        {
            var first = Checkout(scratch, Path.Combine("one", "src"), MergeConfig);
            var second = Checkout(
                scratch,
                Path.Combine("two", "deeper", "work", "tree"),
                MergeConfig
            );

            var exits = await Task.WhenAll(
                Task.Run(() => Merge(first)),
                Task.Run(() => Merge(second))
            );

            await Assert.That(exits[0]).IsEqualTo(MergeDriver.ExitSuccess);
            await Assert.That(exits[1]).IsEqualTo(MergeDriver.ExitSuccess);
            await AssertSameAndLocationFree(scratch, first, second);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    [Test]
    public async Task Failed_merge_report_in_two_checkouts_is_byte_identical_and_names_no_path()
    {
        var scratch = NewScratch();
        try
        {
            // A missing file, a path outside the allowed roots and an oversized document: every
            // diagnostic that used to quote the absolute path of the document.
            var config = """
                {
                  "title": "Platform API",
                  "version": "1.0.0",
                  "servers": ["https://api.example.test"],
                  "allowedRoots": ["."],
                  "maxDocumentBytes": 64,
                  "documents": [
                    { "serviceId": "missing", "kind": "openapi", "path": "documents/missing.openapi.json" },
                    { "serviceId": "outside", "kind": "openapi", "path": "../outside.openapi.json" },
                    { "serviceId": "large", "kind": "openapi", "path": "documents/orders.openapi.json" }
                  ]
                }
                """;
            var first = Checkout(scratch, Path.Combine("one", "src"), config);
            var second = Checkout(scratch, Path.Combine("two", "deeper", "work", "tree"), config);

            var exits = await Task.WhenAll(
                Task.Run(() => Merge(first)),
                Task.Run(() => Merge(second))
            );

            await Assert.That(exits[0]).IsEqualTo(MergeDriver.ExitMergeError);
            await Assert.That(exits[1]).IsEqualTo(MergeDriver.ExitMergeError);
            using var report = JsonDocument.Parse(
                File.ReadAllBytes(Path.Combine(first, "wwwroot", MergeSession.ReportFileName))
            );
            await Assert.That(report.RootElement.GetProperty("hasErrors").GetBoolean()).IsTrue();
            var messages = report
                .RootElement.GetProperty("diagnostics")
                .EnumerateArray()
                .ToDictionary(
                    static d => d.GetProperty("sourceA").GetString()!,
                    static d =>
                        (
                            Code: d.GetProperty("code").GetString()!,
                            Message: d.GetProperty("message").GetString()!
                        ),
                    StringComparer.Ordinal
                );
            await Assert.That(messages.Count).IsEqualTo(3);
            await Assert.That(messages["missing"].Code).IsEqualTo(OemCodes.MissingFile);
            await Assert
                .That(messages["missing"].Message)
                .IsEqualTo("File 'documents/missing.openapi.json' does not exist.");
            await Assert.That(messages["outside"].Code).IsEqualTo(OemCodes.PathEscape);
            await Assert
                .That(messages["outside"].Message)
                .IsEqualTo("Path '../outside.openapi.json' is outside the allowed roots.");
            await Assert.That(messages["large"].Code).IsEqualTo(OemCodes.DocumentTooLarge);
            await Assert
                .That(messages["large"].Message)
                .Contains("File 'documents/orders.openapi.json' is ", StringComparison.Ordinal);
            await AssertSameAndLocationFree(scratch, first, second);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private const string MergeConfig = """
        {
          "title": "Platform API",
          "version": "1.0.0",
          "servers": ["https://api.example.test"],
          "documents": [
            { "serviceId": "orders", "kind": "openapi", "path": "documents/orders.openapi.json" },
            { "serviceId": "notes", "kind": "opentransport", "path": "documents/notes.catalog.json" }
          ]
        }
        """;

    private static int Merge(string checkout)
    {
        using var diagnostics = new StringWriter();
        return MergeDriver.Run(
            Path.Combine(checkout, "merge.json"),
            Path.Combine(checkout, "wwwroot"),
            diagnostics
        );
    }

    private static async Task AssertSameAndLocationFree(string scratch, string first, string second)
    {
        foreach (var checkout in new[] { first, second })
        {
            var written = Directory
                .GetFiles(Path.Combine(checkout, "wwwroot"))
                .Select(Path.GetFileName)
                .Order(StringComparer.Ordinal)
                .ToArray();
            await Assert.That(written.Length).IsGreaterThan(0);
            foreach (var name in written)
            {
                await Assert.That(OutputFiles.Contains(name)).IsTrue();
            }
        }

        foreach (var name in OutputFiles)
        {
            var firstPath = Path.Combine(first, "wwwroot", name);
            var secondPath = Path.Combine(second, "wwwroot", name);
            await Assert.That(File.Exists(firstPath)).IsEqualTo(File.Exists(secondPath));
            if (!File.Exists(firstPath))
            {
                continue;
            }

            var firstBytes = File.ReadAllBytes(firstPath);
            await Assert
                .That(firstBytes.AsSpan().SequenceEqual(File.ReadAllBytes(secondPath)))
                .IsTrue();
            var text = Encoding.UTF8.GetString(firstBytes);
            foreach (var forbidden in Forbidden(scratch, first, second))
            {
                await Assert
                    .That(text.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                    .IsFalse();
            }
        }
    }

    private static string[] Forbidden(string scratch, string first, string second) =>
        [
            Path.GetFileName(scratch),
            first,
            second,
            Path.GetDirectoryName(first)!,
            Path.GetDirectoryName(second)!,
            AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
            "localhost",
            "127.0.0.1",
            "0.0.0.0",
        ];

    private static string Checkout(string scratch, string relative, string mergeJson)
    {
        var checkout = Path.Combine(scratch, relative);
        var documents = Path.Combine(checkout, "documents");
        Directory.CreateDirectory(documents);
        var samples = Path.Combine(FindRepoRoot(), "samples", "Sample.Gateway", "documents");
        foreach (var name in new[] { "orders.openapi.json", "notes.catalog.json" })
        {
            File.Copy(Path.Combine(samples, name), Path.Combine(documents, name));
        }

        File.WriteAllText(Path.Combine(checkout, "merge.json"), mergeJson);
        return checkout;
    }

    private static string NewScratch()
    {
        var scratch = Path.Combine(
            AppContext.BaseDirectory,
            "location-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(scratch);
        return scratch;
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
