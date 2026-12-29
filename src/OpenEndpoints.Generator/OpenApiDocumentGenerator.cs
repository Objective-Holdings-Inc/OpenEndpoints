// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Immutable;
using System.Linq;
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

        var services = context
            .SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => EndpointDiscovery.IsTypeDeclaration(node),
                static (syntaxContext, _) => EndpointDiscovery.AsCatalogService(syntaxContext)
            )
            .Where(static type => type is not null)
            .Select(static (type, _) => type!)
            .Collect();

        var merged = context
            .AdditionalTextsProvider.Combine(context.AnalyzerConfigOptionsProvider)
            .Where(static pair => IsMergedDocument(pair.Right.GetOptions(pair.Left)))
            .Select(static (pair, token) => pair.Left.GetText(token)?.ToString())
            .Collect();
        context.RegisterSourceOutput(merged, static (output, texts) => EmitMerged(output, texts));

        var options = context.AnalyzerConfigOptionsProvider.Select(
            static (provider, _) => ReadOptions(provider.GlobalOptions)
        );

        var profiles = context
            .AdditionalTextsProvider.Combine(context.AnalyzerConfigOptionsProvider)
            .Select(
                static (pair, token) =>
                    ReadProfileCandidate(pair.Left, pair.Right.GetOptions(pair.Left), token)
            )
            .Where(static candidate => candidate.IsCandidate)
            .Collect();

        context.RegisterSourceOutput(
            context
                .CompilationProvider.Combine(endpoints)
                .Combine(groups)
                .Combine(services)
                .Combine(options)
                .Combine(profiles),
            static (output, input) =>
            {
                var compilation = input.Left.Left.Left.Left.Left;
                var endpointSymbols = input.Left.Left.Left.Left.Right;
                var groupSymbols = input.Left.Left.Left.Right;
                var serviceSymbols = input.Left.Left.Right;
                var documentOptions = input.Left.Right;
                var profileTexts = input.Right;
                Generate(
                    output,
                    compilation,
                    endpointSymbols,
                    groupSymbols,
                    serviceSymbols,
                    documentOptions,
                    profileTexts
                );
            }
        );
    }

    private static bool IsMergedDocument(AnalyzerConfigOptions options) =>
        options.TryGetValue("build_metadata.AdditionalFiles.OpenEndpointsMerged", out var flag)
        && string.Equals(flag?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    private static void EmitMerged(SourceProductionContext output, ImmutableArray<string?> texts)
    {
        if (texts.Length == 0)
        {
            return;
        }

        if (texts.Length > 1 || texts[0] is null)
        {
            output.ReportDiagnostic(
                OeDiagnostics.Error(
                    OeDiagnostics.MergedDocumentNotSingle,
                    Location.None,
                    texts.Length,
                    texts.Count(static t => t is not null)
                )
            );
            return;
        }

        output.AddSource(DocumentEmitter.MergedHintName, DocumentEmitter.MergedSource(texts[0]!));
    }

    private readonly struct ProfileCandidate
    {
        internal ProfileCandidate(bool isCandidate, bool hasMetadata, string? text)
        {
            IsCandidate = isCandidate;
            HasMetadata = hasMetadata;
            Text = text;
        }

        internal bool IsCandidate { get; }

        internal bool HasMetadata { get; }

        internal string? Text { get; }
    }

    private static ProfileCandidate ReadProfileCandidate(
        AdditionalText file,
        AnalyzerConfigOptions options,
        System.Threading.CancellationToken token
    )
    {
        var hasMetadata =
            options.TryGetValue("build_metadata.AdditionalFiles.OpenEndpointsProfile", out var flag)
            && string.Equals(flag?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        var isDefaultName = IsDefaultProfileFileName(file.Path);
        if (!hasMetadata && !isDefaultName)
        {
            return default;
        }

        return new ProfileCandidate(true, hasMetadata, file.GetText(token)?.ToString());
    }

    private static bool IsDefaultProfileFileName(string path)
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
        options.TryGetValue("build_property.OpenEndpointsProfile", out var profilePath);
        options.TryGetValue("build_property.OpenEndpointsCatalog", out var catalog);
        options.TryGetValue("build_property.OpenEndpointsCatalogTitle", out var catalogTitle);
        options.TryGetValue("build_property.OpenEndpointsCatalogVersion", out var catalogVersion);
        options.TryGetValue("build_property.OpenEndpointsRuntime", out var runtime);
        var on = string.Equals(enabled?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        var catalogOn = string.Equals(catalog?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        var documentTitle = string.IsNullOrWhiteSpace(title) ? "API" : title!.Trim();
        return new DocumentOptions(
            on,
            documentTitle,
            string.IsNullOrWhiteSpace(version) ? "0.1.0" : version!.Trim(),
            string.IsNullOrWhiteSpace(naming) ? null : naming!.Trim(),
            DocumentProfile.Default,
            catalogOn,
            string.IsNullOrWhiteSpace(catalogTitle) ? documentTitle : catalogTitle!.Trim(),
            string.IsNullOrWhiteSpace(catalogVersion) ? "1.0" : catalogVersion!.Trim(),
            string.Equals(runtime?.Trim(), "true", StringComparison.OrdinalIgnoreCase),
            profilePath is { Length: > 0 } ? profilePath : null
        );
    }

    private static void Generate(
        SourceProductionContext output,
        Compilation compilation,
        ImmutableArray<INamedTypeSymbol> endpoints,
        ImmutableArray<INamedTypeSymbol> groups,
        ImmutableArray<INamedTypeSymbol> services,
        DocumentOptions options,
        ImmutableArray<ProfileCandidate> profileCandidates
    )
    {
        if (
            options.GenericNamingOverride is not null
            && !string.Equals(
                options.GenericNamingOverride,
                SchemaNames.Underscore,
                StringComparison.Ordinal
            )
        )
        {
            output.ReportDiagnostic(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    Location.None,
                    "profile-invalid: OpenEndpointsGenericNaming must be Underscore"
                )
            );
            return;
        }

        var diagnostics = new System.Collections.Generic.List<Diagnostic>();
        var selectedProfiles = options.ProfilePath is not null
            ? profileCandidates.Where(static c => c.HasMetadata).ToImmutableArray()
            : profileCandidates;
        if (selectedProfiles.Length > 1)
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

        DocumentProfile profile;
        if (selectedProfiles.Length == 0)
        {
            if (options.ProfilePath is not null)
            {
                output.ReportDiagnostic(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        Location.None,
                        "profile-invalid: OpenEndpointsProfile file was not found"
                    )
                );
                return;
            }

            profile = DocumentProfile.Default;
        }
        else if (
            !DocumentProfile.TryLoad(
                selectedProfiles[0].Text,
                Location.None,
                diagnostics,
                out profile
            )
        )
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
            profile,
            options.CatalogEnabled,
            options.CatalogTitle,
            options.CatalogVersion,
            options.RuntimeEnabled,
            options.ProfilePath
        );
        // The hubs are read once for the catalog and for the generated runtime (the 405 routes of
        // the operations that list no rest), so each refusal is reported once.
        var hubServices =
            options.CatalogEnabled || options.RuntimeEnabled
                ? CatalogComposer.Read(compilation, services, diagnostics)
                : null;
        if (options.Enabled || options.RuntimeEnabled)
        {
            var graph = DocumentComposer.Route(compilation, endpoints, groups);
            diagnostics.AddRange(graph.Diagnostics);
            if (graph.Diagnostics.Count == 0 && options.Enabled)
            {
                var (json, composeDiagnostics) = DocumentComposer.Compose(
                    compilation,
                    graph,
                    options
                );
                diagnostics.AddRange(composeDiagnostics);
                if (json is not null)
                {
                    output.AddSource(DocumentEmitter.HintName, DocumentEmitter.Source(json));
                }
            }

            if (graph.Diagnostics.Count == 0 && options.RuntimeEnabled)
            {
                var (sources, runtimeDiagnostics) = RuntimeComposer.Compose(
                    compilation,
                    graph,
                    options.Enabled,
                    hubServices ?? []
                );
                diagnostics.AddRange(runtimeDiagnostics);
                foreach (var (hintName, source) in sources)
                {
                    output.AddSource(hintName, source);
                }
            }
        }

        if (options.CatalogEnabled)
        {
            var (catalogJson, catalogDiagnostics) = CatalogComposer.Compose(
                compilation,
                hubServices,
                options
            );
            diagnostics.AddRange(catalogDiagnostics);
            if (catalogJson is not null)
            {
                output.AddSource(
                    CatalogDocumentEmitter.HintName,
                    CatalogDocumentEmitter.Source(catalogJson)
                );
            }
        }

        foreach (var diagnostic in diagnostics)
        {
            output.ReportDiagnostic(diagnostic);
        }
    }
}
