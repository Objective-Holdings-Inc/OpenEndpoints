using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Packaging.Tests;

/// <summary>
/// Issue #19 item 2: the packed <c>OpenEndpoints</c> package pins <c>OpenTransport.Serialization</c>
/// to an exact package version rather than an open range derived from a <c>ProjectReference</c>.
/// </summary>
public sealed class OpenEndpointsPackageTests
{
    private const string PINNED_SERIALIZATION_VERSION = "0.0.0-local.54d78aeed80d";

    private static readonly TimeSpan PackTimeout = TimeSpan.FromMinutes(5);

    [Test]
    public async Task The_packed_runtime_pins_OpenTransport_Serialization_to_an_exact_version()
    {
        var csproj = XDocument.Load(
            Path.Combine(RepoRoot.Path, "src", "OpenEndpoints", "OpenEndpoints.csproj")
        );
        var serializationProjectReferences = csproj
            .Descendants()
            .Where(static e =>
                e.Name.LocalName == "ProjectReference"
                && (e.Attribute("Include")?.Value ?? string.Empty).Contains(
                    "OpenTransport.Serialization",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            .ToArray();
        await Assert.That(serializationProjectReferences.Length).IsEqualTo(0);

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
            var dependency = nuspec
                .Descendants()
                .Single(static e =>
                    e.Name.LocalName == "dependency"
                    && e.Attribute("id")?.Value == "OpenTransport.Serialization"
                );
            var version = dependency.Attribute("version")?.Value ?? string.Empty;

            await Assert.That(version).IsEqualTo($"[{PINNED_SERIALIZATION_VERSION}]");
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

            await Assert.That(packageVersion).Contains("-local.54d78aeed80d");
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
