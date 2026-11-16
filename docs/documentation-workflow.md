# Documentation Workflow

## 1. Keep Specifications Lean

Start at [index §0](index.md). Change the canonical owner: PRD for product intent; FRD for mechanics, architecture, numeric limits, data, security and acceptance checks. Framework records route and govern this work; they do not become duplicate specifications. No pitch or expanded spec suite without a new request.

## 2. Record Material Decisions

Routine edits belong in their owner. Hard-to-reverse choices with a real trade-off get an ADR, a DEC ledger entry and an ADR index row. Proposed decisions override nothing. Supersede Accepted decisions rather than rewriting history. Use an index overlay only while reconciling an Accepted decision into its owner, then remove it.

## 3. Verify the Selected Profile

Owner-local commands, from repository root:

```sh
python3 cef/tools/check-doc-status.py docs
python3 cef/tools/check-context-overlay.py --index docs/index.md --ledger docs/decision-ledger.md
git diff --check
```

Also check relative links, F/US coverage against FRD mechanics/acceptance checks, and the absence of references to removed specs. Phase-plan checks do not apply until execution tracking is requested. The full CEF evaluator expects BUILD and phase records; its default blueprint score is not a certification for this intentionally lean profile. Do not generate extra docs merely to satisfy that default.

The private factory is not needed to read or implement the shared specifications. Collaborators without it can inspect the same contracts manually; hooks report unavailable checkers rather than implying they ran.

## 4. Delivery and Evidence

Research, static checks, unit tests, actual media integration and browser behavior are different evidence. Planned tests are not passing tests. Keep private media, models, secrets and scratch out of Git. No automatic commit, push, invitation, hook installation or external synchronization. [Hook setup](../hooks/README.md) is optional per clone.
