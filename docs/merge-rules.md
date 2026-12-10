# Merge rules

This is the contract of `OpenEndpoints.Merge`. Conflicts are errors. The same inputs produce
the same bytes: ordinal key order, `\n` line endings, invariant culture, no clock, no machine
path.

## Document kinds

| Kind (canonical) | Also accepted | Floor |
| --- | --- | --- |
| `openapi` | `OpenApi` | OpenAPI `3.2.x` only (`OEM1001`, plan `MERGE0001`) |
| `opentransport` | `OpenTransportApi`, `OpenTransport` | Catalog format `1.0` (`OEM1106`) |

`OpenEndpoints.Merge` references neither `OpenTransport.Api` nor `Microsoft.OpenApi`. Catalog
JSON is parsed as a document kind. A later `OpenEndpoints.Merge.OpenTransport` package may wrap
`OpenTransport.Api` when that package exists.

## Schema naming (plan 2.2)

Until the generator and the OpenTransport OpenAPI projection agree on one file, this is the
naming contract the merge tool uses:

- OpenAPI component name = simple type name.
- Closed generics: `Name_Arg_Arg` (`QueryResultDto_ContactDto_ContactFields`).
- Catalog types keep catalog `name` (`Item`, `Page`). A catalog type and an OpenAPI schema of
  the same simple name are one entity when their shapes match (see Cross-kind).
- Two different shapes under one name are `OEM1102` / `OEM1110`, never a silent rename.
- Option `onSchemaConflict: prefix` qualifies to `{Service}{Name}` (`orders` + `Item` →
  `OrdersItem`) and rewrites every `$ref` of that source, including refs inside responses,
  parameters, callbacks, discriminator mappings, `allOf` / `oneOf` / `anyOf`.

## Conflict matrix

| Element | Rule | Code |
| --- | --- | --- |
| `openapi` | 3.2.x only; output `3.2.0` | `OEM1001` |
| `info`, `$self`, `jsonSchemaDialect` | from merge configuration | — |
| `servers` | merge.json / `OpenEndpointsMergeServers`, else `OT_BASE_ADDRESS` / `OpenTransport:BaseAddress` / `OpenTransport__BaseAddress`; omitted when unset. Non-absolute, loopback, trailing-dot localhost, scheme-relative, and path/operation loopback URLs are errors | `OEM1117` |
| source `servers` | dropped (warning) unless a path or operation override is absolute | `OEM1115`, `OEM1112` |
| `paths` | prefixed `/{serviceId}` (empty allowed); duplicate `path + method` is an error | `OEM1101` |
| `components.*` except `securitySchemes` | structurally equal (canonical JSON) dedupes; different shape errors, or `prefix` | `OEM1102` (plan `MERGE0102`) |
| `securitySchemes` | identical dedupes; different errors; no prefix | `OEM1103` |
| root `security` | pushed onto operations that have none, then dropped | — |
| `tags` | union by name; different description is a warning, first service (ordered id) wins; `groupByService` adds a parent tag per service | `OEM1113` |
| `operationId` | unique, or `prefix` (`orders_GetItem`) | `OEM1104` |
| `webhooks` | name `{service}.{name}`; duplicate errors | `OEM1105` |
| root `x-` | kept only when identical in every source; else dropped with a warning. `x-opentransport` is included | `OEM1114` |
| `$ref` | internal `#/components/...` only, including discriminator `mapping` values | `OEM1007` |
| `$ref` cycle | error | `OEM1010` |
| `$ref` missing target | error | `OEM1011` |
| catalog `format` | exactly the string `1.0`; any other text (another major, a higher minor, `1.00`, a trailing line feed, a non-ASCII digit) is refused | `OEM1106` |
| catalog keys and containers | the catalog has exactly the keys `$schema`, `format`, `info`, `types`, `services` and `closedUses`, and `format`, `info`, `types` and `services` are required, and `info` is an object (OT-CAT-001). Any other key is refused: a precursor-dialect body under a `format` key (`version`, `serializers`) and an `x-openendpoints-route` route hint, which only the merge configuration and an OpenAPI document may set. `types` and `services` are arrays of objects; each type has a string `name` and `entry`, its `members` and `cases` (when present) are arrays of objects with a string `name` (`id` for a case) and a member `type` that is a string; `closedUses` is an array of strings; each service has a string `id`, a `mount` that is a string when present, and `hubs` and `operations` arrays, each hub has a string `pattern` and an `operations` array, each operation has a string `name` and `pattern` (empty allowed), and a service `pattern` that is present is a string. A catalog this reader refuses is refused whole, never read in part; the engine runs the same walk on a catalog that any other registered document kind returns. Only what the merge reads is judged, and a key below the top level is not (the validator refuses it). This is a second copy of the rules the merge reads (`OpenEndpoints.Merge` references no OpenTransport assembly); the rest is the validator's | `OEM1120` |
| catalog types | deduped by `name`; different shape errors | `OEM1107` |
| catalog services | unioned by `id`; different content errors | `OEM1108` |
| catalog id grammar | `^[a-z][a-z0-9]*(-[a-z0-9]+)*$`, matched to the end of the text (a final line feed does not match) | `OEM1109` |
| catalog `mount` | a relative path of literal segments, each of which may begin with one dot (OT-CAT-070): no leading or trailing `/`, no `://`, no parameter or wildcard | `OEM1118` |
| catalog mounts across sources | no mount equals another mount, or another mount plus `-ws`, compared without regard to case. A mount is claimed once, even by a copy of the same service in another document: each document has its own route and destination. Neither a mount nor its `-ws` route may be the composed path (service, hub and operation pattern joined by `/`) of an operation of any source, compared without regard to ASCII case. The report names the operation's source first and the mount's second | `OEM1119` |
| JSON | duplicate keys refused; `__proto__`, `constructor`, `prototype`, and related keys refused | `OEM1005`, `OEM1006` |
| size / depth | `MaxDocumentBytes` (32 MiB), `MaxNestingDepth` (256) | `OEM1008`, `OEM1009` |
| path escape / missing file | canonicalize (symlinks); an allowed root is required | `OEM0001`, `OEM0002` |
| unreadable file | a file that exists but cannot be read (permission denied, locked) | `OEM0004` |
| output not written | the output folder or a file in it cannot be created or written | `OEM0005` |

Provenance: every path item and operation gets `x-openendpoints-service`.

## Cross-kind DTO dedupe

A catalog type and an OpenAPI `components.schemas` entry with the same name are the same
entity. Shapes are compared after mapping catalog kinds onto OpenAPI (`uuid` ↔
`string`+`format=uuid`, `int32` ↔ `integer`, object members ↔ `properties`). Equal shapes
produce one row in `x-openendpoints-entities` and in the merge report. Different shapes are
`OEM1110`.

## Associativity, commutativity, idempotence

Sources are ordered by `order`, then service id (ordinal), then kind. Shuffled inputs of a
disjoint set therefore produce identical bytes (commutative output ordering). A single document
merged twice produces identical bytes (idempotent). Associativity holds for disjoint services
under that ordering: `merge(merge(A,B),C)` is not a supported API (the engine always merges the
original set); the property tests shuffle the original set instead.

## Outputs

1. Merged OpenAPI 3.2 document.
2. Merged OpenTransport catalog (when any source is a catalog).
3. Proxy-neutral route table v1 (`RouteTable`).
4. Merge report: diagnostics (OEM codes + JSON pointers), entity links, applied policies.

## CLI and build

`openendpoints-merge --config merge.json --out <folder>` writes `openapi.json`,
`catalog.json` (when present), `openendpoints.routes.json` and `merge-report.json`.
Exit `0` success, `1` merge errors, `2` usage, `3` missing or invalid config / IO.

`OpenEndpoints.Merge.Build` runs the same library at build time from
`OpenEndpointsDocument` items into `OpenEndpointsMergeOutput` (a relative wwwroot
folder, checkout-relative). Path escape is `OEM0001`. A missing file is `OEM0002`.
Invalid merge.json is `OEM0003`. A file that cannot be read is `OEM0004`. Loopback `servers` is `OEM1117`. No service is
started. No host or port is baked in. Output is location-independent: diagnostics in
`merge-report.json` show a path relative to the project or config folder (with `/` separators and
without control characters), never an absolute path, so two checkouts at different paths write
byte-identical output.

Route table contract: [`docs/route-table.md`](route-table.md). Goldens:
`tests/Golden/route-table/`.

YAML sources are not read in this slice (AOT). JSON only.
