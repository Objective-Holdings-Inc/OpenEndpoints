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

The runtime, abstractions, FluentValidation adapter, AI adapter and merge library pack as
separate projects. The generator writes an OpenAPI 3.2 document at compile time into a path
relative to the project (`OpenEndpointsDocumentOutput`, for example
`wwwroot/help/v1/openapi.json`). Native AOT status of each package is in
`docs/aot-baseline.md`. Schema naming shared with OpenTransport is in
`docs/schema-conventions.md`. Merge rules are in `docs/merge-rules.md`. The proxy-neutral
route table is in `docs/route-table.md`. The optional `openendpoints.profile.json` (see
`docs/profile.md`) is AdditionalFiles: info, servers, naming, type map, extra schemas and
security schemes.

Merge a set of documents at build time with no running service:

```text
dotnet build samples/Sample.Gateway
openendpoints-merge --config samples/Sample.Gateway/merge.json --out wwwroot
```

## Build

```text
dotnet tool restore
dotnet csharpier check .
dotnet build
dotnet test
```

OpenAPI 3.2 is the floor: nothing older is read, written or converted. Licence: MIT.
