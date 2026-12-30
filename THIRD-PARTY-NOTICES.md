# Third-party notices

## OpenAPI 3.2 JSON Schema (generator tests)

- Files: `tests/OpenEndpoints.Generator.Tests/Vendor/oas-3.2-schema.json`
- Source: <https://spec.openapis.org/oas/3.2/schema/2025-09-17>
- Copyright: The Linux Foundation and the OpenAPI Initiative
- Licence: Apache License 2.0

```text
Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

    http://www.apache.org/licenses/LICENSE-2.0
```

## OpenAPI 3.2 JSON Schema (merge)

- Path: `docs/schemas/openapi-3.2/schema-2025-11-23.json`
- Source: <https://spec.openapis.org/oas/3.2/schema/2025-11-23>
- Copyright: The OpenAPI Initiative
- Licence: Apache License 2.0 (<https://www.apache.org/licenses/LICENSE-2.0>)

## Corvus.Text.Json, Corvus.Regex.Ecma262, NodaTime (runtime via OpenTransport.Validation) and Corvus.Text.Json.Validator (tests)

- Runtime packages carried transitively by `OpenEndpoints.Merge` (and therefore
  `OpenEndpoints.Merge.Tool` when packed) through `OpenTransport.Validation` (DESIGN-LOCK D4,
  amended 2026-12-29 for OpenEndpoints#30): `Corvus.Text.Json` 5.8.14,
  `Corvus.Regex.Ecma262` 1.0.15 and `NodaTime` 3.3.1.
- Test-only package referenced by `tests/OpenEndpoints.Generator.Tests` and
  `tests/OpenEndpoints.Merge.Tests`: `Corvus.Text.Json.Validator` 5.8.14 (depends on
  `Corvus.Text.Json`).
- Sources: <https://github.com/corvus-dotnet/Corvus.JsonSchema>,
  <https://github.com/corvus-dotnet/Corvus.Regex.Ecma262> and <https://github.com/nodatime/nodatime>
- Copyright of `Corvus.Text.Json.Validator`, `Corvus.Text.Json` and `Corvus.Regex.Ecma262`: Endjin
  Limited (package metadata: "Copyright (c) Endjin Limited 2023")
- Copyright of `NodaTime`: the Noda Time Authors; <https://nodatime.org/>. Its `NOTICE.txt` (Apache
  License 2.0, section 4(d)), verbatim from `https://github.com/nodatime/nodatime` at commit
  `832acdf7e040478d0a2105f577884c97cb245d10`:

```text
=============================================================================
= NOTICE file corresponding to section 4d of the Apache License Version 2.0 =
=============================================================================
This product includes ports of software developed by
Joda.org (http://www.joda.org/).

(Portions of Noda Time were derived from Joda Time 1.6.0; Joda Time
1.6.0 is copyright 2001-2009 Stephen Colebourne.)
```

- Licence of all four packages: Apache License 2.0 (`src/licenses/Apache-2.0.txt`, packed under
  `licenses/`). `Corvus.Text.Json` 5.8.14 carries a `THIRD-PARTY-NOTICES.txt` listing tables under
  the Unicode License V3 and tables derived from regress (MIT or Apache-2.0); those texts are
  copied verbatim into `src/licenses/Corvus.Text.Json-THIRD-PARTY-NOTICES.txt`,
  `src/licenses/Unicode-3.0.txt` and `src/licenses/MIT-regress.txt` and packed under `licenses/`.

## Data embedded in OpenTransport.Validation.dll

- `Schemas/openapi-3.2.schema.json`: official OpenAPI 3.2 JSON Schema at
  <https://spec.openapis.org/oas/3.2/schema/2025-09-17>, retrieved 2026-12-04. Copyright the
  OpenAPI Initiative. Apache License 2.0 (`src/licenses/Apache-2.0.txt`, packed under `licenses/`;
  the licence file appendix names The Linux Foundation).
- `Spec/free-text-joiners.json` (packed as
  `OpenTransport.Validation.Spec.free-text-joiners.json`): lists code points of Unicode 17.0.0 (the
  virama signs: Canonical_Combining_Class 9 of `UnicodeData.txt`; the Joining_Type values of
  `extracted/DerivedJoiningType.txt`; the Extended_Pictographic values of `emoji/emoji-data.txt`).
  Copyright (c) 1991-2026 Unicode, Inc. Unicode License V3 (`src/licenses/Unicode-3.0.txt`, packed
  under `licenses/`).

## Karpathy guidelines (agent skill)

- Path: `.agents/skills/karpathy-guidelines/SKILL.md`, byte-identical to the upstream file
- Source: <https://github.com/szkocot/andrej-karpathy-skills> (`skills/karpathy-guidelines/SKILL.md`; a fork of
  <https://github.com/multica-ai/andrej-karpathy-skills>), recorded in `skills-lock.json`
- Licence: MIT, as the skill's own front matter declares (`license: MIT`). Neither upstream repository publishes a
  license file or names a copyright holder, so there is no license text to reproduce. This file is not licensed under
  `LICENSE.md` and carries no header of the Objective Holdings license.

## Agent process skills (vendored)

- Paths: `.agents/skills/<name>/` for each of the following, and the symlink `.claude/skills` that points to the same
  folder: `ask-matt`, `code-review`, `codebase-design`, `diagnosing-bugs`, `domain-modeling`, `grill-me`,
  `grill-with-docs`, `grilling`, `handoff`, `implement`, `improve-codebase-architecture`, `prototype`, `research`,
  `setup-matt-pocock-skills`, `tdd`, `teach`, `to-questionnaire`, `to-spec`, `to-tickets`, `triage`, `wait-what`,
  `wayfinder`, `wizard`, `writing-for-agents`
- Source: <https://github.com/mattpocock/skills> at commit `abeeaf95660ba9e8b7c753eb38f441ca707a8823`
  (`skills-lock.json` records the source and commit of each)
- The files are byte-identical to the upstream files at that commit.
- Copyright: Copyright (c) 2026 Matt Pocock
- Licence: MIT. These files are not licensed under `LICENSE.md`, carry no file header of the Objective Holdings license,
  and are not part of any package. The upstream license text follows.

```text
MIT License

Copyright (c) 2026 Matt Pocock

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
