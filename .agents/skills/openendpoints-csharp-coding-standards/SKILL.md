---
name: openendpoints-csharp-coding-standards
description: Authoritative C# standards for OpenEndpoints. Copied from the C# standards of the first consuming application and trimmed to the rules that apply to a library. USE FOR any .cs write/edit: naming §0, var, CT last, csharpier. Not csharp-coding-standards.
invocable: false
---

# OpenEndpoints C# Coding Standards

Copied from the C# coding-standards skill of the first consuming application (through the
OpenSerializers copy) and trimmed to the rules that apply to this library: the rules about that
application's data store, hubs, serializers, solution file and test database are not copied.
`AGENTS.md` wins over this skill where they differ (for example: public `const` members stay
PascalCase because CA1707 refuses underscores in public names; private and internal `const` are
SCREAMING_SNAKE).

**Use it for every C# write or edit in this repository, before you write code; re-read it before edits.**

## Core Mandates (do it right the first time)

### 0. Naming is C# standards — hard-coded (never invent, never "discover from warnings")


| Kind                                                         | Style                         | Examples                                              |
| ------------------------------------------------------------ | ----------------------------- | ----------------------------------------------------- |
| Namespaces, types, methods, properties, events, enum members | **PascalCase**                | `MergeEngine`, `ReadJsonAsync`             |
| Interfaces                                                   | **I** + PascalCase            | `IApiDocumentKind`                                        |
| Type parameters                                              | **T** + PascalCase            | `TState`                                              |
| Locals, parameters                                           | **camelCase**                 | `cancellationToken`, `hubUrl`                         |
| Private **instance** fields                                  | **\_camelCase**               | `_connection`, `_gate`                                |
| **static readonly** (any accessibility)                      | **PascalCase**                | `DefaultStepTimeout`, `MarkdownFence`                 |
| **const** (private, internal)                                   | **SCREAMING_SNAKE**           | `SWITCH_NAME` — **private/internal const only**, not static readonly |
| Async methods                                                | PascalCase + **Async** suffix | `ConnectAsync`                                        |

**Forbidden in C#:**

- `DEFAULT_STEP_TIMEOUT`, `STEP_TIMEOUT`, `MARKDOWN_FENCE` on **static readonly** or methods — that is not C#. PascalCase only for static readonly.
- Renaming to SCREAMING because IDE1006 complained about PascalCase while a **broken** ALL_UPPER static-readonly rule was present. That conflict is fixed in `.editorconfig`: static readonly = PascalCase; const = SCREAMING.


If you are unsure, open `.editorconfig` § ".NET Naming Rules" — do not invent a third convention from a single warning.

### 1. var for all locals (non-negotiable)

- `var` everywhere for local declarations.
- Never use explicit types for locals: no `byte[] x =`, no `List<T> y =`, no `string name =`.
- Even for apparent or nullable: `var x = GetFoo();` `var y = (string?)null;`
- Enforced by .editorconfig (csharp*style_var*\*) + IDE0007 as warning.
- Fix before the compile step.

### 2. Modern collection initialization

- Use `[]`, target-typed `new()`, collection expressions.
- Prefer `var routes = new List<RouteEntry>();` or better `List<RouteEntry> routes = [];`
- Follow .editorconfig.

### 4. CancellationToken discipline

- Always declare `CancellationToken cancellationToken = default` (or required param) on async methods and test methods.
- Always forward it to every async call that accepts it: `await FooAsync(..., cancellationToken);` (eliminates CA2016).
- In TUnit tests: declare CT on the test method, and pass it explicitly to ExecuteTestAsync( async () => {..}, cancellationToken );
- Update private ExecuteTestAsync helpers to accept the CT param (declare as `CancellationToken cancellationToken = default` and reference it e.g. \_ = cancellationToken; to avoid IDE0060 on helper).
- Link tokens for timeouts when needed.
- Never ignore CT in test setup or providers.

### 5. Zero warnings on your delta — ZERO TOLERANCE (do not leave a mess)

- **Do not** "fix" a naming warning by inventing SCREAMING_SNAKE for non-const members. Use §0 naming. If two rules conflict, fix `.editorconfig` / the skill — do not paper over with bogus names.
- **Do not** leave CA1068 (CancellationToken not last), IDE1006 (naming), CS0108 (hides inherited — use `new` or rename), IDE0060, IDE0007, or CA1822 on code you wrote or edited.
- "Pre-existing elsewhere" is never an excuse for warnings **in files you changed**.
- Common ones to avoid:
  - **IDE1006**: wrong casing — apply §0; static readonly = PascalCase; const = SCREAMING only
  - **CS0108**: hides inherited member — intentional `new` + docs, or different name; never ignore
  - **CA1068**: `CancellationToken` must be last parameter
  - IDE0007: use var
  - IDE0060: unused params — use or remove
  - IDE0390/IDE0391: remove unnecessary `async`
  - IDE0022: expression body where appropriate
  - IDE0011: always braces
  - IDE0300: use `[]`
  - CA1822: mark static when no instance state
  - TUnitAssertions0016 / 0005 / TUnit0018 as before
  - IDE0052 / CS0414 / CS0169: dead members

### 6. Control structures must use braces (IDE0011)

- Always wrap if, else, for, foreach, while, using, lock etc. bodies in { } even for single statements.
- Avoid single-line if without braces.

### 7. Expression-bodied members where possible (IDE0022, IDE0090)

- Use => expression body for simple one-line methods, ctors, properties, etc. (e.g. private Foo() => expr; ).
- Use target-typed `new()` or `[]` for initialization to simplify (avoids IDE0090, IDE0300 etc.).

### 8. Mark as static / seal / readonly when possible (CA1822, CA1852, IDE0044, IDE0052)

- If a member does not access instance state, mark `static`.
- If a class has no subtypes, mark `sealed`.
- Make fields `readonly` if never reassigned after init.
- Remove private members/fields that are assigned but never read (or used only for init).

### 9. Test method hygiene (TUnit rules, IDE0060 in tests)

- Test methods should avoid direct mutation of instance fields (TUnit0018); prefer setup helpers or locals.
- Avoid `Assert.That(constantValue)` (TUnitAssertions0005); use meaningful conditions.
- For byte[]/collections: always .IsEquivalentTo(...) not .IsEqualTo(...) (TUnitAssertions0016).
- For private setup methods with unused params (e.g. configure, balance in test scenario builders), remove the param from signature and update call sites, or use the value.
- Naming violations like '\_**\_RULE_VIOLATION\_\_**' are intentional for rule-testing tests (ignore IDE1006 for those).
- Always pass CT from test methods and fix braces/expr in test code first.
- Avoid `Assert.That(constant)` (TUnitAssertions0005); use var x = true; Assert.That(x).
- Extract instance data assignments out of test method bodies into private helpers (TUnit0018).

### 10. Formatting & build hygiene (mandatory)


## General Modern C# Practices (from base standards)

(These are incorporated; see original csharp-coding-standards for full details on records, value objects, async/await, Span/Memory, API design, error handling with Results, pattern matching, etc.)

Key principles:

- Use records for immutable data, readonly record struct for value objects. **Never use public fields for data carriers, test scenarios, or DTOs** — even in tests. Records give you immutability, equality, `with` expressions, and deconstruction for free.
- Prefer async, pass CT everywhere.
- Use Span/Memory for perf.
- Result type for expected errors.
- Avoid reflection, mutable DTOs, etc.

**Test data rule**: Scenario objects, test data bags, and small DTOs returned from setup helpers **must** be records. Public-field classes like the old `ReceiveMoneyScenario` are forbidden.

### 12. Prefer raw / interpolated string literals — no string concatenation

- Prefer C# raw string literals (`"""..."""`) and interpolated raw strings (`$"""..."""`) for multi-line text, prompts, system messages, frame payloads, and any multi-fragment string content.
- Prefer single-expression interpolation (`$"...{x}..."` or `$"""...{x}..."""`) over joining pieces with `+`.
- **Do not** build multi-line prompts, AI instructions, or user-facing multi-line messages with `"..." + "..." + ...` or repeated `message += ...` concatenation.
- When a string grows conditionally, rebuild with one `$"""..."""` (or compose via a clear intermediate) rather than appending fragments with `+`.
- `const string` multi-line values must use `"""` raw literals, not concatenated `"...\n" + "..."` chains.
- Simple single-token joins that are not multi-line prose (e.g. path separators via `Path.Combine`, or intentional single-char joins) are fine; this rule targets readable multi-line / multi-clause string construction.

### 13. No premature abstractions (hard-learned)

- **Do not** invent static helpers, “shared extractors,” or micro-frameworks to DRY 3–10 lines of obvious code across sibling classes.
- Prefer **duplicate clear code in the consumer/endpoint** over a one-off `FormatIngest`-style type that wraps path resolve + one service call + a catch that swallows failures.
- Extract a shared type only when it carries real domain behavior reused in multiple layers, has non-trivial invariants, or is already a established platform primitive — not “I see two similar methods.”
- Consumer handlers: use `Consumer<,>` base + override `HandleAsync` + `LogAndReturn`. No outer try/catch/Stopwatch/completion logs in the concrete type (base `HandleCoreAsync` owns that sausage).
- If you catch yourself writing `internal static class X` for a single call site family during a migration, **stop** and put the code in the callers.

### 16. Result and union access order

- Never read a success payload before checking and handling the error arm.
- For legacy `Result<TSuccess>`, check `Failure`, report/return/throw with `Error`, and only then read `Success`.
- For `SuccessResult`, check `Value is MinimalError error` or `Failure` first; after the branch returns, the remaining case is `SuccessOutcome`.
- For `ValidationResult`, match `ValidationError` first, report/return it, and then use `ValidationOutcome`.
- For an exhaustive two-case union, do not add a redundant second success-type guard after the error branch. Consume the remaining arm directly with a cast or equivalent remaining-arm pattern.
- Preserve the distinction between legacy `Result<TSuccess>` and generated endpoint/message unions; do not perform a blind global migration based on names such as `Result`, `Success`, or `Error`.
