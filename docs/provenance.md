# Provenance

The first sources in this repository were imported once, as a fresh tree, from a private
repository at source commit `9a10ef30eacd4b8ade186df774ecf7673d24a034`. No history was carried
over. The import is mechanical and byte for byte for every non-project source file, apart from
the exclusions below.

| Source path | Path here |
| --- | --- |
| `Api/Libraries/MinimalEndpoints` | `src/OpenEndpoints` |
| `Api/Libraries/Minimal.Abstractions` | `src/OpenEndpoints.Abstractions` |
| `Api/Libraries/OpenApiBuilder` | `src/OpenEndpoints.Merge` (staging: the prototype the merge tool replaces) |
| `Api/Tests/Libraries/MinimalEndpoints` | `tests/OpenEndpoints.Tests` |
| `Api/Tests/UnitTests/OpenApiBuilder` | `tests/OpenEndpoints.Merge.Tests` (staging) |

Project files are rewritten so the tree builds on its own: local project references, pinned
package versions, `LangVersion` preview (C# `union` types), implicit usings, and
`InternalsVisibleTo` the new test assembly name. One added file,
`src/OpenEndpoints/Host/EnvironmentExtensions.cs`, stands in for a single host helper the
imported exception handler called.

Excluded from the import:

- the three `AGENTS.md` files of the source libraries (they are the originating repository's
  contracts; this repository has its own);
- the prototype's `readme.md` (it describes a published package that does not exist and is
  replaced when the merge tool is rewritten);
- the `<Copyright>` property group of the two project files (it named the originating
  organisation; `Directory.Build.props` sets the copyright here).
