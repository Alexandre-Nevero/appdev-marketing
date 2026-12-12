# Documentation Index — Raw-Takes Rough-Cut Assistant

Updated 2026-12-09. CEF 8.0.0, user-selected lean profile. Framework scaffolding stays; build specifications are **PRD + FRD only**.

## 0. Source-of-Truth Map

Read the owner of the concern, not the entire directory. Precedence: active scoped decision overlay backed by an Accepted ADR; Accepted ADR pending reconciliation; canonical owner below; historical records. Proposed decisions override nothing.

| Concern | Canonical owner | Role |
|---|---|---|
| Scope, users, F features, US stories, BR rules, product outcomes | [PRD](prd.md) | Build specification |
| Functional mechanics, errors, technical limits, security, data, calculations and acceptance checks | [FRD](frd.md) | Build specification |
| Intake, assessment unknowns and lean framework selection | [Context](context.md) | Framework support |
| Decisions, immutable identifiers and unresolved trade-offs | [Decision ledger](decision-ledger.md) | Framework support |
| Decision rationale and status | [ADR index](adr/index.md) | Framework support |
| Documentation changes and verification workflow | [Documentation workflow](documentation-workflow.md) | Framework support |
| Agent entry point and boundaries | [AGENTS.md](../AGENTS.md) | Framework support |
| Commit-time guards and setup | [Hooks](../hooks/README.md) | Framework support |
| Evidence, alternatives and observed tool spike | [Research](../research/2026-11-16-rough-cut-local-automation.md) | Research, not product authority |

### 0.5 Active Decision Overlays

| Concern | Base owner | Active decision | Affected IDs/sections | Consolidate by |
|---|---|---|---|---|
| Opt-in cloud hosting and container FFmpeg inventory | [FRD](frd.md) | [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md) (Accepted, DEC-002) | FRD §5.3 (loopback-only scoped to explicit opt-in); FRD §5.1 (Debian `ffmpeg` >= 6.0, GPLv2+/GPLv3+ inventory) | Next FRD revision |
| Course-required stack: SQL Server, NUnit and Moq; Azure-only hosting | [FRD](frd.md) | [ADR-0003](adr/ADR-0003-course-required-stack.md) (Accepted, DEC-003) | FRD §5.1 (SQL Server replaces SQLite; NUnit and Moq), FRD §6.3 (one writer at a time); DEC-002's Render target removed | Next FRD revision |

## 1. Build Specification Suite

| Document | File | Status | Last updated |
|---|---|---|---|
| Product requirements | [prd.md](prd.md) | draft | 2026-11-16 |
| Functional requirements | [frd.md](frd.md) | draft | 2026-12-12 |

Framework records are listed in §0, not expanded into additional build specs. No standalone system design, data model, QA plan, security spec, methods spec or pitch document.

## 2. Verification

Run status/frontmatter and decision-overlay checks in [documentation workflow](documentation-workflow.md). Verify links and PRD-to-FRD coverage. Full-factory phase/blueprint checks assume execution records that this profile intentionally omits; do not describe that as full-factory certification or application test evidence.
