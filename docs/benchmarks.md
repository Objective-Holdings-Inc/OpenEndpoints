# Benchmarks and Allocation Gates

OpenEndpoints separates performance verification into two layers:

1. **Deterministic allocation gates** in `tests/` (`tests/OpenEndpoints.Tests/StaticDocumentAllocationTests.cs`, `tests/OpenEndpoints.Tests/AllocationGateTests.cs`, and `tests/OpenEndpoints.Merge.Tests/AllocationGateTests.cs`). These count calling-thread allocations via `GC.GetAllocatedBytesForCurrentThread()` after warmup with tiered compilation disabled. They are deterministic across busy or shared hosts and run with `dotnet test`.
2. **Timing micro-benchmarks and the 500k-request load harness** in `benchmarks/OpenEndpoints.Benchmarks`. These measure wall-clock latency, throughput, and end-to-end allocations on an isolated, quiet host in `Release` configuration.

Timing runs are **never** CI gates and **never** run on fork pull requests.

## Policy: maintainer dispatch only (and CI status)

- **Maintainer dispatch only, never fork PRs:** Any future timing workflow must be triggered exclusively by maintainer `workflow_dispatch` on a dedicated, quiet runner. Fork pull requests must never execute timing jobs or push benchmark artifacts (both to prevent noisy/unreproducible numbers and to avoid exposing repository write permissions to untrusted code).
- **CI is currently paused:** GitHub Actions is disabled on this repository by owner instruction (`AGENTS.md`). Run the allocation gates and benchmarks locally on a quiet host until CI is re-enabled.
- **`bench-results` branch policy:** Benchmark reports and raw HdrHistogram `.hgrm` captures belong on an orphan `bench-results` branch (never committed to `main` or feature PRs). Archive one directory per run named `<yyyy-MM-dd>-<short-sha>/` containing the JSON summary, `.hgrm` files, BenchmarkDotNet markdown summaries, and host metadata (`uname -a`, CPU model, `.NET` SDK version, and git SHA). Only maintainers push to `bench-results`.

## Running on a quiet host

Before collecting timing numbers:

- Always build and run in `Release` configuration (`-c Release`). `Debug` builds box `async Task` state machines and disable JIT optimizations.
- Close browsers, video calls, background builds, and indexing jobs; avoid running multiple heavy workloads concurrently.
- Pin power/frequency scaling to performance mode where supported, and record the host CPU model, core count, OS kernel, and commit SHA alongside results.
- Ensure sibling repositories (`OPENTRANSPORT_NET`, local `OpenTransport.Serialization` feed) are prepared as described in `README.md` before building the solution.

## Micro-benchmarks (BenchmarkDotNet)

`benchmarks/OpenEndpoints.Benchmarks` includes four BenchmarkDotNet suites with `[MemoryDiagnoser]`:

| Suite | What it measures | Parameters |
| --- | --- | --- |
| `StaticDocumentBenchmarks` | `MapOpenEndpointsDocument` 200 OK and 304 Not Modified serving | `DocumentBytes`: `1024`, `65536` |
| `MergeBenchmarks` | Merging the two-service `Sample.Gateway` fixture (`orders` OpenAPI 3.2 + `notes` OpenTransport catalog) | — |
| `ScaledMergeBenchmarks` | Merging synthetic OpenAPI 3.2 documents with per-service and shared deduplicated schemas | `Scale`: `5x20` (100 paths), `50x500` (25,000 paths) |
| `GeneratorBenchmarks` | `OpenApiDocumentGenerator` cold generation and incremental re-run after a non-endpoint syntax edit | `EndpointCount`: `10`, `50` |

Run all micro-benchmarks:

```bash
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --micro --filter '*'
```

Run a single suite (for example, the scaled merge benchmark or the generator benchmark):

```bash
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --micro --filter '*ScaledMergeBenchmarks*'
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --micro --filter '*GeneratorBenchmarks*'
```

Quick smoke filter on a developer workstation (short job):

```bash
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --micro --job short --filter '*StaticDocumentBenchmarks*'
```

## 500k-request open-loop Kestrel load harness

The `--load` mode starts a single in-process Kestrel server bound to loopback on an ephemeral port (`http://127.0.0.1:0` — never a fixed port) and drives both OpenEndpoints routes and plain ASP.NET minimal-API control routes in the same process:

| Route key | Path | Subject |
| --- | --- | --- |
| `control-static` | `/control-static` | Plain minimal-API control writing the identical pre-allocated UTF-8 document bytes |
| `openapi` | `/openapi.json` | OpenEndpoints `MapOpenEndpointsDocument` static document route |
| `control-endpoint` | `/control-endpoint` | Plain minimal-API control returning `Results.Ok(cachedResponse)` |
| `endpoint` | `/endpoint` | OpenEndpoints `ResponseEndpoint<T, TResponse>` returning the identical cached response |

### Open-loop pacing (no coordinated omission)

When `--rate <req/s>` is positive (default `25000`), every request index `i` has a fixed ideal arrival timestamp `t0 + i / rate`. Latency is measured from that **scheduled send timestamp** to response completion. If Kestrel or the worker pool stalls, subsequent requests accumulate queueing delay in their measured latency rather than hiding behind a closed-loop slowdown. Set `--rate 0` for unthrottled maximum-throughput saturation.

### CLI flags

```text
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --load [options]

  --requests <int>     Measured requests per route (default: 500000)
  --warmup <int>       Warmup requests per route before measurement (default: 5000)
  --rate <int>         Target open-loop arrival rate in req/s; 0 = unthrottled (default: 25000)
  --concurrency <int>  Concurrent HTTP worker tasks and MaxConnectionsPerServer (default: 64)
  --route <name>       all | control-static | openapi | control-endpoint | endpoint (default: all)
  --hgrm-dir <dir>     Write raw HdrHistogram .hgrm percentile distribution files per route
  --json <file>        Write canonical JSON summary report for bench-results archiving
```

### Example commands

Full 500k-request quiet-host run with archived HdrHistogram and JSON outputs:

```bash
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --load \
  --requests 500000 \
  --warmup 5000 \
  --rate 25000 \
  --concurrency 64 \
  --hgrm-dir artifacts/bench/hgrm \
  --json artifacts/bench/load-summary.json
```

Quick local sanity run (10k requests, unthrottled):

```bash
dotnet run -c Release --project benchmarks/OpenEndpoints.Benchmarks -- --load \
  --requests 10000 \
  --warmup 1000 \
  --rate 0 \
  --concurrency 32
```

## HdrHistogram output format

Each worker records request latencies in nanoseconds into a thread-private `HdrHistogram.LongHistogram` configured with 3 significant digits (`0.1%` quantization accuracy, tracking up to 1 hour). After the measurement window completes, worker histograms are merged via `Add(...)` with zero lock contention during the run.

### Console summary table

Stdout reports one row per route with `p50`, `p95`, `p99`, `p99.9`, and `max` latencies in milliseconds, achieved `RPS`, and process-wide `Alloc/req` (`GC.GetTotalAllocatedBytes(precise: false)` delta across the measured window divided by succeeded requests), followed by side-by-side deltas against the matching minimal-API control:

```text
Route              Reqs      Fail     RPS      Alloc/req   p50 ms    p95 ms    p99 ms   p99.9 ms   max ms
----------------------------------------------------------------------------------------------------------
/control-static   500000       0     25000        1240.0 B    0.112    0.205    0.340     0.910    4.120
/openapi.json     500000       0     25000        1240.0 B    0.115    0.210    0.348     0.925    4.180
/control-endpoint 500000       0     25000        1620.0 B    0.145    0.260    0.420     1.150    5.010
/endpoint         500000       0     25000        1980.0 B    0.168    0.295    0.475     1.290    5.440
```

*(The table above shows the output layout only; real measurements must be captured on a quiet Release host.)*

### Raw `.hgrm` files

When `--hgrm-dir` is supplied, the harness calls `OutputPercentileDistribution` scaled to milliseconds (`outputValueUnitScalingRatio: 1_000_000.0`, 5 ticks per half-distance) and writes `<route-key>.hgrm` with standard HdrHistogram columns:

- `Value`: latency in milliseconds at the percentile boundary
- `Percentile`: cumulative fraction in `[0.0, 1.0]`
- `TotalCount`: cumulative sample count up to that bucket
- `1/(1-Percentile)`: tail ratio (`100` = p99, `1000` = p99.9, `10000` = p99.99)

These files can be compared directly with `HdrHistogramPlotter` or archived verbatim on the `bench-results` branch.

### JSON summary report

When `--json` is supplied, the harness writes a canonical `\n`-terminated UTF-8 JSON document containing host metadata (`framework`, `os`, `processorCount`), run parameters (`requests`, `warmup`, `ratePerSecond`, `concurrency`), and per-route records (`key`, `path`, `succeeded`, `failed`, `elapsedSeconds`, `rps`, `allocatedBytesPerRequest`, `p50Ms`, `p95Ms`, `p99Ms`, `p999Ms`, `maxMs`).
