# Schema conventions (shared with OpenTransport.OpenApi)

This is the naming and component contract so `OpenEndpoints.Merge` can dedupe DTOs that
OpenEndpoints and OpenTransport emit. The rules are stable. A rename is a breaking change.

## Component keys

- Component name = the CLR simple type name.
- Closed generics follow the single OpenTransport rule (OT-CAT-096): `Name_Arg_Arg`
  (`QueryResultDto_ContactDto_ContactFields`).
- Primitive generic arguments use their OpenTransport catalog kind names (`Page<int>` → `Page_int32`,
  `Pair<string, Guid>` → `Pair_string_uuid`), nullable arguments prefix `Nullable_` (`Page<int?>` →
  `Page_Nullable_int32`, `Outer<Page<Item>?>` → `Outer_Nullable_Page_Item`), and `byte[]` maps to
  `bytes`.
- Nested generics apply the same rule inside each argument: `Box_List_Item`.
- Arrays append `Array` to the element name (`int32Array`); one-dimensional `byte[]` is `bytes`.
- Two types that would share one simple name in different namespaces, or a user type or
  `extraSchemas` entry whose name collides with the built-in `ProblemDetails` or
  `ValidationProblemDetails` schemas, are `OE0020` unless the type carries a non-colliding
  `[OpenApiSchemaName("...")]`.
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
- `byte[]` → `type: string`, `contentEncoding: base64` (see Primitives).

## Primitives

Every scalar is its OpenTransport kind, and its schema is that kind's `openapi.schema` in the spec's
`slots.json`, unchanged (`SlotProjectionTests` compares them):

| CLR | kind | schema (besides `x-opentransport-kind`) |
| --- | --- | --- |
| `string` | string | `type: string` |
| `bool` | boolean | `type: boolean` |
| `sbyte`, `short`, `int`, `long` | int8, int16, int32, int64 | `type: integer`, the width's `format`, `minimum`, `maximum`, exact |
| `byte`, `ushort`, `uint`, `ulong` | uint8, uint16, uint32, uint64 | same |
| `Int128`, `UInt128` | int128, uint128 | `type: integer`, `minimum`, `maximum`, exact |
| `Half`, `float`, `double` | binary16, binary32, binary64 | `type: number` (`float`, `double`), exact |
| `decimal`, `System.Numerics.Decimal128` | decimal128 | `type: number`, `format: decimal128`, exact |
| `Guid` | uuid | `type: string`, `format: uuid`, the lowercase `pattern` |
| `DateTimeOffset` | datetime | `type: string`, `format: date-time`, `pattern` (six fraction digits, `Z` or an offset) |
| `DateOnly` | date | `type: string`, `format: date`, `pattern` |
| `TimeOnly` | time | `type: string`, `pattern` (six fraction digits, no offset, no `format` — spec P111) |
| `byte[]` | bytes | `type: string`, `contentEncoding: base64` |
| `Uri` | uri | `type: string`, `format: uri`, `pattern` (an absolute URI with an authority, ASCII), `maxLength: 8192` |

A `Uri` is a member of a body, a response or a hub frame, alone, nullable or as a list item. It is never a hub
operation path parameter (`OE0039`, OT-CAT-062: a `uri` holds `/`, `?`, `#` and `:`), a map key (`OTS0026`) or a client
default (`OTS0036`). With `OpenEndpointsRuntime` on it is also never a route, query, header or form parameter
(`OE0301`).

`decimal128` has one REST form: a JSON number. The schema is `type: number` (nullable: `["number","null"]`) with no
string alternative, a quoted text such as `"1.50"` is not a form of the kind, and the reader refuses it (spec vector `decimal128.refuse.text.quoted`). A route, query,
header or form parameter carries the same number text (`1.50`), unquoted by nature. Owner decision (2026-12-06,
issue OpenEndpoints-archive#46, option a): one strict form on every wire.

Route, query, header and form parameters are read in the spec's canonical text of their kind
(`spec/number-text.md`, `spec/protocol.md`), the text a JSON body carries, not every text the
OpenAPI type admits: clients must send canonical forms. `1.0` for an integer, `1e3` for a float,
`-0` or `-0.0`, a datetime without six fraction digits or with an offset beyond ±14:00, or a date
or time out of range (`24:00:00.000000`, `23:59:60.000000`, `99:99:99.999999`) are answered 422
although `type: number`, `type: integer` and the patterns admit some of them. Patterns are
ECMA-262, where `$` is the end of the text (unlike .NET or Python, where `$` also matches before a
trailing line feed). The OpenAPI schema of a kind intentionally admits a superset of its canonical
text, and no member states the text a second time (spec `fe97ba5`, point P111, lock record C23).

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
   evaluation matches the expanded form. `x-openendpoints-generic` remains a link; the test
   validator (Corvus.Text.Json.Validator) ignores that annotation.

The 2020-12 `$ref` plus `$defs` binding form is not the primary emitted form. A test proves the
expanded schema and the template-plus-binding form accept and reject the same instances. The tests
validate with Corvus.Text.Json.Validator (Apache-2.0, pinned to one version, test-only; the
runtime packages carried transitively by `OpenEndpoints.Merge` and `OpenEndpoints.Merge.Tool`
through `OpenTransport.Validation` are `Corvus.Text.Json`, `Corvus.Regex.Ecma262` and `NodaTime`,
DESIGN-LOCK D4 amended 2026-12-29 for OpenEndpoints#30): JSON Schema
2020-12 with `format` as an annotation and ECMA-262 patterns, where `$` is the end of the text. It
keeps every compiled schema in a process-wide cache keyed by the canonical URI, so
`tests/Shared/CompiledSchema.cs` compiles each schema under a URI of its own and hands a schema that
refers to another by `$id` that document from memory. JsonSchema.Net, JsonPointer.Net and Json.More.Net
(Open Source Maintenance Fee licence) are banned packages (`Scripts/BannedTerms.cs`).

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
