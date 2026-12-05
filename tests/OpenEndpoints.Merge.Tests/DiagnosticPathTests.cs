using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// Diagnostics land in merge-report.json, so they show a path relative to the first allowed root
/// (the project or config folder), never an absolute path, and never raw control characters.
/// </summary>
public sealed class DiagnosticPathTests
{
    [Test]
    public async Task Directory_with_trailing_separator_keeps_its_relative_name()
    {
        var project = NewProject();
        try
        {
            var diagnostics = new List<MergeDiagnostic>();
            var resolved = PathScope.ResolveDirectory(
                Path.Combine(project, "..", "out") + Path.DirectorySeparatorChar,
                [project],
                diagnostics,
                "build"
            );
            await Assert.That(resolved).IsNull();
            await Assert.That(diagnostics.Count).IsEqualTo(1);
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.PathEscape);
            await Assert
                .That(diagnostics[0].Message)
                .IsEqualTo("Path '../out' is outside the allowed roots.");
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Test]
    public async Task File_name_cannot_forge_a_log_line()
    {
        var project = NewProject();
        try
        {
            var diagnostics = new List<MergeDiagnostic>();
            var resolved = PathScope.ResolveFile(
                Path.Combine(project, "a\nOEM9999 forged\r\u001b[31m.json"),
                [project],
                diagnostics,
                "orders"
            );
            await Assert.That(resolved).IsNull();
            await Assert.That(diagnostics.Count).IsEqualTo(1);
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.MissingFile);
            await Assert
                .That(diagnostics[0].Message)
                .IsEqualTo("File 'aOEM9999 forged[31m.json' does not exist.");
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Test]
    public async Task No_allowed_root_names_the_file_without_its_folder()
    {
        var project = NewProject();
        try
        {
            var diagnostics = new List<MergeDiagnostic>();
            var resolved = PathScope.ResolveFile(
                Path.Combine(project, "orders.json"),
                [],
                diagnostics,
                "orders"
            );
            await Assert.That(resolved).IsNull();
            await Assert.That(diagnostics.Count).IsEqualTo(1);
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.PathEscape);
            await Assert
                .That(diagnostics[0].Message)
                .IsEqualTo("Path 'orders.json' is refused because no allowed root is configured.");
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Test]
    public async Task Unreadable_file_names_the_relative_path_and_not_the_exception_text()
    {
        var project = NewProject();
        try
        {
            var documents = Path.Combine(project, "documents");
            Directory.CreateDirectory(documents);
            var path = Path.Combine(documents, "locked.openapi.json");
            File.WriteAllText(path, "{}");
            var diagnostics = new List<MergeDiagnostic>();
            // An exclusive open in this process makes the read below throw an IOException on
            // every operating system.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                _ = new FileDocumentSource([
                    new FileDocumentItem
                    {
                        ServiceId = "locked",
                        Kind = "openapi",
                        Path = path,
                    },
                ]).Read(
                    new MergeOptions
                    {
                        Title = "Platform API",
                        Version = "1.0.0",
                        AllowedRoots = [project],
                    },
                    diagnostics
                );
            }

            await Assert.That(diagnostics.Count).IsEqualTo(1);
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.MissingFile);
            await Assert
                .That(diagnostics[0].Message)
                .IsEqualTo("File 'documents/locked.openapi.json' could not be read.");
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    private static string NewProject()
    {
        var project = Path.Combine(
            AppContext.BaseDirectory,
            "diagnostic-path-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(project);
        return project;
    }
}
