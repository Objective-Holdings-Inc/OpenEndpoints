# Generator diagnostics

Every diagnostic is an error. The message starts with the code name. `OE0035`, `OE0036`, `OE0037`,
`OE0301` and `OE0302` are refusals that say why no catalog or document was written; they are
`NotConfigurable`, so a project cannot lower or suppress them in an editorconfig or a pragma.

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
| OE0030 | hub-metadata-not-constant | Hub `Id`, `Pattern` (including OT-CAT-071 8,192-code-point cap and OT-CAT-070 duplicate hub root path), `Roles`, `Description`, or nested operations are not constant or violate those rules |
| OE0031 | hub-operation-metadata-not-constant | Hub operation metadata (`IsAnonymous` included) is not constant, violates OT-CAT-071 (pattern length > 8,192 code points), OT-CAT-095 (reserved operation name `Session`, `OpenClientChannel` on a hub with `push`, or reserved path parameter `request`/`cancellationToken`/`call`/`session`), OT-CAT-064 (nullable emitted `request` or `response`), or the catalog method, OT-CAT-063 problems, or OT-CAT-080 record rules fail |
| OE0032 | catalog-service-metadata-not-constant | Catalog service `Id`, `Pattern` (including OT-CAT-071 8,192-code-point cap), `Mount`, `Roles`, or `Description` is not constant or violates those rules |
| OE0033 | invalid-catalog-id | A service or hub id is not lowercase words joined by hyphens |
| OE0034 | invalid-transports | A hub operation's `Transports` break OT-CAT-061: `duplex` and `push` list exactly `websocket`, `webtransport`; a `unary`, `server-stream` or `client-stream` lists `websocket`, `webtransport` (session only, no REST route) or `rest`, `websocket`, `webtransport`. The message names the operation, its shape, its transports and the legal set |
| OE0035 | anonymous-on-push | A `push` hub operation is marked `IsAnonymous` (OT-CAT-120): the server calls a push and no client does |
| OE0036 | anonymous-on-record | An operation of an `IRecordHub` is marked `IsAnonymous` (OT-CAT-120): the read and write checks of a record judge the principal of the session. A `push` of a record hub reports this and `OE0035` |
| OE0037 | anonymous-with-roles | OpenEndpoints fail-closed authoring restriction: an `IsAnonymous` operation cannot have non-empty effective `Roles` (the `Roles` of its hub, else of its service). Lift a service's gate with `Roles => []` on the hub that holds the anonymous operations |
| OE0038 | route-collision | With `OpenEndpointsRuntime` on, the composed path of a hub operation that lists no `rest` (the route that answers 405) is also another such route, the route of an endpoint of the assembly, or a session mount or its `-ws` route; routes are compared without regard to case, a leading `~` or slash and a trailing slash, the name and constraint of a parameter ignored (OT-CAT-061: that path is still a route no other operation may take; two templates one request can match are refused) |
| OE0039 | invalid-parameter-type | A path parameter of a hub operation is not of a kind with a canonical text in a path (OT-CAT-062): the integer kinds, `boolean`, `string`, `uuid`, `date`, `time`, `datetime` or an enum; a `Uri`, a `decimal`, a float, `byte[]`, a nullable, a list, a map or an object is refused with the catalog kind it would have, and a type with no catalog expression (`int[]`, `dynamic`) with its C# type name |
| OE0101 | unsafe-output | `OpenEndpointsDocumentOutput` is absolute, escapes the project, is a folder, is a symbolic link, or has a symbolic link in a folder between it and the project folder |
| OE0102 | no-document | The assembly has no `OpenEndpointsDocument.Json` |
| OE0103 | not-an-assembly | The extract path is not a readable managed assembly |
| OE0110 | document-info | Title/version hold `;`, `#`, a line break, or surrounding space, or the writer TFM is not in `TargetFrameworks` |
| OE0301 | parameter-not-bindable | With `OpenEndpointsRuntime` on, a request member bound from a route value, the query, a header or the form has no wire text: use a string, `bool`, an integer or float kind, `decimal`, `Decimal128`, `Guid`, `DateOnly`, `TimeOnly`, `DateTimeOffset`, an enum, or a nullable of one. Each is read in its kind's one text (the OpenTransport text readers); an integer enum by its member values, a `JsonStringEnumConverter` enum by its member names, as the document describes them |
| OE0302 | request-not-constructible | With `OpenEndpointsRuntime` on, a request bound from parameters or a form has no public parameterless constructor or a member without a public setter |
