// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using BenchmarkDotNet.Running;

namespace OpenEndpoints.Benchmarks;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintMicroBanner();
            _ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
            return 0;
        }

        var first = args[0];
        if (
            string.Equals(first, "--help", StringComparison.OrdinalIgnoreCase)
            || string.Equals(first, "-h", StringComparison.OrdinalIgnoreCase)
        )
        {
            PrintUsage();
            return 0;
        }

        if (
            string.Equals(first, "--load", StringComparison.OrdinalIgnoreCase)
            || string.Equals(first, "load", StringComparison.OrdinalIgnoreCase)
        )
        {
            if (
                args.Length > 1
                && (
                    string.Equals(args[1], "--help", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(args[1], "-h", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                PrintUsage();
                return 0;
            }

            if (!TryParseLoadOptions(args.AsSpan(1), out var options, out var error))
            {
                Console.Error.WriteLine(error);
                Console.Error.WriteLine();
                PrintUsage();
                return 2;
            }

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cts.Cancel();
            };
            return await LoadHarness.RunAsync(options, cts.Token);
        }

        if (
            string.Equals(first, "--micro", StringComparison.OrdinalIgnoreCase)
            || string.Equals(first, "micro", StringComparison.OrdinalIgnoreCase)
        )
        {
            PrintMicroBanner();
            _ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args[1..]);
            return 0;
        }

        PrintMicroBanner();
        _ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
        return 0;
    }

    private static bool TryParseLoadOptions(
        ReadOnlySpan<string> args,
        out LoadOptions options,
        out string error
    )
    {
        var requests = LoadOptions.DEFAULT_REQUESTS;
        var warmup = LoadOptions.DEFAULT_WARMUP;
        var rate = LoadOptions.DEFAULT_RATE_PER_SECOND;
        var concurrency = LoadOptions.DEFAULT_CONCURRENCY;
        var routeFilter = "all";
        var hgrmDir = (string?)null;
        var jsonPath = (string?)null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (
                string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase)
            )
            {
                options = LoadOptions.Default;
                error = "Load harness options:";
                return false;
            }

            if (string.Equals(arg, "--requests", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadPositiveInt(args, ref i, "--requests", out requests, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }
            }
            else if (string.Equals(arg, "--warmup", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadNonNegativeInt(args, ref i, "--warmup", out warmup, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }
            }
            else if (string.Equals(arg, "--rate", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadNonNegativeInt(args, ref i, "--rate", out rate, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }
            }
            else if (string.Equals(arg, "--concurrency", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadPositiveInt(args, ref i, "--concurrency", out concurrency, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }

                if (concurrency > LoadOptions.MAX_CONCURRENCY)
                {
                    options = LoadOptions.Default;
                    error =
                        $"--concurrency must be between 1 and {LoadOptions.MAX_CONCURRENCY} (got '{concurrency}').";
                    return false;
                }
            }
            else if (string.Equals(arg, "--route", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadValue(args, ref i, "--route", out routeFilter, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }
            }
            else if (string.Equals(arg, "--hgrm-dir", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadValue(args, ref i, "--hgrm-dir", out var parsedDir, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }

                hgrmDir = parsedDir;
            }
            else if (string.Equals(arg, "--json", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadValue(args, ref i, "--json", out var parsedJson, out error))
                {
                    options = LoadOptions.Default;
                    return false;
                }

                jsonPath = parsedJson;
            }
            else
            {
                options = LoadOptions.Default;
                error = $"Unknown --load option '{arg}'.";
                return false;
            }
        }

        options = new LoadOptions(
            requests,
            warmup,
            rate,
            concurrency,
            routeFilter,
            hgrmDir,
            jsonPath
        );
        error = string.Empty;
        return true;
    }

    private static bool TryReadValue(
        ReadOnlySpan<string> args,
        ref int index,
        string flag,
        out string value,
        out string error
    )
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            error = $"Missing value for {flag}.";
            return false;
        }

        index++;
        value = args[index];
        error = string.Empty;
        return true;
    }

    private static bool TryReadPositiveInt(
        ReadOnlySpan<string> args,
        ref int index,
        string flag,
        out int value,
        out string error
    )
    {
        if (!TryReadValue(args, ref index, flag, out var raw, out error))
        {
            value = 0;
            return false;
        }

        if (
            !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            || value <= 0
        )
        {
            error = $"{flag} must be a positive integer (got '{raw}').";
            return false;
        }

        return true;
    }

    private static bool TryReadNonNegativeInt(
        ReadOnlySpan<string> args,
        ref int index,
        string flag,
        out int value,
        out string error
    )
    {
        if (!TryReadValue(args, ref index, flag, out var raw, out error))
        {
            value = 0;
            return false;
        }

        if (
            !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            || value < 0
        )
        {
            error = $"{flag} must be a non-negative integer (got '{raw}').";
            return false;
        }

        return true;
    }

    private static void PrintMicroBanner()
    {
        Console.WriteLine(
            """
            ==========================================================================================================
            QUIET-HOST WARNING: BenchmarkDotNet timing runs are valid only on an isolated, quiet host in Release.
            Never gate CI or fork pull requests on timing; deterministic allocation gates live in tests/.
            ==========================================================================================================
            """
        );
#if DEBUG
        Console.WriteLine(
            "WARNING: Running in Debug configuration. Re-run with '-c Release' for representative measurements."
        );
#endif
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            """
            OpenEndpoints.Benchmarks

            Modes:
              --micro [BenchmarkDotNet args]
                  Runs BenchmarkDotNet micro-benchmarks (StaticDocumentBenchmarks, MergeBenchmarks,
                  ScaledMergeBenchmarks, GeneratorBenchmarks).
                  Example:
                    dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --micro --filter *Merge*

              --load [options]
                  Runs the open-loop in-process Kestrel load harness with HdrHistogram latency percentiles
                  against both OpenEndpoints routes and plain ASP.NET minimal-API control endpoints.
                  Options:
                    --requests <int>     Measured requests per route (default: 500000)
                    --warmup <int>       Warmup requests per route (default: 5000)
                    --rate <int>         Target open-loop arrival rate in req/s; 0 = unthrottled (default: 25000)
                    --concurrency <int>  Max concurrent worker connections (default: 64, max: 4096)
                    --route <name>       all | control-static | openapi | control-endpoint | endpoint (default: all)
                    --hgrm-dir <dir>     Write raw HdrHistogram .hgrm files per route
                    --json <file>        Write canonical JSON summary report
            """
        );
    }
}
