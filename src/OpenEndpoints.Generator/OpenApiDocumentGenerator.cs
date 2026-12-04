using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace OpenEndpoints.Generator;

/// <summary>
/// Incremental generator: discovers endpoints and groups, walks the registration graph,
/// and emits the OpenAPI 3.2 document as a constant when <c>OpenEndpointsDocument</c> is on.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class OpenApiDocumentGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(static output =>
        {
            output.AddSource("EmbeddedAttribute.g.cs", DocumentEmitter.EmbeddedAttributeSource);
            output.AddSource(
                "OpenEndpointsRootAttribute.g.cs",
                DocumentEmitter.RootAttributeSource
            );
        });

        var endpoints = context
            .SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => EndpointDiscovery.IsTypeDeclaration(node),
                static (syntaxContext, _) => EndpointDiscovery.AsEndpoint(syntaxContext)
            )
            .Where(static type => type is not null)
            .Select(static (type, _) => type!)
            .Collect();

        var groups = context
            .SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => EndpointDiscovery.IsTypeDeclaration(node),
                static (syntaxContext, _) => EndpointDiscovery.AsGroup(syntaxContext)
            )
            .Where(static type => type is not null)
            .Select(static (type, _) => type!)
            .Collect();

        var options = context.AnalyzerConfigOptionsProvider.Select(
            static (provider, _) => ReadOptions(provider.GlobalOptions)
        );

        var profiles = context
            .AdditionalTextsProvider.Where(static text => IsProfileFile(text.Path))
            .Select(static (text, token) => text.GetText(token)?.ToString() ?? string.Empty)
            .Collect();

        context.RegisterSourceOutput(
            context
                .CompilationProvider.Combine(endpoints)
                .Combine(groups)
                .Combine(options)
                .Combine(profiles),
            static (output, input) =>
            {
                var compilation = input.Left.Left.Left.Left;
                var endpointSymbols = input.Left.Left.Left.Right;
                var groupSymbols = input.Left.Left.Right;
                var documentOptions = input.Left.Right;
                var profileTexts = input.Right;
                Generate(
                    output,
                    compilation,
                    endpointSymbols,
                    groupSymbols,
                    documentOptions,
                    profileTexts
                );
            }
        );
    }

    private static bool IsProfileFile(string path)
    {
        var slash = path.LastIndexOfAny(['/', '\\']);
        var name = slash < 0 ? path : path.Substring(slash + 1);
        return string.Equals(
            name,
            "openendpoints.profile.json",
            StringComparison.OrdinalIgnoreCase
        );
    }

    internal static DocumentOptions ReadOptions(AnalyzerConfigOptions options)
    {
        options.TryGetValue("build_property.OpenEndpointsDocument", out var enabled);
        options.TryGetValue("build_property.OpenEndpointsDocumentTitle", out var title);
        options.TryGetValue("build_property.OpenEndpointsDocumentVersion", out var version);
        options.TryGetValue("build_property.OpenEndpointsGenericNaming", out var naming);
        var on = string.Equals(enabled?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        return new DocumentOptions(
            on,
            string.IsNullOrWhiteSpace(title) ? "API" : title!.Trim(),
            string.IsNullOrWhiteSpace(version) ? "0.1.0" : version!.Trim(),
            string.IsNullOrWhiteSpace(naming) ? null : naming!.Trim()
        );
    }

    private static void Generate(
        SourceProductionContext output,
        Compilation compilation,
        ImmutableArray<INamedTypeSymbol> endpoints,
        ImmutableArray<INamedTypeSymbol> groups,
        DocumentOptions options,
        ImmutableArray<string> profileTexts
    )
    {
        var diagnostics = new System.Collections.Generic.List<Diagnostic>();
        if (profileTexts.Length > 1)
        {
            output.ReportDiagnostic(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    Location.None,
                    "profile-invalid: more than one openendpoints.profile.json AdditionalFile"
                )
            );
            return;
        }

        var profileJson = profileTexts.Length == 1 ? profileTexts[0] : null;
        if (!DocumentProfile.TryLoad(profileJson, Location.None, diagnostics, out var profile))
        {
            foreach (var diagnostic in diagnostics)
            {
                output.ReportDiagnostic(diagnostic);
            }

            return;
        }

        options = new DocumentOptions(
            options.Enabled,
            options.Title,
            options.Version,
            options.GenericNamingOverride,
            profile
        );
        var (json, composeDiagnostics) = DocumentComposer.Compose(
            compilation,
            endpoints,
            groups,
            options
        );
        diagnostics.AddRange(composeDiagnostics);
        foreach (var diagnostic in diagnostics)
        {
            output.ReportDiagnostic(diagnostic);
        }

        if (json is null)
        {
            return;
        }

        output.AddSource(DocumentEmitter.HintName, DocumentEmitter.Source(json));
    }
}
