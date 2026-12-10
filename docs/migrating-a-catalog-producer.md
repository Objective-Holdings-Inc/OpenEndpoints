# Migrating a precursor-dialect catalog producer to format 1.0

For the owner of a consuming application. This repository does not change that application; this
note lists, by role, what its catalog producer swaps. The roles were read (not changed) from the
checkout at commit `7b4fdaa`, the one named in `docs/readiness-first-hubs.md`.

The precursor dialect is not a draft of format 1.0. It has a `version` key, a `serializers` list and a
`defaultSerializer`, types with `kind` and `properties`, type expressions that are objects
(`{"kind":"ref","id":"..."}`), and operations that have no `name`, carry `initiator`, `serializers` and
`displayName`, and may have a `null` service pattern. Format 1.0 has none of that, and no reader here
accepts it, so the swap replaces the producer and every consumer of its output together.

## What is swapped

| Today (precursor) | Becomes |
| --- | --- |
| the server generator library: its endpoint catalog generator, its type catalog writer, its build and transitive-build targets, its analyzer release files | the `OpenEndpoints.Generator` analyzer and the `OpenEndpointsCatalog*` properties (`docs/catalog-producer.md`); the types come from the serialization core of OpenTransport.NET |
| the abstractions library: the model of the precursor dialect (catalog load and serialize), its catalog merger, its catalog builder, its merge configuration and its validation folder | `OpenEndpoints.Merge` (`opentransport` document kind) for merging, and `OpenTransport.Validation` for checking; nothing models the catalog in application code |
| the build and transitive-build merge targets of that abstractions library (collect the merge sources, merge the catalogs) | `OpenEndpoints.Merge.Build` targets (`OpenEndpointsMerge*` properties, `OpenEndpointsDocument` items with `Kind="opentransport"`), as in `samples/Sample.Gateway` |
| the `--merge` mode of the client generator library | the `openendpoints-merge` tool. The client generation of that project is a separate matter: it reads a catalog and must be moved to the format 1.0 reader of OpenTransport.NET |
| the project file of the documentation site: the merged-catalog output property, the merge title property, the per-service catalog item metadata, the import of the merge targets | `OpenEndpointsMergeOutput`, `OpenEndpointsMergeTitle`, `OpenEndpointsMergeVersion`, one `OpenEndpointsDocument` item per service |
| the project files of the services: the generator reference, the import of its targets, the catalog description property | the generator reference and `OpenEndpointsCatalogTitle` / `Version` / `Output` of `docs/catalog-producer.md` |
| the startup extension of the shared services library that maps the catalog endpoint (it serves a catalog from dependency injection, and an empty catalog for a service with none) | serve the built file: `MapOpenEndpointsDocumentFile` or `MapOpenEndpointsDocument`. |
| the catalog tests of the application's library test project (generator, document, builder, type writer, enum catalog and configuration tests) | one `SpecAssert.IsValid` per built catalog, as in `ProducerSampleTests` |

The hub declarations change too, not only the package: the precursor describes a hub as a class with
methods on a session hub base, with roles and problems as overrides, while OpenEndpoints describes it
as an `IHub` with nested `IHubOperation` types whose members are constants
(`samples/Sample.Connectors/ConnectorsHub.cs`). Every operation gains a `Name` and loses `initiator`
(a server-initiated call is the `push` shape), `serializers` (the wire is fixed by the catalog) and
`displayName`.

## What format 1.0 describes of the first consumer today

Counted on the precursor catalog as committed in that checkout (the committed catalog of the
documentation site, last changed in commit `33639b9924` on 2026-11-09; 3 services, 9 hubs, read from the
committed blob, not a rebuilt file). It can lag the application's source, so recount before sizing work.
No duplex hub of the connector shape is in it (as in the readiness report); the sample has that shape
from the spec fixture.

| Operations | Count | Described by 1.0 |
| --- | --- | --- |
| hub `duplex`, `websocket` and `webtransport` | 6 | yes (`samples/Sample.Connectors` is this shape) |
| hub `unary`, `websocket` and `webtransport` only | 50 | yes (OT-CAT-061 amended, spec `b0c1f42`) |
| hub `server-stream`, `websocket` and `webtransport` only | 3 | yes (same rule) |
| service-level `unary`, `rest` only | 63 | not written: the catalog writer emits `operations: []` for every service (`src/OpenEndpoints.Generator/CatalogServicesWriter.cs:40`); REST endpoints are described by the OpenAPI 3.2 document |

The 53 session-only operations are described as they are: since the amendment of OT-CAT-061
(`spec/catalog.md`, section 7, spec `b0c1f42`) a `unary`, `server-stream` or `client-stream` operation of a
hub may list `["websocket","webtransport"]` alone, and a hub operation lists the session pair. Each is
declared with that constant `Transports`; it has no REST route, and with the runtime on the generated
`MapOpenEndpoints()` answers 405 `not-allowed` at its composed path. `OE0034` remains for every other list
of transports (`docs/diagnostics.md`). What is left of
the work is the rewrite of each hub to the `IHub` / `IHubOperation` form.

Whether a catalog must also list the 63 REST operations is a question for the spec owner: OpenEndpoints writes them to the OpenAPI document only and does not invent a second place for them.

A `decimal` member is not a gap: it is the `decimal128` kind, and a URL member is not a gap either: a `System.Uri` is the
`uri` kind and the sample declares one without any suppression (`docs/readiness-first-hubs.md`).

## Order

1. Declare the first duplex hub as in the sample, build, and gate its catalog with `SpecAssert`.
2. Replace the merge of the per-service catalogs (the documentation site) with the `opentransport` document kind.
3. Move the client generation to the format 1.0 reader.
4. Delete the precursor libraries only when nothing references them.
