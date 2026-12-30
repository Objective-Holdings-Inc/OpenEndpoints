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
/// Verifies the packed <c>OpenEndpoints</c> package is completely self-contained: zero
/// <c>OpenTransport</c> and zero <c>OpenSerializers</c> dependencies.
/// </summary>
public sealed class OpenEndpointsPackageTests
{
    private static readonly TimeSpan PackTimeout = TimeSpan.FromMinutes(5);

    [Test]
    public async Task The_packed_runtime_has_no_OpenTransport_or_OpenSerializers_dependencies()
    {
        var csproj = XDocument.Load(
            Path.Combine(RepoRoot.Path, "src", "OpenEndpoints", "OpenEndpoints.csproj")
        );
        var forbiddenRefs = csproj
            .Descendants()
            .Where(static e =>
                e.Name.LocalName is "ProjectReference" or "PackageReference"
                && (
                    (e.Attribute("Include")?.Value ?? string.Empty).Contains(
                        "OpenTransport",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || (e.Attribute("Include")?.Value ?? string.Empty).Contains(
                        "OpenSerializers",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            )
            .ToArray();
        await Assert.That(forbiddenRefs.Length).IsEqualTo(0);

        var folder = RepoRoot.TempFolder("openendpoints-pack");
        try
        {
            Pack(
                Path.Combine(RepoRoot.Path, "src", "OpenEndpoints", "OpenEndpoints.csproj"),
                folder
            );

            var packages = Directory.GetFiles(folder, "OpenEndpoints.*.nupkg");
            await Assert.That(packages.Length).IsEqualTo(1);

            using var archive = ZipFile.OpenRead(packages[0]);
            var nuspec = Read(archive, static name =>
                name.EndsWith(".nuspec", StringComparison.Ordinal)
            );
            var forbiddenDeps = nuspec
                .Descendants()
                .Where(static e =>
                    e.Name.LocalName == "dependency"
                    && (
                        (e.Attribute("id")?.Value ?? string.Empty).StartsWith(
                            "OpenTransport",
                            StringComparison.OrdinalIgnoreCase
                        )
                        || (e.Attribute("id")?.Value ?? string.Empty).StartsWith(
                            "OpenSerializers",
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                )
                .Select(static e => e.Attribute("id")?.Value)
                .ToArray();

            await Assert.That(forbiddenDeps).IsEmpty();
        }
        finally
        {
            RepoRoot.DeleteTempFolder(folder);
        }
    }

    [Test]
    public async Task The_packed_AI_adapter_packs_in_lockstep_with_OpenEndpoints()
    {
        var folder = RepoRoot.TempFolder("openendpoints-ai-pack");
        try
        {
            Pack(
                Path.Combine(RepoRoot.Path, "src", "OpenEndpoints.AI", "OpenEndpoints.AI.csproj"),
                folder
            );

            var packages = Directory.GetFiles(folder, "OpenEndpoints.AI.*.nupkg");
            await Assert.That(packages.Length).IsEqualTo(1);

            using var archive = ZipFile.OpenRead(packages[0]);
            var nuspec = Read(archive, static name =>
                name.EndsWith(".nuspec", StringComparison.Ordinal)
            );
            var dependency = nuspec
                .Descendants()
                .Single(static e =>
                    e.Name.LocalName == "dependency" && e.Attribute("id")?.Value == "OpenEndpoints"
                );
            var packageVersion = nuspec
                .Descendants()
                .Single(static e => e.Name.LocalName == "version")
                .Value;
            var dependencyVersion = dependency.Attribute("version")?.Value ?? string.Empty;

            await Assert.That(packageVersion).DoesNotContain("-local.");
            await Assert.That(dependencyVersion).IsEqualTo(packageVersion);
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

    private static void Pack(string projectPath, string output)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = RepoRoot.Path,
        };
        info.ArgumentList.Add("pack");
        info.ArgumentList.Add(projectPath);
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
