// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Packaging.Tests;

/// <summary>
/// The merge tool package: its id sits under the reserved prefix <c>OpenEndpoints.</c> (a publishing key
/// scoped to the prefixes is refused for any other id), and the command a user types is still
/// <c>openendpoints-merge</c>.
/// </summary>
public sealed class MergeToolPackageTests
{
    private static readonly TimeSpan PackTimeout = TimeSpan.FromMinutes(5);

    [Test]
    public async Task The_package_id_is_under_the_reserved_prefix_and_the_command_is_unchanged()
    {
        var folder = RepoRoot.TempFolder("merge-tool-pack");
        try
        {
            Pack(folder);

            var packages = Directory.GetFiles(folder, "*.nupkg");
            await Assert.That(packages.Length).IsEqualTo(1);
            await Assert
                .That(Path.GetFileName(packages[0]))
                .StartsWith("OpenEndpoints.Merge.Tool.", StringComparison.Ordinal);

            using var archive = ZipFile.OpenRead(packages[0]);
            var nuspec = Read(archive, static name =>
                name.EndsWith(".nuspec", StringComparison.Ordinal)
            );
            await Assert
                .That(nuspec.Descendants().First(static e => e.Name.LocalName == "id").Value)
                .IsEqualTo("OpenEndpoints.Merge.Tool");

            var settings = Read(archive, static name =>
                name.EndsWith("/DotnetToolSettings.xml", StringComparison.Ordinal)
            );
            var command = settings.Descendants("Command").Single();
            await Assert.That(command.Attribute("Name")!.Value).IsEqualTo("openendpoints-merge");
            await Assert
                .That(command.Attribute("EntryPoint")!.Value)
                .IsEqualTo("openendpoints-merge.dll");

            var entryNames = archive.Entries.Select(static e => e.FullName).ToArray();
            foreach (
                var required in new[]
                {
                    "THIRD-PARTY-NOTICES.md",
                    "licenses/Apache-2.0.txt",
                    "licenses/Corvus.Text.Json-THIRD-PARTY-NOTICES.txt",
                    "licenses/MIT-regress.txt",
                    "licenses/Unicode-3.0.txt",
                }
            )
            {
                await Assert
                    .That(
                        entryNames.Any(name =>
                            string.Equals(name, required, StringComparison.Ordinal)
                        )
                    )
                    .IsTrue();
            }

            foreach (
                var assembly in new[]
                {
                    "/OpenTransport.Validation.dll",
                    "/Corvus.Text.Json.dll",
                    "/Corvus.Regex.Ecma262.dll",
                    "/NodaTime.dll",
                }
            )
            {
                await Assert
                    .That(
                        entryNames.Any(name =>
                            name.EndsWith(assembly, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    .IsTrue();
            }
        }
        finally
        {
            RepoRoot.DeleteTempFolder(folder);
        }
    }

    private static XDocument Read(ZipArchive archive, Func<string, bool> match)
    {
        using var stream = archive.Entries.Single(e => match(e.FullName)).Open();
        return XDocument.Load(stream);
    }

    // The build of the pack goes to its own folder, so it neither races with the solution build nor leaves
    // bin and obj folders behind, and no build server outlives the test.
    private static void Pack(string output)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = RepoRoot.Path,
        };
        info.ArgumentList.Add("pack");
        info.ArgumentList.Add(
            Path.Combine(
                RepoRoot.Path,
                "src",
                "OpenEndpoints.Merge.Tool",
                "OpenEndpoints.Merge.Tool.csproj"
            )
        );
        info.ArgumentList.Add("--output");
        info.ArgumentList.Add(output);
        info.ArgumentList.Add("--artifacts-path");
        info.ArgumentList.Add(Path.Combine(output, "build"));
        info.ArgumentList.Add("--disable-build-servers");
        info.ArgumentList.Add("--nologo");

        using var process = Process.Start(info)!;
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(PackTimeout))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException($"dotnet pack did not finish within {PackTimeout}.");
        }

        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"dotnet pack exited {process.ExitCode}: {standardOutput.Result}{standardError.Result}"
            );
        }
    }
}
