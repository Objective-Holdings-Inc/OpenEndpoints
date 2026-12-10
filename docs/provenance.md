# Provenance

The first sources in this repository were imported once, as a fresh tree, from a private
repository at source commit `9a10ef30eacd4b8ade186df774ecf7673d24a034`. No history was carried
over. The import is mechanical and byte for byte for every non-project source file, apart from
the exclusions below. Later slices rename types and drop originating-host coupling; they are
not byte-identical.

| Source (by role) | Path here |
| --- | --- |
| the endpoint library | `src/OpenEndpoints` |
| the abstractions library | `src/OpenEndpoints.Abstractions` |
| the OpenAPI builder library | replaced in S7 by `src/OpenEndpoints.Merge` (no prototype remains) |
| the tests of the endpoint library | `tests/OpenEndpoints.Tests` |
| the tests of the OpenAPI builder library | replaced in S7 by `tests/OpenEndpoints.Merge.Tests` |

Project files are rewritten so the tree builds on its own: local project references, pinned
package versions, `LangVersion` preview (C# `union` types), implicit usings, and
`InternalsVisibleTo` the new test assembly name.

Excluded from the import:

- the two `AGENTS.md` files of the source libraries (the endpoint library and the OpenAPI
  builder; the abstractions library had none at the import commit). They are the originating
  repository's contracts; this repository has its own;
- the prototype's `readme.md` (it describes a published package that does not exist and is
  replaced when the merge tool is rewritten);
- the `<Copyright>` property group of the two project files (it named the originating
  organisation; `Directory.Build.props` sets the copyright here).
