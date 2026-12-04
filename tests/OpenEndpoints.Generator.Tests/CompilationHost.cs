using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using OpenEndpoints.Generator;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.Generator.Tests;

internal static class CompilationHost
{
    internal static CSharpCompilation Compile(params string[] sources)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Preview);
        var trees = new SyntaxTree[sources.Length];
        for (var i = 0; i < sources.Length; i++)
        {
            trees[i] = CSharpSyntaxTree.ParseText(
                sources[i],
                parse,
                path: "Probe"
                    + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ".cs"
            );
        }

        return CSharpCompilation.Create(
            "Probe",
            trees,
            References(),
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable
            )
        );
    }

    internal static (
        string? Json,
        ImmutableArray<Diagnostic> Diagnostics,
        CSharpCompilation Compilation
    ) Compose(params string[] sources) =>
        Compose(new DocumentOptions(true, "API", "0.1.0", SchemaNames.Underscore), sources);

    internal static (
        string? Json,
        ImmutableArray<Diagnostic> Diagnostics,
        CSharpCompilation Compilation
    ) Compose(DocumentOptions options, params string[] sources)
    {
        var compilation = Compile(sources);
        var endpoints = DiscoverEndpoints(compilation);
        var groups = DiscoverGroups(compilation);
        var (json, diagnostics) = DocumentComposer.Compose(compilation, endpoints, groups, options);
        return (json, diagnostics, compilation);
    }

    internal static DocumentOptions CatalogOptions(string title = "Chat", string version = "1.0") =>
        new(
            false,
            title,
            "0.1.0",
            SchemaNames.Underscore,
            DocumentProfile.Default,
            true,
            title,
            version
        );

    internal static (
        string? Json,
        ImmutableArray<Diagnostic> Diagnostics,
        CSharpCompilation Compilation
    ) ComposeCatalog(params string[] sources) => ComposeCatalog(CatalogOptions(), sources);

    internal static (
        string? Json,
        ImmutableArray<Diagnostic> Diagnostics,
        CSharpCompilation Compilation
    ) ComposeCatalog(DocumentOptions options, params string[] sources)
    {
        var compilation = Compile(sources);
        var services = DiscoverCatalogServices(compilation);
        var (json, diagnostics) = CatalogComposer.Compose(compilation, services, options);
        return (json, diagnostics, compilation);
    }

    internal static (
        string? Json,
        ImmutableArray<Diagnostic> Diagnostics,
        CSharpCompilation Compilation
    ) ComposeProfile(string profileJson, params string[] sources)
    {
        var parseDiagnostics = new List<Diagnostic>();
        if (!DocumentProfile.TryLoad(profileJson, Location.None, parseDiagnostics, out var profile))
        {
            return (null, parseDiagnostics.ToImmutableArray(), Compile(sources));
        }

        return Compose(new DocumentOptions(true, "API", "0.1.0", null, profile), sources);
    }

    internal static GeneratorDriverRunResult RunGenerator(
        string source,
        IReadOnlyDictionary<string, string>? properties = null
    )
    {
        var compilation = Compile(source);
        var options = properties ?? Defaults();
        var driver = CSharpGeneratorDriver
            .Create(
                generators: [new OpenApiDocumentGenerator().AsSourceGenerator()],
                parseOptions: (CSharpParseOptions)compilation.SyntaxTrees.First().Options
            )
            .WithUpdatedAnalyzerConfigOptions(new BuildProperties(options));
        // GeneratorDriver is immutable: the run result lives on the returned instance.
        var ran = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _);
        return ran.GetRunResult();
    }

    internal static Dictionary<string, string> Defaults() =>
        new(StringComparer.Ordinal)
        {
            ["build_property.OpenEndpointsDocument"] = "true",
            ["build_property.OpenEndpointsDocumentTitle"] = "API",
            ["build_property.OpenEndpointsDocumentVersion"] = "0.1.0",
            ["build_property.OpenEndpointsGenericNaming"] = SchemaNames.Underscore,
            ["build_property.OpenEndpointsCatalog"] = "false",
        };

    internal static Dictionary<string, string> CatalogProperties() =>
        new(StringComparer.Ordinal)
        {
            ["build_property.OpenEndpointsDocument"] = "false",
            ["build_property.OpenEndpointsCatalog"] = "true",
            ["build_property.OpenEndpointsCatalogTitle"] = "Chat",
            ["build_property.OpenEndpointsCatalogVersion"] = "1.0",
        };

    private static ImmutableArray<INamedTypeSymbol> DiscoverEndpoints(Compilation compilation)
    {
        var list = new List<INamedTypeSymbol>();
        foreach (var type in DeclaredTypes(compilation))
        {
            if (
                !type.IsAbstract
                && !type.IsGenericType
                && EndpointDiscovery.Implements(type, EndpointDiscovery.EndpointInterface)
            )
            {
                list.Add(type);
            }
        }

        return list.ToImmutableArray();
    }

    private static ImmutableArray<INamedTypeSymbol> DiscoverCatalogServices(Compilation compilation)
    {
        var list = new List<INamedTypeSymbol>();
        foreach (var type in DeclaredTypes(compilation))
        {
            if (
                !type.IsAbstract
                && !type.IsGenericType
                && EndpointDiscovery.Implements(type, EndpointDiscovery.CatalogServiceInterface)
            )
            {
                list.Add(type);
            }
        }

        return list.ToImmutableArray();
    }

    private static ImmutableArray<INamedTypeSymbol> DiscoverGroups(Compilation compilation)
    {
        var list = new List<INamedTypeSymbol>();
        foreach (var type in DeclaredTypes(compilation))
        {
            if (EndpointDiscovery.ImplementsGeneric(type, EndpointDiscovery.GroupInterface))
            {
                list.Add(type);
            }
        }

        return list.ToImmutableArray();
    }

    private static IEnumerable<INamedTypeSymbol> DeclaredTypes(Compilation compilation)
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (
                    node is TypeDeclarationSyntax syntax
                    && model.GetDeclaredSymbol(syntax) is INamedTypeSymbol type
                )
                {
                    yield return type;
                }
            }
        }
    }

    private static ImmutableArray<MetadataReference> References()
    {
        var list = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        foreach (var path in trusted.Split(Path.PathSeparator))
        {
            if (path.Length == 0 || !seen.Add(path))
            {
                continue;
            }

            list.Add(MetadataReference.CreateFromFile(path));
        }

        Add(list, seen, typeof(IEndpoint).Assembly.Location);
        Add(list, seen, typeof(OpenEndpoints.Abstractions.Outcome).Assembly.Location);
        return list.ToImmutableArray();
    }

    private static void Add(List<MetadataReference> list, HashSet<string> seen, string path)
    {
        if (seen.Add(path))
        {
            list.Add(MetadataReference.CreateFromFile(path));
        }
    }
}
