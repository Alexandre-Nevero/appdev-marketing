# Raw-Takes Rough-Cut Assistant — Agent Guide

## Start Here

1. Inspect branch/worktree/status; preserve unrelated work. No commits, pushes or branches unless requested.
2. Read [docs/index.md](docs/index.md) §0 and §0.5; open only the owner of the concern.
3. PRD and FRD are the only build specs. Keep CEF scaffolding; do not expand the spec suite or add a pitch.
4. `cef/` and `.cef-work/` are owner-local and ignored. Never expose the private factory.
5. Before building or changing UI, read [DESIGN.md](DESIGN.md).

## Canonical Owners

- [PRD](docs/prd.md): users, scope, F features, US stories, BR rules, outcomes and flow.
- [FRD](docs/frd.md): mechanics, errors, architecture/limits (§5), data/calculations (§6), acceptance checks (§7).
- [Context](docs/context.md): intake and unknown assessment requirements.
- [Ledger](docs/decision-ledger.md), [ADR index](docs/adr/index.md): decisions and rationale; Proposed records override nothing.
- [Workflow](docs/documentation-workflow.md): document maintenance and verification.

## Build Boundaries

A frontend scaffold exists: ASP.NET Core MVC on .NET 10 in `src/RoughCut.Web` (Razor views, plain CSS, no Bootstrap or jQuery). Backend work (SQLite, local worker, FFmpeg, whisper.cpp, upload streaming) belongs to another developer and is not built yet; instructor mandate remains unconfirmed. No mandatory paid API, LLM, GPU or Python backend.

Preserve source files/speech. Suggestions never authorize removal or certify meaning. Approval binds an exact revision. Changed, cancelled or deleted work cannot publish. Reject unsupported media explicitly.

Use the simplest safe implementation. Before behavior changes: failing test, observed Red, minimal Green, refactor; independently derived expectations and realistic mutation checks. No production code before a failing test. Do not treat documentation checks as app tests.

## Verification and External Actions

Build and test with `dotnet test RoughCut.slnx` (xUnit view tests through `WebApplicationFactory`); verify installed dependencies before claiming runtime support. Use current official version-matched docs for changing libraries. Separate unit, real-media and browser evidence.

Owner-local document checks:
`python3 cef/tools/check-doc-status.py docs`
`python3 cef/tools/check-context-overlay.py --index docs/index.md --ledger docs/decision-ledger.md`
`git diff --check`

Full-factory execution checks are outside this lean documentation profile. Do not generate BUILD/phase plans or extra specs just to clear default evaluator expectations.

No guessed collaborator identities, public deployment, model/media download, paid signup, hook installation or repository visibility change. No assistant attribution in commits/PRs. Report observed evidence, unknowns and exclusions briefly.
