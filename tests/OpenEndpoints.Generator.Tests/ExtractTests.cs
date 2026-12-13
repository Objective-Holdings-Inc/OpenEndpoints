// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using OpenEndpoints.Build;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class ExtractTests
{
    [Test]
    public async Task Relative_output_is_written_from_metadata()
    {
        var folder = RepoRoot.TempFolder("extract-ok");
        try
        {
            var assembly = EmitDocument(folder, "{\n  \"openapi\": \"3.2.0\"\n}\n");
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "wwwroot/help/v1/openapi.json",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Ok);
            var written = await File.ReadAllTextAsync(
                Path.Combine(folder, "wwwroot", "help", "v1", "openapi.json")
            );
            await Assert.That(written).IsEqualTo("{\n  \"openapi\": \"3.2.0\"\n}\n");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Unchanged_bytes_are_not_rewritten()
    {
        var folder = RepoRoot.TempFolder("extract-unchanged");
        try
        {
            var assembly = EmitDocument(folder, "{}\n");
            var target = "out.json";
            using var firstOut = new StringWriter();
            using var firstErr = new StringWriter();
            _ = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    target,
                    "--project-dir",
                    folder,
                ],
                folder,
                firstOut,
                firstErr
            );
            var path = Path.Combine(folder, target);
            var before = File.GetLastWriteTimeUtc(path);
            Thread.Sleep(20);
            using var secondOut = new StringWriter();
            using var secondErr = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    target,
                    "--project-dir",
                    folder,
                ],
                folder,
                secondOut,
                secondErr
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Ok);
            await Assert
                .That(secondOut.ToString().Contains("unchanged", StringComparison.Ordinal))
                .IsTrue();
            await Assert.That(File.GetLastWriteTimeUtc(path)).IsEqualTo(before);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Absolute_path_is_refused()
    {
        var folder = RepoRoot.TempFolder("extract-abs");
        try
        {
            var assembly = EmitDocument(folder, "{}\n");
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "/etc/passwd",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert
                .That(error.ToString().Contains("OE0101", StringComparison.Ordinal))
                .IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Path_that_escapes_the_project_is_refused()
    {
        var folder = RepoRoot.TempFolder("extract-escape");
        try
        {
            var assembly = EmitDocument(folder, "{}\n");
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "../outside.json",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert
                .That(error.ToString().Contains("OE0101", StringComparison.Ordinal))
                .IsTrue();
            await Assert.That(File.Exists(Path.Combine(folder, "..", "outside.json"))).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Both outputs go through the same check; the catalog output was not covered (issue 42).
    [Test]
    [Arguments("extract-document", "../outside.json")]
    [Arguments("extract-catalog", "../outside.json")]
    [Arguments("extract-document", "wwwroot/../../outside.json")]
    [Arguments("extract-catalog", "wwwroot/../../outside.json")]
    public async Task A_path_that_climbs_out_of_the_project_is_refused_for_both_outputs(
        string command,
        string target
    )
    {
        var folder = RepoRoot.TempFolder("extract-climb");
        try
        {
            var project = Path.Combine(folder, "project");
            Directory.CreateDirectory(project);
            var assembly = EmitDocument(folder, "{}\n");
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [command, "--assembly", assembly, "--output", target, "--project-dir", project],
                project,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert.That(error.ToString()).Contains("OE0101");
            await Assert.That(File.Exists(Path.Combine(folder, "outside.json"))).IsFalse();
            await Assert.That(Directory.Exists(Path.Combine(project, "wwwroot"))).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Folder_output_is_refused()
    {
        var folder = RepoRoot.TempFolder("extract-folder");
        try
        {
            var assembly = EmitDocument(folder, "{}\n");
            Directory.CreateDirectory(Path.Combine(folder, "wwwroot"));
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "wwwroot",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert
                .That(error.ToString().Contains("OE0101", StringComparison.Ordinal))
                .IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Symbolic_link_output_is_refused()
    {
        var folder = RepoRoot.TempFolder("extract-link");
        try
        {
            var assembly = EmitDocument(folder, "{}\n");
            var outside = Path.Combine(folder, "precious.json");
            await File.WriteAllTextAsync(outside, "keep");
            File.CreateSymbolicLink(Path.Combine(folder, "out.json"), outside);
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "out.json",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert
                .That(error.ToString().Contains("OE0101", StringComparison.Ordinal))
                .IsTrue();
            await Assert.That(await File.ReadAllTextAsync(outside)).IsEqualTo("keep");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Output_under_a_linked_ancestor_folder_is_refused()
    {
        var folder = RepoRoot.TempFolder("extract-link-ancestor");
        try
        {
            var assembly = EmitDocument(folder, "{}\n");
            var elsewhere = Path.Combine(folder, "elsewhere");
            Directory.CreateDirectory(Path.Combine(elsewhere, "deep"));
            var project = Path.Combine(folder, "project");
            Directory.CreateDirectory(project);
            Directory.CreateSymbolicLink(Path.Combine(project, "linked"), elsewhere);
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "linked/deep/out.json",
                    "--project-dir",
                    project,
                ],
                project,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert.That(error.ToString()).Contains("is in a folder that is a symbolic link");
            await Assert.That(File.Exists(Path.Combine(elsewhere, "deep", "out.json"))).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Missing_document_is_OE0102()
    {
        var folder = RepoRoot.TempFolder("extract-missing");
        try
        {
            var assembly = EmitEmpty(folder);
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "out.json",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert
                .That(error.ToString().Contains("OE0102", StringComparison.Ordinal))
                .IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Damaged_assembly_is_OE0103()
    {
        var folder = RepoRoot.TempFolder("extract-bad");
        try
        {
            var assembly = Path.Combine(folder, "bad.dll");
            await File.WriteAllBytesAsync(assembly, [0, 1, 2, 3]);
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = ExtractCli.Run(
                [
                    "extract-document",
                    "--assembly",
                    assembly,
                    "--output",
                    "out.json",
                    "--project-dir",
                    folder,
                ],
                folder,
                output,
                error
            );
            await Assert.That(exit).IsEqualTo(ExtractCli.Refused);
            await Assert
                .That(error.ToString().Contains("OE0103", StringComparison.Ordinal))
                .IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string EmitDocument(string folder, string json)
    {
        var source =
            "namespace OpenEndpoints.Generated { internal static class OpenEndpointsDocument { internal const string Json = "
            + Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(json, quote: true)
            + "; } }";
        return Emit(folder, "doc.dll", source);
    }

    private static string EmitEmpty(string folder) =>
        Emit(folder, "empty.dll", "internal static class Empty { }");

    private static string Emit(string folder, string name, string source)
    {
        var compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(name),
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview))],
            Trusted(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );
        var path = Path.Combine(folder, name);
        var result = compilation.Emit(path);
        if (!result.Success)
        {
            throw new InvalidOperationException(
                string.Join("\n", result.Diagnostics.Select(static d => d.ToString()))
            );
        }

        return path;
    }

    private static MetadataReference[] Trusted()
    {
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        return trusted
            .Split(Path.PathSeparator)
            .Where(static p => p.Length > 0)
            .Select(static p => MetadataReference.CreateFromFile(p))
            .ToArray();
    }
}
