# Sample.Gateway

Merges one OpenAPI 3.2 document and one OpenTransport catalog 1.0 at **build time**.
No service is started. Output is `wwwroot/openapi.json`, `wwwroot/catalog.json`,
`wwwroot/openendpoints.routes.json` and `wwwroot/merge-report.json`.

```text
dotnet build samples/Sample.Gateway
```

The same inputs can be merged with the CLI:

```text
dotnet exec src/OpenEndpoints.Merge.Tool/bin/Debug/net11.0/openendpoints-merge.dll \
  --config samples/Sample.Gateway/merge.json \
  --out samples/Sample.Gateway/wwwroot
```
