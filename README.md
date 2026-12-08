# OpenEndpoints

Typed ASP.NET endpoints whose **OpenAPI 3.2 document is generated at build time**, with no running
service, and a tool that **merges the documents of many services** behind one reverse proxy into a
single document and a proxy-neutral route table. C# only for now.

Status: **pre-release**. The source is public under the MIT license; no package is published yet. Packages are published by the release process in [docs/release.md of OpenTransport.NET](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/blob/main/docs/release.md).

## Why

Today an OpenAPI document is built by the running service from its live route table, so the
merged document of a system needs every service up. OpenEndpoints reads the endpoint classes at
compile time (a Roslyn incremental generator), writes the same document into the build output,
and can serve it statically from the final assembly. The merge tool works on those build outputs,
so a gateway's merged document is also a build product.

## Layout

| Path | What |
| --- | --- |
| `src/OpenEndpoints.Abstractions` | the outcome family and `IRequestValidator<T>` |
| `src/OpenEndpoints` | the endpoint runtime: endpoints, groups, hubs, exception handler, static document serving |
| `src/OpenEndpoints.FluentValidation`, `src/OpenEndpoints.AI` | adapters (not Native AOT compatible) |
| `src/OpenEndpoints.Generator` | the Roslyn generator and its MSBuild targets: the OpenAPI 3.2 document, catalog `services`, and (with `OpenEndpointsRuntime`) the generated handlers and registration |
| `src/OpenEndpoints.Build` | the extract CLI that writes the document from a built assembly |
| `src/OpenEndpoints.Merge` | the merge library, with the OpenAPI and OpenTransport document kinds |
| `src/OpenEndpoints.Merge.Tool`, `src/OpenEndpoints.Merge.Build` | the merge CLI and the MSBuild task |
| `src/OpenEndpoints.Merge.Yarp` | the YARP renderer of the route table |
| `tests/` | TUnit tests and the AOT publish smoke |
| `benchmarks/OpenEndpoints.Benchmarks` | micro and load harness (scratch measurements, not gates) |
| `samples/` | `Sample.Orders`, `Sample.Chat`, `Sample.Gateway` and `Sample.Connectors` (a catalog producer) |
| `docs/` | design notes and ADRs |
| `DESIGN-LOCK.md` | decisions that change only with the owner's say-so |

With `OpenEndpointsRuntime=true` the generator also writes the handlers. Their route, query,
header and form parameters are read in the spec's canonical text of each kind, not every text the
OpenAPI type admits: clients must send canonical forms (`docs/schema-conventions.md`).

The runtime, abstractions, FluentValidation adapter, AI adapter and merge library pack as
separate projects. The generator writes an OpenAPI 3.2 document at compile time into a path
relative to the project (`OpenEndpointsDocumentOutput`, for example
`wwwroot/help/v1/openapi.json`). Native AOT status of each package is in
`docs/aot-baseline.md`. Schema naming shared with OpenTransport is in
`docs/schema-conventions.md`. The anonymous operation and the host's part of REST authentication
are in `docs/rest-authentication.md`. Merge rules are in `docs/merge-rules.md`. The proxy-neutral
route table is in `docs/route-table.md`. Writing a catalog producer (format 1.0, `samples/Sample.Connectors`) is in
`docs/catalog-producer.md`; moving a precursor-dialect producer is in `docs/migrating-a-catalog-producer.md`. The optional `openendpoints.profile.json` (see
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
