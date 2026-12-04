# OpenEndpoints

Typed ASP.NET endpoints whose **OpenAPI 3.2 document is generated at build time**, with no running
service, and a tool that **merges the documents of many services** behind one reverse proxy into a
single document and a proxy-neutral route table. C# only for now.

Status: **pre-alpha, private**. Nothing is published.

## Why

Today an OpenAPI document is built by the running service from its live route table, so the
merged document of a system needs every service up. OpenEndpoints reads the endpoint classes at
compile time (a Roslyn incremental generator), writes the same document into the build output,
and can serve it statically from the final assembly. The merge tool works on those build outputs,
so a gateway's merged document is also a build product.

## Layout

| Path | What |
| --- | --- |
| `src/OpenEndpoints*` | runtime, abstractions, adapters (FluentValidation, AI) |
| `src/OpenEndpoints.Generator` | the Roslyn generator and MSBuild targets (OpenAPI 3.2 at build time) |
| `src/OpenEndpoints.Merge*` | the merge library, the OpenTransport document kind, the CLI and MSBuild integration |
| `tests/`, `benchmarks/`, `samples/` | TUnit tests, BenchmarkDotNet and load harnesses, sample services and gateway |
| `docs/` | design notes and ADRs |
| `DESIGN-LOCK.md` | decisions that change only with the owner's say-so |

The runtime, abstractions and merge-prototype projects are imported and decoupled. The
generator, FluentValidation and AI adapter packages, and the rewrite of the merge tool arrive
in later slices.

## Build

```text
dotnet tool restore
dotnet csharpier check .
dotnet build
dotnet test
```

OpenAPI 3.2 is the floor: nothing older is read, written or converted. Licence: MIT.
