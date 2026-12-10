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

## Corvus.Text.Json.Validator (generator and merge tests)

- Packages: `Corvus.Text.Json.Validator` 5.8.14, with `Corvus.Text.Json` 5.8.14,
  `Corvus.Regex.Ecma262` 1.0.15 and `NodaTime` 3.3.1, referenced by `tests/OpenEndpoints.Generator.Tests`
  and `tests/OpenEndpoints.Merge.Tests` only; nothing of it is shipped.
- Sources: <https://github.com/corvus-dotnet/Corvus.JsonSchema>,
  <https://github.com/corvus-dotnet/Corvus.Regex.Ecma262> and <https://github.com/nodatime/nodatime>
- Copyright of `Corvus.Text.Json.Validator`, `Corvus.Text.Json` and `Corvus.Regex.Ecma262`: Endjin
  Limited (package metadata: "Copyright (c) Endjin Limited 2023")
- Copyright of `NodaTime`: its authors (package metadata: Jon Skeet); <https://nodatime.org/>
- Licence of all four packages: Apache License 2.0 (<https://www.apache.org/licenses/LICENSE-2.0>).
  The `Corvus.Text.Json` package (not the validator package) carries a `THIRD-PARTY-NOTICES.txt` that
  lists tables under the Unicode License V3 and tables derived from regress (MIT or Apache-2.0).

## Karpathy guidelines (agent skill)

- Path: `.agents/skills/karpathy-guidelines/SKILL.md`
- Source: <https://github.com/szkocot/andrej-karpathy-skills> (`skills/karpathy-guidelines/SKILL.md`),
  recorded in `skills-lock.json`
- Licence: MIT (declared in the skill's front matter)
