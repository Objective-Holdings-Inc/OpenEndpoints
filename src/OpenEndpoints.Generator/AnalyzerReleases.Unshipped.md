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
