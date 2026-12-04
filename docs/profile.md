# Generator profile

`openendpoints.profile.json` is an AdditionalFiles input. The generator reads it at compile
time. Nothing in the profile requires a running service.

The MSBuild property `OpenEndpointsProfile` may point at a path relative to the project. When
it is empty, `openendpoints.profile.json` in the project directory is used if it exists.

The JSON Schema is `src/OpenEndpoints.Generator/profile.schema.json`.

## Fields

| Key | Meaning |
| --- | --- |
| `info.title` / `info.version` | Override MSBuild title and version when set |
| `info.description` | `info.description` on the document |
| `servers` | OpenAPI 3.2 servers. Omitted when absent. Never a baked host or port |
| `genericNaming` | `Underscore` (`Name_Arg_Arg`, default) or `OfAnd` (`NameOfArgAndArg`) |
| `propertyNaming` | `camelCase` (default), `PascalCase`, or `asDeclared` |
| `dataContract` | When true, types with `[DataContract]` emit only `[DataMember]` properties |
| `legacyNullableExtension` | Also emit `nullable: true` next to `type: [T, "null"]` |
| `securitySchemeName` | Scheme referenced by non-anonymous operations (default `bearer`) |
| `securitySchemes` | OpenAPI security scheme objects. Empty means HTTP bearer |
| `typeMap` | CLR display string to a schema literal (Guid, decimal, dates, …) |
| `extraSchemas` | Extra `components.schemas` entries, merged by name |

Unknown top-level keys are ignored so a consumer can extend the file. Duplicate keys, trailing
commas and comments are `OE0021`.

MSBuild `OpenEndpointsGenericNaming` overrides `genericNaming` when the property is set.
