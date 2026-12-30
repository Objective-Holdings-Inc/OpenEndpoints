# Migrating a catalog producer

Hubs (`Hub<TSelf>`, `IHub`, `IHubOperation`, `IRecordHub<,>`), `OperationShapes`,
`ICatalogService`, catalog `services` output, and the former `Sample.Connectors` / `Sample.Chat`
samples have been removed from `OpenEndpoints` (`DESIGN-LOCK.md`, C7).

`OpenEndpoints` only owns REST `IEndpoint` types and OpenAPI 3.2 output; it does not populate
catalog `services` from endpoints. Any hub or service catalog producer must live outside
`OpenEndpoints`.

The non-service catalog output skeleton (`format`, `info`, `types`, and optional `closedUses`),
the `OpenTransport.Serialization` dependency, and `OpenEndpoints.Merge` (including
`Sample.Gateway`) remain untouched in this repository pending separate owner decisions.
