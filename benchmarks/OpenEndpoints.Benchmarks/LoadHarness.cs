// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using HdrHistogram;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.StartupExtensions;

namespace OpenEndpoints.Benchmarks;

internal sealed record LoadOptions(
    int Requests,
    int Warmup,
    int RatePerSecond,
    int Concurrency,
    string RouteFilter,
    string? HgrmDirectory,
    string? JsonReportPath
)
{
    internal const int DEFAULT_REQUESTS = 500_000;
    internal const int DEFAULT_WARMUP = 5_000;
    internal const int DEFAULT_RATE_PER_SECOND = 25_000;
    internal const int DEFAULT_CONCURRENCY = 64;
    internal const int MAX_CONCURRENCY = 4096;

    internal static LoadOptions Default { get; } =
        new(
            DEFAULT_REQUESTS,
            DEFAULT_WARMUP,
            DEFAULT_RATE_PER_SECOND,
            DEFAULT_CONCURRENCY,
            "all",
            null,
            null
        );
}

internal static class LoadHarness
{
    private const long MAX_TRACKABLE_NANOSECONDS = 3_600_000_000_000L;
    private const int HISTOGRAM_SIGNIFICANT_DIGITS = 3;
    private const double NANOSECONDS_PER_MILLISECOND = 1_000_000.0;
    private const int SCRATCH_BUFFER_BYTES = 4096;

    private static readonly LoadPingResponse CachedPingResponse = new("ok");

    private static readonly JsonWriterOptions ReportJsonOptions = new()
    {
        Indented = true,
        IndentCharacter = ' ',
        IndentSize = 2,
        NewLine = "\n",
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly RouteSpec[] AllRoutes =
    [
        new("control-static", "/control-static", "Plain minimal-API static bytes control"),
        new("openapi", "/openapi.json", "OpenEndpoints MapOpenEndpointsDocument"),
        new("control-endpoint", "/control-endpoint", "Plain minimal-API JSON control"),
        new("endpoint", "/endpoint", "OpenEndpoints ResponseEndpoint"),
    ];

    internal static async Task<int> RunAsync(
        LoadOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        PrintBanner(options);

        var routes = SelectRoutes(options.RouteFilter);
        if (routes.Length == 0)
        {
            Console.Error.WriteLine(
                $"Unknown --route '{options.RouteFilter}'. Expected one of: all, control-static, openapi, control-endpoint, endpoint."
            );
            return 2;
        }

        var documentBytes = BenchmarkFixtures.LoadGatewayDocumentBytes();
        var documentMemory = new ReadOnlyMemory<byte>(documentBytes);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddOpenEndpointsCore();
        builder.Services.AddScoped<LoadPingEndpoint>();

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet(
            "/control-static",
            (RequestDelegate)(
                context =>
                {
                    context.Response.StatusCode = StatusCodes.Status200OK;
                    context.Response.ContentType = StaticDocumentExtensions.JsonContentType;
                    context.Response.ContentLength = documentBytes.Length;
                    return context
                        .Response.Body.WriteAsync(documentMemory, context.RequestAborted)
                        .AsTask();
                }
            )
        );
        app.MapOpenEndpointsDocument("/openapi.json", documentBytes);
        app.MapGet("/control-endpoint", static () => Results.Ok(CachedPingResponse));
        LoadPingEndpoint.Register(app);

        await app.StartAsync(cancellationToken);
        var baseAddress = app.Urls.First();

        try
        {
            using var socketsHandler = new SocketsHttpHandler
            {
                MaxConnectionsPerServer = Math.Max(options.Concurrency, 1),
                PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
                UseProxy = false,
                AllowAutoRedirect = false,
            };
            using var client = new HttpClient(socketsHandler)
            {
                BaseAddress = new Uri(baseAddress),
                Timeout = TimeSpan.FromSeconds(30),
            };

            if (!string.IsNullOrWhiteSpace(options.HgrmDirectory))
            {
                Directory.CreateDirectory(options.HgrmDirectory);
            }

            Console.WriteLine(
                "Route              Reqs      Fail     RPS      Alloc/req   p50 ms    p95 ms    p99 ms   p99.9 ms   max ms"
            );
            Console.WriteLine(new string('-', 106));

            var results = new List<RouteMeasurement>(routes.Length);
            var totalFailures = 0L;

            foreach (var route in routes)
            {
                var measurement = await RunRouteAsync(
                    client,
                    route,
                    options,
                    cancellationToken
                );
                results.Add(measurement);
                totalFailures += measurement.Failed;

                Console.WriteLine(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{route.Path, -17} {measurement.Succeeded, 7} {measurement.Failed, 7} {measurement.RequestsPerSecond, 9:F0} {measurement.AllocatedBytesPerRequest, 11:F1} B {measurement.P50Ms, 8:F3} {measurement.P95Ms, 8:F3} {measurement.P99Ms, 8:F3} {measurement.P999Ms, 9:F3} {measurement.MaxMs, 8:F3}"
                    )
                );

                if (!string.IsNullOrWhiteSpace(options.HgrmDirectory))
                {
                    var hgrmPath = Path.Combine(options.HgrmDirectory, $"{route.Key}.hgrm");
                    WriteHgrm(hgrmPath, measurement.Histogram);
                }
            }

            PrintDeltas(results);

            if (!string.IsNullOrWhiteSpace(options.JsonReportPath))
            {
                WriteJsonReport(options, results);
            }

            if (totalFailures > 0)
            {
                Console.Error.WriteLine(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Load harness failed: {totalFailures} request(s) returned a non-success HTTP status."
                    )
                );
                return 1;
            }

            return 0;
        }
        finally
        {
            await app.StopAsync(CancellationToken.None);
        }
    }

    private static void PrintBanner(LoadOptions options)
    {
        var rateDescription =
            options.RatePerSecond > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"open-loop {options.RatePerSecond} req/s (latency measured from scheduled send time)"
                )
                : "unthrottled max throughput";

        Console.WriteLine(
            """
            ==========================================================================================================
            QUIET-HOST WARNING: Timing and latency percentiles are valid only on an isolated, quiet host in Release.
            Never gate CI or fork pull requests on timing; deterministic allocation gates live in tests/.
            ==========================================================================================================
            """
        );
#if DEBUG
        Console.WriteLine(
            "WARNING: Running in Debug configuration. Re-run with '-c Release' for representative measurements."
        );
#endif
        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Harness: in-process Kestrel (loopback ephemeral port) | requests={options.Requests} warmup={options.Warmup} concurrency={options.Concurrency} pacing={rateDescription}"
            )
        );
        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Host: {RuntimeInformation.FrameworkDescription} | {RuntimeInformation.OSDescription} | CPUs={Environment.ProcessorCount}"
            )
        );
        Console.WriteLine();
    }

    private static RouteSpec[] SelectRoutes(string filter)
    {
        if (string.Equals(filter, "all", StringComparison.OrdinalIgnoreCase))
        {
            return AllRoutes;
        }

        var selected = new List<RouteSpec>();
        foreach (var route in AllRoutes)
        {
            if (
                string.Equals(route.Key, filter, StringComparison.OrdinalIgnoreCase)
                || string.Equals(route.Path, filter, StringComparison.OrdinalIgnoreCase)
            )
            {
                selected.Add(route);
            }
        }

        return [.. selected];
    }

    private static async Task<RouteMeasurement> RunRouteAsync(
        HttpClient client,
        RouteSpec route,
        LoadOptions options,
        CancellationToken cancellationToken
    )
    {
        if (options.Warmup > 0)
        {
            await ExecuteWindowAsync(
                client,
                route.Path,
                options.Warmup,
                ratePerSecond: 0,
                options.Concurrency,
                recordHistogram: false,
                cancellationToken
            );
        }

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        GC.WaitForPendingFinalizers();

        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: false);
        var startTimestamp = Stopwatch.GetTimestamp();

        var window = await ExecuteWindowAsync(
            client,
            route.Path,
            options.Requests,
            options.RatePerSecond,
            options.Concurrency,
            recordHistogram: true,
            cancellationToken
        );

        var elapsed = Stopwatch.GetElapsedTime(startTimestamp);
        var allocatedAfter = GC.GetTotalAllocatedBytes(precise: false);
        var allocatedDelta = Math.Max(0L, allocatedAfter - allocatedBefore);

        var aggregate = new LongHistogram(MAX_TRACKABLE_NANOSECONDS, HISTOGRAM_SIGNIFICANT_DIGITS);
        foreach (var workerHistogram in window.Histograms)
        {
            aggregate.Add(workerHistogram);
        }

        var succeeded = window.Succeeded;
        var rps = elapsed.TotalSeconds > 0 ? succeeded / elapsed.TotalSeconds : 0.0;
        var allocPerReq = succeeded > 0 ? allocatedDelta / (double)succeeded : 0.0;
        var hasSamples = aggregate.TotalCount > 0;

        return new RouteMeasurement(
            route,
            succeeded,
            window.Failed,
            elapsed.TotalSeconds,
            rps,
            allocPerReq,
            hasSamples ? aggregate.GetValueAtPercentile(50.0) / NANOSECONDS_PER_MILLISECOND : 0.0,
            hasSamples ? aggregate.GetValueAtPercentile(95.0) / NANOSECONDS_PER_MILLISECOND : 0.0,
            hasSamples ? aggregate.GetValueAtPercentile(99.0) / NANOSECONDS_PER_MILLISECOND : 0.0,
            hasSamples ? aggregate.GetValueAtPercentile(99.9) / NANOSECONDS_PER_MILLISECOND : 0.0,
            hasSamples ? aggregate.GetMaxValue() / NANOSECONDS_PER_MILLISECOND : 0.0,
            aggregate
        );
    }

    private static async Task<WindowOutcome> ExecuteWindowAsync(
        HttpClient client,
        string path,
        int totalRequests,
        int ratePerSecond,
        int concurrency,
        bool recordHistogram,
        CancellationToken cancellationToken
    )
    {
        var workerCount = Math.Clamp(
            concurrency,
            1,
            Math.Min(LoadOptions.MAX_CONCURRENCY, Math.Max(totalRequests, 1))
        );
        var histograms = recordHistogram ? new LongHistogram[workerCount] : [];
        if (recordHistogram)
        {
            for (var i = 0; i < workerCount; i++)
            {
                histograms[i] = new LongHistogram(
                    MAX_TRACKABLE_NANOSECONDS,
                    HISTOGRAM_SIGNIFICANT_DIGITS
                );
            }
        }

        var nextIndex = 0;
        var succeeded = 0L;
        var failed = 0L;
        var windowStart = Stopwatch.GetTimestamp();
        var ticksPerRequest = ratePerSecond > 0 ? (double)Stopwatch.Frequency / ratePerSecond : 0.0;
        var delayThresholdTicks = Stopwatch.Frequency / 500L; // 2 ms

        var workers = new Task[workerCount];
        for (var workerId = 0; workerId < workerCount; workerId++)
        {
            var localHistogram = recordHistogram ? histograms[workerId] : null;
            workers[workerId] = Task.Run(
                async () =>
                {
                    var scratchBuffer = new byte[SCRATCH_BUFFER_BYTES];
                    while (true)
                    {
                        var index = Interlocked.Increment(ref nextIndex) - 1;
                        if (index >= totalRequests)
                        {
                            break;
                        }

                        var scheduledTimestamp = windowStart;
                        if (ratePerSecond > 0)
                        {
                            scheduledTimestamp = windowStart + (long)(index * ticksPerRequest);
                            while (true)
                            {
                                var now = Stopwatch.GetTimestamp();
                                var remaining = scheduledTimestamp - now;
                                if (remaining <= 0)
                                {
                                    break;
                                }

                                if (remaining > delayThresholdTicks)
                                {
                                    await Task.Delay(1, cancellationToken);
                                }
                                else
                                {
                                    await Task.Yield();
                                }
                            }
                        }
                        else
                        {
                            scheduledTimestamp = Stopwatch.GetTimestamp();
                        }

                        using var response = await client.GetAsync(
                            path,
                            HttpCompletionOption.ResponseHeadersRead,
                            cancellationToken
                        );
                        await using var bodyStream = await response.Content.ReadAsStreamAsync(
                            cancellationToken
                        );
                        while (
                            await bodyStream.ReadAsync(scratchBuffer.AsMemory(), cancellationToken)
                            > 0
                        ) { }

                        if (!response.IsSuccessStatusCode)
                        {
                            Interlocked.Increment(ref failed);
                            continue;
                        }

                        Interlocked.Increment(ref succeeded);
                        if (localHistogram is not null)
                        {
                            var elapsedNs = (long)
                                Stopwatch.GetElapsedTime(scheduledTimestamp).TotalNanoseconds;
                            localHistogram.RecordValue(
                                Math.Clamp(elapsedNs, 1L, MAX_TRACKABLE_NANOSECONDS)
                            );
                        }
                    }
                },
                cancellationToken
            );
        }

        await Task.WhenAll(workers);
        return new WindowOutcome(succeeded, failed, histograms);
    }

    private static void PrintDeltas(List<RouteMeasurement> results)
    {
        Console.WriteLine();
        PrintPairDelta(results, "control-static", "openapi", "Static doc vs minimal-API control");
        PrintPairDelta(
            results,
            "control-endpoint",
            "endpoint",
            "Typed endpoint vs minimal-API control"
        );
    }

    private static void PrintPairDelta(
        List<RouteMeasurement> results,
        string controlKey,
        string subjectKey,
        string label
    )
    {
        var control = (RouteMeasurement?)null;
        var subject = (RouteMeasurement?)null;
        foreach (var item in results)
        {
            if (string.Equals(item.Route.Key, controlKey, StringComparison.Ordinal))
            {
                control = item;
            }
            else if (string.Equals(item.Route.Key, subjectKey, StringComparison.Ordinal))
            {
                subject = item;
            }
        }

        if (control is null || subject is null)
        {
            return;
        }

        var p50Delta = subject.P50Ms - control.P50Ms;
        var p99Delta = subject.P99Ms - control.P99Ms;
        var p999Delta = subject.P999Ms - control.P999Ms;
        var allocDelta = subject.AllocatedBytesPerRequest - control.AllocatedBytesPerRequest;
        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Delta ({label}): p50 {p50Delta:+0.000;-0.000;0.000} ms | p99 {p99Delta:+0.000;-0.000;0.000} ms | p99.9 {p999Delta:+0.000;-0.000;0.000} ms | alloc/req {allocDelta:+0.0;-0.0;0.0} B"
            )
        );
    }

    private static void WriteHgrm(string filePath, LongHistogram histogram)
    {
        using var writer = new StreamWriter(filePath, append: false, Utf8NoBom);
        writer.NewLine = "\n";
        histogram.OutputPercentileDistribution(
            writer,
            percentileTicksPerHalfDistance: 5,
            outputValueUnitScalingRatio: NANOSECONDS_PER_MILLISECOND
        );
    }

    private static void WriteJsonReport(LoadOptions options, List<RouteMeasurement> results)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(options.JsonReportPath!));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, ReportJsonOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("framework", RuntimeInformation.FrameworkDescription);
            writer.WriteString("os", RuntimeInformation.OSDescription);
            writer.WriteNumber("processorCount", Environment.ProcessorCount);
            writer.WriteNumber("requests", options.Requests);
            writer.WriteNumber("warmup", options.Warmup);
            writer.WriteNumber("ratePerSecond", options.RatePerSecond);
            writer.WriteNumber("concurrency", options.Concurrency);

            writer.WriteStartArray("routes");
            foreach (var item in results)
            {
                writer.WriteStartObject();
                writer.WriteString("key", item.Route.Key);
                writer.WriteString("path", item.Route.Path);
                writer.WriteString("description", item.Route.Description);
                writer.WriteNumber("succeeded", item.Succeeded);
                writer.WriteNumber("failed", item.Failed);
                writer.WriteNumber("elapsedSeconds", Math.Round(item.ElapsedSeconds, 6));
                writer.WriteNumber("rps", Math.Round(item.RequestsPerSecond, 2));
                writer.WriteNumber(
                    "allocatedBytesPerRequest",
                    Math.Round(item.AllocatedBytesPerRequest, 2)
                );
                writer.WriteNumber("p50Ms", Math.Round(item.P50Ms, 4));
                writer.WriteNumber("p95Ms", Math.Round(item.P95Ms, 4));
                writer.WriteNumber("p99Ms", Math.Round(item.P99Ms, 4));
                writer.WriteNumber("p999Ms", Math.Round(item.P999Ms, 4));
                writer.WriteNumber("maxMs", Math.Round(item.MaxMs, 4));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        stream.WriteByte((byte)'\n');
        File.WriteAllBytes(options.JsonReportPath!, stream.ToArray());
    }

    private sealed record RouteSpec(string Key, string Path, string Description);

    private sealed record WindowOutcome(
        long Succeeded,
        long Failed,
        LongHistogram[] Histograms
    );

    private sealed record RouteMeasurement(
        RouteSpec Route,
        long Succeeded,
        long Failed,
        double ElapsedSeconds,
        double RequestsPerSecond,
        double AllocatedBytesPerRequest,
        double P50Ms,
        double P95Ms,
        double P99Ms,
        double P999Ms,
        double MaxMs,
        LongHistogram Histogram
    );

    private sealed record LoadPingResponse(string Status);

    private sealed class LoadPingEndpoint
        : ResponseEndpoint<LoadPingEndpoint, LoadPingResponse>,
            IEndpoint
    {
        public static string Pattern => "/endpoint";

        public static EndpointMethods Method => EndpointMethods.Get;

        public static string Name => "LoadPing";

        public static string DisplayName => "Load Ping";

        public static string Description => "In-process load harness typed endpoint.";

        public static IReadOnlyCollection<HttpStatusCode> Problems => [];

        public static IReadOnlyCollection<Enum>? Roles => null;

        public override ValueTask<EndpointResult<LoadPingResponse>> HandleAsync(
            CancellationToken cancellationToken
        )
        {
            _ = cancellationToken;
            return ValueTask.FromResult<EndpointResult<LoadPingResponse>>(CachedPingResponse);
        }
    }
}
