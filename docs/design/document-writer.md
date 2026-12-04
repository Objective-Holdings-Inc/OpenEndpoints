# The document writer (slice S4)

The OpenAPI 3.2 document is a build product. Nothing in the generator writes a file
(RS1035). The mechanism matches OpenTransport's catalog writer, reimplemented here so the
repositories stay decoupled.

## Mechanism

1. `OpenEndpoints.Generator` (netstandard2.0 incremental generator) walks endpoint and group
   symbols and emits `OpenEndpoints.Generated.OpenEndpointsDocument.Json` as a `const string`
   raw literal, plus `OpenEndpointsRootAttribute`.
2. After `CoreCompile`, `OpenEndpoints.Build` (`openendpoints-gen extract-document`) reads that
   constant from the built assembly with `System.Reflection.Metadata` and writes
   `OpenEndpointsDocumentOutput`, a path **relative to the project**. The default in the sample
   is `wwwroot/help/v1/openapi.json`. Catalog 1.0 `services` use the same channel:
   `OpenEndpoints.Generated.OpenEndpointsCatalog.Json` and `extract-catalog` /
   `OpenEndpointsCatalogOutput`. Types come from `WireGenerator.Generate`; this generator fills
   `services`.
3. Arguments go through a response file. Design-time builds do not run. A stamp in `obj`
   skips an unchanged assembly. `Inputs` include the output path so a path change rewrites.
   One TFM writes in a multi-targeting project. Absolute paths, `..` escapes, folders and
   symbolic links are `OE0101`. Missing document `OE0102`. Damaged assembly `OE0103`.

## Spike (see `docs/spikes/s4.md`)

Attribute constructor chunks, a `u8` literal, and a `const string` were compared. The chosen
channel is the `const string`, the same family as OpenTransport's catalog constant. Templates
live in `components.schemas`.
