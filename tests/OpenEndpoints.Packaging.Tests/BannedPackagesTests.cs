// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;
using TUnit.Core.Enums;

namespace OpenEndpoints.Packaging.Tests;

/// <summary>
/// The banned-package gate of <c>Scripts/BannedTerms.cs</c>, run against scratch repositories: every
/// layout a project file allows, the lock file, <c>#:package</c> directives, and the exit codes with
/// and without the banned-terms pattern.
/// </summary>
// dotnet builds a file-based script into one shared cache: two runs at once collide on it.
[NotInParallel("file-based-scripts")]
public sealed class BannedPackagesTests
{
    private const string NO_TERM = "zz-no-such-term-zz";

    public static IEnumerable<Func<(string File, string Text, int Line)>> Hits()
    {
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="FluentAssertions" Version="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project(
                    "<PackageReference\n      Version=\"8.0.0\"\n      Include=\"FluentAssertions\"\n    />"
                ),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="xunit;FluentAssertions" Version="1" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="FluentAssertions.Json" Version="1" />"""),
                3
            );
        yield return () =>
            ("a.csproj", Project("<PackageReference Include='fluentassertions' Version='1' />"), 3);
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Update="FluentAssertions" Version="1" />"""),
                3
            );
        yield return () =>
            (
                "Directory.Packages.props",
                Project("""<PackageVersion Include="FluentAssertions" Version="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "Directory.Build.targets",
                Project("""<GlobalPackageReference Include="FluentAssertions" Version="1" />"""),
                3
            );
        yield return () =>
            (
                "a.fsproj",
                Project("""<PackageReference Include="FluentAssertions" Version="1" />"""),
                3
            );
        // The gaps of issue 18: a .proj file, a PackageDownload item, and element and attribute names in
        // another letter case (matched in any case so that no spelling evades the gate). Then the files
        // MSBuild imports on its own (X.csproj.user, shared project items) and an id with a "%XX" escape.
        yield return () =>
            (
                "Build.proj",
                Project("""<PackageReference Include="JsonSchema.Net" Version="9.7.1" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageDownload Include="Json.More.Net" Version="[3.1.0]" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<packagereference include="FluentAssertions" version="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PACKAGEVERSION UPDATE="FluentAssertions" VERSION="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj.user",
                Project("""<PackageReference Include="FluentAssertions" Version="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "Shared.projitems",
                Project("""<PackageReference Include="FluentAssertions" Version="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="%46luentAssertions" Version="8.0.0" />"""),
                3
            );
        // Found by the XML parse already; pinned because a pattern gate misses it.
        yield return () =>
            (
                "a.csproj",
                Project(
                    """<PackageReference Condition="$(A) > 1" Include="FluentAssertions" Version="8.0.0" />"""
                ),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="&#70;luentAssertions" Version="8.0.0" />"""),
                3
            );
        yield return () =>
            (
                "packages.lock.json",
                "{\n  \"version\": 1,\n  \"dependencies\": {\n    \"net11.0\": {\n      \"FluentAssertions\": { \"type\": \"Direct\" }\n    }\n  }\n}\n",
                5
            );
        yield return () =>
            (
                "Tool.cs",
                "#!/usr/bin/env dotnet\n#:package FluentAssertions@8.0.0\nSystem.Console.WriteLine();\n",
                2
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="JsonSchema.Net" Version="9.7.1" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="JsonPointer.Net" Version="7.1.0" />"""),
                3
            );
        yield return () =>
            (
                "a.csproj",
                Project("""<PackageReference Include="Json.More.Net" Version="3.1.0" />"""),
                3
            );
        yield return () =>
            (
                "Directory.Packages.props",
                Project("""<PackageVersion Include="JsonSchema.Net" Version="9.7.1" />"""),
                3
            );
        yield return () =>
            (
                "packages.lock.json",
                "{\n  \"version\": 1,\n  \"dependencies\": {\n    \"net11.0\": {\n      \"JsonPointer.Net\": { \"type\": \"Transitive\" }\n    }\n  }\n}\n",
                5
            );
        yield return () =>
            (
                "Tool.cs",
                "#!/usr/bin/env dotnet\n#:package Json.More.Net@3.1.0\nSystem.Console.WriteLine();\n",
                2
            );
        // Issue 61: another project type (any extension that ends in "proj"), a package an SDK restores
        // (the Sdk attribute of Project and Import, an Sdk element, global.json, #:sdk).
        foreach (var extension in new[] { "esproj", "shproj", "sqlproj", "msbuildproj" })
        {
            yield return () =>
                (
                    "a." + extension,
                    Project("""<PackageReference Include="FluentAssertions" Version="1" />"""),
                    3
                );
        }

        yield return () =>
            (
                "a.csproj",
                "<Project Sdk=\"FluentAssertions/1.0.0\">\n  <ItemGroup />\n</Project>\n",
                1
            );
        yield return () =>
            (
                "a.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk;JsonSchema.Net\">\n  <ItemGroup />\n</Project>\n",
                1
            );
        yield return () =>
            (
                "a.csproj",
                "<Project>\n  <Sdk Name=\"FluentAssertions\" Version=\"1\" />\n</Project>\n",
                2
            );
        yield return () =>
            (
                "a.props",
                "<Project>\n  <Import Sdk=\"FluentAssertions\" Project=\"Sdk.props\" />\n</Project>\n",
                2
            );
        yield return () =>
            (
                "global.json",
                "{\n  \"msbuild-sdks\": {\n    \"FluentAssertions\": \"1.0.0\"\n  }\n}\n",
                3
            );
        yield return () =>
            (
                "Tool.cs",
                "#!/usr/bin/env dotnet\n#:sdk FluentAssertions@1.0.0\nSystem.Console.WriteLine();\n",
                2
            );
    }

    [Test]
    [MethodDataSource(nameof(Hits))]
    public async Task A_banned_package_fails_with_its_file_and_line(
        string file,
        string text,
        int line
    )
    {
        var repo = Repository((file, text));
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains($"{file}:{line}: banned package");
            await Assert.That(output).Contains("banned-packages: 1 hit(s)");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A reference inside an XML comment is no reference, so a commented-out line does not fail the gate.
    [Test]
    public async Task A_reference_in_an_XML_comment_is_not_a_hit()
    {
        var repo = Repository(
            ("a.csproj", Project("<!-- <PackageReference Include=\"FluentAssertions\" /> -->"))
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(0);
            await Assert.That(output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // XmlReader.Create(string) reads its argument as a URI: "%41" would open aA.csproj and "#" cuts the
    // name, so the gate opens the file itself and reads exactly the tracked file.
    [Test]
    [Arguments("a%41.csproj")]
    [Arguments("a#b.csproj")]
    public async Task A_project_file_is_read_by_its_path_and_not_as_a_URI(string file)
    {
        // aA.csproj is clean: the URI form of "a%41.csproj" would read it and pass.
        var repo = Repository(
            (file, Project("""<PackageReference Include="FluentAssertions" Version="8.0.0" />""")),
            ("aA.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains($"{file}:3: banned package FluentAssertions");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A project file that is not XML cannot be checked, which is a failure, never "ok".
    [Test]
    public async Task A_project_file_that_is_not_well_formed_fails()
    {
        var repo = Repository(
            (
                "a.csproj",
                "<Project><ItemGroup><PackageReference Include=\"FluentAssertions\"></ItemGroup></Project>\n"
            )
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("a.csproj: not well-formed XML");
            await Assert.That(output).DoesNotContain("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A project file has no DTD. The gate must not expand one (an entity can hide an id, or grow
    // without bound), so a DTD is a file it cannot read.
    [Test]
    public async Task A_project_file_with_a_DTD_is_refused_and_not_expanded()
    {
        var repo = Repository(
            (
                "a.csproj",
                "<!DOCTYPE Project [<!ENTITY id \"FluentAssertions\">]>\n<Project><ItemGroup><PackageReference Include=\"&id;\" /></ItemGroup></Project>\n"
            )
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("a.csproj: not well-formed XML");
            await Assert.That(output).DoesNotContain("banned package");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    [Test]
    public async Task A_package_hit_fails_even_without_the_terms_pattern()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="FluentAssertions" Version="1" />"""))
        );
        try
        {
            var (exit, output, error) = Gate(repo, pattern: null);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("a.csproj:3: banned package FluentAssertions");
            await Assert.That(error).Contains("OE_BANNED_TERMS is not set");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    [Test]
    public async Task A_clean_repository_passes_and_without_the_pattern_is_a_usage_error()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />""")),
            ("Tool.cs", "#:package Spectre.Console@1.0.0\n")
        );
        try
        {
            var clean = Gate(repo, NO_TERM);
            await Assert.That(clean.Exit).IsEqualTo(0);
            await Assert.That(clean.Output).Contains("banned-packages: ok");
            await Assert.That(clean.Output).Contains("banned-terms: ok");

            var unset = Gate(repo, pattern: null);
            await Assert.That(unset.Exit).IsEqualTo(2);
            await Assert.That(unset.Output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    [Test]
    public async Task Packages_only_needs_no_pattern()
    {
        var clean = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        var banned = Repository(
            ("a.csproj", Project("""<PackageReference Include="FluentAssertions" Version="1" />"""))
        );
        try
        {
            await Assert.That(Gate(clean, pattern: null, packagesOnly: true).Exit).IsEqualTo(0);
            var hit = Gate(banned, pattern: null, packagesOnly: true);
            await Assert.That(hit.Exit).IsEqualTo(1);
            await Assert.That(hit.Error).DoesNotContain("OE_BANNED_TERMS");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(clean);
            RepoRoot.DeleteTempFolder(banned);
        }
    }

    // An SDK id in global.json is read from msbuild-sdks only: another key may hold any text.
    [Test]
    public async Task A_global_json_without_a_banned_sdk_passes()
    {
        var repo = Repository(
            (
                "global.json",
                "{\n  \"sdk\": { \"version\": \"11.0.100\" },\n  \"other\": { \"FluentAssertions\": \"1.0.0\" },\n  \"msbuild-sdks\": { \"Microsoft.Build.NoTargets\": \"3.7.0\" }\n}\n"
            )
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(0);
            await Assert.That(output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A file of another extension that a project imports by a literal path is read as a project
    // file, relative to the importing file.
    [Test]
    [Arguments("a.csproj", "deps.xml", "deps.xml")]
    [Arguments("sub/b.csproj", "../deps.xml", "deps.xml")]
    // MSBuild reads a backslash as a slash on every OS, splits at ";" and unescapes "%XX".
    [Arguments("src/a.csproj", "..\\build\\deps.xml", "build/deps.xml")]
    [Arguments("a.csproj", "x.props;deps.xml", "deps.xml")]
    [Arguments("a.csproj", "d%65ps.xml", "deps.xml")]
    // Issue 69: literal "$", unclosed "$(", and escaped "%24"/"%2A"/"%3F" are checked.
    [Arguments("a.csproj", "a$b.xml", "a$b.xml")]
    [Arguments("a.csproj", "a$(b.xml", "a$(b.xml")]
    [Arguments("a.csproj", "a%24(X).xml", "a$(X).xml")]
    // A name that starts with two dots is a file name, not the parent folder.
    [Arguments("a.csproj", "..deps.xml", "..deps.xml")]
    [Arguments("a.csproj", "..b/deps.xml", "..b/deps.xml")]
    public async Task A_file_a_project_imports_is_checked(
        string project,
        string import,
        string imported
    )
    {
        var repo = Repository(
            (project, Project($"<Import Project=\"{import}\" />")),
            (imported, Project("""<PackageReference Include="FluentAssertions" Version="1" />"""))
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains($"{imported}:3: banned package FluentAssertions");
            await Assert.That(output).Contains("banned-packages: 1 hit(s)");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // Issue 69: escaped "*" and "?" denote literal filename characters on Unix filesystems.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    [Arguments("a%2Ab.xml", "a*b.xml")]
    [Arguments("a%3Fb.xml", "a?b.xml")]
    public async Task An_escaped_wildcard_import_is_checked_on_unix(string import, string imported)
    {
        var repo = Repository(
            ("a.csproj", Project($"<Import Project=\"{import}\" />")),
            (imported, Project("""<PackageReference Include="FluentAssertions" Version="1" />"""))
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains($"{imported}:3: banned package FluentAssertions");
            await Assert.That(output).Contains("banned-packages: 1 hit(s)");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // Genuine MSBuild property expressions and wildcards cannot be resolved statically and are skipped.
    [Test]
    [Arguments("$(Prop)/deps.xml")]
    [Arguments("*.xml")]
    [Arguments("?.xml")]
    public async Task A_property_or_wildcard_import_is_skipped(string import)
    {
        var repo = Repository(
            ("a.csproj", Project($"<Import Project=\"{import}\" />")),
            ("deps.xml", Project("""<PackageReference Include="FluentAssertions" Version="1" />"""))
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(0);
            await Assert.That(output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A gitlink is a directory that git ls-files lists as a file: its content is not in this
    // repository, so its packages cannot be checked.
    [Test]
    public async Task A_submodule_fails()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        Run(
            "git",
            [
                "update-index",
                "--add",
                "--cacheinfo",
                "160000,1111111111111111111111111111111111111111,vendor",
            ],
            repo,
            null,
            null
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("vendor: a submodule, packages cannot be checked");
            await Assert.That(output).DoesNotContain("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A tracked link may point at a device or a pipe, so the gate never follows one: a link with a
    // name the gate reads (a project file, a lock file, global.json, a .cs file) fails, because what
    // MSBuild reads through it is not checked; a link with any other name is not read.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    [Arguments("link.csproj", 1)]
    [Arguments("Directory.Build.props", 1)]
    [Arguments("global.json", 1)]
    [Arguments("Tool.cs", 1)]
    [Arguments("README.md", 0)]
    public async Task A_tracked_symlink_that_the_gate_would_read_fails(string link, int exitCode)
    {
        var repo = RepoRoot.TempFolder("banned-packages");
        try
        {
            File.WriteAllText(
                Path.Combine(repo, "deps.xml"),
                Project("""<PackageReference Include="FluentAssertions" Version="1" />""")
            );
            File.CreateSymbolicLink(Path.Combine(repo, link), "deps.xml");
            Run("git", ["init", "--quiet"], repo, null, null);
            Run("git", ["add", "."], repo, null, null);

            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(exitCode);
            if (exitCode == 1)
            {
                await Assert
                    .That(output)
                    .Contains($"{link}: a symlink, packages behind it cannot be checked");
            }
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A literal import of a file that exists in the repository but that git does not track as a
    // regular file cannot be checked: that fails, it is not skipped.
    [Test]
    public async Task An_import_of_an_untracked_file_fails()
    {
        var repo = Repository(("a.csproj", Project("""<Import Project="gen.props" />""")));
        File.WriteAllText(
            Path.Combine(repo, "gen.props"),
            Project("""<PackageReference Include="FluentAssertions" Version="1" />""")
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains("a.csproj:3: imports gen.props, which is not a tracked regular file");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // MSBuild treats an unclosed "$(" as literal text, so an existing untracked file with that name fails closed.
    [Test]
    public async Task An_import_with_an_unclosed_property_of_an_untracked_file_fails()
    {
        var repo = Repository(("a.csproj", Project("""<Import Project="a$(b.xml" />""")));
        File.WriteAllText(
            Path.Combine(repo, "a$(b.xml"),
            Project("""<PackageReference Include="FluentAssertions" Version="1" />""")
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains("a.csproj:3: imports a$(b.xml, which is not a tracked regular file");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // MSBuild turns "%FF" into the one character U+00FF; a UTF-8 reading would leave it as it is.
    [Test]
    [RunOn(OS.Linux)]
    public async Task A_high_byte_escape_in_an_import_is_read_as_one_character()
    {
        var repo = Repository(
            ("a.csproj", Project("""<Import Project="d%FFeps.xml" />""")),
            (
                "d\u00FFeps.xml",
                Project("""<PackageReference Include="FluentAssertions" Version="1" />""")
            )
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("banned package FluentAssertions");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A path the file system cannot take is a failure with a message, never an unhandled exception.
    [Test]
    public async Task An_import_with_a_null_character_fails_with_a_message()
    {
        var repo = Repository(("a.csproj", Project("""<Import Project="a%00b.props" />""")));
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains("a.csproj:3: imports a path that cannot be resolved");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // An import that is only guarded by a condition and names no file is not a hit.
    [Test]
    public async Task An_import_of_a_file_that_does_not_exist_is_not_a_hit()
    {
        var repo = Repository(
            (
                "a.csproj",
                Project(
                    """<Import Project="missing.props" Condition="Exists('missing.props')" />"""
                )
            )
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(0);
            await Assert.That(output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // Two tracked names that differ in letter case are two files on Linux, and MSBuild picks the
    // one that is spelled in the import: the gate reads both.
    [Test]
    [RunOn(OS.Linux)]
    public async Task Every_tracked_spelling_of_an_imported_file_is_read()
    {
        var repo = Repository(
            ("a.csproj", Project("""<Import Project="deps.xml" />""")),
            ("DEPS.xml", Project("""<PackageReference Include="TUnit" Version="1" />""")),
            ("deps.xml", Project("""<PackageReference Include="FluentAssertions" Version="1" />"""))
        );
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("deps.xml:3: banned package FluentAssertions");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A file the gate cannot read is a failure with a message, never an unhandled exception.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    [Arguments("packages.lock.json", "{}")]
    [Arguments("Tool.cs", "System.Console.WriteLine();\n")]
    public async Task A_lock_or_source_file_that_cannot_be_read_fails_with_a_message(
        string file,
        string text
    )
    {
        Skip.When(IsRoot(), "chmod 000 does not deny reads to root");
        var repo = Repository((file, text));
        var path = Path.Combine(repo, file);
        File.SetUnixFileMode(path, UnixFileMode.None);
        try
        {
            var (exit, output, _) = Gate(repo, NO_TERM);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains($"{file}: could not be read, packages cannot be checked");
        }
        finally
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // --restored reads the project.assets.json files that a restore wrote: a package that
    // an allowed one depends on is there, in no tracked file.
    [Test]
    public async Task A_banned_package_in_the_restored_graph_fails_and_a_clean_graph_passes()
    {
        var banned = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        var clean = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            Directory.CreateDirectory(Path.Combine(banned, "obj"));
            File.WriteAllText(
                Path.Combine(banned, "obj", "project.assets.json"),
                "{\n  \"version\": 3,\n  \"libraries\": {\n    \"TUnit/1.0.0\": { \"type\": \"package\" },\n    \"FluentAssertions/8.0.0\": { \"type\": \"package\" }\n  }\n}\n"
            );
            Directory.CreateDirectory(Path.Combine(clean, "obj"));
            File.WriteAllText(
                Path.Combine(clean, "obj", "project.assets.json"),
                "{\n  \"version\": 3,\n  \"libraries\": {\n    \"TUnit/1.0.0\": { \"type\": \"package\" }\n  }\n}\n"
            );

            var hit = Gate(banned, pattern: null, restored: true);
            var ok = Gate(clean, pattern: null, restored: true);

            await Assert.That(hit.Exit).IsEqualTo(1);
            await Assert
                .That(hit.Output)
                .Contains("obj/project.assets.json:5: banned package FluentAssertions");
            await Assert.That(ok.Exit).IsEqualTo(0);
            await Assert.That(ok.Output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(banned);
            RepoRoot.DeleteTempFolder(clean);
        }
    }

    // The folder of an assets file is the project's choice (MSBuildProjectExtensionsPath), not always obj.
    [Test]
    public async Task A_restored_graph_outside_obj_is_read()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            Directory.CreateDirectory(Path.Combine(repo, "restore"));
            File.WriteAllText(
                Path.Combine(repo, "restore", "project.assets.json"),
                "{\n  \"libraries\": {\n    \"FluentAssertions/8.0.0\": { \"type\": \"package\" }\n  }\n}\n"
            );

            var (exit, output, _) = Gate(repo, pattern: null, restored: true);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains("restore/project.assets.json:3: banned package FluentAssertions");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // In-repo directory links (including .claude/skills -> ../.agents/skills) are skipped without
    // following because the walk scans their target folder directly, so they neither loop nor fail.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    public async Task A_restored_scan_does_not_follow_in_repo_links()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            Directory.CreateDirectory(Path.Combine(repo, "a"));
            Directory.CreateDirectory(Path.Combine(repo, ".agents", "skills"));
            Directory.CreateDirectory(Path.Combine(repo, ".claude"));
            File.CreateSymbolicLink(Path.Combine(repo, "a", "l1"), "..");
            File.CreateSymbolicLink(Path.Combine(repo, "a", "l2"), "..");
            File.CreateSymbolicLink(
                Path.Combine(repo, ".claude", "skills"),
                "../.agents/skills"
            );
            File.WriteAllText(
                Path.Combine(repo, "project.assets.json"),
                "{\n  \"libraries\": {\n    \"TUnit/1.0.0\": { \"type\": \"package\" }\n  }\n}\n"
            );

            var (exit, output, _) = Gate(
                repo,
                pattern: null,
                restored: true,
                limit: TimeSpan.FromSeconds(60)
            );

            await Assert.That(exit).IsEqualTo(0);
            await Assert.That(output).Contains("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A symlink loop cannot be resolved to an in-repo target and fails closed.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    public async Task A_restored_scan_fails_closed_on_a_symlink_loop()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            Directory.CreateDirectory(Path.Combine(repo, "a"));
            File.CreateSymbolicLink(Path.Combine(repo, "a", "loop1"), "loop2");
            File.CreateSymbolicLink(Path.Combine(repo, "a", "loop2"), "loop1");
            File.WriteAllText(
                Path.Combine(repo, "project.assets.json"),
                "{\n  \"libraries\": {\n    \"TUnit/1.0.0\": { \"type\": \"package\" }\n  }\n}\n"
            );

            var (exit, output, _) = Gate(
                repo,
                pattern: null,
                restored: true,
                limit: TimeSpan.FromSeconds(60)
            );

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains("a/loop1: a symlink, packages behind it cannot be checked");
            await Assert.That(output).DoesNotContain("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // Issue 69: a symlinked project directory, obj directory, or project.assets.json fails closed.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    [Arguments("linked-project")]
    [Arguments("obj")]
    [Arguments("project.assets.json")]
    public async Task A_restored_scan_fails_closed_on_a_symlinked_graph_path(string linkName)
    {
        var outside = RepoRoot.TempFolder("banned-packages-outside");
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            var outsideAssets = Path.Combine(outside, "project.assets.json");
            File.WriteAllText(
                outsideAssets,
                "{\n  \"libraries\": {\n    \"FluentAssertions/8.0.0\": { \"type\": \"package\" }\n  }\n}\n"
            );
            var target = linkName == "project.assets.json" ? outsideAssets : outside;
            File.CreateSymbolicLink(Path.Combine(repo, linkName), target);

            var (exit, output, _) = Gate(repo, pattern: null, restored: true);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(output)
                .Contains($"{linkName}: a symlink, packages behind it cannot be checked");
            await Assert.That(output).DoesNotContain("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
            RepoRoot.DeleteTempFolder(outside);
        }
    }

    // A folder the scan cannot read might hold the banned graph: that fails, it is not skipped.
    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_restored_scan_fails_on_a_folder_it_cannot_read()
    {
        Skip.When(IsRoot(), "chmod 000 does not deny reads to root");
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        var locked = Path.Combine(repo, "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(repo, "project.assets.json"), "{\"libraries\":{}}");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var (exit, output, _) = Gate(repo, pattern: null, restored: true);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("could not be read, packages cannot be checked");
        }
        finally
        {
            File.SetUnixFileMode(
                locked,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    // A restore that was not run has no graph to read: that is not "ok".
    [Test]
    public async Task Restored_with_no_assets_file_fails()
    {
        var repo = Repository(
            ("a.csproj", Project("""<PackageReference Include="TUnit" Version="1" />"""))
        );
        try
        {
            var (exit, output, _) = Gate(repo, pattern: null, restored: true);

            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(output).Contains("no project.assets.json found");
            await Assert.That(output).DoesNotContain("banned-packages: ok");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(repo);
        }
    }

    [Test]
    public async Task Outside_a_repository_git_ls_files_fails_and_is_not_ok()
    {
        var folder = Path.Combine(Path.GetTempPath(), "oe-gate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var (exit, output, error) = Gate(folder, NO_TERM, ceiling: folder);

            await Assert.That(exit).IsEqualTo(2);
            await Assert.That(error).Contains("git ls-files failed");
            await Assert.That(output).DoesNotContain("ok");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static bool IsRoot() =>
        !OperatingSystem.IsWindows()
        && Run("id", ["-u"], Path.GetTempPath(), pattern: null, ceiling: null).Output.Trim()
            == "0";

    private static string Project(string item) =>
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    "
        + item
        + "\n  </ItemGroup>\n</Project>\n";

    private static string Repository(params (string File, string Text)[] files)
    {
        var repo = RepoRoot.TempFolder("banned-packages");
        foreach (var (file, text) in files)
        {
            var path = Path.Combine(repo, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        Run("git", ["init", "--quiet"], repo, null, null);
        Run("git", ["add", "."], repo, null, null);
        return repo;
    }

    private static (int Exit, string Output, string Error) Gate(
        string directory,
        string? pattern,
        string? ceiling = null,
        bool packagesOnly = false,
        bool restored = false,
        TimeSpan? limit = null
    ) =>
        Run(
            "dotnet",
            restored ? [Path.Combine(RepoRoot.Path, "Scripts", "BannedTerms.cs"), "--restored"]
                : packagesOnly
                    ? [Path.Combine(RepoRoot.Path, "Scripts", "BannedTerms.cs"), "--packages-only"]
                : [Path.Combine(RepoRoot.Path, "Scripts", "BannedTerms.cs")],
            directory,
            pattern,
            ceiling,
            limit
        );

    private static (int Exit, string Output, string Error) Run(
        string file,
        string[] arguments,
        string directory,
        string? pattern,
        string? ceiling,
        TimeSpan? limit = null
    )
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = directory,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment.Remove("OE_BANNED_TERMS");
        if (pattern is not null)
        {
            info.Environment["OE_BANNED_TERMS"] = pattern;
        }

        if (ceiling is not null)
        {
            // stop git from finding a repository above the scratch folder
            info.Environment["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(ceiling);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (limit is { } deadline && !process.WaitForExit(deadline))
        {
            // Only the process this test started, and what it started.
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{file} did not end within {deadline}.");
        }

        process.WaitForExit();
        if (file == "git" && process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"git {string.Join(' ', arguments)} failed: {error.Result}"
            );
        }

        return (process.ExitCode, output.Result, error.Result);
    }
}
