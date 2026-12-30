# Generator diagnostics

Every diagnostic is an error. The message starts with the code name. `OE0301` and `OE0302` are
refusals that say why no document or runtime was written; they are `NotConfigurable`, so a project
cannot lower or suppress them in an editorconfig or a pragma.

| Id | Name | When |
| --- | --- | --- |
| OE0001 | pattern-not-constant | `Pattern` is not a constant string |
| OE0002 | method-not-constant | `Method` is not a constant `EndpointMethods` value |
| OE0003 | name-not-constant | `Name` is not a constant string |
| OE0004 | display-name-not-constant | `DisplayName` is not a constant string |
| OE0005 | description-not-constant | `Description` is not a constant string |
| OE0006 | problems-not-constant | `Problems` is not a constant collection of status codes |
| OE0007 | roles-not-constant | `Roles` is not null or a constant collection of enum members |
| OE0008 | tags-or-obsolete-not-constant | `Tags`, `IsObsolete`, or a group `Pattern` is not a constant |
| OE0009 | type-not-describable | A type, path or schema cannot be described statically (object, delegate, open generic, `EndpointResult`, duplicate path+method) |
| OE0010 | registration-not-static | `RegisterEndpoints` / `RegisterSubGroups` is not a sequence of `Type.Register(builder)` |
| OE0020 | schema-name-collision | Two types would share one component name, or a type or `extraSchemas` entry uses a built-in `ProblemDetails` or `ValidationProblemDetails` schema name; give the type `[OpenApiSchemaName]` |
| OE0021 | profile-invalid | `openendpoints.profile.json` or configured `OpenEndpointsProfile` is missing, blank, unreadable, not JSON, has a bad field, or holds surrounding whitespace, `;`, `#`, CR, or LF; or `OpenEndpointsGenericNaming` is not `Underscore` |
| OE0022 | merged-document-not-single | More than one `AdditionalFiles` item carries `OpenEndpointsMerged`, or the marked item cannot be read; exactly one readable merged document can be embedded |
| OE0023 | invalid-schema-name | An `[OpenApiSchemaName]` value is empty or contains a character outside `[a-zA-Z0-9.\-_]` |
| OE0101 | unsafe-output | `OpenEndpointsDocumentOutput` is absolute, escapes the project, is a folder, is a symbolic link, or has a symbolic link in a folder between it and the project folder |
| OE0102 | no-document | The assembly has no `OpenEndpointsDocument.Json` |
| OE0103 | not-an-assembly | The extract path is not a readable managed assembly |
| OE0110 | document-info | Title/version hold `;`, `#`, a line break, or surrounding space, or the writer TFM is not in `TargetFrameworks` |
| OE0301 | parameter-not-bindable | When `OpenEndpointsDocument` or `OpenEndpointsRuntime` is on, a request member bound from a route value, the query, a header (or the form when `OpenEndpointsRuntime` is on) has no wire text: use a string, `bool`, an integer or float kind, `decimal`, `Decimal128`, `Guid`, `DateOnly`, `TimeOnly`, `DateTimeOffset`, an enum, or a nullable of one. Each is read in its kind's one text (the strict wire text readers in `OpenEndpoints.Serialization`); an integer enum by its member values, a `JsonStringEnumConverter` enum by its member names, as the document describes them |
| OE0302 | request-not-constructible | With `OpenEndpointsRuntime` on, a request bound from parameters or a form has no public parameterless constructor or a member without a public setter |
| OES0001 | contract-missing | A reachable type has no `[DataContract]` |
| OES0002 | contract-argument | `[DataContract]` carries an argument |
| OES0003 | member-unmarked | A public property has neither `[DataMember]` nor `[IgnoreDataMember]` |
| OES0004 | member-name | `[DataMember(Name = ...)]` is refused |
| OES0006 | member-argument | `[DataMember]` sets an argument other than `Order` |
| OES0008 | known-type | A union (`[KnownType]` or abstract contract) is declared wrongly |
| OES0010 | enum-member-value | `[EnumMember(Value = ...)]` is refused |
| OES0011 | collection-contract | `[CollectionDataContract]` is refused |
| OES0012 | foreign-attribute | An attribute of another serializer is refused |
| OES0013 | no-slot | A type has no wire kind |
| OES0014 | duplicate-type-name | Two contract types share the same simple name |
| OES0015 | not-sealed | A contract record is not sealed |
| OES0016 | duplicate-order | Two members at one inheritance level declare the same `Order` |
| OES0017 | negative-order | A member declares a negative `Order` |
| OES0018 | duplicate-member-name | A wire name occurs twice in a hierarchy |
| OES0019 | invalid-member-name | A wire name does not match `^[a-z][A-Za-z0-9]*$` |
| OES0020 | invalid-case-id | A union case id does not match `^[a-z][A-Za-z0-9]*$` |
| OES0022 | not-immutable-member | A contract member is not an init-only property |
| OES0023 | mutable-collection | A contract uses a mutable collection |
| OES0024 | not-a-record | A contract type is not a record |
| OES0025 | not-constructible | A contract cannot be constructed by the generated code |
| OES0026 | invalid-map-key | A map key is not a `string` or `System.Guid` |
| OES0027 | internal-error | Internal generator failure; nothing emitted |
| OES0028 | generic-too-deep | A closed generic nests too deeply or exceeds the closure limit |

## Serializer diagnostics

Each `OES` diagnostic links directly to its heading below (`#oes0001`–`#oes0028`). Ids `0005`,
`0007`, `0009`, and `0021` are retired and never reused.

### OES0001

`contract-missing` — A reachable type has no `[DataContract]`.

### OES0002

`contract-argument` — `[DataContract]` carries an argument.

### OES0003

`member-unmarked` — A public property has neither `[DataMember]` nor `[IgnoreDataMember]`.

### OES0004

`member-name` — `[DataMember(Name = ...)]` is refused.

### OES0006

`member-argument` — `[DataMember]` sets an argument other than `Order`.

### OES0008

`known-type` — A union (`[KnownType]` or abstract contract) is declared wrongly.

### OES0010

`enum-member-value` — `[EnumMember(Value = ...)]` is refused.

### OES0011

`collection-contract` — `[CollectionDataContract]` is refused.

### OES0012

`foreign-attribute` — An attribute of another serializer is refused.

### OES0013

`no-slot` — A type has no wire kind.

### OES0014

`duplicate-type-name` — Two contract types share the same simple name.

### OES0015

`not-sealed` — A contract record is not sealed.

### OES0016

`duplicate-order` — Two members at one inheritance level declare the same `Order`.

### OES0017

`negative-order` — A member declares a negative `Order`.

### OES0018

`duplicate-member-name` — A wire name occurs twice in a hierarchy.

### OES0019

`invalid-member-name` — A wire name does not match `^[a-z][A-Za-z0-9]*$`.

### OES0020

`invalid-case-id` — A union case id does not match `^[a-z][A-Za-z0-9]*$`.

### OES0022

`not-immutable-member` — A contract member is not an init-only property.

### OES0023

`mutable-collection` — A contract uses a mutable collection.

### OES0024

`not-a-record` — A contract type is not a record.

### OES0025

`not-constructible` — A contract cannot be constructed by the generated code.

### OES0026

`invalid-map-key` — A map key is not a `string` or `System.Guid`.

### OES0027

`internal-error` — Internal generator failure; nothing emitted.

### OES0028

`generic-too-deep` — A closed generic nests too deeply or exceeds the closure limit.
