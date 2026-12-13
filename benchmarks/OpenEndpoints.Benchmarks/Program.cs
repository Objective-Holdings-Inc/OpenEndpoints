// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Extensions;
using OpenEndpoints.Merge;

// A scratch measurement, not a gate (the gates are the allocation tests in tests/): run it in Release on a
// quiet machine. Timing jobs are maintainer-dispatched and never run for fork pull requests.
//   dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- micro
//   dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- load [requests] [rate-per-second]
// micro: nanoseconds and allocated bytes per operation for serving the static document and merging the
// gateway fixture. load: an open-loop run against in-process Kestrel (loopback, port 0) at a fixed arrival rate,
// the static document beside a plain control endpoint in the same process; latency is measured from the
// scheduled send time, so a slow server cannot hide its queueing (no coordinated omission).
var mode = args.Length > 0 ? args[0] : "micro";
return mode switch
{
    "micro" => Micro(),
    "load" => await Load(
        args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 20_000,
        args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 2_000
    ),
    _ => Usage(),
};

static int Micro()
{
    var document = Fixture.Document();
    var serve = Fixture.StaticDocumentHandler(document);
    var context = new DefaultHttpContext();
    context.Response.Body = Stream.Null;
    Measure("static document 200", 200_000, () => serve(context).GetAwaiter().GetResult());

    var inputs = Fixture.MergeInputs();
    var engine = new MergeEngine(new MergeOptions { Title = "Platform API", Version = "1.0.0" });
    Measure("merge gateway fixture", 2_000, () => engine.Merge(inputs));
    return 0;
}

static void Measure(string name, int iterations, Action action)
{
    for (var i = 0; i < iterations / 10; i++)
    {
        action();
    }

    var before = GC.GetAllocatedBytesForCurrentThread();
    var clock = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        action();
    }

    clock.Stop();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{name, -28} {clock.Elapsed.TotalNanoseconds / iterations, 12:F1} ns/op {allocated / (double)iterations, 12:F1} B/op"
        )
    );
}

static async Task<int> Load(int requests, int rate)
{
    var builder = WebApplication.CreateSlimBuilder();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    await using var app = builder.Build();
    app.MapOpenEndpointsDocument("/openapi.json", Fixture.Document());
    var control = "{\"ok\":true}"u8.ToArray();
    app.MapGet(
        "/control",
        (RequestDelegate)(context => context.Response.Body.WriteAsync(control).AsTask())
    );
    await app.StartAsync();
    using var client = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 64 })
    {
        BaseAddress = new Uri(app.Urls.First()),
    };

    foreach (var path in new[] { "/control", "/openapi.json" })
    {
        var latencies = new double[requests];
        var interval = TimeSpan.FromSeconds(1.0 / rate);
        var start = Stopwatch.GetTimestamp();
        var pending = new Task[requests];
        for (var i = 0; i < requests; i++)
        {
            var scheduled = start + (long)(i * interval.TotalSeconds * Stopwatch.Frequency);
            while (Stopwatch.GetTimestamp() < scheduled)
            {
                await Task.Yield();
            }

            var index = i;
            pending[i] = Task.Run(async () =>
            {
                using var response = await client.GetAsync(path);
                response.EnsureSuccessStatusCode();
                await response.Content.LoadIntoBufferAsync();
                latencies[index] = Stopwatch.GetElapsedTime(scheduled).TotalMilliseconds;
            });
        }

        await Task.WhenAll(pending);
        var elapsed = Stopwatch.GetElapsedTime(start);
        Array.Sort(latencies);
        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{path, -14} {requests} requests at {rate}/s in {elapsed.TotalSeconds:F1}s  p50 {Percentile(latencies, 0.50):F2} ms  p90 {Percentile(latencies, 0.90):F2} ms  p99 {Percentile(latencies, 0.99):F2} ms  max {latencies[^1]:F2} ms"
            )
        );
    }

    await app.StopAsync();
    return 0;
}

static double Percentile(double[] sorted, double p) =>
    sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(p * sorted.Length) - 1)];

static int Usage()
{
    Console.Error.WriteLine("usage: micro | load [requests] [rate-per-second]");
    return 2;
}

internal static class Fixture
{
    internal static byte[] Document() =>
        File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "documents", "orders.openapi.json")
        );

    internal static IReadOnlyList<MergeInput> MergeInputs() =>
        [
            Input("orders", "openapi", "orders.openapi.json"),
            Input("notes", "opentransport", "notes.catalog.json"),
        ];

    internal static RequestDelegate StaticDocumentHandler(byte[] document)
    {
        var builder = WebApplication.CreateSlimBuilder();
        var app = builder.Build();
        app.MapOpenEndpointsDocument("/openapi.json", document);
        return ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(static s => s.Endpoints)
            .OfType<RouteEndpoint>()
            .Single()
            .RequestDelegate!;
    }

    private static MergeInput Input(string service, string kind, string file) =>
        new()
        {
            ServiceId = service,
            Kind = kind,
            Document = JsonNode.Parse(
                File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "documents", file))
            )!,
        };
}
