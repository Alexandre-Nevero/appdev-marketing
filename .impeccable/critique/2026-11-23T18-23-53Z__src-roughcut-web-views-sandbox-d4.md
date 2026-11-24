---
target: Cutlist sandbox D4 Workspace
total_score: 25
max_score: 36
na_heuristics: 9
p0_count: 0
p1_count: 2
target_identity: "file:C:\\Users\\Bennett\\Documents\\PROJECT\\appdev-marketing\\src\\RoughCut.Web\\Views\\Sandbox\\d4"
timestamp: 2026-11-23T18-23-53Z
slug: src-roughcut-web-views-sandbox-d4
---
⚠️ DEGRADED: single-context design review (independent reviewer rate-limited). The automated pass ran separately.

**Design verdict: 25/36.** D4 is specific to Cutlist. The inspector exposes “three” versus “four” and gives both takes equal weight. Approval shows the exact words and ranges leaving the plan. That evidence, not the three-pane layout, makes it more than a generic editor.

| Heuristic | Score | Evidence |
|---|---:|---|
| System status | 3/4 | Pending count, runtime, and cut states update together. |
| Match to creator workflow | 3/4 | Plain-language decisions; timecodes match the source. |
| User control | 3/4 | Change any decision; Escape cancels armed approval. |
| Consistency | 3/4 | Equal-weight take choices and one timecode format. |
| Error prevention | 3/4 | Pending decisions gate approval; approval shows the exact draft. |
| Recognition | 3/4 | Word differences appear in context; timeline has a legend. |
| Efficiency | 2/4 | Keyboard comparison works; mobile evidence sits far below the list. |
| Minimal design | 3/4 | Technical metadata stays on approval; the empty player dominates first run. |
| Error recovery | N/A | No real media or render failures in this sandbox. |
| Help | 2/4 | “How this was found” helps; the walkthrough has no playable recording. |

**No P0. Two P1s before production:**
1. **First run:** “Watch the walkthrough” is strongest but cannot play. Make import primary until the video exists. On mobile, import also sits below the whole walkthrough and empty Projects panel.
2. **Mobile review:** Selecting a decision changes evidence below the player without moving the viewport. Put evidence and choices within reach of the selected row before shipping mobile review.

**P2:** “Hold B” works by touch but reads like a keyboard-only instruction. Label the hold action directly and show B as a shortcut.

**Journey:** The first-time creator hits the missing walkthrough first. The repeat reviewer gets a faster desktop loop. Approval ends with exact cuts and a clear no-file-created state. Automated contrast, nested-tile and filename-wrap findings were fixed. Only the approved Geist warning remains.
