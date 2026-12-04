using System.Reflection;
using System.Xml.Linq;
using OpenEndpoints.Abstractions;
using OpenEndpoints.AI;
using OpenEndpoints.FluentValidation;
using OpenEndpoints.Merge;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Packaging.Tests;

public sealed class AotBaselineTests
{
    [Test]
    public async Task Package_status_table_matches_project_and_assembly_flags()
    {
        var root = FindRepoRoot();
        var defaultAot = ReadBool(
            Path.Combine(root, "src", "Directory.Build.props"),
            "IsAotCompatible"
        )
            ?? throw new InvalidOperationException(
                "src/Directory.Build.props must set IsAotCompatible."
            );
        await Assert.That(defaultAot).IsTrue();

        var rows = ReadPackageStatusTable(
            File.ReadAllText(Path.Combine(root, "docs", "aot-baseline.md"))
        );
        await Assert.That(rows.Count).IsEqualTo(7);

        foreach (var (package, compatible) in rows)
        {
            var csproj = Path.Combine(root, "src", package, package + ".csproj");
            await Assert.That(File.Exists(csproj)).IsTrue();

            var projectAot = ReadBool(csproj, "IsAotCompatible") ?? defaultAot;
            var projectTrimmable = ReadBool(csproj, "IsTrimmable") ?? projectAot;
            await Assert.That(projectAot).IsEqualTo(compatible);
            await Assert.That(projectTrimmable).IsEqualTo(compatible);

            var assembly = AssemblyOf(package);
            await Assert.That(MetadataFlag(assembly, "IsAotCompatible")).IsEqualTo(compatible);
            await Assert.That(MetadataFlag(assembly, "IsTrimmable")).IsEqualTo(compatible);
        }
    }

    private static Dictionary<string, bool> ReadPackageStatusTable(string markdown)
    {
        var rows = new Dictionary<string, bool>(StringComparer.Ordinal);
        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var i = 0;
        while (i < lines.Length && !lines[i].Contains("| Package |", StringComparison.Ordinal))
        {
            i++;
        }

        if (i + 2 >= lines.Length)
        {
            throw new InvalidOperationException("Package status table is missing.");
        }

        for (i += 2; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0 || line[0] != '|')
            {
                break;
            }

            var cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length < 3)
            {
                continue;
            }

            var package = cells[1].Trim('`');
            if (package.Length == 0)
            {
                continue;
            }

            rows[package] = !cells[2]
                .Contains("not compatible", StringComparison.OrdinalIgnoreCase);
        }

        return rows;
    }

    private static bool? ReadBool(string path, string property)
    {
        var value = XDocument.Load(path).Descendants(property).FirstOrDefault()?.Value;
        return value is null ? null : bool.Parse(value);
    }

    private static bool MetadataFlag(Assembly assembly, string name)
    {
        foreach (var attribute in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (attribute.Key == name)
            {
                return bool.Parse(attribute.Value ?? "false");
            }
        }

        return false;
    }

    private static Assembly AssemblyOf(string package) =>
        package switch
        {
            "OpenEndpoints.Abstractions" => typeof(Outcome).Assembly,
            "OpenEndpoints" => typeof(OpenEndpointsServiceCollectionExtensions).Assembly,
            "OpenEndpoints.FluentValidation" => typeof(FluentValidationRequestValidator<>).Assembly,
            "OpenEndpoints.AI" => typeof(AIExtensions).Assembly,
            "OpenEndpoints.Merge" => typeof(OpenApiBuilder).Assembly,
            "OpenEndpoints.Generator" =>
                typeof(OpenEndpoints.Generator.OpenApiDocumentGenerator).Assembly,
            "OpenEndpoints.Build" => typeof(OpenEndpoints.Build.DocumentExtractor).Assembly,
            _ => throw new InvalidOperationException($"No assembly mapped for {package}."),
        };

    private static string FindRepoRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "OpenEndpoints.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("OpenEndpoints.slnx was not found.");
    }
}
