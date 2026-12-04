# Glossary

- **Endpoint**: a class that declares one HTTP operation through static constant metadata
  (pattern, method, name, description, problems, roles) and a typed `HandleAsync`.
- **Group**: a class that gives a path prefix to a set of endpoints and sub-groups.
- **Registration graph**: the groups and endpoints reachable from the root group; the generator
  reads it statically.
- **Document**: the OpenAPI 3.2 JSON a service publishes. A build product, never a run-time one.
- **Profile**: a declarative file that maps CLR types to schemas, names generic types, and holds
  the document's `info`, servers and security schemes.
- **Generic template**: the open schema of a generic type, using `$dynamicAnchor` and
  `$dynamicRef`; each closed use is an expanded schema that links back to it.
- **Merge**: combining the documents of many services into one, prefixed per service.
- **Document kind**: a reader and merger for one input format (`OpenApi`, `OpenTransportApi`).
- **Route table**: the proxy-neutral JSON the merge tool writes for a reverse proxy.
- **Static serving**: the document is a constant in the assembly (or a file in the output) and
  the host serves bytes; nothing is generated at run time.
- **Catalog service**: a class that implements `ICatalogService` and registers hubs. The generator
  writes those hubs and operations into OpenTransport catalog format 1.0 `services`. Types still
  come from the OpenTransport catalog writer (`WireGenerator`).
- **Hub**: a class that implements `IHub` (optionally `IRecordHub<TRecord, TPatch>`) with nested
  `IHubOperation` types. REST `IEndpoint` types still emit OpenAPI.
