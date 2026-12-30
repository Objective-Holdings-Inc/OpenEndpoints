# Merge rules

This is the contract of `OpenEndpoints.Merge`. Conflicts are errors. The same inputs produce
the same bytes: ordinal key order, `\n` line endings, invariant culture, no clock, no machine
path.

## Document kinds

| Kind (canonical) | Also accepted | Floor |
| --- | --- | --- |
| `openapi` | `OpenApi` | OpenAPI `3.2.x` only (`OEM1001`, plan `MERGE0001`) |

`OpenEndpoints.Merge` references no `Microsoft.OpenApi` or external transport library. Extra
document kinds can be registered explicitly through `extraKinds`.

## Schema naming (plan 2.2)

This is the naming contract the merge tool uses:

- OpenAPI component name = simple type name.
- Closed generics: `Name_Arg_Arg` (`QueryResultDto_ContactDto_ContactFields`).
- Two different shapes under one name are `OEM1102`, never a silent rename.
- Option `onSchemaConflict: prefix` qualifies to `{Service}{Name}` (`orders` + `Item` →
  `OrdersItem`) and rewrites every `$ref` of that source, including refs inside responses,
  parameters, callbacks, discriminator mappings, `allOf` / `oneOf` / `anyOf`.

## Conflict matrix

| Element | Rule | Code |
| --- | --- | --- |
| `openapi` | 3.2.x only, as a string (a number, `null` or an array is refused with the text found); output `3.2.0` | `OEM1001` |
| source texts and containers the merge reads | `tags` is an array of objects whose `name` and `description`, when present, are strings; an `operationId` (across `paths`, `webhooks`, `components.pathItems`, `components.callbacks`, inline `operation.callbacks`, and `additionalOperations`), when present, is a string; `components`, each `components.<map>`, `paths`, non-`x-` path items (whose keys must start with `/`), `webhooks`, webhook items, fixed HTTP methods, `additionalOperations` and its entries, `operation.callbacks`, callback entries, and non-`x-` callback expression path items (on non-`$ref` callbacks) are objects; Callback Reference Objects (`$ref` present) allow only string `summary`/`description` siblings; component entries are objects (plus OAS 3.2 boolean schemas `true`/`false` in `components.schemas`); any other JSON type (including `null`) is refused, never read as absent | `OEM1004` |
| source route hint (`x-openendpoints-route`) | an object whose `protocols`, `hosts` and `policies` are arrays of strings, whose `timeouts.requestMicroseconds` and `timeouts.idleMicroseconds` are positive integers at most `long.MaxValue / 10`, and whose `limits.maxRequestBodyBytes` is a positive 64-bit integer; any other form is refused, never read as absent | `OEM1004` |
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
| root `x-` | kept only when identical in every source; else dropped with a warning | `OEM1114` |
| `$ref` | internal `#/components/...` only, including discriminator `mapping` and `defaultMapping` values; Path Item `$ref` must target `#/components/pathItems/<name>` and Callback `$ref` must target `#/components/callbacks/<name>` (no suffix) | `OEM1007` |
| `$ref` cycle | error | `OEM1010` |
| `$ref` missing target | error | `OEM1011` |
| OpenAPI component keys & HTTP methods | `components.*` keys across all 11 OpenAPI 3.2 maps must match `^[a-zA-Z0-9.\-_]+$` (including post-prefix qualified keys); path-item HTTP method keys across `paths`, `webhooks`, `components.pathItems`, `components.callbacks`, and inline `operation.callbacks` must be lowercase (`get`, `put`, `post`, `delete`, `options`, `head`, `patch`, `trace`, `query`), and `additionalOperations` keys must be non-standard RFC 9110 `1*tchar` method tokens | `OEM1109` |
| JSON | duplicate keys refused; `__proto__`, `constructor`, `prototype`, and related keys refused | `OEM1005`, `OEM1006` |
| size / depth | `MaxDocumentBytes` (32 MiB), `MaxNestingDepth` (256) | `OEM1008`, `OEM1009` |
| path escape / missing file | canonicalize (symlinks); an allowed root is required | `OEM0001`, `OEM0002` |
| unreadable file | a file that exists but cannot be read (permission denied, locked) | `OEM0004` |
| output not written | the output folder or a file in it cannot be created or written | `OEM0005` |

Provenance: every path item and operation gets `x-openendpoints-service`.

## Associativity, commutativity, idempotence

Sources are ordered by `order`, then service id (ordinal), then kind. Shuffled inputs of a
disjoint set therefore produce identical bytes (commutative output ordering). A single document
merged twice produces identical bytes (idempotent). Associativity holds for disjoint services
under that ordering: `merge(merge(A,B),C)` is not a supported API (the engine always merges the
original set); the property tests shuffle the original set instead.

## Outputs

1. Merged OpenAPI 3.2 document.
2. Proxy-neutral route table v1 (`RouteTable`).
3. Merge report: diagnostics (OEM codes + JSON pointers), path counts, applied policies.

## CLI and build

`openendpoints-merge --config merge.json --out <folder>` writes `openapi.json`,
`openendpoints.routes.json` and `merge-report.json`.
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
