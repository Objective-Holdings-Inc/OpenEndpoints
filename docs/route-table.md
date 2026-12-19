# Proxy-neutral route table v1

OpenEndpoints.Merge writes `openendpoints.routes.json`. The proxy project reads it. YARP
configuration is a renderer (`OpenEndpoints.Merge.Yarp`) over this document. No proxy
type appears in the model.

Normative JSON Schema: [`docs/schemas/openendpoints.routes.v1.json`](schemas/openendpoints.routes.v1.json).
Unknown members are refused. Integers only for durations (microseconds). Ordinal key
order, `\n` line endings.

Goldens shared with the reader tests of the proxy project live at
`tests/Golden/route-table/` (copied next to this schema).

## Document

| Field | Meaning |
| --- | --- |
| `version` | `1` |
| `services[]` | one entry per merged service (plan 2.4) |
| `routes[]` | one entry per REST path item and each OpenTransport mount |

## Service entry

| Field | Meaning | Source |
| --- | --- | --- |
| `service` | service id | merge configuration |
| `prefix` | path prefix the merged document uses | merge configuration (`/{serviceId}` default) |
| `stripPrefix` | whether the proxy removes the prefix | merge configuration (default true) |
| `destination` | logical name, never an address | merge configuration (default: service id) |
| `protocols` | `http1`, `http2`, `http3` | `x-openendpoints-route` of an OpenAPI document, or configuration (a catalog never carries the key: `OEM1120`) |
| `mounts[]` | `{ kind: "webtransport" \| "websocket", path }` | document kind |
| `hosts[]` | hostnames for host-based routing | configuration or document |
| `timeouts.requestMicroseconds` | request timeout | configuration or document |
| `timeouts.idleMicroseconds` | idle timeout | configuration or document |
| `limits.maxRequestBodyBytes` | per-route 413 at the edge | configuration or document |
| `policies[]` | names only of proxy policies | configuration or document |

A field set in both the document extension and the merge configuration with different
content is `OEM1116`. Identical values are accepted.

## Route entry

| Field | Meaning |
| --- | --- |
| `service` | owning service id |
| `destination` | logical destination key |
| `path` | path pattern after mount prefixing |
| `methods` | upper-case HTTP methods, ordinal |
| `operationId` | OpenAPI operation id when present |
| `roles` | unified roles from OpenAPI `x-roles` across the path item: omitted or JSON `null` is anonymous, `[]` is deny-all, `[r…]` is any-of; if any operation is deny-all the row is deny-all; a non-array or an array with a non-string item is refused (`OEM1004`) |
| `shape` | `rest`, `opentransport-hub`, `websocket`, or `webtransport` |
| `hosts[]` | copied from the service when set |
| `timeouts` | copied from the service when set |

OpenTransport catalog mounts produce two routes: `<mount>` as `webtransport` with
method `CONNECT` (extended CONNECT, OT-SES-001) and `<mount>-ws` as `websocket` with
method `GET` (the HTTP upgrade).
