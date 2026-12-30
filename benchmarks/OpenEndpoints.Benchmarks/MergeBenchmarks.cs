// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using BenchmarkDotNet.Attributes;
using OpenEndpoints.Merge;

namespace OpenEndpoints.Benchmarks;

public readonly record struct MergeScale(int Services, int PathsPerService)
{
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Services}x{PathsPerService}");
}

[MemoryDiagnoser]
public class MergeBenchmarks
{
    private MergeInput[] _gatewayInputs = [];
    private MergeEngine _engine = new();

    [GlobalSetup]
    public void Setup()
    {
        _gatewayInputs = BenchmarkFixtures.LoadGatewayMergeInputs();
        _engine = new MergeEngine(new MergeOptions { Title = "Platform API", Version = "1.0.0" });
    }

    [Benchmark(Description = "Merge Sample.Gateway fixture")]
    public int MergeGatewayFixture()
    {
        var result = _engine.Merge(_gatewayInputs);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Gateway fixture merge failed.");
        }

        return result.RouteTable!.Routes.Count;
    }
}

[MemoryDiagnoser]
public class ScaledMergeBenchmarks
{
    private static readonly MergeScale[] Scales =
    [
        new(5, 20),
        new(50, 500),
    ];

    private MergeInput[] _inputs = [];
    private MergeEngine _engine = new();

    public static IEnumerable<MergeScale> ScaleProfiles => Scales;

    [ParamsSource(nameof(ScaleProfiles))]
    public MergeScale Scale { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _inputs = BenchmarkFixtures.CreateScaledMergeInputs(Scale.Services, Scale.PathsPerService);
        _engine = new MergeEngine(
            new MergeOptions
            {
                Title = "Scaled Platform API",
                Version = "1.0.0",
                MaxDocumentBytes = 64 * 1024 * 1024,
            }
        );
    }

    [Benchmark(Description = "Merge scaled OpenAPI 3.2 fixture")]
    public int MergeScaledFixture()
    {
        var result = _engine.Merge(_inputs);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Scaled merge failed for {Scale} ({result.Report.Diagnostics.Count} diagnostics)."
            );
        }

        return result.RouteTable!.Routes.Count;
    }
}
