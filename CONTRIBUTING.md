# Contributing to OpenEndpoints

1. Read `AGENTS.md` (the binding contract), `CONTEXT.md` (vocabulary) and `DESIGN-LOCK.md`
   (decisions that change only with the owner's say-so).
2. Build and test: `dotnet tool restore`, `dotnet csharpier check .`, `dotnet build`, `dotnet test`.
3. Public API changes update `PublicAPI.Unshipped.txt` in the same change; a new generator
   diagnostic updates `AnalyzerReleases.Unshipped.md`.
4. Set `git config user.email noreply@objective.holdings` in your clone before the first commit;
   no personal address appears in a commit or a file.
5. No commercial or community-licensed dependency (for example `FluentAssertions`, `JsonSchema.Net`,
   `JsonPointer.Net`, `Json.More.Net` and every package whose id starts with one of them) belongs in any Objective-Holdings repository. Check it with
   `dotnet Scripts/BannedTerms.cs --packages-only` (exit 0 clean, 1 a banned package with its
   `file:line`); it needs no secret and CI runs it on every build, and runs `dotnet Scripts/BannedTerms.cs --restored` after
   the build to check the restored dependency graph (`project.assets.json`). Product, tenant and personal names
   never appear in files or commit messages: set `OE_BANNED_TERMS` to the maintainers' pattern and
   run `dotnet Scripts/BannedTerms.cs`, which checks packages first and then terms (exit 2 when the
   pattern is not set and no package is banned). The gate's own tests are
   `tests/OpenEndpoints.Packaging.Tests/BannedPackagesTests.cs`.
6. In a test project that references `Corvus.Text.Json` (today `tests/OpenEndpoints.Generator.Tests` and
   `tests/OpenEndpoints.Merge.Tests`) write a `System.Text.Json` property name as a UTF-8 literal
   (`"name"u8`): the analyzer `CTJ001` of that package asks for it, and warnings are errors.
7. Behaviour shared with the OpenTransport repositories (generic naming, the generic link, route
   table fields) is agreed there first.
8. Reviews are done by maintainers and their review agents; there is no automated review bot.
   A change merges after CI is green and the review ledger approves it; findings are fixed in the
   change (`AGENTS.md`, "Findings are fixed, not deferred").
9. Licence: MIT. By contributing you agree your contribution is MIT-licensed.
