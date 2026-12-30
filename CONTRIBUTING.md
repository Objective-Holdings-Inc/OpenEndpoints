# Contributing to OpenEndpoints

Contributions are welcome. OpenEndpoints is source-available under the Objective Holdings Source-Available License 1.0
(`LICENSE.md`). It is not open source, and that changes a few things about how you contribute. Please read this page
before you open a pull request.

## The short version

1. Open an issue first for anything larger than a small fix, so we can agree on the approach.
2. Fork the repository with GitHub's Fork button, make your change on a branch, and open a pull request.
3. Tick the CLA box in the pull request template. We cannot merge anything without it.
4. Delete your fork (or make it private and stop using it) within 30 days after your last pull request from it is merged
   or closed.

## How to make a change

1. Read `AGENTS.md` (the binding contract), `CONTEXT.md` (vocabulary) and `DESIGN-LOCK.md`
   (decisions that change only with the owner's say-so).
2. Build and test: `dotnet tool restore`, `dotnet csharpier check .`, `dotnet build`, `dotnet test`.
3. Public API changes update `PublicAPI.Unshipped.txt` in the same change; a new generator
   diagnostic updates `AnalyzerReleases.Unshipped.md`.
4. Set `git config user.email noreply@git.objective.holdings` in your clone before the first commit;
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
6. In a test project that references `Corvus.Text.Json` directly (without `OpenTransport.Validation`, whose
   `buildTransitive` target removes the Corvus analyzers when it flows through `OpenEndpoints.Merge`), write a
   `System.Text.Json` property name as a UTF-8 literal (`"name"u8`): the analyzer `CTJ001` of that package asks
   for it, and warnings are errors.
7. Behaviour shared with the OpenTransport repositories (generic naming, the generic link, route
   table fields) is agreed there first.
8. Reviews are done by maintainers and their review agents; there is no automated review bot.
   A change merges after CI is green and the review ledger approves it; findings are fixed in the
   change (`AGENTS.md`, "Findings are fixed, not deferred").

## Your fork is temporary

The license forbids forks, with one exception: a fork whose only purpose is to send us a contribution (LICENSE.md,
Section 4.2). That fork must follow these rules:

- Use it only to prepare, test and submit pull requests to this repository.
- Open your pull request within 90 days after you create the fork, or delete the fork.
- Do not use it, or anything in it, in production or in your own product, and do not publish packages or binaries from it.
- Delete it, or make it private and stop using it, within 30 days after your last pull request from it is merged, closed
  or rejected, or straight away if we ask.

If you need a fix in your product before we merge it, the license lets you keep a private patch for a defect, a security
issue or a build problem (LICENSE.md, Section 3.4). Please still send it to us.

## Contributor License Agreement

Every contribution is made under the Objective Holdings Contributor License Agreement 1.0 (`CLA.md`). In short: you keep
your copyright, and you give Objective Holdings Inc. a permanent, broad license to use, change, sublicense and relicense
your contribution, including in paid commercial licenses. Read the full text before you agree.

- **Individuals:** tick the CLA box in the pull request template. If the box is missing, comment on the pull request:
  "I have read the Objective Holdings CLA 1.0 and I agree to it."
- **If you contribute as part of your job:** your employer may own your work. Ask your employer to sign the corporate
  CLA (the signature block and Schedule A in `CLA.md`) and email it to `licensing@git.objective.holdings`
  before you open the pull request.
- One agreement covers all your future contributions to every Objective Holdings repository.

## What you may include

- Your own original work.
- Third-party material only under MIT, BSD-2-Clause, BSD-3-Clause, Apache-2.0, ISC, Zlib, Unicode-3.0 or CC0-1.0, and
  only if you name its source, owner and license in the pull request and add it to the repository's third-party
  notices. Keep its original license header and do not add our file header to it.
- Nothing under GPL, LGPL, AGPL, MPL, EPL, CDDL, EUPL, SSPL, Creative Commons share-alike or non-commercial terms, the
  Business Source License, or any other source-available or proprietary license.
- Code written with AI tools only if you have reviewed it and the tool's terms let you contribute it (CLA Section 6.4).

## File header

Put this header at the top of every new source file you write, in the comment syntax of the language. Never put it on
third-party files. In a file with a shebang (`#!`) the header goes on the line after the shebang.

For C#:

```text
// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
```

For shell scripts, YAML and TOML files (the same three lines with `#`):

```text
# Copyright (c) 2026 Objective Holdings Inc.
# SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
# Source-available, not open source. Use is subject to LICENSE.md in the repository root.
```

For XML and MSBuild files (`.props`, `.targets`, `.csproj`, `.slnx`):

```text
<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
  Source-available, not open source. Use is subject to LICENSE.md in the repository root.
-->
```

Keep each pull request to one change, with tests that prove it. Pull requests that do not build, or that lower test
coverage, are not merged. Submitting a pull request does not oblige us to review, merge or credit it.

## Security issues

Do not open a public issue for a security vulnerability. Follow [SECURITY.md](SECURITY.md).
