# Lane Tb: tables (batch 3)

Merges 6.E ([6E-tables.md](6E-tables.md)). Branch `css21/b3-tb`, worktree `C:\Repos\Lite\.claude\worktrees\b3-tb`.
Case list `Lite.Conformance/artifacts/lanes/Tb.txt` (pass list `Tb-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Layout/TableEngine.cs
- Lite/Layout/BoxEngine.Normalize.cs (anonymous table boxes and the block-in-inline split)

## Opens with (parked findings)

- Clusters: `css/CSS2/tables` (64 WPT), `table-height-algorithm`, `table-visual-layout`,
  `row-visibility`.
- **First: the table percentage width.** `width: 100%` on a bordered `display: table` box is sized as a
  content box, so the table overflows its container by the border.
  - It blocks lane J's judge fix for `text-align-applies-to-007/012/013/015`.
  - The 12 passing siblings `…-006/008/009/010/011/014` must keep passing.
  - Tell lane J when it lands.
- `margin-*-applies-to-007/012..015`: §8.3, margin does not apply to table-internal boxes (6C). The
  `min/max-width-applies-to` and `padding-*-applies-to` table variants likely share the cause.
- `border-*-applies-to-004` (16): in the collapsing model, a row's left/right border lands on interior
  cell boundaries (6I).
- `outline-applies-to-016/017`: an `<img>` with `display: table-column(-group)` produces no box (6I).
- `content-172`: a cell's max-content when a pseudo child holds newlines (6F).
- `c5520-brdr-b-001`: the nested table lays out above the cell's leading anonymous block (6I).
- `border-conflict-element-029`: rtl column order. Coordinate with lane Bd before editing
  `BuildGrid`/`CellX`.
- `s-11-1-1b-002/003/004` are proposed defective; lane J holds the proposal.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

## Edits outside owned files

- `Lite/Layout/BoxEngine.Inline.cs` (commit `d32b5ac2`): the inline-table sizing call passes the
  containing block width to `MeasureTableWidth` — §10.2/§17.4, one line at the inline-table branch.
- `Lite.Tests/TableSizingTests.cs` (commit `d32b5ac2`): the focused unit test for that fix
  (`InlineTablePercentWidth_ResolvesAgainstTheContainingBlock`), per README rule 3.

## Progress

### Batch 3 (2 commits so far)

- **`c0b8e804` — table width percentages can resolve against the containing block
  (§10.2/§17.4)**: `MeasureTableWidth` gains a `containingBlockW` parameter (default NaN = the old
  base) and border-box handling for explicit widths on the HTML TABLE element / `box-sizing:
  border-box` (matching BoxEngine.Block's "the tag, not the display, decides"). Behavior-neutral
  for the existing callers. Units 792/792.
- **`d32b5ac2` — inline-table percentage widths resolve against the containing block
  (§10.2/§17.4)**: the inline path sized `width: 100%` against the space left after the table's
  own border/padding, so a bordered inline-table's border box was exactly 100% where its
  display:table twin overflows by the border. **Moved: `text-align-applies-to-007` (official +
  WPT)** — the judge case that blocked lane J; handed in to J-judges.md. The 12 passing siblings
  (`…-006/008/009/010/011/014`) are display:table and untouched (T-pass green). -012/013/015 still
  fail with the 6.M-diagnosed ink-at-body-edge render: the engine ink sits at the body content
  edges (8/792) and the judge compares viewport edges (0/800) — judge-side, lane J's container
  read now unblocked. Unit `InlineTablePercentWidth_ResolvesAgainstTheContainingBlock` added.

Environment note: this worktree shipped without the gitignored `Lite.Conformance/vendor`
checkouts (wpt/test262/acid/html5lib), which made the curated gates 404 and 24 unit tests fail on
missing data; copied them from the main checkout's vendor (not committed; gitignored). After the
copy: units 792/792, css21 gate 51 + 1 expected-fail, wpt gate 86 + 2, Tb lane list 92/92 still
failing (no queue case is in scope of these two commits), Tb-pass 1788/1788, canary 963/963,
T-pass 1982/1982 (lane T's list, its BoxEngine.Inline.cs touched).

Queue triage is next: the §8.3 margin-on-table-internal parked finding lists cases that no lane
currently holds as failing (all `margin-applies-to-*` table variants pass); the live queue's
clusters are border-collapse-dynamic (9), border-conflict-element (9), collapsing/separated border
models (10), fixed-table-layout-025..031 (5), caption vs table box (4), row-visibility (6),
anonymous-table-box/anonymous-objects/text-indent (6), and singles.

- **`dafe8c70` — a table cell's painted box clamps to its column area (§17.5.2.1)**: a fixed-layout
  table can hand an auto column 0 width while the cell keeps 25px/50px of padding; the cell's
  content box then fell wholly outside the column and the derived border box painted the padding
  across the neighbouring columns. CommitPlacements now shrinks the stored horizontal
  padding/border edges to the column area (content layout, vertical alignment and collapsed-border
  resolution keep the real edges). **Moved: fixed-table-layout-025/028/029/030/031** (css/CSS2).
  Unit `FixedLayoutCell_ClampsToItsColumnArea`.
- **`8a226224` — a collapsed row's left/right borders stay on the row's outer edges
  (§17.6.2.1)**: the resolution let a row's left/right borders join every interior vertical edge
  between its own cells; a row box spans the full table width, so those borders adjoin only the
  first/last cell's edges. Interior verticals now conflict only the two cells plus column edges.
  **Moved: border-collapse-dynamic-row-001/003** (official + WPT each). The row-001 render matches
  its reference 0-diff at 600x500 — note the reference paints crossings in plain DOM order (the
  green cell verticals cross over the yellow 11px row bands), so any width-ordered deferred
  repaint of collapsed segments would be wrong; the immediate per-cell painter is the oracle.
  Unit `CollapsedRowBorder_StaysOnTheRowsOuterEdges`.

Checks after each commit: units 793/793 then 794/794; css21 gate 51 + 1 expected-fail; wpt gate
86 + 2; Tb lane list 87 then 83 failing; Tb-pass 1788/1788 both times; canary 963/963 both times.

Still failing in the border-collapse-dynamic family: cell-003, colgroup-002, column-002, row-002,
rowgroup-002, table-002 (both corpora) and border-collapse-offset-001/002 (official) — the same
family's remaining dynamic-change paths, not yet diagnosed.
