# Catalog producer status

Hubs (`Hub<TSelf>`, `IHub`, `IHubOperation`, `IRecordHub<,>`), `OperationShapes`,
`ICatalogService`, and catalog `services` output have been removed from `OpenEndpoints`
(`DESIGN-LOCK.md`, C7). The former catalog producer samples (`Sample.Chat`, `Sample.Connectors`),
the hub/service readers and writers (`HubGraph`, `HubModel`, `HubReader`, `CatalogServicesWriter`),
the hub/service-only diagnostics (`OE0030`–`OE0037`), and their tests were removed with them.

`OpenEndpoints` describes REST `IEndpoint` types through OpenAPI 3.2 and does not populate catalog
`services` from endpoints.

## Retained pending separate decisions

The following remain in place until separate owner decisions resolve them:

- The non-service catalog output skeleton (`CatalogComposer` emits `format`, `info`, `types`, and
  optional `closedUses` without `services`, wired through `CatalogDocumentEmitter`,
  `DocumentOptions`, `OpenEndpoints.Generator.{props,targets}`, and `OpenEndpoints.Build`).
- The `OpenTransport.Serialization` runtime dependency and generator core compile include.
- `OpenEndpoints.Merge`, `Sample.Gateway`, and `tests/OpenEndpoints.Merge.Tests`.
