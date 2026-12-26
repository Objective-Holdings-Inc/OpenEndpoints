# Generator profile

`openendpoints.profile.json` is an AdditionalFiles input. The generator reads it at compile
time. Nothing in the profile requires a running service.

The MSBuild property `OpenEndpointsProfile` may point at a path relative to the project. When
it is empty, `openendpoints.profile.json` in the project directory is used if it exists. When
`OpenEndpointsProfile` is set, the configured file must exist and must not have surrounding
whitespace or contain `;`, `#`, CR, or LF; a missing configured path, an invalid property value,
or a blank or unreadable profile file is refused with `OE0021`.

The JSON Schema is `src/OpenEndpoints.Generator/profile.schema.json`.

## Fields

| Key | Meaning |
| --- | --- |
| `info.title` / `info.version` | Override MSBuild title and version when set |
| `info.description` | `info.description` on the document |
| `servers` | OpenAPI 3.2 servers. Omitted when absent. Never a baked host or port |
| `genericNaming` | `Underscore` (`Name_Arg_Arg`, default; the only accepted value, OT-CAT-096) |
| `propertyNaming` | `camelCase` (default), `PascalCase`, or `asDeclared` |
| `dataContract` | When true, types with `[DataContract]` emit only `[DataMember]` properties |
| `legacyNullableExtension` | Also emit `nullable: true` next to `type: [T, "null"]` |
| `securitySchemeName` | Scheme referenced by non-anonymous operations (default `bearer`) |
| `securitySchemes` | OpenAPI security scheme objects. Empty means HTTP bearer |
| `typeMap` | CLR display string to a schema literal (Guid, decimal, dates, …) |
| `extraSchemas` | Extra `components.schemas` entries, merged by name |

`securitySchemeName`, `securitySchemes` keys, and `extraSchemas` keys must match
`^[a-zA-Z0-9.\-_]+$` (the OpenAPI component key grammar) or are refused with `OE0021`.
`securitySchemeName` must be `bearer` when `securitySchemes` is empty or match one of
`securitySchemes`'s keys (otherwise `OE0021`). Neither user types nor `extraSchemas` can collide
with the built-in `ProblemDetails` or `ValidationProblemDetails` schemas (`OE0020`).

Unknown top-level keys are ignored so a consumer can extend the file. Duplicate keys, trailing
commas and comments are `OE0021`.

MSBuild `OpenEndpointsGenericNaming` accepts only `Underscore`; any other value is `OE0021`.
