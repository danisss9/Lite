# Lane F: flow: block, margins, floats and clear (batch 3)

Merges 6.B ([6B-floats.md](6B-floats.md)) and 6.C ([6C-block.md](6C-block.md)). Branch `css21/b3-f`, worktree `C:\Repos\Lite\.claude\worktrees\b3-f`.
Case list `Lite.Conformance/artifacts/lanes/F.txt` (pass list `F-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Layout/BoxEngine.Block.cs
- Lite/Layout/BoxEngine.Floats.cs
- Lite/Layout/BoxDimensions.cs
- Lite/Layout/CssUnits.cs

## Opens with (parked findings)

- Clusters: `normal-flow` (43 WPT), `margin-padding-clear` (33), `floats` + `floats-clear` (43),
  `margin-collapse` + `margin-collapse-clear` (20), `css/CSS2/visudet` (10).
- `margin-collapse-162/163`: the scalar running collapse loses negative margins in chains of three or
  more. Carry the collapsed margin as (maxPositive, minNegative) through `LayoutBlock`'s returned
  bottom margin.
- `margin-collapse-145..148`: a float inside a collapsed-through chain must track the chain bottom (6C).
- `list-style-*-applies-to-017` (WPT): an empty list item beside a float keeps its full-width band (6B).
- `border-dynamic-001/002`: inside a bordered auto-height block, an empty child's self-collapsed margin
  is lost (6C).
- `margin-percentage-inherit-001` still fails on the abs-pos overlay geometry (6C).
- The float behaviour behind the reverted `ch` fix (6D): a right float inside nowrap text paints over
  the line instead of shortening it (`float-nowrap-3/4/8/9`). Fix this first, then lane T lands `ch`.
- `c5525-fltinln-000`, `c5525-fltmrgn-000`: an anonymous `#text` paints its block parent's background
  colour over the background image (`Drawer.cs` `PaintInlineBoxOwnContent`, 6D). This touches lane V's
  painting, so coordinate with V.
- `hit-test-floats-003/005`: `elementFromPoint` over floats returns "error" (6M). This is hit testing:
  check it before assuming a layout cause.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

## Edits outside owned files

- **Lite/Layout/IntrinsicSizer.cs** (commit 5db69e6a, one return expression in `OuterMinMax`):
  the outer (margin-box) width now adds signed horizontal margins instead of clamping them at 0,
  and `auto` reads 0. Merge-next expect: a shrink-to-fit float or abs box whose content has a
  negative horizontal margin is that much smaller (margin-right-007); `margin-005` and
  `margin-right-112` pin the auto side. F-pass 1645/1917 and canary green with it in.

## Progress

### Commit 93190245 — percentage margins in a nested empty chain use its own containing width

- **Moved (4):** `margin-bottom-103` and `margin-bottom-104` (official html4 + WPT twins).
- **What changed:** §8.3 makes a percentage margin resolve against the containing block's
  WIDTH. `FirstInFlowSiblingChain` recursed with the width it was handed, so an empty child's
  `margin-bottom: 50%` inside a 2in wrapper resolved against the body (392px instead of 96px)
  and the sibling after it landed a wrapper-width too low. The walk now resolves each level's
  own content width (`ContentWidthOf`, §10.3.3: specified width, else the containing block
  minus non-auto horizontal margins/border/padding) before reading the children's margins.
- **Still fails, honestly:** the float/percentage cases in the queue (`float-percentage-
  resolution-quirks-mode`) are not this path; the `margin-em-inherit` family still needs the
  parse-time AngleSharp fix (6.K).
- **Checks:** units 792/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 2/77 + 2/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 25b4b754 — negative clearance when the cleared margin is the float's chain

- **Moved (4):** WPT `adjoining-float-before-clearance`, `negative-clearance-after-adjoining-float`,
  `adjoining-float-new-fc`, `adjoining-float-nested-forced-clearance`.
- **What changed:** §9.5.1 rule 4 (a float occurring between two collapsing margins is positioned
  as if an empty anonymous in-flow block took part) means a cleared box whose top margin is still
  in that chain would have pulled the float down to its own hypothetical top, so clearance IS
  introduced. `ClearanceBottom` now returns the raw float bottom (it was clamped at the cursor, so
  the box could never move back up), and the cleared box is placed exactly on that bottom —
  §9.5.2's second permitted reading, "set exactly to the amount necessary to place the border edge
  even with the bottom outer edge of the lowest float", whose note allows negative clearance.
- **Reading chosen where the suite disagrees:** §9.5.2 permits both readings. The negative one
  applies only where nothing is committed above the float and the box has no top border/padding
  (the float and the cleared margin are the first thing in the box). With committed content above
  the float the Microsoft-era `clear-clearance-calculation-001/003` assert the first reading
  ("the margin is collapsed with previous in-flow children ... placed at the point of the
  resulting collapsed margin") and are kept green.
- **Still fails, honestly:** `no-clearance-due-to-large-margin` (+`-after-left-right`) needs the
  other half: a cleared first child whose hypothetical is past an *external* float must let its
  margin collapse through its parent's top edge (the parent's border box then starts at the
  child's top). The chain walker still severs a cleared child's margin unconditionally.
  `new-fc-separates-from-float-2/3` and `adjoining-float-nested-forced-clearance-002` remain.
- **Checks:** units 793/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 2/77 + 6/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 2c6e7ffc — over-constrained rtl block solves margin-left and keeps its left edges

- **Moved (6):** `block-non-replaced-width-004`, `block-in-inline-margins-002a`,
  `block-in-inline-margins-002b` (official html4 + WPT twins).
- **What changed:** §10.3.3 ignores and solves `margin-left` when the horizontal equation is
  over-constrained under the containing block's `direction: rtl`. The rtl branch derived a
  content edge that subtracted the box's own left border and padding a second time (a 110px
  inner box in a 100px rtl parent landed 20px too far left) and never stored the solved margin.
  It now solves `margin.Left` and recomputes the content edge from it.
- **Checks:** units 794/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 5/77 + 9/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 396077ce — block-level out-of-flow static position follows the line it interrupts

- **Moved (2):** `block-non-replaced-width-001` (official html4 + WPT twin).
- **What changed:** §10.6.4 with §9.7: an absolutely positioned `<div>`'s hypothetical box is
  block-level, so its static position is the containing block's content edge at the flow position
  after the inline content preceding it. The inline run recorded the pen, putting
  block-non-replaced-width-001's absolute bar beside the inline-block. Boxes with no inline
  content before them keep the line start (the body-level abs square ahead of an inline-table —
  `height-width-inline-table-001a..e` stay green).
- **Checks:** units 795/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 6/77 + 10/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit e8010ed8 — BFC beside a float checks its border-box rectangle, not the free band

- **Moved (4):** WPT `floats-wrap-bfc-with-margin-004`, `-005`, `-008.tentative`,
  `-009.tentative`.
- **What changed:** §9.5 requires a BFC's BORDER box to avoid every float's margin box, but
  `FitBfcBesideFloats` measured only the containing block's free band and ignored the box's own
  horizontal margins. It now resolves the border rectangle (rtl anchors at the band's right
  edge, zero-area floats block nothing) and moves down one float bottom at a time.
- **Still fails:** `-006`/`-007` (negative start margin with the float outside the wrapper's
  containing block) and `-001..-003` (flex-based references, 6.K `align-content`).
- **Checks:** units 796/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 6/77 + 14/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 5db69e6a — shrink-to-fit outer width counts signed margins and treats auto as zero (edit outside owned files)

- **Moved (2):** `margin-right-007` (official html4 + WPT twin).
- **What changed:** §10.3.5 — a float's shrink-to-fit width follows its content's outer
  (margin-box) width. `IntrinsicSizer.OuterMinMax` clamped negative margins to 0 (the empty block
  with `border-right: 2px; margin-right: -2px` measured 2px, so the float's black border passed
  its own red border). Signed margins now count; `auto` reads 0 as before (`margin-005`,
  `margin-right-112` pin that side).
- **Checks:** units 797/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 7/77 + 15/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

