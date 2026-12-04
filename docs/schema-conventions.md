# Schema conventions (shared with OpenTransport.OpenApi)

This is the naming and component contract so `OpenEndpoints.Merge` can dedupe DTOs that
OpenEndpoints and OpenTransport emit. The rules are stable. A rename is a breaking change.

## Component keys

- Component name = the CLR simple type name.
- Closed generics follow the OpenTransport rule by default: `Name_Arg_Arg`
  (`QueryResultDto_ContactDto_ContactFields`).
- The `OfAnd` profile (`OpenEndpointsGenericNaming=OfAnd`) emits `NameOfArgAndArg`
  (`QueryResultDtoOfContactDtoAndContactFields`) so existing generated clients keep their names.
- Nested generics apply the same rule inside each argument: `Box_List_Item` /
  `BoxOfListOfItem`.
- Arrays append `Array` to the element name (`Int32Array`).
- Two types that would share one simple name in different namespaces are `OE0020`
  unless one carries `[OpenApiSchemaName("...")]`.
- `$ref` is always `#/components/schemas/{Name}`.

## Identifiers

- JSON property names are camelCase of the CLR property name (`OrderId` → `orderId`).
- Route parameter names keep the pattern token (`{Id}` stays `Id`).
- `operationId` is the endpoint `Name`.
- Enum member names in `x-enum-varnames` and role names in `x-roles` are the CLR member names.

## Nullability

- OpenAPI 3.2 JSON Schema 2020-12: `type: ["string", "null"]` (or the schema type plus `"null"`).
- Reference-type nullability follows NRT annotations. `Nullable<T>` unwraps and marks nullable.
- `required` lists properties that are neither nullable nor NRT-annotated.
- Profile switch `legacyNullableExtension` also emits `nullable: true` for older clients.

## Enums

- Default: `type: integer`, `enum: [numeric values]`, `x-enum-varnames: [member names]`.
- `[JsonConverter(typeof(JsonStringEnumConverter))]` yields `type: string` and string
  `enum` values.

## Collections and maps

- Arrays, `List<T>`, `IList<T>`, `IReadOnlyList<T>`, `IEnumerable<T>` → `type: array`.
- `HashSet<T>`, `ISet<T>`, `IReadOnlySet<T>` → `type: array` with `uniqueItems: true`.
- `Dictionary<string, T>` and the read-only interfaces → `additionalProperties` of `T`.
- `byte[]` → `type: string`, `format: byte`.

## Primitives

| CLR | type | format |
| --- | --- | --- |
| `string` | string | |
| `bool` | boolean | |
| `byte`, `sbyte`, `short`, `ushort`, `int`, `uint` | integer | int32 |
| `long`, `ulong` | integer | int64 |
| `float` | number | float |
| `double` | number | double |
| `decimal` | number | decimal |
| `Guid` | string | uuid |
| `DateTimeOffset` | string | date-time |
| `DateOnly` | string | date |
| `TimeOnly` | string | time |
| `Uri` | string | uri |

A consumer profile may replace formats through a declarative type map. The default profile
follows `System.Text.Json`.

## Generics (three layers)

1. Every closed instantiation is a normal schema with properties substituted.
2. That schema carries `x-openendpoints-generic: { "template": "PagedResult", "args": [ { "$ref": "#/components/schemas/User" } ] }`.
   OpenTransport's `x-opentransport-generic` has the same `{ template, args }` shape. Merge treats
   both keys as one concept.
3. The open template lives in `components.schemas` (OpenAPI 3.2 has no document-level `$defs`)
   with `$dynamicAnchor` / `$dynamicRef` placeholders and
   `x-openendpoints-generic-template: { "parameters": [...] }`. Nested generic uses inside a
   template emit the specialized object at the use site (bound `$dynamicRef` args) so 2020-12
   evaluation matches the expanded form. `x-openendpoints-generic` remains a link; JsonSchema.Net
   ignores that annotation.

The 2020-12 `$ref` plus `$defs` binding form is not the primary emitted form. A test proves the
expanded schema and the template-plus-binding form accept and reject the same instances.

## Polymorphism, unions, forms, files, problems

- `[JsonPolymorphic]` / `[JsonDerivedType]` → `oneOf` plus `discriminator` (`defaultMapping` is
  the 3.2 addition).
- C# union types → `oneOf` with `x-union: true`.
- `EndpointResult<T>` never appears; it maps to the success schema plus problem responses.
- `FormPost` → `multipart/form-data`. `FileResponse` → `application/octet-stream` `string/binary`.
  `Stream` and `IFormFile` → `string/binary`.
- `ProblemDetails` and `ValidationProblemDetails` are components. Operations list declared
  `Problems` plus implicit 422 and 500. `x-problem-types` lists outcome type names.

## Security

- `Roles == null` → `security: []`.
- Otherwise `security: [{ bearer: [] }]` and `x-roles: [member names]`.
- The scheme definition (bearer, OIDC URL) comes from the profile; the default is HTTP bearer.
