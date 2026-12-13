// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using TUnit.Assertions;
using TUnit.Core;
using TUnit.Core.Enums;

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
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(diagnostics[0].Message)
                .IsEqualTo("File 'documents/locked.openapi.json' could not be read.");
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    // Permission bits are the Unix way to make a file unreadable; on Windows the exclusive open
    // above covers the same diagnostic.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_file_without_read_permission_is_OEM0004_and_not_a_crash()
    {
        var project = NewProject();
        var path = Path.Combine(project, "denied.openapi.json");
        try
        {
            File.WriteAllText(path, "{}");
            File.SetUnixFileMode(path, UnixFileMode.None);
            var diagnostics = new List<MergeDiagnostic>();

            var documents = new FileDocumentSource([
                new FileDocumentItem
                {
                    ServiceId = "denied",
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

            await Assert.That(documents.Count).IsEqualTo(0);
            await Assert.That(diagnostics.Count).IsEqualTo(1);
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(diagnostics[0].Message)
                .IsEqualTo("File 'denied.openapi.json' could not be read.");
        }
        finally
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Directory.Delete(project, recursive: true);
        }
    }

    [Test]
    public async Task A_control_character_in_any_diagnostic_text_cannot_forge_a_line()
    {
        var diagnostic = new MergeDiagnostic(
            OemCodes.DuplicatePathMethod,
            MergeSeverity.Error,
            "/paths/~1a\nOEM9999 forged",
            "Path '/a\r\nOEM9999 forged' is declared twice.\u001b[31m"
        );

        var line = DiagnosticText.Line(diagnostic);

        await Assert.That(line.Split('\n').Length).IsEqualTo(1);
        await Assert.That(line.Any(char.IsControl)).IsFalse();
        await Assert
            .That(line)
            .IsEqualTo(
                "OEM1101 /paths/~1a\\u000aOEM9999 forged Path '/a\\u000d\\u000aOEM9999 forged' is declared twice.\\u001b[31m"
            );
    }

    // A bidi control reorders the text around it in a terminal or a log viewer, and the Unicode
    // line and paragraph separators end a line in some viewers, so they are escaped as well.
    [Test]
    [Arguments(0x061C)]
    [Arguments(0x200E)]
    [Arguments(0x200F)]
    [Arguments(0x202A)]
    [Arguments(0x202B)]
    [Arguments(0x202C)]
    [Arguments(0x202D)]
    [Arguments(0x202E)]
    [Arguments(0x2066)]
    [Arguments(0x2067)]
    [Arguments(0x2068)]
    [Arguments(0x2069)]
    [Arguments(0x2028)]
    [Arguments(0x2029)]
    public async Task A_bidi_control_or_a_unicode_line_separator_is_escaped(int code)
    {
        var printable = DiagnosticText.Printable("a" + (char)code + "b");

        await Assert
            .That(printable)
            .IsEqualTo("a\\u" + code.ToString("x4", CultureInfo.InvariantCulture) + "b");
    }

    [Test]
    public async Task Ordinary_text_in_other_scripts_is_kept()
    {
        const string Text = "Pfad /d\u00e9j\u00e0/\u4e2d\u6587/\u05e9\u05dc\u05d5\u05dd";

        await Assert.That(DiagnosticText.Printable(Text)).IsEqualTo(Text);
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
