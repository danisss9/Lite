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

- From lane V (batch 3), `border-*-applies-to-004` (16, official + WPT): verified actual render — the
  row's `border-left/right` is added at the INTERIOR cell boundary too. `ResolveCollapsedBorders`
  runs `rowBorders["left"]`/`["right"]` in the branches where a west/east cell exists; §17.6.2.1
  gives a row's edge only at the row's outer left/right. With the 3px row border on a zero-width
  cell pair the doubled contribution paints 6px where the reference has 3px
  (`border-left-applies-to-004` actual x=8..13 vs expected x=8..10).
- From lane V (batch 3), `outline-applies-to-016/017` (WPT): verified actual is blank; the replaced
  `<img>` with `display: table-column(-group)` produces no laid-out box, so nothing paints. The
  reference is a blue box.
- From lane V (batch 3), `background-position-applies-to-001a/002a` (WPT): the row group's box is
  110px wide (x=8..118) where the cells' area is x=10..116, i.e. it includes the outer
  border-spacing. The background image is positioned against the wider padding box and clipped to
  the cell area, so the 15px swatch paints 13px at x=103..115 against the reference's
  x=101..115. The row-group box should exclude the outer spacing.

## Edits outside owned files

## Progress
