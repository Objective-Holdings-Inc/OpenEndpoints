# Changelog

All notable changes to this repository. Nothing is published yet; the packages are released by the
release train of OpenTransport.NET.

## Unreleased

### Changed (divestment)

- Complete divestment from `OpenTransport` (`DESIGN-LOCK.md`, C9): `OpenEndpoints` now owns its
  self-contained REST JSON serializer runtime (`src/OpenEndpoints/Serialization/`, namespace
  `OpenEndpoints.Serialization`) and JSON codec source generator
  (`src/OpenEndpoints.Generator/Serialization/`, namespace `OpenEndpoints.Generator.Serialization`),
  stripping MessagePack, binary-wire, catalog, service, and hub-only code.
- Removed the `OpenTransport.Serialization` `PackageReference`, `OpenTransportNetRoot`,
  `OPENTRANSPORT_NET`, `OPENTRANSPORT_SPEC`, `OpenTransport.Validation` test references, local
  `opentransport-local` NuGet source/mapping, and CI sibling checkout/pack steps.
- Renamed serializer diagnostics emitted by the owned generator from `OTS*` to `OES0001`–`OES0028`
  and updated `AnalyzerReleases.Unshipped.md` to match 1:1.
- Added in-repo golden fixtures under `tests/Golden/` (`derived-names.json`, `scalar-schemas.json`)
  and removed `SpecFixture.cs`.
- Preserved Design Lock D10 ("the user declares nothing", zero host `JsonSerializerContext`, exact
  REST JSON wire form, exact `decimal128` round-trip including `1E-28`).
- `OpenEndpoints.Packaging.Tests` now asserts that the packed `OpenEndpoints` package has zero
  `OpenTransport` and zero `OpenSerializers` dependencies.

### Changed (breaking)

- `OE0301` (`parameter-not-bindable`) is now reported for unbindable route, query, and header members (`Uri`, `DateTime`, `TimeSpan`, `char`, collections, etc.) even when `OpenEndpointsRuntime` is off (reported once per endpoint member; OpenEndpoints#40).

### Changed (license)

- The repository is licensed under the Objective Holdings Source-Available License 1.0 (`LICENSE.md`); it replaces the
  MIT license, and releases before its effective date stay available under MIT. New: `CLA.md`, the contribution rules
  in `CONTRIBUTING.md`, the pull request template, an SPDX file header on every owned code, build and script file
  (the generator's emitted sources included), and the NuGet license metadata (`PackageLicenseFile`, license acceptance, copyright,
  `source-available` tag, `LICENSE.md` packed). `THIRD-PARTY-NOTICES.md` also attributes the vendored process skills.

### Added

- Internal `OpenEndpointsRawPathPolicy` (`MatcherPolicy`, `IEndpointSelectorPolicy`, order `-1002`) enforces raw-path literal matching and dot-segment rejection on OpenEndpoints routes inside ASP.NET Core routing, keeping `RequireHost`, `IRequestSizeLimitMetadata`, constraints, `PathBase` (decoded base segments only), branch middleware, session mounts, and route-value decoding intact. A request whose server gives no raw target (`TestServer`) is left to routing; a rewritten path stays 404 (owner decision, 2026-12-29). `GeneratedHandlers.NotAllowed` delegates to `RestRouteMatcher.WriteNotAllowedAsync`, emitting `application/problem+json`, `Vary: Origin`, and `Cache-Control: no-store` when `Authorization` is present (OpenEndpoints#88).
- A wrong method on the path of a generated endpoint answers 405 `not-allowed` with an exact `Allow` (OT-SES-800): `GeneratedHandlers.Map` also maps an any-method route on the pattern, and the internal `NotAllowedPolicy` (order `-1001`) drops it whenever a real endpoint is valid. The host's own endpoints beside a managed path keep their methods in `Allow`, their bare 405 and their 415 (OpenEndpoints#88).
- `samples/Sample.Connectors`, a sample catalog producer (format 1.0: one service, one hub, one `duplex`
  operation `v1/connectors/stream`, a union of six cases) that equals the spec's duplex fixture and passes
  `SpecAssert`; `docs/catalog-producer.md`; `docs/migrating-a-catalog-producer.md` lists what a consuming
  application's precursor-dialect producer swaps and what it cannot yet describe (OpenEndpoints#50). The
  precursor dialect is refused by `SpecAssert` and by the merge reader (`OEM1106`). The URL member of the
  union, `AccountAuthorize.AuthorizeUrl`, is a `System.Uri` (the `uri` kind, spec `a60e383`, OpenTransport.NET
  `f0ad18a`) with no analyzer suppression; `DuplexHubFixtureTests` declares it the same way (OpenEndpoints#39).
- Generated runtime (S6, OpenEndpoints-archive#20): with `OpenEndpointsRuntime=true` the generator writes the codec of
  every JSON request body and response (the OpenTransport serialization core, D10), one request
  delegate per endpoint (route, query, header and form binding in each kind's one wire text, the
  validator, the handler, the result through the codec; refused input answers the declared 422
  `ValidationError`), and the `AddOpenEndpoints()` / `MapOpenEndpoints()` pair, plus
  `MapOpenEndpointsDocument(pattern)` when the document is on. Binding failures the generator can see are `OE0301` and `OE0302`.
- `AddOpenEndpointsCore()` adds options, the exception handler and problem details without
  scanning an assembly (OpenEndpoints-archive#20).
- The dynamic registration path is a feature switch (`OpenEndpoints.DynamicRegistration.IsSupported`);
  the runtime package's build targets turn it off for trimmed and AOT publishes (OpenEndpoints-archive#20).
- The AOT publish smoke (`tests/OpenEndpoints.AotSmoke`) serves every endpoint kind and the
  embedded document and checks each body against the generated document (D8 guard
  `PublishedBinaryServesEveryEndpointKind`), and runs in CI (OpenEndpoints-archive#20).
- `OpenEndpointsOptions.IsWriteConflict` recognizes a host's store write conflict (409
  `record-changed`, no store text) (OpenEndpoints-archive#31, OpenEndpoints-archive#13).
- `MapOpenEndpointsDocument(pattern, json)` and `MapOpenEndpointsDocument(pattern, utf8)` serve a
  document held in the assembly with a strong ETag and 304 (OpenEndpoints-archive#20, OpenEndpoints-archive#24).
- Compile-time merge embedding (S10, OpenEndpoints-archive#24): `OpenEndpointsMergeEmbed=true` compiles the merged
  `openapi.json` into the gateway as `OpenEndpointsMergedDocument.Utf8`, byte-identical to the
  file; the gateway sample serves it.
- `OEM0004`: a merge input that exists but cannot be read (OpenEndpoints-archive#43).
- Endpoint invoke telemetry: the `OpenEndpoints` activity source and meter
  (`openendpoints.endpoint.duration`), see `docs/telemetry.md` (OpenEndpoints-archive#12).
- `benchmarks/OpenEndpoints.Benchmarks` (micro and open-loop load harness) and deterministic
  allocation gates for static serving and merge (OpenEndpoints-archive#25).
- The emitted duplex hub catalog is pinned against the spec fixture
  `conformance/catalog/duplex-hub.catalog.json` (OpenEndpoints-archive#41).
- The anonymous-operation marker (OpenEndpoints-archive#51, spec OT-CAT-120, rules of spec commit
  `20b65f2329d58bbca6fe35d70e1ee86fb0b49af1`, `C32`): a hub operation sets `IsAnonymous => true`
  and the catalog carries `security: { "roles": null }` on it and on no other operation (never
  inferred from `Roles`). A `push` is `OE0035` (`OT-CAT-120`), an operation of a record hub
  `OE0036` (`OT-CAT-120`), and OpenEndpoints' fail-closed restriction refuses `IsAnonymous => true`
  under non-empty effective `Roles` (`OE0037`). The emitted catalog is pinned against
  `conformance/catalog/anonymous.catalog.json`. The OpenAPI document and the REST mapping of an
  endpoint with `Roles` null were already `security: []` and allow-anonymous; the host contract for
  the `Authorization` header is `docs/rest-authentication.md`.
- Session-only hub operations (OpenEndpoints#34, OpenEndpoints#36, spec OT-CAT-061 amended, spec commit
  `b0c1f42b24dfd0998075685706bddd3c164e1fc6`, OpenTransport.NET `391b9f5468616216084c5e625b2a3e9ef36e831c`): a
  `unary`, `server-stream` or `client-stream` operation of a hub may list the session pair only
  (`Transports => ["websocket", "webtransport"]`, the constant it already declares). The catalog carries that
  list and no REST route exists for it: with `OpenEndpointsRuntime` on, the generated `MapOpenEndpoints()`
  maps the composed path of every hub operation that lists no `rest` (these shapes, `duplex` and `push`) to
  405 `not-allowed` for any method and without a token (OT-SES-800, OT-SES-803 step 1), and an unknown path
  stays 404. A CORS preflight to that path is answered 405 too (this library has no CORS handling). The
  hubs are now read when only the runtime is on, so a malformed hub fails such a build too, and a composed
  path that another 405 route, an endpoint or a session mount (`<mount>`, `<mount>-ws`) already takes is
  `OE0038 route-collision`. The OpenAPI document does not name such an operation. The 53 session-only unary and
  server-stream operations of the first consuming application's catalog are describable
  (`docs/readiness-first-hubs.md`, gap 3).
- A `uri` kind (OpenEndpoints#35, spec OT-WIRE-420 to 422 and OT-CAT-062, point P82, spec `5728bc4`,
  OpenTransport.NET `f0ad18a19d52c946677eb7d7e61e89168e03bff7`): a member, nullable member or list item of
  type `System.Uri` is the catalog kind `uri`, and its OpenAPI schema is the `openapi.schema` of `uri` in the
  spec's `slots.json` (`type: string`, `format: uri`, the pattern of the grammar, `maxLength: 8192`,
  `x-opentransport-kind: uri`), in a request body and a response; before, the REST document said
  `format: uri` only. A `Uri` map key is `OTS0026 invalid-map-key` and a `Uri` client default is
  `OTS0036 client-default-ineligible`, both from the generator core. A hub operation path parameter that is
  not a boolean, string, uuid, date, time, datetime, integer kind or enum (a `Uri`, a `decimal`, a nullable,
  a list, an object) is `OE0039 invalid-parameter-type` (OT-CAT-062); it was reported as `OE0031` before.
- Agent skills `karpathy-guidelines` and `openendpoints-csharp-coding-standards` (OpenEndpoints-archive#10).
- `Scripts/BannedTerms.cs` first fails on a banned package id (`FluentAssertions` and every id that
  starts with it) in a tracked project, props, targets, `packages.lock.json` or `#:package`
  directive, with or without the term pattern; `--packages-only` runs that check alone, and CI runs
  it on every build.
- `Scripts/BannedTerms.cs` also bans `JsonSchema.Net`, `JsonPointer.Net` and `Json.More.Net` (Open
  Source Maintenance Fee licence), with gate tests for each (spec issue OpenTransport-archive#87).
- `docs/readiness-first-hubs.md`: what catalog format 1.0 can and cannot yet describe for the
  first consumer hubs (OpenEndpoints-archive#27).

### Changed

- A configured `OpenEndpointsProfile` that is missing, has surrounding whitespace, or contains `;`, `#`,
  CR or LF, and any blank or unreadable profile file, is refused with `OE0021` instead of silently using
  the default profile; `securitySchemeName`, `securitySchemes` keys, and `extraSchemas` keys must match
  `^[a-zA-Z0-9.\-_]+$` and `securitySchemeName` must be `bearer` (when `securitySchemes` is empty) or
  match a declared `securitySchemes` key or are refused with `OE0021` (OpenEndpoints#73). `extraSchemas`
  and user types cannot collide with built-in `ProblemDetails` or `ValidationProblemDetails` (`OE0020`).
  With the property unset and no file present, the default still applies.
- `OpenEndpoints` pins `OpenTransport.Serialization` as an exact `PackageReference`
  (`[$(OpenTransportSerializationVersion)]`, defaulting to `0.0.0-local.54d78aeed80d` from the
  local `PackAll` feed mapped in `nuget.config`), all packable `src/` projects carry the
  `-local.54d78aeed80d` prerelease suffix in lockstep, and `OpenEndpoints.Generator` checks that
  `OPENTRANSPORT_NET` matches the pinned 40-char commit with clean `Generator.Core` (#19).
- `OpenEndpoints.Generator` catalog emitter aligns with `OpenTransport` spec `20b65f23`
  (`OT-CAT-060` + `C32`): omits `"method"` on hub operations that do not list `"rest"`, omits
  `"request"` on `push` operations, sorts emitted `security.roles` in ascending UTF-8 byte order
  (`OT-CAT-122`), and emits `security: { "roles": null }` for `IsAnonymous` hub operations
  (matching `OpenEndpoints.Merge` #78).
- Breaking, merge: OpenTransport catalogs use unified `security.roles` (`null` anonymous on an
  operation, `[]` deny-all, `[r…]` any-of). A legacy `security.anonymous` key is refused
  (`OEM1120`). WebSocket session mounts in the route table use method `GET`; WebTransport stays
  `CONNECT`. Empty OpenAPI `x-roles` is deny-all in the route table (`roles: []`); omitted or
  JSON-null `x-roles` stays anonymous; a non-array or non-string array is refused (`OEM1004`);
  a path item with any deny-all `x-roles: []` keeps deny-all for the whole row (OpenEndpoints#78).
- The package id of the merge tool is `OpenEndpoints.Merge.Tool` (it was `openendpoints-merge`, outside the reserved
  id prefix `OpenEndpoints.`); the command a user types is still `openendpoints-merge` (OpenEndpoints#43).
- The generator and merge tests validate with Corvus.Text.Json.Validator 5.8.14 (Apache-2.0, test-only)
  instead of JsonSchema.Net; the harness no longer rewrites a trailing `$` in a parameter pattern to
  `\z`, because the validator reads patterns as ECMA-262 (spec issue OpenTransport-archive#87).
- A validator failure answers the `ValidationError` problem (type and title `ValidationError`,
  422), the same vocabulary as a returned `ValidationError` (OpenEndpoints-archive#34).
- The `DetailedErrors` default (`IsDevelopment()`) runs before every host options callback, so a
  host setting wins whether it is registered before or after (OpenEndpoints-archive#33).
- The FluentValidation adapter runs every registered `IValidator<T>` and merges their fields (OpenEndpoints-archive#35).
- `CA2225` and `CA1065` are suppressed only at the union members that need them (OpenEndpoints-archive#32).
- A merge source that names an unregistered document kind is `OEM1012` naming the source and the
  kind; content is no longer used to guess a kind (OpenEndpoints-archive#23).
- Console and MSBuild merge diagnostics escape control characters (OpenEndpoints-archive#43).
- The extract task refuses an output under a symbolic-link folder anywhere below the project
  folder (OpenEndpoints-archive#43).
- A hub operation whose transports break OT-CAT-061 is `OE0034 invalid-transports`, naming the
  operation, its shape, its transports and the legal set; it was `OE0031 ... must be a constant`.
  Since spec commit `b0c1f42` a `unary`, `server-stream` or `client-stream` hub operation that lists the
  session pair only is legal; `OE0034` is now a hub operation that lists `rest` without the session pair
  (its message says the session pair, with or without `rest`), and a `duplex` or `push` that lists `rest`.
- `decimal` and `System.Numerics.Decimal128` members are described as the spec's `decimal128`
  kind (`type: number`, `format: decimal128`, `x-opentransport-kind`, `x-opentransport-exact`); a
  `decimal` was `format: decimal` and `Decimal128` an empty object. With OpenTransport.NET-archive#180 a
  C# `decimal` is the `decimal128` slot in the catalog and the generated codecs (exact write,
  scale kept, `Range` refusal outside `System.Decimal`), pinned by `DecimalWireTests` and the AOT
  smoke (OpenEndpoints-archive#46).
- Route, query, header and form values are read in the form the document gives them: an integer
  enum by its member values (`?view=1`; a name is refused), a `JsonStringEnumConverter` enum by
  name, and every scalar in its kind's one wire text through the OpenTransport readers (`decimal`
  as `decimal128` text within `System.Decimal`, `DateTimeOffset` as datetime text, `true`/`false`,
  integers without sign, space or leading zero); a route value bound to a request member is
  documented with that member's schema instead of the route constraint.
- Every scalar is documented with its OpenTransport kind's projection from the spec's `slots.json`
  (the integer range and format of its width, the `pattern` of the one uuid, date, time and
  datetime text, `contentEncoding: base64` for bytes, the kind annotations), the same text its
  binder and its codec read; `byte`, `ushort` and `uint` were `int32`. Enum values are written
  exactly (a `long` or `ulong` value outside `int` crashed the generator).
- A second embedded merged document is `OE0022 merged-document-not-single` (it borrowed `OE0009`).
- Every package carries the repository README (OpenEndpoints-archive#37).
- CI checks out the spec repository and OpenTransport.NET at pinned commits (OpenEndpoints-archive#45).
- Breaking, merge: a catalog `mount` with a leading `/` (`"/chat"`), which the merge reader used to
  accept and normalize, is refused (`OEM1118`): the specification's one form is a relative path without a
  leading or trailing `/` (OT-CAT-070). Remove the leading `/` in the producer.

### Fixed

- Merge, entity linking (OpenEndpoints#75, OT-CAT-022, spec PR 115): `CatalogShape.MapCatalogType` stops at
  130 syntactic levels (`MAX_PARSE_DEPTH = 130`, iterative with no recursion) and refuses deeper catalog member
  type expressions with `OEM1120` instead of recursing unboundedly.
- Merge, alignment with spec `91583a7` (OpenEndpoints#72, OT-CAT-090, OT-CAT-001): a type or service conflict is
  reported at `/<i>/types/<k>` or `/<i>/services/<k>` with the index of its fragment; two services with one composed
  path (compared as route templates, without regard to case) are `OEM1122`; a number of a catalog that is not an
  integer in canonical text, or has more than 40 characters, is refused (`OEM1120`). The merge cases of the spec's
  `pairs.json` run in `SpecMergePairsTests`.
- Merge: no value of another JSON type makes the merge throw (OpenEndpoints#68, OpenEndpoints#65). A `type` or
  `format` of an OpenAPI component schema that is not a string (also in a `type` array, a property, an array
  item or a referenced schema) is `OEM1004`, as are a tag `name` or `description`, an `operationId` and a
  route hint (`x-openendpoints-route`) of another form; an `openapi` that is not a string is `OEM1001` with the
  text found. A route hint with a wrong type is refused, no longer read as absent. The refusals of one catalog
  are listed up to 100, the rest counted in one `OEM1120`; the location of an unknown catalog key and the
  mounts and ids in `OEM1119` messages are escaped and cut like the other messages. A `pattern` of a service, hub or operation of more than 8,192 code points is `OEM1120` at its key (OT-CAT-071, spec `91583a7`).
- The allocation gate of the merge (`AllocationGateTests`) no longer fails on the macOS runner: the test project
  turns tiered compilation off, because the background tier-up of the merge code (run by other tests of the
  process) changes what it allocates between the two measured calls.
- Merge on Windows: a drive root (`C:\`) lost its separator and became `C:`, which is relative to
  the current folder of that drive, so every merge input was looked up under the current folder
  (`OEM0002`) and the output folder was created there. The root is now kept whole, and on Windows
  the allowed-root check ignores the case of ASCII letters only (OpenEndpoints-archive#57).
- `OpenEndpoints.Packaging.Tests` clear the read-only attribute git sets on its object files
  before they delete their scratch repository, so the tests pass on Windows (OpenEndpoints-archive#58).
- The `opentransport` document kind applies the catalog specification's refusals it can without a
  dependency on the validator: `format` is compared as the exact string `1.0` (a leading-zero minor
  such as `1.00` is refused; a line feed or a non-ASCII digit stayed refused), the service id is matched
  to the end of the text (a final line feed no longer matches), and no two services, and no copy of one
  service in another document, may claim one endpoint, a mount or its `-ws` twin, compared without
  regard to case (`OEM1119`) (#20, #30 in part).
- The `opentransport` document kind refuses a catalog that breaks the part of the schema it reads instead of
  skipping what it does not understand (`OEM1120`, OT-CAT-001): a top-level key outside the catalog (the precursor dialect's
  `version` and `serializers`, an `x-openendpoints-route` route hint, which a catalog never sets), a
  missing `format`, `info`, `types` or `services`, a type without a string `name` or `entry`, a
  service, hub, operation, member or case entry that is not an object, an operation without a string `name`
  and `pattern`, a `closedUses` that is not an array of strings, and a `pattern` that is not a string. A mount, or its `-ws`
  route, that is the composed path of an operation of any source is refused as well (`OEM1119`,
  OT-CAT-070). A service id that is not a string is a refusal (`OEM1120`, see below) instead of an unhandled
  exception, and the id outside the grammar is shown cut to 64 characters like the other values (#30, #56 item 2).
- The merge engine runs the catalog schema walk on every catalog a document kind returns, so a kind a host
  registers cannot hand the catalog merger a shape it reads without a type test (#63); the walk now also
  requires a string service `id` and a string `mount`, so a non-string id or mount is `OEM1120` (a value of
  another JSON type, OT-CAT-001) and the grammar codes `OEM1109` and `OEM1118` are for strings only. An OpenAPI
  property whose `type` is an array (`["string","null"]`), and a schema with no properties and such a `type`,
  no longer throws when its schema shares a name with a catalog type: it is compared as the nullable scalar it
  is (#64). New tests: the mount grammar of the generator and of the merge reader run the same cases (#56
  item 3), and the MSBuild task's log for an unreadable document and an unwritable output names a code and no
  absolute path (#56 item 1); the refusal tests cover the pointer token of an unknown key, `info`, and a
  positive catalog with enum, union and `closedUses` (#65).
- A merge output that cannot be written is `OEM0005` and an unreadable config file `OEM0004`, each
  without the absolute path of the exception text; `DiagnosticText.Printable` also escapes bidirectional
  controls and U+2028/U+2029 (#19 items 3 and 7).
- An endpoint that allows anonymous callers judges an `Authorization` header that is present
  (OT-SES-830): a header that is not the one accepted form, or one for which the host's default
  authentication scheme reports a failure, is 401 `unauthenticated` with `WWW-Authenticate: Bearer`;
  token validation stays the host's (`docs/rest-authentication.md`, #21).
- The same gate (`Runtime/CredentialGate`) now runs on every REST endpoint: an `Authorization` header that is
  not the one accepted form is 401 on an endpoint with roles too (stock bearer middleware accepts
  `bearer x` and `Bearer  x`), and on an anonymous endpoint a well-formed header for which the host's default
  authentication scheme answers "no result" is 401, not a fall back to anonymous (OT-SES-830: a server does
  not ignore a credential it was given). The span of an endpoint records the gate's 401 (#58 items 1 to 3).
  The gate is part of the endpoint, so a middleware that answers first (the host's authorization: 403 for too
  few roles) answers before it; `docs/rest-authentication.md` says so.
- Breaking (hardening): an anonymous endpoint that receives an `Authorization` header on a host with no
  authentication scheme, or with schemes but no default authentication scheme, now fails closed with 401
  `unauthenticated` (`WWW-Authenticate: Bearer`, `Cache-Control: no-store`) instead of allowing the request
  through anonymously (OT-SES-830: a server does not ignore a credential it was given); requests without an
  `Authorization` header still succeed (#58). Every response started by the endpoint for a request carrying
  `Authorization` carries `Cache-Control: no-store` (OT-SES-833), except Kestrel's bare 500 after an
  unhandled exception, which does not invoke `HttpResponse.OnStarting`.
- The endpoint span and the duration measurement of an exception that escapes the handler carry the
  error and `error.type` instead of a status 200 (#19 item 5); a generated handler refuses a request
  body whose read the reader reports as canceled instead of decoding the partial body, and the memory held per body is
  documented (#19 item 6).
- `OE0035`, `OE0036`, `OE0037`, `OE0301` and `OE0302` are `NotConfigurable`, so a project cannot hide why no
  catalog was written (#27). A hub path parameter whose type has no catalog expression (`int[]`,
  `dynamic`) is `OE0039` like every other type that is no path kind, not `OE0031` (#41).
- The banned-package gate (`Scripts/BannedTerms.cs`) also scans `*.proj`, `*.projitems` and `*.user` files,
  finds a `PackageDownload` item, matches element and attribute names in any letter case, unescapes `%XX`
  in an id as MSBuild does, opens each file by its path instead of reading the name as a URI, reports a file
  it cannot read as a failure, and refuses a DTD in a project file instead of expanding it (#18).
- The same gate also parses every extension that ends in `proj` (`*.esproj`, `*.shproj`, `*.sqlproj`,
  `*.msbuildproj`), a file that a project imports by a literal relative path, and the SDKs a build restores
  (the `Sdk` attribute of `Project` and `Import`, an `Sdk` element, `msbuild-sdks` of `global.json`, `#:sdk`);
  it fails on a submodule, does not follow a tracked symlink, reports a lock file or a `.cs` file it cannot
  read as a failure (exit 1) instead of an unhandled exception, and `--restored` reads the libraries of every
  `project.assets.json` after a restore, which CI runs after the build, so a package that an allowed one
  depends on is seen (#61). A tracked symlink with a name the gate reads fails; an import is followed through
  `;` lists, `%XX` (each escape is one character, as MSBuild reads it) and backslashes, and every tracked
  spelling of its name; an import that resolves outside the repository is skipped, and one of an existing file
  that git does not track as a regular file, or of a path the file system cannot take, fails. `--restored` does
  not follow links and fails on a folder it cannot read. Not covered: an import or an id built from an MSBuild
  property, an import through a wildcard, the case of the `#:package` keyword, and a tracked file that is
  missing from the working tree.
- `tests/Shared/RepoRoot.DeleteTempFolder` compares the scratch prefix with the rule of
  `PathScope.IsInside`: on Windows the case of an ASCII letter is ignored (#25). The test schema helper
  sets a regex match timeout of 30 seconds instead of Corvus's 1 second (#24), and the notices name the
  copyright holders of the Corvus packages and NodaTime (#24). The two `AnalyzerReleases` files are
  excluded from markdownlint through `.markdownlintignore`, since the Roslyn format fixes their header
  lines (#28).
- `EndpointRegistrationCoverageTests.Endpoint_invoke_records_a_span_and_a_duration` waits for the span to
  stop on a `TaskCompletionSource` instead of reading an unguarded list right after the response (#23).

### Removed

- Remaining catalog producer output (`CatalogComposer`, `CatalogDocumentEmitter`,
  `OpenEndpointsCatalog*` MSBuild properties and targets, `extract-catalog`, the 4-argument
  `DocumentExtractor.Read` overload, and unused diagnostics `OE0038`–`OE0039`).
- Catalog and cross-kind linking inputs from `OpenEndpoints.Merge` (`OpenTransportDocumentKind`,
  `CatalogMerger`, `CatalogSchema`, `EntityLinker`, `MountContribution`, `OEM1106`–`OEM1108`,
  `OEM1110`, `OEM1118`–`OEM1120`, `OEM1122`, and `catalog.json` / `entityLinks` / `mounts`
  outputs), `docs/catalog-producer.md`, `docs/migrating-a-catalog-producer.md`, and
  `samples/Sample.Gateway/documents/notes.catalog.json` (replaced with OpenAPI 3.2
  `documents/notes.openapi.json`). Shared JSON excerpt and refusal helpers moved to
  `JsonExcerpt`. `OpenEndpoints.Merge` produces OpenAPI 3.2 and the REST route table only.
- Hubs (`Hub<TSelf>`, `IHub`, `IHubOperation`, `IHubOperation<,>`, `IHubOperation<,,>`, `IRecordHub<,>`),
  `OperationShapes`, `ICatalogService`, hub/service generator discovery/readers/writers (`HubGraph`,
  `HubModel`, `HubReader`, `CatalogServicesWriter`), catalog `services` output, hub session-only 405
  route emission from `RuntimeComposer`, hub/service-only diagnostics (`OE0030`–`OE0037`),
  `samples/Sample.Chat`, `samples/Sample.Connectors`, `docs/readiness-first-hubs.md`, and the
  hub/service generator tests and golden (`tests/Golden/chat.catalog.json`). `OpenEndpoints` does not
  fill catalog `services` from endpoints. `OpenEndpoints.Merge`, the remaining non-service catalog
  output skeleton (`format`, `info`, `types`, optional `closedUses`), and the
  `OpenTransport.Serialization` dependency remain intact pending separate owner decisions.
- The `OfAnd` closed-generic naming profile (`SchemaNames.OfAnd`, profile `genericNaming: "OfAnd"` and
  MSBuild `OpenEndpointsGenericNaming=OfAnd`); `Underscore` (`Name_Arg_Arg`, OT-CAT-096) is the only
  accepted value, and any other value is refused with `OE0021` (OpenEndpoints#73). Under OT-CAT-096,
  default component names for closed generics with primitive, nullable, or `byte[]` arguments also align
  to catalog kind names (`Page_Int32` -> `Page_int32`, `Nullable_` prefix, and `bytes`). Empty
  `[OpenApiSchemaName]` values or values outside `^[a-zA-Z0-9.\-_]+$` are refused with `OE0023`.
- The `release-beta` and `release-production` workflows, `Scripts/Release.cs` and its tests: they pushed this
  repository's packages to nuget.org on their own. The release train of OpenTransport.NET packs and pushes all
  the packages of the five repositories in lockstep behind an approval (OpenEndpoints#44).
- `ConfigureEndpoints(params Assembly[])` and its `Assembly.GetTypes` scan (OpenEndpoints-archive#20).
- The `RavenDB.Client` dependency of the runtime package (OpenEndpoints-archive#31, OpenEndpoints-archive#13).
- `IApiDocumentKind.Recognizes` (OpenEndpoints-archive#23).
- The internal `ProcessException` and its tests: nothing in the runtime called it, the exception handler
  maps exceptions (#19 item 4).
