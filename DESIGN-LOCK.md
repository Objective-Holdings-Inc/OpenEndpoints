---
lockVersion: 9
date: 2026-12-29
owner: the owner
built: false
---

# OpenEndpoints design lock

Decisions here change only with the owner's say-so. A change needs `lockVersion + 1`, a new
change record with the owner's quoted instruction, and the guard tests kept. `built: false`
means no guard exists yet; each decision's guard is the test the implementation must create with
exactly that name.

## Locked decisions

### D1. The endpoint library is its own C# library

- Decision: the typed endpoint library lives here as `OpenEndpoints`, C# only for now.
- Owner words: "move [the endpoint library of the consuming application] into its own library called OpenEndpoints, C# only for now" (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `tests/OpenEndpoints.Tests/ArchitectureTests.cs::NoReferenceToAnyProductProject`
- Status: LOCKED

### D2. The OpenAPI document is generated at build time, never by a running service

- Decision: the document is produced by the build of the project that defines the endpoints, by a generator that reads symbols and runs no user code.
- Owner words: "It must SELF-GENERATE at BUILD time (without running the service ...) unlike today where the backend service must be running" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `tests/OpenEndpoints.Generator.Tests/BuildTimeGenerationTests.cs::DocumentIsProducedWithoutStartingAHost`
- Status: LOCKED

### D3. OpenAPI 3.2 is the floor, with full generics

- Decision: documents are OpenAPI 3.2 only, in both directions; there is no down-conversion and no 3.0 or 3.1 input or output. Generic types are emitted as expanded closed schemas plus `$dynamicRef` templates plus a generic link.
- Owner words: "OpenAPI 3.2 is the FLOOR everywhere: nothing below 3.2 is supported" (relayed, 2026-12-01); divestment ruling (Owner (2026-12-29)): OpenEndpoints produces and merges OpenAPI 3.2 only, with no catalog producer output.
- Date: 2026-12-29
- Ports: none
- Guard: `tests/OpenEndpoints.Merge.Tests/VersionFloorTests.cs::DocumentsBelow32AreRefused`
- Status: LOCKED

### D4. The merge tool lives here and merges OpenAPI 3.2 documents

- Decision: the tool that merges the OpenAPI 3.2 documents of many services behind one reverse proxy is hosted here. Its input is a list of sources with a kind (`openapi`, or an explicitly registered custom `IApiDocumentKind`), a path, and an optional service prefix. `OpenEndpoints.Merge` has no catalog kind, no cross-kind entity linker, no mount contributions, and no external transport dependency.
- Owner words: "The tooling that MERGES the OpenAPI documents of many services behind one reverse proxy into a single document is hosted in OpenEndpoints" (relayed, 2026-11-30); divestment ruling (Owner (2026-12-29)): OpenEndpoints is completely divested from OpenTransport catalog producer and merge inputs.
- Date: 2026-12-29
- Ports: none
- Guard: `tests/OpenEndpoints.Merge.Tests/ArchitectureTests.cs::CoreMergeReferencesNoTransport`
- Status: LOCKED

### D5. The merged output feeds YARP and a reverse proxy alike

- Decision: besides the merged document, the tool writes a proxy-neutral route table with its own JSON Schema; YARP configuration is a renderer over it, and no proxy type appears in the model.
- Owner words: "the OpenAPI merge tool's output must be consumable by it as well as by YARP" (relayed, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `tests/OpenEndpoints.Merge.Tests/RouteTableTests.cs::RouteTableIsReadableWithoutProxyTypes`
- Status: LOCKED

### D6. The document can be embedded at compile time and served statically

- Decision: the generator can embed the document in the assembly, and the merge can run at compile time from relative paths; the host then serves bytes, never generating at run time. This is a stretch goal: it never blocks the build-time generation.
- Owner words: "the OpenAPI builder should ALSO be able to run at COMPILE time, if possible, taking relative paths and pulling the result into the final output at build time, so the OpenAPI document is then served STATICALLY" (relayed, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `tests/OpenEndpoints.Contract.Tests/StaticServingTests.cs::EmbeddedDocumentIsServedWithoutGeneration`
- Status: LOCKED

### D7. Source-available licence, private until the owner says public

- Decision: the Objective Holdings Source-Available License 1.0 (`LICENSE.md`; C6); the repository stays private and nothing is published until the owner says so.
- Owner words: "licence MIT for all of these repos"; "Your repo stays PRIVATE until [the owner] says public" (relayed, 2026-11-30 and 2026-12-01)
- Date: 2026-11-30
- Ports: none
- Guard: `Scripts/BannedTerms.cs::exists`
- Status: LOCKED

### D8. Fully Native-AOT and trim compatible, no reflection-only paths

- Decision: every runtime package is Native-AOT and trim compatible, with the trim and AOT analyzers on and warnings as errors, an AOT publish smoke test in CI on every supported OS, and no reflection-only path; source generators replace reflection. The generator project itself is a build-time component and is exempt.
- Owner words: "they must be FULLY NATIVE-AOT compatible (trimming and AOT analyzers on, an AOT publish smoke test in CI, no reflection-only paths: use source generators)" (relayed by the Orchestrator, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `tests/OpenEndpoints.AotSmoke/AotSmokeTests.cs::PublishedBinaryServesEveryEndpointKind`
- Status: LOCKED

### D9. A library that hosts add with extension methods

- Decision: the libraries are built into other projects and spun up with simple extension methods in the style of `AddReverseProxy`; nothing requires scanning assemblies or a particular host builder.
- Owner words: "usable as LIBRARIES built into other projects with simple extension-method tooling to spin up (like YARP's AddReverseProxy)" (relayed, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `tests/OpenEndpoints.Contract.Tests/ExtensionSurfaceTests.cs::HostIsConfiguredByTwoExtensionMethods`
- Status: LOCKED

### D10. JSON is generated from the endpoint graph; the user declares nothing

- Decision: request and response serialization is emitted by the generator from the types of every endpoint (nested, generic, list, map, nullable, union and enum types included). The host declares no serializer context and tags nothing beyond the contract attributes its types already carry. The build fails with a diagnostic only for a type that cannot be handled. `OpenEndpoints` owns its self-contained REST JSON codec emitter (`src/OpenEndpoints.Generator/Serialization/`, entry `WireGenerator.Generate(Compilation, IEnumerable<ITypeSymbol>)`) and runtime helpers (`src/OpenEndpoints/Serialization/`, namespace `OpenEndpoints.Serialization`), with zero `OpenTransport` package, source, spec, or CI dependencies (C9). Golden scalar projections and derived component names live under `tests/Golden/`.
- Owner words: "[the generator] does this automatically for users so that they don't have to tag ... endlessly" (relayed by the Orchestrator, 2026-12-01); divestment ruling (Owner (2026-12-29)): complete divestment from OpenTransport while keeping D10 ("the user declares nothing") and the exact REST JSON wire form.
- Date: 2026-12-29
- Ports: none
- Guard: `tests/OpenEndpoints.Generator.Tests/SerializationDiscoveryTests.cs::EveryEndpointTypeHasAGeneratedCodecWithoutDeclaration` (guard file pending rename/creation; current runtime emission coverage lives in `RuntimeEmissionTests.cs`)
- Status: LOCKED

### D11. One named outcome per standard HTTP error status

- Decision: the abstractions package replaces the originating repository's abstractions, and its outcome family has a named type for every standard 4xx and 5xx status (the table is in the extraction plan); the first release ships the ones in use, and the shape lets the rest be added without a breaking change.
- Owner words: "eventually Outcome types that map to ALL standard HTTP error statuses ... each standard 4xx/5xx status has a named outcome type" (relayed, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `tests/OpenEndpoints.Tests/OutcomeFamilyTests.cs::EveryOutcomeMapsItsStatusToAProblem`
- Status: LOCKED

## Change records

### C1. Initial lock

- Date: 2026-12-01
- Owner instruction: the instructions quoted in D1 to D7, relayed by the Orchestrator.
- Evidence: none (pre-build)

### C2. Native AOT and library shape

- Date: 2026-12-01
- Owner instruction: the instructions quoted in D8 and D9, relayed by the Orchestrator.
- Evidence: none (pre-build)

### C3. JSON generation and the outcome family

- Date: 2026-12-01
- Owner instruction: the instructions quoted in D10 and D11, relayed by the Orchestrator. D6 is unchanged; the static serving it describes replaces the runtime merge of the originating application (owner: "Q7 YES").
- Evidence: none (pre-build)

### C4. Shared serialization core accepted

- Date: 2026-12-01
- Owner instruction: the D10 ruling stands; the OpenTransport owner accepted the shared core with two amendments (REST-only types have no catalog entry; reads take a `ReadOnlySequence<byte>`, writes an `IBufferWriter<byte>`).
- Evidence: none (design agreement; nothing built)

### C5. Publication bump

- Date: 2026-12-06
- Owner instruction: owner decision, 2026-12-06: `lockVersion` moves once, at publication, with every change accepted since the last bump (lockVersion 4, 2026-12-01); and no personal names in files.
- Change: `lockVersion` 4 to 5. The text of D1 to D11 is unchanged except that a personal name inside the owner words of D7 is replaced by `[the owner]`. The one bump covers the owner decisions of 2026-12-06 that the repository records: (1) issue OpenEndpoints-archive#9: this repository stays on its newer tool pins (TUnit 1.90.0 and csharpier 1.4.2, no central package management), recorded as a deviation from the shared standards in `AGENTS.md` (OpenEndpoints-archive#50, 7cc519d). (2) Issue OpenEndpoints-archive#46, option (a): `decimal128` has one REST form, a JSON number (schema `type: number`, nullable `["number","null"]`, no string alternative), a quoted text is not a form of the kind and is refused, and a route, query, header or form parameter carries the same number text, so there is one strict form on every wire (`docs/schema-conventions.md`; OpenEndpoints-archive#50, 7cc519d); D10 and D11 are unchanged, and the mapping of a C# `decimal` to the `decimal128` slot in the first surface (576eeaf) follows the owner's answer that the lock wins. (3) The anonymous operation marker (pull request OpenEndpoints-archive#56; spec C14, OT-CAT-120 and OT-CAT-121; owner decision 2026-12-06): an operation of a hub is anonymous only where its constant `IsAnonymous` says so, the catalog emitter writes `security: { "anonymous": true }` for it and nothing else, a marked push or record operation or a marked operation under a role gate is refused at compile time (OE0035, OE0036, OE0037), and an `IsAnonymous` that cannot be read as an own constant static property is OE0031; D1 to D11 are unchanged. Not included: the Windows path fix (OpenEndpoints-archive#57, OpenEndpoints-archive#58, OpenEndpoints-archive#59), the banned-package gate and the Corvus test dependency (OpenEndpoints-archive#55) and the rest of the first surface (576eeaf) build decisions that are already locked.
- Evidence: none to run: no test pins `lockVersion`, and the guards of D1 to D11 are unchanged. Each cited commit carries its own tests.

### C6. Source-available licence

- Date: 2026-12-13
- Owner instruction: owner decision, 2026-12-13, verbatim: "Update all of our OSS licensing so that copy left (ie forking into new libraries or personal use is expressly forbidden and all use by any company over $30 million in gross revenue requires a license. Everyone else is free to use until that point. Contributions welcome." and "Push everything. The quitclaim can come later."
- Change: D7 now names the Objective Holdings Source-Available License 1.0 (`LICENSE.md`) instead of MIT; its owner words stay as the record of the earlier decision. Releases and revisions before the effective date of the new licence stay available under MIT for those releases and revisions (LICENSE.md, Section 14.2). `lockVersion` 5 to 6: this change edits the text of a decision, so it does not wait for the publication bump.
- Evidence: none to run: no test pins `lockVersion`, and the guard of D7 (`Scripts/BannedTerms.cs::exists`) is unchanged apart from its file header.

### C7. Removal of hubs, `ICatalogService`, and catalog `services` output

- Date: 2026-12-29
- Owner instruction:
  - Owner (2026-12-29): "OpenEndpoints doesn't have hubs. It only has endpoints. ... All concrete endpoints MUST fill in a value including null."
  - Owner (2026-12-29): "Open transport has absolutely nothing to do with open endpoints. It shouldn't matter one whit"
- Change: `lockVersion` 6 to 7. Removes hubs (`Hub`, `IHub`, `IHubOperation`, `IRecordHub`), `OperationShapes`, `ICatalogService`, hub/service generator readers and writers (`HubGraph`, `HubModel`, `HubReader`, `CatalogServicesWriter`), catalog `services` output, hub/service-only diagnostics (`OE0030`–`OE0037`), hub samples (`Sample.Chat`, `Sample.Connectors`), and hub/service tests. `OpenEndpoints` does not fill catalog `services` from endpoints. Kept untouched pending separate owner decisions: the rest of the non-service catalog output (`CatalogComposer` skeleton, `CatalogDocumentEmitter`, `DocumentOptions`, generator props/targets, `OpenEndpoints.Build`), the `OpenTransport.Serialization` dependency and generator core compile include, and `OpenEndpoints.Merge` (including `Sample.Gateway` and `OpenEndpoints.Merge.Tests`).
- Evidence: pending next build-enabled environment; no build, test, restore, or analyze was run for this change.

### C8. Removal of catalog producer output and merge catalog inputs

- Date: 2026-12-29
- Owner instruction:
  - Owner (2026-12-29): OpenEndpoints produces and merges OpenAPI 3.2 only, completely divested from OpenTransport catalog producer and merge inputs.
- Change: `lockVersion` 7 to 8. Updates D3 and D4 to reflect OpenAPI 3.2 only production and merge. Removes `CatalogComposer`, `CatalogDocumentEmitter`, `OpenEndpointsCatalog*` options/props/targets, `extract-catalog`, the 4-argument `DocumentExtractor.Read` overload, and unused diagnostics `OE0038` and `OE0039`. Extracts shared JSON excerpt and refusal helpers from `CatalogSchema` into `JsonExcerpt`, then removes `Catalog/`, `CrossKind/EntityLinker.cs`, `MountContribution`, and catalog/link/mount handling from `OpenEndpoints.Merge` (including `OEM1106`–`OEM1108`, `OEM1110`, `OEM1118`–`OEM1120`, and `OEM1122`, keeping `OEM1109`). Replaces `Sample.Gateway`'s catalog fixture with OpenAPI 3.2 `documents/notes.openapi.json`. Serialization divestment (`OpenTransport.Serialization`, `RuntimeComposer`, `GeneratedHandlers`) follows in the next stacked branch.
- Evidence: pending next build-enabled environment; no build, test, restore, or analyze was run for this change.

### C9. Complete divestment from OpenTransport; owned REST JSON serializer

- Date: 2026-12-29
- Owner instruction:
  - Owner (2026-12-29): `OpenEndpoints` is strictly MinimalEndpoints cleaned up, completely divested from `OpenTransport` with zero package, source, spec, or CI dependencies, while preserving D10 ("the user declares nothing") and the exact REST JSON wire form.
- Change: `lockVersion` 8 to 9. Updates D10's implementation note to reflect owned REST JSON runtime helpers (`src/OpenEndpoints/Serialization/`, namespace `OpenEndpoints.Serialization`) and JSON-only codec emitter (`src/OpenEndpoints.Generator/Serialization/`, namespace `OpenEndpoints.Generator.Serialization`), with all MessagePack, binary-wire, catalog, service, and hub-only code stripped. Removes the `OpenTransport.Serialization` package reference, `OpenTransportNetRoot`, `OPENTRANSPORT_NET`, `OPENTRANSPORT_SPEC`, `OpenTransport.Validation` test references, local NuGet source/mapping, and CI sibling checkouts/pack step. Renames emitted serializer diagnostics from `OTS*` to `OES0001`–`OES0028` (parity with `AnalyzerReleases.Unshipped.md`). Stores golden scalar projections and derived names in `tests/Golden/`. D10's core rule ("the user declares nothing", zero host `JsonSerializerContext`, strict REST JSON wire form) is preserved intact.
- Evidence: pending next build-enabled environment; no build, test, restore, or analyze was run for this change.
