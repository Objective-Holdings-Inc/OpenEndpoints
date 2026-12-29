# OpenEndpoints

Typed ASP.NET endpoints whose **OpenAPI 3.2 document is generated at build time**, with no running
service, and a tool that **merges the documents of many services** behind one reverse proxy into a
single document and a proxy-neutral route table. C# only for now.

Status: **pre-release**. The source is source-available (see [License](#license)); no package is published yet. Packages are published by the release process in [docs/release.md of OpenTransport.NET](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/blob/main/docs/release.md).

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

`OpenEndpoints` pins `OpenTransport.Serialization` (`OPENTRANSPORT_NET` commit
`54d78aeed80d68ba11e957d8f602b39653840141`) and `OpenTransport.Validation` (`OPENTRANSPORT_SPEC`
commit `6e02294752766475c5490d1d0fd0b4c97d57b2de`) as exact `PackageReference`s sourced from the
local folder `../opentransport-packages-54d78aeed80d` (`nuget.config` maps `OpenTransport`,
`OpenTransport.*`, `OpenEndpoints`, `OpenEndpoints.*`, `OpenSerializers`, and `OpenSerializers.*`
exclusively to that source so none of these prefixes can fall through to `nuget.org`). Populate it
locally with `dotnet Scripts/PackAll.cs` from `OpenTransport.NET` at commit
`54d78aeed80d68ba11e957d8f602b39653840141` (with `OPENTRANSPORT_QUIC` and `OPENTRANSPORT_SPEC`
exported, and `--output <parent-of-OpenEndpoints>/opentransport-packages-54d78aeed80d`), and pack `$OPENTRANSPORT_SPEC/src/OpenTransport.Validation/OpenTransport.Validation.csproj` and
`$OPENTRANSPORT_SPEC/src/OpenTransport.Validation.Testing/OpenTransport.Validation.Testing.csproj`
at version `0.0.0-local.6e0229475276` into the same folder.
`OpenEndpoints.Generator` and the tests still read `OPENTRANSPORT_NET` and `OPENTRANSPORT_SPEC`
(or sibling checkouts), and the generator build verifies that `OPENTRANSPORT_NET` is checked out
at the pinned commit `54d78aeed80d`.

NuGet caches unpacked packages by ID and version in the global packages folder
(`~/.nuget/packages` by default). If you repack `OpenTransport.Serialization` at the same commit
version `0.0.0-local.54d78aeed80d`, clear the cached entry (for example
`rm -rf ~/.nuget/packages/opentransport.serialization/0.0.0-local.54d78aeed80d` or
`dotnet nuget locals global-packages --clear`) before restoring so NuGet picks up the new bytes.

Downstream consumers referencing local `OpenEndpoints` or `OpenTransport` packages must configure
the same `<packageSourceMapping>` in their own `nuget.config` (package source mappings do not
travel inside `.nupkg` files), mapping `OpenTransport`, `OpenTransport.*`, `OpenEndpoints`,
`OpenEndpoints.*`, `OpenSerializers`, and `OpenSerializers.*` exclusively to their local feed so
restore cannot fall through to `nuget.org`.

```text
dotnet tool restore
dotnet csharpier check .
dotnet build
dotnet test
```

OpenAPI 3.2 is the floor: nothing older is read, written or converted.

## License

`OpenEndpoints` is **source-available** under the
[Objective Holdings Source-Available License 1.0](https://github.com/Objective-Holdings-Inc/OpenEndpoints/blob/main/LICENSE.md) (`LicenseRef-Objective-Holdings-SAL-1.0`). It is not open
source.

- **Free to use** as a dependency of your own product or service, for individuals and for organizations whose group
  (the organization plus every company it controls, is controlled by, or shares control with), in its last completed
  fiscal year, had gross revenue of US$30 million or less **and** raised US$30 million or less in equity or debt
  financing.
- **Commercial license required** if either figure is above US$30 million. You have 90 days after the end of the fiscal
  year in which you crossed it. Contact `licensing@git.objective.holdings`.
- **No forks, ports or competing libraries**, for anyone, except a temporary fork used only to send us a pull request.
- **Contributions welcome** under our [Contributor License Agreement](https://github.com/Objective-Holdings-Inc/OpenEndpoints/blob/main/CLA.md). See [CONTRIBUTING.md](https://github.com/Objective-Holdings-Inc/OpenEndpoints/blob/main/CONTRIBUTING.md).

This summary is not the license. [LICENSE.md](https://github.com/Objective-Holdings-Inc/OpenEndpoints/blob/main/LICENSE.md) is the binding text.

Versions published before 2026-12-29 (up to commit
`04938b77cc0dadd444df3881db1de281ad6d3195`) were released under the MIT License and remain under it, for those versions
only.
