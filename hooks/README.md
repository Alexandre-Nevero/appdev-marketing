# hooks/ — IDE-agnostic CEF ledger & plan enforcement

These hooks keep `docs/decision-ledger.md`, `docs/index.md`, `docs/BUILD.md`, and
`docs/plans/phase-*.md` honest at commit time, **regardless of which IDE or agent you use**
(Claude Code, Cursor, Gemini CLI, Codex, or a bare terminal). They live at the git layer so
discipline cannot be lost when switching tools.

## What's here

- **`pre-commit`** — enforces five mechanically checkable invariants:
  1. **ADR ⇒ ledger:** blocks commits that create, edit, or move an `ADR-NNN*.md` record under
     `docs/adr/` without staging `docs/decision-ledger.md` in the same commit (`docs/adr/index.md`
     and `docs/adr/README.md` edits do not trigger this rule).
  2. **Overlay/ledger/BUILD consistency:** when `docs/index.md`, `docs/decision-ledger.md`, or
     `docs/BUILD.md` is staged, runs `check-context-overlay.py` (passing `--build docs/BUILD.md`
     when present).
  3. **Phase-plan integrity:** when `docs/BUILD.md` or `docs/plans/phase-*.md` is staged, runs
     `check-phase-plan.py` (passing `--build docs/BUILD.md` when present) to verify task DAGs,
     `BLK-##` blocker gates, and write scopes.
  4. **Clean staged changes:** blocks trailing whitespace, a blank line at end of file, or a
     leftover conflict marker in the staged changes (`git diff --cached --check`).
  5. **App build and tests:** when anything under `src/` or `tests/`, or the solution file, is
     staged, runs `dotnet test RoughCut.slnx`. Stop the running app first; otherwise the build
     reports a locked file.

Tool discovery checks `cef/tools/`, `CEF/tools/`, and `${CEF_KIT_PATH:-}/tools/` first, then falls
back to legacy `fmd/tools/`, `FMD/tools/`, and `${FMD_KIT_PATH:-}/tools/`. Checks 2 and 3 degrade to
a non-blocking notice if `python3` or the checker script isn't found, and check 5 if `dotnet` isn't.
Genuine exceptions bypass with `git commit --no-verify`.

`.gitattributes` keeps this folder's line endings LF, because `sh` fails on CRLF scripts.

## Install (pick one)

**Per-clone (simplest):**
```sh
cp hooks/pre-commit .git/hooks/pre-commit && chmod +x .git/hooks/pre-commit
```

**Shared via the repo (survives clones, one-time setup per clone):**
```sh
git config core.hooksPath hooks
chmod +x hooks/pre-commit
```

## What is NOT mechanized here (and why)

- **Semantic conflict resolution and slice quality** stay in `AGENTS.md`, `docs/BUILD.md`, and
  `cef/tools/cef-eval.py` — a local hook cannot judge intent.
- **Task self-checkpoints** run via `reconcile-task.py --apply` before committing `done` status.
