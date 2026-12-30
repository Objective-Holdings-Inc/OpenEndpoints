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
OE0030 | OpenEndpoints.OpenApi | Error | hub-metadata-not-constant
OE0031 | OpenEndpoints.OpenApi | Error | hub-operation-metadata-not-constant
OE0032 | OpenEndpoints.OpenApi | Error | catalog-service-metadata-not-constant
OE0033 | OpenEndpoints.OpenApi | Error | invalid-catalog-id
OE0034 | OpenEndpoints.OpenApi | Error | invalid-transports
OE0035 | OpenEndpoints.OpenApi | Error | anonymous-on-push
OE0036 | OpenEndpoints.OpenApi | Error | anonymous-on-record
OE0037 | OpenEndpoints.OpenApi | Error | anonymous-with-roles
OE0038 | OpenEndpoints.OpenApi | Error | route-collision
OE0039 | OpenEndpoints.OpenApi | Error | invalid-parameter-type
OE0040 | OpenEndpoints.OpenApi | Error | invalid-content-type
OE0301 | OpenEndpoints.OpenApi | Error | parameter-not-bindable
OE0302 | OpenEndpoints.OpenApi | Error | request-not-constructible
OTS0001 | OpenTransport.Serialization | Error | contract-missing
OTS0002 | OpenTransport.Serialization | Error | contract-argument
OTS0003 | OpenTransport.Serialization | Error | member-unmarked
OTS0004 | OpenTransport.Serialization | Error | member-name
OTS0006 | OpenTransport.Serialization | Error | member-argument
OTS0008 | OpenTransport.Serialization | Error | known-type
OTS0010 | OpenTransport.Serialization | Error | enum-member-value
OTS0011 | OpenTransport.Serialization | Error | collection-contract
OTS0012 | OpenTransport.Serialization | Error | foreign-attribute
OTS0013 | OpenTransport.Serialization | Error | no-slot
OTS0014 | OpenTransport.Serialization | Error | duplicate-type-name
OTS0015 | OpenTransport.Serialization | Error | not-sealed
OTS0016 | OpenTransport.Serialization | Error | duplicate-order
OTS0017 | OpenTransport.Serialization | Error | negative-order
OTS0018 | OpenTransport.Serialization | Error | duplicate-member-name
OTS0019 | OpenTransport.Serialization | Error | invalid-member-name
OTS0020 | OpenTransport.Serialization | Error | invalid-case-id
OTS0022 | OpenTransport.Serialization | Error | not-immutable-member
OTS0023 | OpenTransport.Serialization | Error | mutable-collection
OTS0024 | OpenTransport.Serialization | Error | not-a-record
OTS0025 | OpenTransport.Serialization | Error | not-constructible
OTS0026 | OpenTransport.Serialization | Error | invalid-map-key
OTS0027 | OpenTransport.Serialization | Error | internal-error
OTS0028 | OpenTransport.Serialization | Error | generic-too-deep
OTS0029 | OpenTransport.Serialization | Error | catalog-info
OTS0030 | OpenTransport.Serialization | Error | catalog-name
OTS0031 | OpenTransport.Serialization | Error | catalog-enum
OTS0032 | OpenTransport.Serialization | Error | invalid-text
OTS0033 | OpenTransport.Serialization | Error | catalog-generic
OTS0034 | OpenTransport.Serialization | Error | catalog-union
OTS0035 | OpenTransport.Serialization | Error | uninhabitable-type
OTS0036 | OpenTransport.Serialization | Error | client-default
OTS0037 | OpenTransport.Serialization | Error | catalog-service
OTS0038 | OpenTransport.Serialization | Error | catalog-operation
OTS0039 | OpenTransport.Serialization | Error | catalog-security
OTS0040 | OpenTransport.Serialization | Error | catalog-record-hub
