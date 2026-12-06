# Sample.Gateway

Merges one OpenAPI 3.2 document and one OpenTransport catalog 1.0 at **build time**.
No service is started. Output is `wwwroot/openapi.json`, `wwwroot/catalog.json`,
`wwwroot/openendpoints.routes.json` and `wwwroot/merge-report.json`.

With `OpenEndpointsMergeEmbed` the merged `openapi.json` is also compiled into the assembly as the
UTF-8 literal `OpenEndpoints.Generated.OpenEndpointsMergedDocument.Utf8` (byte-identical to the
file), and `GatewayApp` serves it at `/openapi.json` with a strong ETag and 304 for a matching
`If-None-Match`. Nothing is fetched from another service and no file is read at run time.

```text
dotnet build samples/Sample.Gateway
dotnet run --project samples/Sample.Gateway
```

The same inputs can be merged with the CLI:

```text
dotnet exec src/OpenEndpoints.Merge.Tool/bin/Debug/net11.0/openendpoints-merge.dll \
  --config samples/Sample.Gateway/merge.json \
  --out samples/Sample.Gateway/wwwroot
```
