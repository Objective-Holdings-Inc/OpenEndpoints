---
name: oe-review-security
description: Security review of exception and error mapping, ProblemDetails content, document parsing and merging, path handling in the merge configuration and MSBuild targets, and any parser of untrusted input in this repo. Runs on a different model from the quality review.
---

# Security review

Run on the strongest available model, and always for changes to: the exception handler and the
error to problem mapping (what text and identifiers reach a client), authorization metadata and
how it is documented, the merge tool's readers (JSON and YAML from files and HTTP), path
resolution (relative paths, allowed roots, symlinks) in the configuration and the MSBuild
targets, `$ref` resolution, HTTP fetching of source documents, and the generator's handling of
untrusted source text.

Check: no exception text, stack, type name or identifier reaches a client outside development;
a path from configuration cannot escape its allowed roots and a symlink cannot widen them;
`$ref` never leaves the document; a fetched document is size-bounded and time-bounded before it
is parsed; a parser refuses malformed input rather than guessing; YAML cannot instantiate types;
secrets never appear in logs, errors, reports, URLs or test fixtures; no stringly-typed security
decision. A finding names the input that triggers it, with a concrete fix. Findings, rounds and
merging: `AGENTS.md`, "Findings are fixed, not deferred".
