using System.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;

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

    private static string Project(string item) =>
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    "
        + item
        + "\n  </ItemGroup>\n</Project>\n";

    private static string Repository(params (string File, string Text)[] files)
    {
        var repo = RepoRoot.TempFolder("banned-packages");
        foreach (var (file, text) in files)
        {
            File.WriteAllText(Path.Combine(repo, file), text);
        }

        Run("git", ["init", "--quiet"], repo, null, null);
        Run("git", ["add", "."], repo, null, null);
        return repo;
    }

    private static (int Exit, string Output, string Error) Gate(
        string directory,
        string? pattern,
        string? ceiling = null,
        bool packagesOnly = false
    ) =>
        Run(
            "dotnet",
            packagesOnly
                ? [Path.Combine(RepoRoot.Path, "Scripts", "BannedTerms.cs"), "--packages-only"]
                : [Path.Combine(RepoRoot.Path, "Scripts", "BannedTerms.cs")],
            directory,
            pattern,
            ceiling
        );

    private static (int Exit, string Output, string Error) Run(
        string file,
        string[] arguments,
        string directory,
        string? pattern,
        string? ceiling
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
