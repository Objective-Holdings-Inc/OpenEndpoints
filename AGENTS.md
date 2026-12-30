# OpenEndpoints contract

This is the binding contract for everyone working in this repository, human or agent. Closer
files win on detail; nothing here is weakened by a child file.

## NO HACKS (binding, not negotiable)

Hacks are never allowed. If you cannot fix the actual problem, stop and report the full story to
your human: what you tried, the root cause (file:line, log line, command output), the evidence,
why you cannot fix it, the options you see, and ask for help. Never ship, run or leave behind a
workaround.

Examples of hacks: swallowed or ignored exceptions; disabling or relaxing a check, guard,
analyzer rule or test; sleeps and retry loops that hide a race; hard-coded ids, ports or paths;
regex or string parsing of structured data (JSON, OpenAPI, C# source); reflection into runtime
internals; copies of third-party code without its licence header and an entry in
`THIRD-PARTY-NOTICES.md`; special cases for tests in product code; feature flags that hide a
bug; killing processes you did not start.

## Findings are fixed, not deferred (binding)

1. Every finding from a review, test run or investigation (blocker, should, nit or task) is fixed
   inline in the change that surfaced it, before that change counts as done.
2. Filing an issue records a finding; it never defers one. Deferring an item needs the
   maintainer's express, quoted permission for that specific item. "Out of scope", "pre-existing",
   "nit" and "follow-up" are not reasons.
3. A feature, for the version being worked on, is done when no bugs and no outstanding tasks remain
   for it. A slice, milestone, beta or release is not reported done while issues against that
   version are open.
4. Review loop: round 1 is a full review and the author fixes all findings; round 2 re-reads the
   fixes only, and findings that surface in round 2 are fixed too (a security or wire-format fix
   gets a reviewer re-read). A change merges only when no finding is open. A reviewer gives each
   finding a concrete fix and never recommends filing an issue instead.
5. Issues are still opened to track work, with the issue type and labels this repository already
   uses (`docs/agents/issue-tracker.md`, `docs/agents/triage-labels.md`), and the change that fixes
   an issue closes it.

## What this repository is

A library of typed ASP.NET endpoints plus a Roslyn generator that writes the service's OpenAPI
3.2 document at build time, and a merge tool that combines the documents of many services (and,
through `OpenEndpoints.Merge.OpenTransport`, OpenTransport catalogs) into one document and one
proxy-neutral route table. Read `DESIGN-LOCK.md` first.

## Rules

YOU MUST follow the Karpathy guidelines skill (`karpathy-guidelines`). It is not negotiable. For
every C# write or edit, load `openendpoints-csharp-coding-standards` first.
A finding under "Findings are fixed, not deferred" counts as asked for: the guidelines limit
clean-ups nobody requested, never the fixing of a finding.

1. **OpenAPI 3.2 is the floor.** Nothing below 3.2 is read, written or converted.
2. **Native AOT and trimming.** Runtime packages set `IsAotCompatible`; trim and AOT warnings are
   errors; no reflection-only path (`BannedSymbols.txt`, an architecture test, and the AOT publish
   smoke test in CI). Use the generator, not reflection.
3. **No service is run to get a document.** The document is a build product of the project that
   defines the endpoints. Anything that needs a started host to produce or merge documentation is
   a design error, not a mode.
4. **Deterministic output.** The same inputs give the same bytes on every OS: ordinal ordering,
   `\n` line endings, invariant culture, no clock, no machine path.
5. **Conflicts are errors.** The merge tool never lets one document silently win; every
   non-default conflict policy is explicit configuration and is written to the merge report.
6. **Anti-slop.** No filler layers, no helper whose only job is to forward a call with the same
   signature, no speculative abstraction. Put `[EnumeratorCancellation]` on the public iterator.
7. **Anti-complexity.** The smallest change that matches the existing pattern. Fixes for findings
   are part of the change ("Findings are fixed, not deferred"). Prefer deleting over adding an
   indirection.
8. **Evidence first.** Prove behaviour with a test that fails without the change. A test run that
   reports no test count is a failure.
9. **Generator discipline.** A generator reads symbols and never runs user code; whatever it
   cannot analyze statically is a diagnostic with an `OE` id (listed in
   `AnalyzerReleases.*.md`), never a silent skip.
10. **Public API visibility.** `PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt` change in the
   same PR as the code that changes the surface.
11. **Naming.** Microsoft C# naming: PascalCase types, members and `static readonly`; camelCase
    locals; `_camelCase` private instance fields; SCREAMING_SNAKE only for `const`. Public `const`
    members (for example `Outcome.StatusCode`, `OemCodes.*`) stay PascalCase: they are public API
    and CA1707 refuses underscores in public names.
12. **Formatting.** CSharpier (pinned in `.config/dotnet-tools.json`), then `dotnet build` with
    warnings as errors.
13. **No product, tenant or personal names** in files, tests or commit messages
    (`dotnet Scripts/BannedTerms.cs`; the pattern comes from `OE_BANNED_TERMS`).
14. **Commit identity.** Author and committer email is `noreply@objective.holdings` (name
    unchanged), set repo-locally with `git config user.email noreply@objective.holdings` before
    the first commit. No personal address appears in a commit or a file.
15. **No commercial or community-licensed test dependencies** (for example `FluentAssertions`) in
    any Objective-Holdings repository; `dotnet Scripts/BannedTerms.cs --packages-only` fails on a
    banned package id (CI runs it unconditionally).
16. **No secrets** in the repository, ever. The registry key lives only in the protected
    environment of the release train of OpenTransport.NET, in no repository secret here; agents never
    create registry accounts or keys.

## Commands

```text
dotnet tool restore
dotnet csharpier format .
dotnet build
dotnet test
dotnet Scripts/BannedTerms.cs
```

## Recorded deviations from the shared standards

Owner decision (2026-12-06, issue OpenEndpoints-archive#9): this repository stays on its newer tool pins. The shared standards of the
first consuming application pin TUnit 1.76.45 and csharpier 1.3.0 and use central package management. Here:

| Item | Shared standard | This repository |
| --- | --- | --- |
| TUnit | 1.76.45 | 1.90.0, set in each `tests/*/*.csproj` (no central package management, so there is no `Directory.Packages.props`) |
| csharpier | 1.3.0 | 1.4.2 (`.config/dotnet-tools.json`); `dotnet csharpier check .` is clean on it |
| Package versions | central package management | inline `Version` in each project file |

Reason: the suites are written and run against TUnit 1.90.0 and the tree is formatted by csharpier 1.4.2; both are
downgrades if aligned, which would reformat the tree and retarget the suites for no gain. The consuming application moves up
instead. Not part of this decision, still open on issue OpenEndpoints-archive#9: `.editorconfig`, `Directory.Build.props` (this repository sets
`AnalysisLevel` `latest-all` and `TreatWarningsAsErrors`, which rule 12 and the AOT rule depend on) and renaming the
non-public `const` fields that are not yet SCREAMING_SNAKE (rule 11).

## HTTP CRUD, polling, and hub split

Owner ruling (2026-12-29, issue `#3`):

- **HTTP CRUD stays `POST` / `PUT`.** `OpenEndpoints` owns typed HTTP endpoints, `Outcome` error
  types, and build-time OpenAPI/catalog generation. It does not introduce an HTTP `Upsert` verb.
- **`Upsert` lives on `OpenTransport.NET` record hubs (`IRecordHub`).**
- **No polling.** Live updates are pushed over session hubs (`OpenTransport.NET`), never via client
  polling timers or re-query loops.

## Sibling repositories

The generator compiles the OpenTransport.NET generator core into itself, and its tests use the
OpenTransport spec repository (the validation library) and the OpenTransport.NET tools. Each is
found the same way: the environment variable first, else a folder of that name beside this
repository (one or two levels up). A build or test run without them fails with a message that
names the variable; nothing is skipped.

| Variable | Folder | Needed by |
| --- | --- | --- |
| `OPENTRANSPORT_SPEC` | `OpenTransport` (the spec repository) | `OpenEndpoints.Generator.Tests`, `OpenEndpoints.Merge.Tests` |
| `OPENTRANSPORT_NET` | `OpenTransport.NET` | `OpenEndpoints.Generator` and its tests |

No project file holds an absolute path; `ProjectFileHygieneTests` fails on one.

Large builds and test runs on a shared machine go through that machine's slot runner; never run
more than one heavy job per agent.

## CI is paused (owner's instruction, 2026-12-01)

GitHub Actions is disabled on this repository. Do not re-enable it, do not trigger or re-run a
workflow, and disable Actions immediately on any new repository
(`gh api -X PUT repos/Objective-Holdings-Inc/<repo>/actions/permissions -F enabled=false`).
Keep writing workflow files and run every gate locally instead: the commands above, `actionlint`
on `.github/workflows/*.yml`, and the AOT publish smoke test once it exists, through the host's
slot scripts. The owner says when CI is switched back on.

## Review

Internal and agent-driven: a quality review (`oe-review-quality`) and a security review
(`oe-review-security`, on a different and stronger model) per PR; ledgers are posted as COMMENT
reviews. No GitHub review bot, no Copilot review. Rounds and findings follow "Findings are fixed,
not deferred", and so do the reports of the vendored skills (`code-review`, `diagnosing-bugs`): a
label such as "scope creep", "judgement call" or "note it" never excuses leaving a finding unfixed.
A change merges after green CI and an APPROVE ledger.

## Model routing

Planning, design, architecture and security review: strongest model. Implementation and tests:
mid-tier. Mechanical runs, formatting, triage: smallest model. Escalate a child that fails its
gate twice.

## Process hygiene

Keep a ledger of every process you start (PID, what, why); tear everything down when the task
ends and list what you started, stopped and left running in your report. Never stop a process
you did not start.

**No registry credential on an agent host.** An agent host never holds a login or an API key for a package
registry (NuGet, pub.dev or any other) or a token that can create a release. Packages are published only by the
release workflow, in a protected environment that a human approves, or by the owner by hand. Reviewers and helper
agents are read-only: they never run a command that writes to a remote (publish, login, token, push, release,
workflow dispatch, a write through the GitHub API). Run any command that can publish only with its dry-run flag. A
brief that says so enforces nothing; the absence of the credential does (a read-only reviewer once published a
package with a stored login).

## Releases

`main` is development and never publishes. This repository has no release workflow and no tags: its
packages are packed, checked and published in lockstep with those of the other four repositories by the
release train of OpenTransport.NET (`docs/release.md` there), at the commit pinned in that repository's
`build/release-pins.txt`, behind an approval. The repository stays private until the owner says otherwise.

## Agent skills (process config — not coding MUSTS)

Matt Pocock–style process skills live under `docs/agents/` (`README.md` index). Specs and tickets
are GitHub issues (`issue-tracker.md`). After grilling, `/to-spec` publishes the issue and
`/to-tickets` creates tickets; title work `#N`. PR review: skills `oe-review-quality` and
`oe-review-security` (internal; never watch GitHub Actions; never assign `@copilot`, never
comment `@copilot`). Not a substitute for the coding MUSTS above.

Closed-loop live test & fix session (no PR/review until done): `/realtime-test` (`.agents/skills/realtime-test/SKILL.md`).

## Asking James questions (James, 2026-12-28)

Always ask properly. Never dump questions into chat, and never write them inline as vague lists. Ask in question-and-answer format, with the full context James needs to make an intelligent decision: what it is about, what you found, the choices, and what each choice means. Use, in this order:

1. The T3 Code MCP question tool, if the session has one.
2. Otherwise, whatever question tool the agent harness has.
3. Only if neither exists, standard grill-me questioning.
