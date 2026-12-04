# Generator diagnostics

Every diagnostic is an error. The message starts with the code name.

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
| OE0020 | schema-name-collision | Two types would share one component name; give one `[OpenApiSchemaName]` |
| OE0021 | profile-invalid | `openendpoints.profile.json` is missing, not JSON, or has a bad field |
| OE0101 | unsafe-output | `OpenEndpointsDocumentOutput` is absolute, escapes the project, is a folder, or is a symbolic link |
| OE0102 | no-document | The assembly has no `OpenEndpointsDocument.Json` |
| OE0103 | not-an-assembly | The extract path is not a readable managed assembly |
| OE0110 | document-info | Title/version hold `;`, `#`, a line break, or surrounding space, or the writer TFM is not in `TargetFrameworks` |
