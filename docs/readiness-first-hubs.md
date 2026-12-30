# Readiness: the first consumer hubs in catalog format 1.0

Issue OpenEndpoints-archive#27, read-only. What OpenEndpoints can and cannot yet describe for the first hubs of the
first consuming application, measured on 2026-12-05 by running the emitter on small neutral
reproductions of their shapes. No consumer source was changed or copied: the reproductions carry
the same member kinds and operation shapes under invented names.

Inputs: OpenEndpoints `wp/first-surface`, OpenTransport.NET `c0f6a47` (generator core, codec
runtime), spec repository `eb30113` (`conformance/catalog/duplex-hub.catalog.json`); the decimal
rows were rerun on 2026-12-06 with OpenTransport.NET `08ab229` (OpenTransport.NET-archive#180 merged) and the spec at
`e01caee` (P81); the session-only rows were added on 2026-12-07 against the spec at `b0c1f42` and
OpenTransport.NET `391b9f5`; the `uri` rows were added on 2026-12-08 against the spec at `5728bc4` and OpenTransport.NET
`f0ad18a` (OpenEndpoints#35). The decimal rows were rerun on 2026-12-07 on the rewritten histories (OpenEndpoints
`59d9837`, OpenTransport.NET `6b7fc05`, spec `ef8cf4e`): the decimal tests pass there (OpenEndpoints#52). The producer sample
(OpenEndpoints#50) and its `uri` member were checked on 2026-12-08 against the spec at `a60e383` (the duplex fixture models
`authorizeUrl` as `uri`) and OpenTransport.NET `f0ad18a` (OpenEndpoints#39).

## The three hubs

| Hub (role) | Shapes | Member kinds |
| --- | --- | --- |
| connector hub | one `duplex` operation, the same union on both directions | union of six object cases, two enums, `uuid`, nullable `uuid`, `uri`, `list<object>`, `int64` |
| lookup hub | two unary lookups and a search, one server stream | `decimal` and nullable `decimal`, `datetime` and nullable `datetime`, `uuid`, a tagged event record |
| stream hub | one server stream plus request records | `uuid`, `list<uuid>`, nullable `uuid`, nullable `datetime` |

The connector hub is not in the consumer checkout that was read (its main branch at
`7b4fdaa`); its shape is the one of the spec fixture `duplex-hub.catalog.json`, which stands in for
it. `DateOnly` is not in the lookup or stream contracts at that commit but is in other
contracts of the same service (nullable start and result dates), so the probe includes it. The rows
that cite `ReadinessFirstHubsProbeTests` were added for issue #19 item 13 to replace the earlier
one-off scratch measurement; those tests are written and unrun pending builds.

## What is described today

| Kind or shape | Catalog 1.0 (`services` and `types`) | OpenAPI 3.2 document | Generated REST runtime | Evidence |
| --- | --- | --- | --- | --- |
| `duplex` operation, union request and response, a `uri` member (`System.Uri`, no suppression) | yes, key-for-key equal to the spec fixture; written by a real build of `samples/Sample.Connectors` and accepted by `SpecAssert` | n/a (session only) | n/a | `DuplexHubFixtureTests`; `ProducerSampleTests` (`docs/catalog-producer.md`) |
| union of object cases, enums, `uuid`, nullable `uuid`, `list<T>`, `int64` | yes | yes | yes | fixture test; `RuntimeEmissionTests`; AOT smoke |
| hub `security.roles` | yes, on the hub | n/a | n/a | fixture test |
| unary, server-stream operations, `uuid` path parameter | yes, when the transports are `rest`, `websocket`, `webtransport` | no for `IHubOperation` (only `IEndpoint` types emit OpenAPI paths) | no for `IHubOperation` (only `IEndpoint` types emit REST handlers; hub operations without `rest` get 405 `MapNotAllowed`) | `ReadinessFirstHubsProbeTests` (`Unary_server_stream_and_uuid_path_parameter_emit_in_catalog_1_0`, `Hub_operations_listing_rest_do_not_emit_openapi_paths_or_rest_handlers`; written, unrun pending builds) |
| unary, server-stream and client-stream operations of a hub that list the session pair only | yes, `transports: ["websocket", "webtransport"]` (OT-CAT-061, spec `b0c1f42`) | not written (no REST route) | 405 `not-allowed` at the composed path | `CatalogServicesTests`, `SessionOnlyHubRuntimeTests`, `NotAllowedRouteTests` |
| `DateTimeOffset`, nullable | `datetime`, `nullable<datetime>` | `string`, `date-time` | codec (on `IEndpoint`) | `ReadinessFirstHubsProbeTests` (`DateOnly_DateTimeOffset_and_Guid_list_members_emit_their_catalog_kinds`, `DateOnly_DateTimeOffset_and_Guid_list_members_project_to_openapi_32_slot_schemas`, `Rest_endpoint_with_DateOnly_DateTimeOffset_and_Guid_list_members_emits_codecs_and_compiles_clean`; written, unrun pending builds) |
| `DateOnly`, nullable | `date`, `nullable<date>` | `string`, `date` | codec (on `IEndpoint`) | `ReadinessFirstHubsProbeTests` (`DateOnly_DateTimeOffset_and_Guid_list_members_emit_their_catalog_kinds`, `DateOnly_DateTimeOffset_and_Guid_list_members_project_to_openapi_32_slot_schemas`, `Rest_endpoint_with_DateOnly_DateTimeOffset_and_Guid_list_members_emits_codecs_and_compiles_clean`; written, unrun pending builds) |
| `IReadOnlyList<Guid>` | `list<uuid>` | `array` of `uuid` | codec (on `IEndpoint`) | `ReadinessFirstHubsProbeTests` (`DateOnly_DateTimeOffset_and_Guid_list_members_emit_their_catalog_kinds`, `DateOnly_DateTimeOffset_and_Guid_list_members_project_to_openapi_32_slot_schemas`, `Rest_endpoint_with_DateOnly_DateTimeOffset_and_Guid_list_members_emits_codecs_and_compiles_clean`; written, unrun pending builds) |
| `Uri`, nullable, `IReadOnlyList<Uri>` | `uri`, `nullable<uri>`, `list<uri>` (spec OT-WIRE-420 to 422) | `string`, `format: uri`, the pattern of the grammar, `maxLength: 8192` | codec | `UriKindTests`, `SlotProjectionTests`; a `Uri` is never a path parameter (`OE0039`), a map key (`OTS0026`) or a client default (`OTS0036`) |

## Gaps

1. **`decimal` is the `decimal128` kind** (resolved). The owner's answer (the design lock wins:
   money is `decimal128`, a real JSON number; no separate `decimal` kind) and the spec note P81
   make a C# `decimal` a second C# type of the `decimal128` slot, converted at the edge.
   OpenTransport.NET-archive#180 (merged at `08ab229`) carries the mapping in the generator core that
   OpenEndpoints compiles in, so the catalog says `decimal128`, `nullable<decimal128>` and
   `list<decimal128>`, and the generated codecs write the datum exactly with its scale and refuse
   on read, with `Range`, a datum outside `System.Decimal` (`1E+3`, 2^96, `1E-29`). Pinned by
   `DecimalWireTests` (catalog slot, hub request and response, REST codecs compile clean) and by
   the AOT smoke over HTTP (`1.50` and `1.5` kept apart, `decimal.MaxValue` and `MinValue`,
   `1E-28` round trip; the three refusals). Before OpenTransport.NET-archive#180 the core refused every such member with
   `OTS0013 no-slot: 'decimal' ... use System.Numerics.Decimal128` (the fail-first run of those
   tests); OTS0013 remains for kinds that still have no slot.
2. **The OpenAPI schema of `decimal128` is the slot table's projection** (fixed on this branch).
   `decimal`, `decimal?`, `IReadOnlyList<decimal>` and `System.Numerics.Decimal128` are all
   `{"type":"number","format":"decimal128","x-opentransport-kind":"decimal128","x-opentransport-exact":true}`
   (nullable: `"type":["number","null"]`), exactly the `openapi.schema` of `decimal128` in
   `spec/slots.json`; `SlotProjectionTests` reads the expected schema from that file. Before, `decimal`
   was `{"type":"number","format":"decimal"}` and `Decimal128` an empty object.
3. **Session-only unary and stream operations** (resolved). The consumer's lookup and stream
   hubs serve unary and stream operations over WebTransport only. OT-CAT-061 used to require
   `rest` beside the session pair for every shape but `duplex` and `push`, and the hub reader
   refused `["websocket","webtransport"]` with `OE0034`. The owner decision of 2026-12-07 (spec
   commit `b0c1f42`, design lock D1 amended) lets a `unary`, `server-stream` or `client-stream`
   operation of a hub list the session pair only. The reader now accepts it, the catalog writes
   `transports: ["websocket", "webtransport"]`, and `OE0034` remains for a hub operation that
   lists `rest` without the session pair and for a `duplex` or `push` that lists `rest`. An
   application declares such an operation by listing exactly the session pair in the constant
   `Transports` of its `IHubOperation`; there is no other switch. The operation has no REST
   route: the generated `MapOpenEndpoints()` maps its composed path to 405 `not-allowed`
   (OT-SES-800, before the credentials are judged), the OpenAPI document does not name it.
   In the first consuming application's committed catalog (commit `7b4fdaa`: 9 hubs, 59 hub
   operations) 6 operations are `duplex` and the other 53 (50 `unary`, 3 `server-stream`) list
   only `websocket` and `webtransport`: all 53 are describable as they are, with no REST
   projection to design. A service-level operation outside a hub still lists `rest` (not
   declarable here: `services[].operations` is written empty, OpenEndpoints#31).
4. **The refusal read as a constant problem** (fixed on this branch). It was reported as
   `OE0031 hub-operation-metadata-not-constant: 'SearchOperation' Transports must be a constant`.
   It is now `OE0034 invalid-transports`, which names the operation, its shape, the transports it
   lists, OT-CAT-061 and the legal set. The refusal itself matches `spec/catalog.md` OT-CAT-061
   ("Every other shape MUST list `rest`").
5. **The hub programming model differs.** The consumer's hubs are classes with methods on a
   session hub base (methods returning a reply or an async stream, roles and problems as instance
   overrides); OpenEndpoints describes a hub as an `IHub` with nested `IHubOperation` types whose
   metadata is constant. Producing the consumer's catalog from OpenEndpoints therefore means
   rewriting each hub's declaration (OpenEndpoints-archive#28, blocked on the consumer port), not only a package switch.
6. **Strict member order on JSON bodies.** The generated REST runtime reads bodies with the
   strict codec, which refuses members out of the wire order (`MemberOrder`, answered 422 by the
   generated handler; AOT smoke check "members out of the one wire order"). Generated clients
   write that order; a hand-written client that does not is refused.

## The consumer's contracts, kind by kind

A read-only inventory of the member kinds of four of the consumer's contract groups (89 records, every
one `[DataContract]`, every sampled enum
`[DataContract]` with `[EnumMember]`). These are kind counts, not a compile of those types:

| Kind | Members | Described today |
| --- | --- | --- |
| `Guid`, nullable | 124 | yes (`uuid`) |
| `string` | 124 | yes |
| `DateTimeOffset`, nullable | 27 | yes (`datetime`) |
| `DateOnly`, nullable | 2 | yes (`date`) |
| `int`, `bool`, `double` | 35 | yes |
| `byte[]` | 1 | not probed |
| enums, lists, nested records | many | yes (union shapes too, see the duplex row) |
| `decimal`, nullable, in lists | 37 | yes (`decimal128`, since OpenTransport.NET-archive#180) |

So the member kinds of those four contract groups are all
describable now (the one `byte[]` member was not probed; `bytes` is a slot of the spec), and so are
the session-only unary and stream operations of the 53 (gap 3). What still stands between those hubs
and a catalog produced here is their declarations: they need the `IHub` / `IHubOperation` form (gap
5, OpenEndpoints-archive#28).

## Reproduction

The earlier probe was a temporary test (`ReadinessProbe`) run once and deleted: it composed the
catalog, the OpenAPI document and the generated runtime for the shapes above, once with `decimal`
and once with `System.Numerics.Decimal128`, and wrote the outputs and diagnostics under
`artifacts/readiness/`. The `duplex` row is a permanent test (`DuplexHubFixtureTests`).

For issue #19 item 13, `tests/OpenEndpoints.Generator.Tests/ReadinessFirstHubsProbeTests.cs` pins
the `DateOnly`, `DateTimeOffset`, `IReadOnlyList<Guid>`, unary (`Get` on `items/{id}` with `uuid`
path parameter, `Search`), and `server-stream` (`Stream`, `StreamSessionOnly`) rows. These tests
are written and unrun pending builds. Inspection of `src/OpenEndpoints.Generator` showed that
`DocumentComposer.Route` and `RuntimeComposer.Compose` walk `IEndpoint` and `IGroup` types only:
hub operations listing `rest` emit into catalog 1.0, not into OpenAPI 3.2 paths or generated REST
handlers (and `RuntimeComposer` emits 405 `MapNotAllowed` only for hub operations that omit `rest`).
That discrepancy is pinned by
`Hub_operations_listing_rest_do_not_emit_openapi_paths_or_rest_handlers`.
