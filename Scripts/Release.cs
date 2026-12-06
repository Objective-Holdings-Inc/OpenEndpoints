#!/usr/bin/env dotnet
// The release logic of the beta and production workflows, runnable locally against a folder feed.
// The workflows call it, so the dry-run and the real release share one implementation.
//   dotnet Scripts/Release.cs beta-version [--repo <dir>]
//       prints X.Y.Z-beta.N: X.Y.Z is the VERSION file, N the next number after the highest vX.Y.Z-beta.* tag
//   dotnet Scripts/Release.cs require-beta-tag [--repo <dir>] [--rev <rev>]
//       exit 0 when the commit (default HEAD) carries a vX.Y.Z-beta.N tag; production is only ever a beta commit
//   dotnet Scripts/Release.cs dry-run <beta|production> --feed <dir> [--repo <dir>] [--rev <rev>]
//       the release of that channel without tagging, pushing or publishing: computes the version (production
//       refuses a commit without a beta tag) and packs every package into the folder feed
// Exit 0 success, 1 refused, 2 usage.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

var arguments = new Queue<string>(args);
if (arguments.Count == 0)
{
    return Usage();
}

var command = arguments.Dequeue();
string? channel = command == "dry-run" && arguments.Count > 0 ? arguments.Dequeue() : null;
var repo = Directory.GetCurrentDirectory();
var rev = "HEAD";
string? feed = null;
while (arguments.Count > 0)
{
    var name = arguments.Dequeue();
    if (arguments.Count == 0)
    {
        return Usage();
    }

    var value = arguments.Dequeue();
    switch (name)
    {
        case "--repo":
            repo = Path.GetFullPath(value);
            break;
        case "--rev":
            if (value.StartsWith('-', StringComparison.Ordinal))
            {
                Console.Error.WriteLine(
                    $"--rev '{value}' is refused: a revision does not start with '-'"
                );
                return 2;
            }

            rev = value;
            break;
        case "--feed":
            // MSBuild strips quotes from and splits at ';' in a property value, so such a path
            // would not be the folder the packages land in.
            if (
                value.Contains('"', StringComparison.Ordinal)
                || value.Contains(';', StringComparison.Ordinal)
            )
            {
                Console.Error.WriteLine(
                    $"--feed '{value}' is refused: a feed path holds no '\"' and no ';'"
                );
                return 2;
            }

            feed = Path.GetFullPath(value);
            break;
        default:
            return Usage();
    }
}

var versionFile = Path.Combine(repo, "VERSION");
if (!File.Exists(versionFile))
{
    Console.Error.WriteLine("VERSION was not found in " + repo);
    return 2;
}

var baseVersion = File.ReadAllText(versionFile).Trim();
if (!Regex.IsMatch(baseVersion, @"^[0-9]+\.[0-9]+\.[0-9]+$"))
{
    Console.Error.WriteLine($"VERSION must be X.Y.Z, found '{baseVersion}'");
    return 2;
}

switch (command)
{
    case "beta-version":
        Console.WriteLine(NextBeta());
        return 0;
    case "require-beta-tag":
        return RequireBetaTag() ? 0 : 1;
    case "dry-run" when channel is "beta" or "production" && feed is not null:
        string version;
        if (channel == "production")
        {
            if (!RequireBetaTag())
            {
                return 1;
            }

            version = baseVersion;
        }
        else
        {
            version = NextBeta();
        }

        Directory.CreateDirectory(feed);
        var pack = Run(
            "dotnet",
            [
                "pack",
                Path.Combine(repo, "OpenEndpoints.slnx"),
                "--configuration",
                "Release",
                "-p:Version=" + version,
                "--output",
                feed,
            ],
            echo: true
        );
        if (pack.ExitCode != 0)
        {
            Console.Error.WriteLine("pack failed");
            return 1;
        }

        var packages = Directory.GetFiles(feed, "*." + version + ".nupkg");
        Console.WriteLine(
            $"dry-run {channel} {version}: {packages.Length} package(s) in the folder feed; nothing tagged, pushed or published"
        );
        return packages.Length > 0 ? 0 : 1;
    default:
        return Usage();
}

string NextBeta()
{
    var prefix = "v" + baseVersion + "-beta.";
    var highest = Git(["tag", "--list", prefix + "*"])
        .Select(tag => tag.Substring(prefix.Length))
        .Select(n =>
            int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0
        )
        .DefaultIfEmpty(0)
        .Max();
    return baseVersion + "-beta." + (highest + 1).ToString(CultureInfo.InvariantCulture);
}

bool RequireBetaTag()
{
    var pattern = new Regex("^v" + Regex.Escape(baseVersion) + @"-beta\.[0-9]+$");
    if (Git(["tag", "--points-at", rev]).Any(pattern.IsMatch))
    {
        return true;
    }

    Console.Error.WriteLine(
        $"production must be promoted from a beta commit: no v{baseVersion}-beta.N tag on {rev}"
    );
    return false;
}

IReadOnlyList<string> Git(string[] arguments)
{
    var result = Run("git", ["-C", repo, .. arguments], echo: false);
    if (result.ExitCode != 0)
    {
        throw new InvalidOperationException(
            "git " + string.Join(' ', arguments) + " failed: " + result.Error
        );
    }

    return result.Output.Split(
        '\n',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
    );
}

// Every argument is its own ArgumentList entry, so no value (a feed path, a revision) is re-parsed
// by a shell or split into further arguments.
static (int ExitCode, string Output, string Error) Run(string file, string[] arguments, bool echo)
{
    var info = new ProcessStartInfo(file)
    {
        RedirectStandardOutput = !echo,
        RedirectStandardError = !echo,
    };
    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    using var process = Process.Start(info)!;
    var output = echo ? "" : process.StandardOutput.ReadToEnd();
    var error = echo ? "" : process.StandardError.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, output, error);
}

static int Usage()
{
    Console.Error.WriteLine(
        "usage: dotnet Scripts/Release.cs beta-version | require-beta-tag [--rev <rev>] | dry-run <beta|production> --feed <dir> [--rev <rev>]  (all take --repo <dir>)"
    );
    return 2;
}
