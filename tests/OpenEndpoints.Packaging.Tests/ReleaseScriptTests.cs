using System.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Packaging.Tests;

/// <summary>
/// The release logic the beta and production workflows run (<c>Scripts/Release.cs</c>), against a
/// scratch repository: beta numbering from the tags, and production refusing a commit that no beta
/// tag marks. Nothing is packed or published here; the folder-feed dry-run is in docs/releasing.md.
/// </summary>
// dotnet builds a file-based script into one shared cache: two runs at once collide on it.
[NotInParallel("file-based-scripts")]
public sealed class ReleaseScriptTests
{
    [Test]
    public async Task Production_refuses_a_commit_without_a_beta_tag()
    {
        var repo = NewRepository();
        try
        {
            var (exit, _, error) = Release("require-beta-tag", "--repo", repo);

            await Assert.That(exit).IsEqualTo(1);
            await Assert
                .That(error)
                .Contains(
                    "production must be promoted from a beta commit: no v1.2.3-beta.N tag on HEAD"
                );

            Git(repo, "tag v1.2.3-beta.1");
            await Assert.That(Release("require-beta-tag", "--repo", repo).Exit).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Test]
    public async Task A_beta_tag_of_another_version_does_not_admit_production()
    {
        var repo = NewRepository();
        try
        {
            Git(repo, "tag v1.2.2-beta.4");

            await Assert.That(Release("require-beta-tag", "--repo", repo).Exit).IsEqualTo(1);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Test]
    public async Task Beta_numbers_follow_the_highest_tag_of_the_version()
    {
        var repo = NewRepository();
        try
        {
            await Assert
                .That(Release("beta-version", "--repo", repo).Output.Trim())
                .IsEqualTo("1.2.3-beta.1");

            Git(repo, "tag v1.2.3-beta.2");
            Git(repo, "tag v1.2.3-beta.10");
            Git(repo, "tag v1.2.4-beta.40");

            await Assert
                .That(Release("beta-version", "--repo", repo).Output.Trim())
                .IsEqualTo("1.2.3-beta.11");
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Test]
    public async Task A_revision_that_looks_like_an_option_is_refused()
    {
        var repo = NewRepository();
        try
        {
            var (exit, _, error) = Release(
                "require-beta-tag",
                "--repo",
                repo,
                "--rev",
                "--format=%H"
            );

            await Assert.That(exit).IsEqualTo(2);
            await Assert.That(error).Contains("a revision does not start with '-'");
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Test]
    [Arguments("\" --output \"")]
    [Arguments(";x")]
    public async Task A_feed_path_msbuild_cannot_carry_is_refused_before_anything_is_written(
        string injected
    )
    {
        var repo = NewRepository();
        try
        {
            var feed = Path.Combine(repo, "f" + injected + Path.Combine(repo, "outside"));
            var before = Directory.GetFileSystemEntries(repo).Length;

            var (exit, _, error) = Release("dry-run", "beta", "--feed", feed, "--repo", repo);

            await Assert.That(exit).IsEqualTo(2);
            await Assert.That(error).Contains("a feed path holds no");
            await Assert.That(Directory.GetFileSystemEntries(repo).Length).IsEqualTo(before);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    private static string NewRepository()
    {
        var repo = RepoRoot.TempFolder("release");
        File.WriteAllText(Path.Combine(repo, "VERSION"), "1.2.3\n");
        Git(repo, "init --quiet");
        Git(repo, "add VERSION");
        Git(
            repo,
            "-c user.name=release-test -c user.email=noreply@objective.holdings commit --quiet -m init"
        );
        return repo;
    }

    private static (int Exit, string Output, string Error) Release(params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = RepoRoot.Path,
        };
        info.ArgumentList.Add(Path.Combine(RepoRoot.Path, "Scripts", "Release.cs"));
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.Result, error.Result);
    }

    private static void Git(string repo, string arguments)
    {
        using var process = Process.Start(
            new ProcessStartInfo("git", $"-C \"{repo}\" {arguments}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            }
        )!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {arguments} failed: {error}");
        }
    }
}
