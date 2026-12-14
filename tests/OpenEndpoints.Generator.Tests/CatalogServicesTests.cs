// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class CatalogServicesTests
{
    [Test]
    public async Task Sample_hub_catalog_snapshot_is_catalogcheck_clean()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(Snippets.ChatHub());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        var catalog = json!;
        await Assert
            .That(catalog.Contains("\"format\": \"1.0\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(catalog.Contains("\"services\": []", StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(catalog.Contains("\"shape\": \"duplex\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(catalog.Contains("\"name\": \"Chat\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(catalog.Contains("\"name\": \"Message\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(catalog.Contains("\"entry\": \"object\"", StringComparison.Ordinal))
            .IsTrue();

        var parsed = JsonNode.Parse(catalog)!.AsObject();
        var services = parsed["services"]!.AsArray();
        await Assert.That(services.Count).IsEqualTo(1);
        var chat = services[0]!.AsObject()["hubs"]![0]!.AsObject()["operations"]![0]!.AsObject();
        await Assert.That((string)chat["shape"]!).IsEqualTo("duplex");
        await Assert.That((string?)chat["request"]).IsEqualTo("Message");
        await Assert.That((string)chat["response"]!).IsEqualTo("Message");

        var golden = Path.Combine(RepoRoot.Path, "tests", "Golden", "chat.catalog.json");
        Directory.CreateDirectory(Path.GetDirectoryName(golden)!);
        if (!File.Exists(golden))
        {
            await File.WriteAllTextAsync(golden, catalog);
        }

        var expected = await File.ReadAllTextAsync(golden);
        await Assert.That(catalog).IsEqualTo(expected);
        await AssertCatalogCheck(catalog);
    }

    [Test]
    public async Task Sample_chat_wwwroot_catalog_is_non_empty()
    {
        var path = Path.Combine(
            RepoRoot.Path,
            "samples",
            "Sample.Chat",
            "wwwroot",
            "help",
            "v1",
            "catalog.json"
        );
        await Assert.That(File.Exists(path)).IsTrue();
        var json = await File.ReadAllTextAsync(path);
        await Assert.That(json.Contains("\"services\": []", StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(json.Contains("\"shape\": \"duplex\"", StringComparison.Ordinal))
            .IsTrue();
        await AssertCatalogCheck(json);
    }

    [Test]
    public async Task Duplex_listing_rest_is_OE0034_and_does_not_emit_catalog()
    {
        await AssertRefusesCatalog(
            Snippets.ChatHub(transports: """["rest", "websocket", "webtransport"]"""),
            "OE0034"
        );
    }

    [Test]
    public async Task Hub_unary_on_rest_only_is_OE0034_and_does_not_emit_catalog()
    {
        await AssertRefusesCatalog(
            Snippets.ChatHub(shape: "OperationShapes.Unary", transports: """["rest"]"""),
            "OE0034"
        );
    }

    [Test]
    [Arguments("OperationShapes.Unary", "unary", "EndpointMethods.Get")]
    [Arguments("OperationShapes.ServerStream", "server-stream", "EndpointMethods.Post")]
    [Arguments("OperationShapes.ClientStream", "client-stream", "EndpointMethods.Post")]
    public async Task A_hub_operation_of_a_non_duplex_shape_may_list_the_session_pair_only(
        string shape,
        string wireShape,
        string method
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                shape: shape,
                method: method,
                transports: """["websocket", "webtransport"]"""
            )
        );

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        var operation = OperationsOf(json!).Single();
        await Assert.That((string)operation["shape"]!).IsEqualTo(wireShape);
        await Assert
            .That(operation["transports"]!.AsArray().Select(static t => (string)t!))
            .IsEquivalentTo(new[] { "websocket", "webtransport" });
        await AssertCatalogCheck(json!);
    }

    [Test]
    public async Task A_hub_keeps_rest_on_the_operations_that_list_it_beside_session_only_ones()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                shape: "OperationShapes.Unary",
                transports: """["websocket", "webtransport"]""",
                extraOps: Snippets.SessionOnlyAndRestOperations
            )
        );

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        var transports = OperationsOf(json!)
            .ToDictionary(
                static o => (string)o["name"]!,
                static o =>
                    string.Join(",", o["transports"]!.AsArray().Select(static t => (string)t!)),
                StringComparer.Ordinal
            );
        await Assert.That(transports["Chat"]).IsEqualTo("websocket,webtransport");
        await Assert.That(transports["Collect"]).IsEqualTo("websocket,webtransport");
        await Assert.That(transports["Follow"]).IsEqualTo("websocket,webtransport");
        await Assert.That(transports["Total"]).IsEqualTo("rest,websocket,webtransport");
        await Assert.That(transports["Watch"]).IsEqualTo("websocket,webtransport");
        await AssertCatalogCheck(json!);
    }

    [Test]
    public async Task The_shared_validator_accepts_the_spec_fixture_of_session_only_hub_operations()
    {
        await AssertCatalogCheck(
            await File.ReadAllTextAsync(SpecFixture.Path("session-only-hub.catalog.json"))
        );
    }

    [Test]
    [Arguments("OperationShapes.Unary", "unary")]
    [Arguments("OperationShapes.ServerStream", "server-stream")]
    [Arguments("OperationShapes.ClientStream", "client-stream")]
    public async Task A_hub_operation_that_lists_rest_without_the_session_pair_is_refused_with_the_rule_it_breaks(
        string shape,
        string wireShape
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                shape: shape,
                method: "EndpointMethods.Post",
                transports: """["rest"]"""
            )
        );

        await Assert.That(json).IsNull();
        var diagnostic = diagnostics.Single(static d => d.Id == "OE0034");
        await Assert
            .That(diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
            .IsEqualTo(
                $"invalid-transports: 'ChatOperation' ({wireShape}) lists [rest]; OT-CAT-061: a {wireShape} hub operation is on the session pair and may also list rest: websocket, webtransport or rest, websocket, webtransport"
            );
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsFalse();
    }

    [Test]
    public async Task A_duplex_hub_operation_listing_rest_is_refused_with_the_rule_it_breaks()
    {
        var (_, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(transports: """["rest", "websocket", "webtransport"]""")
        );

        await Assert
            .That(
                diagnostics
                    .Single(static d => d.Id == "OE0034")
                    .GetMessage(System.Globalization.CultureInfo.InvariantCulture)
            )
            .IsEqualTo(
                "invalid-transports: 'ChatOperation' (duplex) lists [rest, websocket, webtransport]; OT-CAT-061: a duplex operation is not projectable to REST and lists exactly the session pair: websocket, webtransport"
            );
    }

    [Test]
    [Arguments("EndpointMethods.Put")]
    [Arguments("EndpointMethods.FormPost")]
    public async Task Put_and_FormPost_are_OE0031_and_are_not_rewritten_to_POST(string method)
    {
        await AssertRefusesCatalog(Snippets.ChatHub(method: method), "OE0031");
    }

    [Test]
    public async Task Problem_status_outside_vocabulary_is_OE0031_and_does_not_emit_catalog()
    {
        await AssertRefusesCatalog(
            Snippets.ChatHub(problems: "[HttpStatusCode.ImATeapot]"),
            "OE0031"
        );
    }

    [Test]
    public async Task Implied_405_and_500_are_omitted_and_catalog_is_emitted()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                problems: "[HttpStatusCode.MethodNotAllowed, HttpStatusCode.InternalServerError, HttpStatusCode.Unauthorized]"
            )
        );
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        await Assert.That(json!.Contains("405", StringComparison.Ordinal)).IsFalse();
        await Assert.That(json.Contains("500", StringComparison.Ordinal)).IsFalse();
        await Assert.That(json.Contains("401", StringComparison.Ordinal)).IsTrue();
        await AssertCatalogCheck(json);
    }

    [Test]
    public async Task Record_hub_without_ot_cat_080_is_diagnostic_and_does_not_emit_catalog()
    {
        await AssertRefusesCatalog(
            Snippets.ChatHub(hubIfaces: "IRecordHub<Message, Message>"),
            "OE0031"
        );
    }

    [Test]
    public async Task Record_hub_satisfying_ot_cat_080_emits_record()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(Snippets.RecordHub());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        var catalog = json!;
        await Assert.That(catalog.Contains("\"record\"", StringComparison.Ordinal)).IsTrue();
        await Assert
            .That(catalog.Contains("\"type\": \"Note\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(catalog.Contains("\"patch\": \"NotePatch\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(catalog.Contains("\"name\": \"Open\"", StringComparison.Ordinal))
            .IsTrue();
        await AssertCatalogCheck(catalog);
    }

    [Test]
    public async Task Missing_hub_metadata_is_OE0030_and_does_not_emit_empty_services()
    {
        var source = Snippets.ChatHub("DateTime.UtcNow.ToString()");
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0030")).IsTrue();
        await Assert.That(json).IsNull();

        var result = CompilationHost.RunGenerator(source, CompilationHost.CatalogProperties());
        await Assert.That(result.Diagnostics.Any(static d => d.Id == "OE0030")).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s => s.HintName == "OpenEndpointsCatalog.g.cs")
            )
            .IsFalse();
        foreach (var sourceFile in result.Results[0].GeneratedSources)
        {
            await Assert
                .That(
                    sourceFile
                        .SourceText.ToString()
                        .Contains("\"services\": []", StringComparison.Ordinal)
                )
                .IsFalse();
        }
    }

    [Test]
    public async Task OpenTransport_net_hub_generator_compiles_stubs_from_the_emitted_file()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(Snippets.ChatHub());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();

        var hubgen = HubGeneratorProject();
        var folder = RepoRoot.TempFolder("hubgen-stubs");
        try
        {
            var catalogPath = Path.Combine(folder, "catalog.json");
            await File.WriteAllTextAsync(catalogPath, json);
            var output = Path.Combine(folder, "out");
            Directory.CreateDirectory(output);
            var generate = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "dotnet",
                    ArgumentList =
                    {
                        "run",
                        "--project",
                        hubgen,
                        "-c",
                        "Release",
                        "--",
                        "generate",
                        "--catalog",
                        catalogPath,
                        "--output",
                        output,
                        "--namespace",
                        "Chat.Generated",
                    },
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(hubgen)!,
                }
            );
            await Assert.That(generate).IsNotNull();
            var stdout = await generate!.StandardOutput.ReadToEndAsync();
            var stderr = await generate.StandardError.ReadToEndAsync();
            await generate.WaitForExitAsync();
            if (generate.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "hubgen generate failed ("
                        + generate.ExitCode.ToString(
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                        + "): "
                        + stdout
                        + stderr
                );
            }

            var netRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(hubgen)!, ".."));
            var session = Path.Combine(
                netRoot,
                "OpenTransport.Session",
                "OpenTransport.Session.csproj"
            );
            var serialization = Path.Combine(
                netRoot,
                "OpenTransport.Serialization",
                "OpenTransport.Serialization.csproj"
            );
            var generator = Path.Combine(
                netRoot,
                "OpenTransport.Serialization.Generator",
                "OpenTransport.Serialization.Generator.csproj"
            );
            await File.WriteAllTextAsync(
                Path.Combine(folder, "Directory.Build.props"),
                "<Project />\n"
            );
            await File.WriteAllTextAsync(
                Path.Combine(folder, "Directory.Build.targets"),
                "<Project />\n"
            );
            var stubProject = Path.Combine(folder, "Stubs.csproj");
            await File.WriteAllTextAsync(
                stubProject,
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>enable</Nullable>
                    <IsAotCompatible>false</IsAotCompatible>
                    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                    <GenerateDocumentationFile>false</GenerateDocumentationFile>
                    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup>
                    <Compile Include="out/**/*.cs" />
                    <ProjectReference Include="
                """
                    + session
                    + """
                        " />
                        <ProjectReference Include="
                    """
                    + serialization
                    + """
                        " />
                        <ProjectReference Include="
                    """
                    + generator
                    + """
                        " OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                      </ItemGroup>
                    </Project>
                    """
            );
            var build = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "dotnet",
                    ArgumentList = { "build", stubProject, "-c", "Release", "--nologo" },
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    WorkingDirectory = folder,
                }
            );
            await Assert.That(build).IsNotNull();
            var buildOut = await build!.StandardOutput.ReadToEndAsync();
            var buildErr = await build.StandardError.ReadToEndAsync();
            await build.WaitForExitAsync();
            if (build.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "stub compile failed ("
                        + build.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "): "
                        + buildOut
                        + buildErr
                );
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task AssertRefusesCatalog(string source, string code)
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);
        await Assert.That(diagnostics.Any(d => d.Id == code)).IsTrue();
        await Assert.That(json).IsNull();

        var result = CompilationHost.RunGenerator(source, CompilationHost.CatalogProperties());
        await Assert.That(result.Diagnostics.Any(d => d.Id == code)).IsTrue();
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s => s.HintName == "OpenEndpointsCatalog.g.cs")
            )
            .IsFalse();
        foreach (var sourceFile in result.Results[0].GeneratedSources)
        {
            await Assert
                .That(
                    sourceFile
                        .SourceText.ToString()
                        .Contains("\"services\": []", StringComparison.Ordinal)
                )
                .IsFalse();
        }
    }

    // The operations of the one hub of the one service of an emitted catalog.
    private static JsonObject[] OperationsOf(string catalog) =>
        JsonNode.Parse(catalog)!.AsObject()["services"]![0]!.AsObject()["hubs"]![0]!.AsObject()[
            "operations"
        ]!
            .AsArray()
            .Select(static o => o!.AsObject())
            .ToArray();

    private static async Task AssertCatalogCheck(string catalog)
    {
        var findings = new OpenTransport.Validation.CatalogChecker().Check(catalog);
        await Assert
            .That(
                string.Join(
                    "\n",
                    findings.Select(static f => f.Code + " " + f.Path + " " + f.Message)
                )
            )
            .IsEqualTo(string.Empty);
    }

    // The OpenTransport.NET checkout the generator project resolved (OPENTRANSPORT_NET, else a sibling folder).
    private static string HubGeneratorProject()
    {
        var root = typeof(CatalogServicesTests)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(static a => a.Key == "OpenTransportNetRoot")
            ?.Value;
        if (string.IsNullOrEmpty(root))
        {
            throw new InvalidOperationException(
                "The OpenTransport.NET checkout was not found: set OPENTRANSPORT_NET to its path."
            );
        }

        var folder = Path.Combine(root, "src", "OpenTransport.ClientGenerator");
        if (!File.Exists(Path.Combine(folder, "Emit", "ServiceEmitter.cs")))
        {
            throw new InvalidOperationException(
                $"{root} has no hub service generator (src/OpenTransport.ClientGenerator/Emit/ServiceEmitter.cs): set OPENTRANSPORT_NET to an OpenTransport.NET checkout that holds it."
            );
        }

        return Path.Combine(folder, "OpenTransport.ClientGenerator.csproj");
    }
}
