// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using BenchmarkDotNet.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using OpenEndpoints.Generator;

namespace OpenEndpoints.Benchmarks;

[MemoryDiagnoser]
public class GeneratorBenchmarks
{
    private CSharpCompilation? _baseCompilation;
    private CSharpCompilation? _editedCompilation;
    private CSharpParseOptions _parseOptions = new(LanguageVersion.Preview);
    private AnalyzerConfigOptionsProvider _optionsProvider =
        BenchmarkFixtures.CreateGeneratorOptionsProvider();
    private GeneratorDriver? _warmDriver;

    [Params(10, 50)]
    public int EndpointCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _baseCompilation = BenchmarkFixtures.CreateGeneratorCompilation(
            EndpointCount,
            helperRevision: 1,
            out var initialHelperTree
        );
        _parseOptions = (CSharpParseOptions)initialHelperTree.Options;
        var editedHelperTree = BenchmarkFixtures.CreateHelperSyntaxTree(2, _parseOptions);
        _editedCompilation = _baseCompilation.ReplaceSyntaxTree(
            initialHelperTree,
            editedHelperTree
        );
        _optionsProvider = BenchmarkFixtures.CreateGeneratorOptionsProvider();

        var initialDriver = CreateDriver();
        _warmDriver = initialDriver.RunGenerators(_baseCompilation);
    }

    [Benchmark(Description = "Generator cold run")]
    public int ColdGeneration()
    {
        var compilation =
            _baseCompilation
            ?? throw new InvalidOperationException("Benchmark setup has not run.");
        var driver = CreateDriver();
        var run = driver.RunGenerators(compilation).GetRunResult();
        return VerifyGeneratedSources(run);
    }

    /// <summary>
    /// Measures a warm driver run after an unrelated syntax-tree edit. Because
    /// <see cref="OpenApiDocumentGenerator" /> combines <c>CompilationProvider</c>, syntax-node
    /// caches hit while <c>Generate</c> still re-runs on compilation change.
    /// </summary>
    [Benchmark(Description = "Generator warm run (unrelated syntax edit)")]
    public int IncrementalNonEndpointEdit()
    {
        var warmDriver =
            _warmDriver ?? throw new InvalidOperationException("Benchmark setup has not run.");
        var edited =
            _editedCompilation
            ?? throw new InvalidOperationException("Benchmark setup has not run.");
        var run = warmDriver.RunGenerators(edited).GetRunResult();
        return VerifyGeneratedSources(run);
    }

    private GeneratorDriver CreateDriver() =>
        CSharpGeneratorDriver.Create(
            generators: [new OpenApiDocumentGenerator().AsSourceGenerator()],
            parseOptions: _parseOptions,
            optionsProvider: _optionsProvider
        );

    private static int VerifyGeneratedSources(GeneratorDriverRunResult run)
    {
        var generated = run.Results[0].GeneratedSources;
        for (var i = 0; i < generated.Length; i++)
        {
            if (
                string.Equals(
                    generated[i].HintName,
                    "OpenEndpointsDocument.g.cs",
                    StringComparison.Ordinal
                )
            )
            {
                return generated.Length;
            }
        }

        throw new InvalidOperationException(
            "OpenApiDocumentGenerator did not emit OpenEndpointsDocument.g.cs."
        );
    }
}
