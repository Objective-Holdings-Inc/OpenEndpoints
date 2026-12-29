# Merge rules

This is the contract of `OpenEndpoints.Merge`. Conflicts are errors. The same inputs produce
the same bytes: ordinal key order, `\n` line endings, invariant culture, no clock, no machine
path.

## Document kinds

| Kind (canonical) | Also accepted | Floor |
| --- | --- | --- |
| `openapi` | `OpenApi` | OpenAPI `3.2.x` only (`OEM1001`, plan `MERGE0001`) |
| `opentransport` | `OpenTransportApi`, `OpenTransport` | Catalog format `1.0` or `1.1` (`OEM1106`) |

`OpenEndpoints.Merge` references `OpenTransport.Validation` (DESIGN-LOCK D4, amended 2026-12-29
for OpenEndpoints#30) and does not reference `OpenTransport.Api` or `Microsoft.OpenApi`. Catalog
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
| `openapi` | 3.2.x only, as a string (a number, `null` or an array is refused with the text found); output `3.2.0` | `OEM1001` |
| source texts and containers the merge reads | `tags` is an array of objects whose `name` and `description`, when present, are strings; an `operationId` (across `paths`, `webhooks`, `components.pathItems`, `components.callbacks`, inline `operation.callbacks`, and `additionalOperations`), when present, is a string; `components`, each `components.<map>`, `paths`, non-`x-` path items (whose keys must start with `/`), `webhooks`, webhook items, fixed HTTP methods, `additionalOperations` and its entries, `operation.callbacks`, callback entries, and non-`x-` callback expression path items (on non-`$ref` callbacks) are objects; Callback Reference Objects (`$ref` present) allow only string `summary`/`description` siblings; component entries are objects (plus OAS 3.2 boolean schemas `true`/`false` in `components.schemas`); any other JSON type (including `null`) is refused, never read as absent | `OEM1004` |
| source route hint (`x-openendpoints-route`) | an object whose `protocols`, `hosts` and `policies` are arrays of strings, whose `timeouts.requestMicroseconds` and `timeouts.idleMicroseconds` are positive integers at most `long.MaxValue / 10`, and whose `limits.maxRequestBodyBytes` is a positive 64-bit integer; any other form is refused, never read as absent | `OEM1004` |
| entity link: a schema that is also a catalog type | a `type` or `format` that is not a string (an entry of a `type` array too), in the schema or in one it refers to, is refused before the shapes are compared | `OEM1004` |
| entity link: catalog member type nesting | a catalog member type expression that is malformed, longer than 4,096 characters, or nests more than 130 syntactic levels (OT-CAT-022) is refused before the shapes are compared | `OEM1120` |
| `info`, `$self`, `jsonSchemaDialect` | from merge configuration | — |
| `servers` | merge.json / `OpenEndpointsMergeServers`, else `OT_BASE_ADDRESS` / `OpenTransport:BaseAddress` / `OpenTransport__BaseAddress`; omitted when unset. Non-absolute, control-character or interior-whitespace-bearing, loopback, `*.localhost`, IDN-normalized localhost, IPv4-mapped IPv6 loopback/unspecified, trailing-dot localhost, scheme-relative, backslash authority-confusion, `userinfo`-bearing, and path/operation loopback URLs (across `paths`, `webhooks`, `components.pathItems`, `components.callbacks`, inline `operation.callbacks`, and `additionalOperations`) are errors | `OEM1117` |
| source `servers` | when present on a path item or operation (across `paths`, `webhooks`, `components.pathItems`, `components.callbacks`, inline `operation.callbacks`, and `additionalOperations`), must be a JSON array (`OEM1004`); root `servers` are dropped (warning), while path/operation overrides are dropped unless absolute | `OEM1004`, `OEM1115`, `OEM1112` |
| `paths` | non-`x-` keys must start with `/` (`OEM1004`); prefixed `/{serviceId}` (empty allowed); `x-*` extensions on `paths` are skipped; duplicate `path + method` (including `additionalOperations`) and collisions involving a `$ref` path item are errors | `OEM1101` |
| `components.*` except `securitySchemes` | structurally equal (canonical JSON) dedupes; different shape errors, or `prefix` | `OEM1102` (plan `MERGE0102`) |
| `securitySchemes` | identical dedupes; different errors; no prefix | `OEM1103` |
| root and operation `security` | when present, must be a JSON array (`[]` is valid as an empty/anonymous override); any non-array value is refused before merge. Root `security` is pushed onto operations that have none across `components.pathItems`, `components.callbacks`, `paths`, `webhooks`, inline `operation.callbacks`, and `additionalOperations` (subject to depth and `MaxDocumentBytes` limits), then dropped | `OEM1004`, `OEM1008`, `OEM1009` |
| `tags` | union by name; different description is a warning, first service (ordered id) wins; `groupByService` adds a parent tag per service | `OEM1113` |
| `operationId` | unique across `paths`, `webhooks`, `additionalOperations`, inline `operation.callbacks`, and newly committed `components.pathItems` / `components.callbacks`, or `prefix` (`orders_GetItem`) | `OEM1104` |
| `webhooks` | name `{service}.{name}`; duplicate errors | `OEM1105` |
| root `x-` | kept only when identical in every source; else dropped with a warning. `x-opentransport` is included | `OEM1114` |
| `$ref` | internal `#/components/...` only, including discriminator `mapping` and `defaultMapping` values; Path Item `$ref` must target `#/components/pathItems/<name>` and Callback `$ref` must target `#/components/callbacks/<name>` (no suffix) | `OEM1007` |
| `$ref` cycle | error | `OEM1010` |
| `$ref` missing target | error | `OEM1011` |
| catalog `format` | exactly the string `1.0` or `1.1`; all fragments must share the same format (`OEM1106` at `/<i>/format`); any other text (another major, a higher minor, `1.00`, a trailing line feed, a non-ASCII digit) is refused | `OEM1106` |
| catalog keys and containers | the catalog has exactly the keys `$schema`, `format`, `info`, `types`, `services` and `closedUses`, and `format`, `info`, `types` and `services` are required, and `info` is an object (OT-CAT-001). Any other key is refused: a precursor-dialect body under a `format` key (`version`, `serializers`) and an `x-openendpoints-route` route hint, which only the merge configuration and an OpenAPI document may set. `types` and `services` are arrays of objects; each type has a string `name` and `entry`, its `members` and `cases` (when present) are arrays of objects with a string `name` (`id` for a case) and a member `type` that is a string; `closedUses` is an array of strings; each service has a string `id`, a `mount` that is a string when present, and `hubs` and `operations` arrays, each hub has a string `pattern` and an `operations` array, each operation has a string `name` and `pattern` (empty allowed), and a service `pattern` that is present is a string; a `pattern` of a service, a hub or an operation has at most 8,192 code points, a surrogate pair counting as one (OT-CAT-071, refused at its key). When `security` is present on a service, hub or operation it is `{ "roles": ... }` (OT-CAT-120, OT-CAT-121): `null` is anonymous and allowed only on an operation, `[]` is deny-all, `[r…]` is any-of, and a legacy `anonymous` key is refused. A catalog this reader refuses is refused whole, never read in part; the engine runs the same walk on a catalog that any other registered document kind returns. Only what the pre-check reads is judged here; every catalog source (including catalogs returned by custom document kinds) is also validated by the shared `OpenTransport.Validation` validator (DESIGN-LOCK D4, amended 2026-12-29 for OpenEndpoints#30). The report lists the first 100 refusals of a catalog and counts the rest in one closing `OEM1120` at `/`; the location of an unknown key writes a control or bidirectional character as `\uXXXX` | `OEM1120` |
| catalog types | deduped by `name` in format `1.0` and by `(namespace, name)` in format `1.1` (OT-CAT-097), ordered ascending by namespace then name ordinal; a type that differs from the first one met under its key is an error at `/<i>/types/<k>` (`i` the index of its fragment among the catalogs). Identical is equality as a JSON value: key order is free, the order of an array and every text (a `description` too) count (OT-CAT-090). Namespace prefix case collisions, same-namespace type name case collisions, type-vs-namespace collisions, and cross-fragment `parameter-shadows-type` are errors (`OEM1109`) | `OEM1107`, `OEM1109` |
| catalog services | unioned by `id`; a service that differs from the first one met under its id is an error at `/<i>/services/<k>` | `OEM1108` |
| catalog composed paths | two services (two ids) must not take one composed path (service, hub and operation pattern joined by `/`), compared as route templates (every `{name}` is one placeholder) and without regard to ASCII case; an error at `/<i>/services/<k>` of the second (OT-CAT-090) | `OEM1122` |
| catalog file operations (format `1.1`) | `file-download` and `file-upload` require format `1.1` and a `file` object (refused on format `1.0` and other shapes, OT-CAT-065/066); `file-download` forbids `response`, allows `GET` (no `request`) or `POST` (string `request`) on `rest` and no `method` when session-only, forbids active browser media types (`text/html`, `image/svg+xml`, `*+xml`, JS MIME types, etc.), and allows `disposition` of `attachment` or `inline`; `file-upload` requires a string `response`, `POST` on `rest` and no `method` when session-only, `maxTotalBytes >= maxFileBytes`, and `maxFiles >= minFiles` (default 1); `mediaTypes` must be unique, lowercase `[a-z0-9][a-z0-9!#$&^_.+-]{0,126}` on each side (<= 255 chars), sorted ascending by UTF-8 bytes (OT-CAT-067/068/069) | `OEM1120` |
| catalog numbers | a number is an integer in canonical text of at most 40 characters (OT-CAT-001: no fraction, no exponent, no leading zero, no `-0`), so two fragments never spell one number two ways; refused at its pointer in the fragment | `OEM1120` |
| OpenAPI component keys & HTTP methods | `components.*` keys across all 11 OpenAPI 3.2 maps must match `^[a-zA-Z0-9.\-_]+$` (including post-prefix qualified keys); path-item HTTP method keys across `paths`, `webhooks`, `components.pathItems`, `components.callbacks`, and inline `operation.callbacks` must be lowercase (`get`, `put`, `post`, `delete`, `options`, `head`, `patch`, `trace`, `query`), and `additionalOperations` keys must be non-standard RFC 9110 `1*tchar` method tokens | `OEM1109` |
| catalog id grammar | `^[a-z][a-z0-9]*(-[a-z0-9]+)*$`, matched to the end of the text (a final line feed does not match) | `OEM1109` |
| catalog `mount` | a relative path of literal segments, each of which may begin with one dot (OT-CAT-070): no leading or trailing `/`, no `://`, no parameter or wildcard | `OEM1118` |
| catalog mounts across sources | no mount equals another mount, or another mount plus `-ws`, compared without regard to case. A mount is claimed once, even by a copy of the same service in another document: each document has its own route and destination. Neither a mount nor its `-ws` route may be the composed path (service, hub and operation pattern joined by `/`) of an operation of another source, compared without regard to ASCII case. The report names the operation's source first and the mount's second (a mount colliding with an operation path in the same source is refused earlier by the shared validator as `OEM1120`, `duplicate-mount:`) | `OEM1119` |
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
