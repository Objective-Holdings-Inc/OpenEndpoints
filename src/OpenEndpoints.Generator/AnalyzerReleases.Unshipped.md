; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
OE0001 | OpenEndpoints.OpenApi | Error | pattern-not-constant
OE0002 | OpenEndpoints.OpenApi | Error | method-not-constant
OE0003 | OpenEndpoints.OpenApi | Error | name-not-constant
OE0004 | OpenEndpoints.OpenApi | Error | display-name-not-constant
OE0005 | OpenEndpoints.OpenApi | Error | description-not-constant
OE0006 | OpenEndpoints.OpenApi | Error | problems-not-constant
OE0007 | OpenEndpoints.OpenApi | Error | roles-not-constant
OE0008 | OpenEndpoints.OpenApi | Error | tags-or-obsolete-not-constant
OE0009 | OpenEndpoints.OpenApi | Error | type-not-describable
OE0010 | OpenEndpoints.OpenApi | Error | registration-not-static
OE0020 | OpenEndpoints.OpenApi | Error | schema-name-collision
OE0021 | OpenEndpoints.OpenApi | Error | profile-invalid
OE0022 | OpenEndpoints.OpenApi | Error | merged-document-not-single
OE0023 | OpenEndpoints.OpenApi | Error | invalid-schema-name
OE0301 | OpenEndpoints.OpenApi | Error | parameter-not-bindable
OE0302 | OpenEndpoints.OpenApi | Error | request-not-constructible
OES0001 | OpenEndpoints.Serialization | Error | contract-missing
OES0002 | OpenEndpoints.Serialization | Error | contract-argument
OES0003 | OpenEndpoints.Serialization | Error | member-unmarked
OES0004 | OpenEndpoints.Serialization | Error | member-name
OES0006 | OpenEndpoints.Serialization | Error | member-argument
OES0008 | OpenEndpoints.Serialization | Error | known-type
OES0010 | OpenEndpoints.Serialization | Error | enum-member-value
OES0011 | OpenEndpoints.Serialization | Error | collection-contract
OES0012 | OpenEndpoints.Serialization | Error | foreign-attribute
OES0013 | OpenEndpoints.Serialization | Error | no-slot
OES0014 | OpenEndpoints.Serialization | Error | duplicate-type-name
OES0015 | OpenEndpoints.Serialization | Error | not-sealed
OES0016 | OpenEndpoints.Serialization | Error | duplicate-order
OES0017 | OpenEndpoints.Serialization | Error | negative-order
OES0018 | OpenEndpoints.Serialization | Error | duplicate-member-name
OES0019 | OpenEndpoints.Serialization | Error | invalid-member-name
OES0020 | OpenEndpoints.Serialization | Error | invalid-case-id
OES0022 | OpenEndpoints.Serialization | Error | not-immutable-member
OES0023 | OpenEndpoints.Serialization | Error | mutable-collection
OES0024 | OpenEndpoints.Serialization | Error | not-a-record
OES0025 | OpenEndpoints.Serialization | Error | not-constructible
OES0026 | OpenEndpoints.Serialization | Error | invalid-map-key
OES0027 | OpenEndpoints.Serialization | Error | internal-error
OES0028 | OpenEndpoints.Serialization | Error | generic-too-deep
