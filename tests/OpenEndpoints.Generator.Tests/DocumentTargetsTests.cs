// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

[NotInParallel("dotnet-build")]
public sealed class DocumentTargetsTests
{
    [Test]
    public async Task Design_time_build_does_not_write_the_document()
    {
        var folder = RepoRoot.TempFolder("targets-design");
        try
        {
            WriteProbe(folder);
            var result = Run(
                folder,
                "msbuild",
                Path.Combine(folder, "Probe.csproj"),
                "-restore",
                "-t:CoreCompile",
                "-p:DesignTimeBuild=true",
                "-p:SkipCompilerExecution=true",
                "-p:ProvideCommandLineArgs=true",
                "-p:BuildProjectReferences=false"
            );
            if (result.Exit != 0)
            {
                throw new InvalidOperationException(
                    "design-time CoreCompile failed:\n" + result.Output
                );
            }

            await Assert.That(result.Exit).IsEqualTo(0);
            await Assert
                .That(File.Exists(Path.Combine(folder, "wwwroot", "help", "v1", "openapi.json")))
                .IsFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Absolute_output_is_OE0101()
    {
        var folder = RepoRoot.TempFolder("targets-abs");
        try
        {
            WriteProbe(folder, output: "/tmp/oe-forbidden.json");
            var result = Run(folder, "build");
            await Assert.That(result.Exit).IsNotEqualTo(0);
            await Assert.That(result.Output.Contains("OE0101", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Two_relative_outputs_do_not_overlap()
    {
        var first = RepoRoot.TempFolder("targets-a");
        var second = RepoRoot.TempFolder("targets-b");
        try
        {
            WriteProbe(first, output: "wwwroot/help/v1/openapi.json");
            WriteProbe(second, output: "wwwroot/help/v2/openapi.json");
            var firstRun = Run(first, "build");
            var secondRun = Run(second, "build");
            await Assert.That(firstRun.Exit).IsEqualTo(0);
            await Assert.That(secondRun.Exit).IsEqualTo(0);
            var firstFile = Path.Combine(first, "wwwroot", "help", "v1", "openapi.json");
            var secondFile = Path.Combine(second, "wwwroot", "help", "v2", "openapi.json");
            await Assert.That(File.Exists(firstFile)).IsTrue();
            await Assert.That(File.Exists(secondFile)).IsTrue();
            await Assert
                .That(File.Exists(Path.Combine(first, "wwwroot", "help", "v2", "openapi.json")))
                .IsFalse();
            await Assert
                .That(File.Exists(Path.Combine(second, "wwwroot", "help", "v1", "openapi.json")))
                .IsFalse();
            var firstJson = await File.ReadAllTextAsync(firstFile);
            await Assert
                .That(firstJson.Contains("localhost", StringComparison.OrdinalIgnoreCase))
                .IsFalse();
            // Section G: the document does not depend on where the checkout is.
            var secondJson = await File.ReadAllTextAsync(secondFile);
            await Assert.That(secondJson).IsEqualTo(firstJson);
            foreach (var forbidden in new[] { first, second, RepoRoot.Path, "127.0.0.1" })
            {
                await Assert
                    .That(firstJson.Contains(forbidden, StringComparison.Ordinal))
                    .IsFalse();
            }
        }
        finally
        {
            Directory.Delete(first, recursive: true);
            Directory.Delete(second, recursive: true);
        }
    }

    [Test]
    [Arguments("Underscore;OfAnd", false)]
    [Arguments(";OfAnd", false)]
    [Arguments("Underscore#OfAnd", false)]
    [Arguments("underscore", false)]
    [Arguments("Underscore;OfAnd", true)]
    public async Task Invalid_OpenEndpointsGenericNaming_is_OE0021_before_CoreCompile(
        string genericNaming,
        bool documentEnabled
    )
    {
        var folder = RepoRoot.TempFolder("targets-naming");
        try
        {
            WriteProbe(
                folder,
                documentEnabled: documentEnabled,
                extraProperties: $"<OpenEndpointsGenericNaming>{genericNaming}</OpenEndpointsGenericNaming>"
            );
            var result = Run(folder, "build");
            await Assert.That(result.Exit).IsNotEqualTo(0);
            await Assert.That(result.Output.Contains("OE0021", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [Arguments("typo.profile.json", false, true, false, false)]
    [Arguments("typo.profile.json", false, false, false, false)]
    [Arguments("   ", true, false, false, false)]
    [Arguments(";typo.json", false, false, false, false)]
    [Arguments("#typo.json", false, false, false, false)]
    [Arguments("\nvalid.profile.json\n", true, false, true, false)]
    [Arguments("typo.profile.json", false, true, false, true)]
    public async Task Invalid_or_missing_OpenEndpointsProfile_in_msbuild_is_OE0021(
        string profileValue,
        bool passViaCli,
        bool documentEnabled,
        bool createValidProfile,
        bool addProjectListedDefaultProfile
    )
    {
        var folder = RepoRoot.TempFolder("targets-profile-invalid");
        try
        {
            if (createValidProfile)
            {
                File.WriteAllText(
                    Path.Combine(folder, "valid.profile.json"),
                    """{ "propertyNaming": "camelCase" }"""
                );
            }

            var extraItems = "";
            if (addProjectListedDefaultProfile)
            {
                File.WriteAllText(
                    Path.Combine(folder, "openendpoints.profile.json"),
                    """{ "propertyNaming": "camelCase" }"""
                );
                extraItems = """<AdditionalFiles Include="openendpoints.profile.json" />""";
            }

            WriteProbe(
                folder,
                documentEnabled: documentEnabled,
                extraProperties: passViaCli
                    ? ""
                    : $"<OpenEndpointsProfile>{profileValue}</OpenEndpointsProfile>",
                extraItems: extraItems
            );
            var result = passViaCli
                ? Run(folder, "build", $"-p:OpenEndpointsProfile={profileValue}")
                : Run(folder, "build");
            await Assert.That(result.Exit).IsNotEqualTo(0);
            await Assert.That(result.Output.Contains("OE0021", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Valid_OpenEndpointsProfile_is_accepted_and_wins_over_unmarked_default_profile(
        bool addUnmarkedDefaultProfile
    )
    {
        var folder = RepoRoot.TempFolder("targets-profile-valid");
        try
        {
            File.WriteAllText(
                Path.Combine(folder, "valid.profile.json"),
                """{ "propertyNaming": "PascalCase" }"""
            );
            var extraItems = "";
            if (addUnmarkedDefaultProfile)
            {
                File.WriteAllText(
                    Path.Combine(folder, "openendpoints.profile.json"),
                    """{ "propertyNaming": "camelCase" }"""
                );
                extraItems = """<AdditionalFiles Include="openendpoints.profile.json" />""";
            }

            WriteProbe(
                folder,
                extraProperties: "<OpenEndpointsProfile>valid.profile.json</OpenEndpointsProfile>",
                extraItems: extraItems
            );
            var result = Run(folder, "build");
            if (result.Exit != 0)
            {
                throw new InvalidOperationException(
                    "valid OpenEndpointsProfile build failed:\n" + result.Output
                );
            }

            await Assert.That(result.Exit).IsEqualTo(0);
            var docPath = Path.Combine(folder, "wwwroot", "help", "v1", "openapi.json");
            await Assert.That(File.Exists(docPath)).IsTrue();
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(docPath));
            var properties = document
                .RootElement.GetProperty("components"u8)
                .GetProperty("schemas"u8)
                .GetProperty("ProbeDto"u8)
                .GetProperty("properties"u8);
            await Assert.That(properties.TryGetProperty("Name"u8, out _)).IsTrue();
            await Assert.That(properties.TryGetProperty("name"u8, out _)).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void WriteProbe(
        string folder,
        string output = "wwwroot/help/v1/openapi.json",
        bool documentEnabled = true,
        string extraProperties = "",
        string extraItems = ""
    )
    {
        File.WriteAllText(Path.Combine(folder, "Directory.Build.props"), "<Project />\n");
        File.WriteAllText(Path.Combine(folder, "Directory.Build.targets"), "<Project />\n");
        var root = RepoRoot.Path;
        var configuration = new DirectoryInfo(
            AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)
        )
            .Parent!
            .Name;
        var documentTag = documentEnabled ? "true" : "false";
        var outputProperty = documentEnabled
            ? $"<OpenEndpointsDocumentOutput>{output}</OpenEndpointsDocumentOutput>"
            : "";
        File.WriteAllText(
            Path.Combine(folder, "Probe.csproj"),
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <GenerateDocumentationFile>false</GenerateDocumentationFile>
                <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
                <OpenEndpointsDocument>{{documentTag}}</OpenEndpointsDocument>
                <OpenEndpointsDocumentTitle>Probe</OpenEndpointsDocumentTitle>
                <OpenEndpointsDocumentVersion>0.1.0</OpenEndpointsDocumentVersion>
                {{outputProperty}}
                {{extraProperties}}
                <OpenEndpointsGenCommand>dotnet "{{Path.Combine(
                root,
                "src",
                "OpenEndpoints.Build",
                "bin",
                configuration,
                "net11.0",
                "OpenEndpoints.Build.dll"
            )}}"</OpenEndpointsGenCommand>
              </PropertyGroup>
              <ItemGroup>
                {{extraItems}}
                <FrameworkReference Include="Microsoft.AspNetCore.App" />
                <ProjectReference Include="{{Path.Combine(
                root,
                "src",
                "OpenEndpoints",
                "OpenEndpoints.csproj"
            )}}" />
                <ProjectReference
                  Include="{{Path.Combine(
                root,
                "src",
                "OpenEndpoints.Generator",
                "OpenEndpoints.Generator.csproj"
            )}}"
                  OutputItemType="Analyzer"
                  ReferenceOutputAssembly="false"
                />
              </ItemGroup>
              <Import Project="{{Path.Combine(
                root,
                "src",
                "OpenEndpoints.Generator",
                "build",
                "OpenEndpoints.Generator.props"
            )}}" />
              <Import Project="{{Path.Combine(
                root,
                "src",
                "OpenEndpoints.Generator",
                "build",
                "OpenEndpoints.Generator.targets"
            )}}" />
            </Project>
            """
        );
        File.WriteAllText(Path.Combine(folder, "Probe.cs"), Snippets.GetEndpoint());
    }

    private static (int Exit, string Output) Run(string folder, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.ArgumentList.Add("--verbosity");
        start.ArgumentList.Add("minimal");
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("dotnet failed to start");
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(120_000);
        return (process.ExitCode, output);
    }
}
