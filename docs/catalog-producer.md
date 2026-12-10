# Writing a catalog producer (format 1.0)

A producer is a project that declares services, hubs and the types of their frames, and whose build
writes one OpenTransport catalog, format 1.0, with no service started. The sample is
`samples/Sample.Connectors`: one service `accounts` (pattern `v1`), one hub `connectors`, one `duplex`
operation `Stream` that composes to `v1/connectors/stream`, a union of six cases carried in both
directions, two enums, `uuid` members, a `uri` member (`AccountAuthorize.AuthorizeUrl`, a `System.Uri`), and no date or decimal. Its catalog is, key by key, the spec
repository's `conformance/catalog/duplex-hub.catalog.json` (including that fixture's service
`description`, which says the catalog stands in for a producer's output).

## The project

`samples/Sample.Connectors/Sample.Connectors.csproj` is the pattern; a producer needs only these
parts.

| Part | What it is |
| --- | --- |
| Generator reference | the `OpenEndpoints.Generator` analyzer. This repository's samples use a `ProjectReference` with `OutputItemType="Analyzer"` (in-repo wiring), as in `samples/Sample.Chat` |
| Extract tool | `OpenEndpointsGenCommand` names how the build runs it; the default is `dotnet tool run openendpoints-gen`, and the samples point it at the `OpenEndpoints.Build` they reference |
| `OpenEndpointsCatalog` | `true` turns the catalog on (it is on by default when the output is set) |
| `OpenEndpointsCatalogTitle`, `OpenEndpointsCatalogVersion` | `info.title` and `info.version`; no `;`, `#`, line break or edge space (`OE0110`) |
| `OpenEndpointsCatalogOutput` | a path relative to the project, for example `wwwroot/help/v1/catalog.json` (`OE0101` for a rooted path) |

A service is a class that implements `ICatalogService` and registers its hubs; a hub is an `IHub`
whose operations are nested `IHubOperation<TRequest, TResponse>` types. Every member of both is a
constant, which is how the generator reads it without running code; a member it cannot read is an
`OE0030`, `OE0031` (hub) or `OE0032` (service) diagnostic and no catalog is written. A frame type is a `[DataContract]`
record, a union is an abstract record with `[KnownType]` cases, an enum is `[DataContract]` with
`[EnumMember]`. The `types` of the catalog are the serialization core's walk of those frames
(the same one that writes the codecs), so the catalog and the wire cannot differ.

The file is the constant `OpenEndpoints.Generated.OpenEndpointsCatalog.Json` of the compiled
assembly, read out of metadata by the extract tool and replaced only when its bytes change.

## What a producer refuses

The generator writes no catalog when a rule of the spec would be broken, and says which:

- `OE0034 invalid-transports` names the operation, its shape, the transports it lists, OT-CAT-061 and
  the legal set. A `duplex` or `push` operation lists exactly `websocket` and `webtransport`; a
  unary, server-stream or client-stream operation of a hub lists those two (session only, no REST
  route) or `rest` before them.
- `OE0031` for `PUT` and `FormPost` (the catalog has neither), a problem status outside the
  vocabulary of OT-CAT-063, and a record hub that breaks OT-CAT-080.
- `OTS` diagnostics of the serialization core for a member kind with no wire kind.

There is one form. The version key of a catalog is `format`, its types are `entry` objects, and an
operation names its types by name. The dialect that names the version `version` and describes a
type with `kind` objects is read by nothing here: `SpecAssert` refuses it as an unknown document,
and the merge reader refuses it with `OEM1106` (a catalog without `format`). A document that
carries the old body under a `format` field is refused by `SpecAssert` on its shape and by the merge
reader with `OEM1120` (the keys of the old body are not keys of a catalog).

## The gate

`tests/OpenEndpoints.Generator.Tests/ProducerSampleTests.cs` is the gate of the sample. It builds
nothing itself: the test project references `Sample.Connectors`, so the catalog exists when the
test starts.

1. The built file has `format` `1.0`, one service, a non-empty `types`, and the `duplex` operation.
2. `SpecAssert.IsValid` (`OpenTransport.Validation.Testing`, the shared validator of the spec
   repository: the same checks as `CatalogCheck`) passes on it.
3. The whole document equals the spec fixture, key by key.
4. The precursor dialect, and its body under a `format` field, are refused by `SpecAssert`;
   `OpenEndpoints.Merge.Tests` pins `OEM1106` and, for the body under a `format` field, `OEM1120` for the merge reader.

A consuming application copies item 2 into its own test project, one assertion per catalog its
build writes. The spec repository's `docs/validation.md` also describes `OpenTransportValidateSpec`,
an MSBuild target that fails the build; this repository does not wire it.

## Limits to know

- **A session-only unary or stream operation is described.** OT-CAT-061 (`spec/catalog.md`, section 7)
  lets a `unary`, `server-stream` or `client-stream` operation of a hub list the session pair alone
  (`Transports => ["websocket", "webtransport"]`); it has no REST route and the generated runtime
  answers 405 at its path (`docs/readiness-first-hubs.md`, gap 3). See
  `docs/migrating-a-catalog-producer.md` for how many operations of the first consumer this is.
- **A URL member is a `System.Uri`, not a string.** A `Uri` is the catalog kind `uri` (OT-WIRE-420 to
  422): an absolute URI with an authority, ASCII only (every character outside the grammar percent-encoded),
  at most 8,192 bytes, written exactly as read (`spec/number-text.md`, section 9). A URI with no
  authority (`mailto:`, `urn:`) is a `string`. A `Uri` is never a map key (`OTS0026`), a client default
  (`OTS0036`) or a hub path parameter (`OE0039`). No analyzer suppression is needed for the member (CA1056 asks for a `Uri`). A `uri` is checked for syntax only: an
  application allow-lists the scheme and host before it follows, fetches or redirects to one, compares the
  parsed scheme, host and port rather than the text, and checks every redirect hop.
- **The merge reader checks the format, not the shape.** `OpenEndpoints.Merge` refuses a document
  with no `format` or a minor above 1.0 and checks service ids, but it does not run the shared
  validator; a document under a `format` field is not shape-checked, and a service `mount` or route
  hint of a source reaches the route table unchecked. Gate each producer's output with `SpecAssert`
  before it reaches a merge (OpenEndpoints#30).
