# Lane F: flow: block, margins, floats and clear (batch 3)

Merges 6.B ([6B-floats.md](6B-floats.md)) and 6.C ([6C-block.md](6C-block.md)). Branch `css21/b3-f`, worktree `C:\Repos\Lite\.claude\worktrees\b3-f`.
Case list `Lite.Conformance/artifacts/lanes/F.txt` (pass list `F-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-f`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f` (reused). Queue: `F.txt` (52 failing). Route list: `F-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). 114 cases left `F.txt` (to J 32, P 30, Tb 26, T 18, S 6, G 2), so the queue is now F's own: `normal-flow` (22 WPT), `visudet` (9), `floats-clear` (6), `floats` (5).
- `floats-wrap-bfc-with-margin-006/007.tentative` moved to J for your hold proposal.
- `intrinsic-size-with-anonymous-block`: `<canvas>` is now an inline replaced element (lane S, `ead2225f`); re-diagnose it.
- `blocks-026` (official + WPT): the author `background` of a `display: block` input does not paint over the native control face in `Drawer.cs`. Fix it as an edit outside owned files (its own commit, every lane's pass list), or leave it diagnosed.
- `floats-line-wrap-shifted-001`: the break re-entry is in T's `BoxEngine.Inline.cs`; coordinate through T's notes if you take it.

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-f`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f` (reused). Queue: `F.txt` (177 failing). Route list: `F-route.txt` (run it, no new fail). Read "Handed in" first.

- `margin-collapse-through-for-various-height-values.tentative` (WPT) is on `F.txt` only because it hit the 10 s testharness timeout under baseline load. It takes 7.5 s alone, and the batch-4 base times out the same way under load. Making it faster is welcome but not required.
- Then: `normal-flow` (38 WPT), `margin-padding-clear` (26), `floats-clear` (18), `floats` (14), `margin-collapse-clear` (10).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-f`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f`. Queue: `F.txt` (192 failing). Route list: `F-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

**Returned under the 0-loss rule** (reverted on `main`; re-land each only with its lost cases passing):
  - `25b4b754` negative clearance through a collapsing chain: it turned `margin-collapse-164` (official + WPT, manual-pending) red. Its 4 WPT gains (`adjoining-float-*`, `negative-clearance-after-adjoining-float`) come back with it.
  - `e8010ed8` the BFC border-box fit beside floats: it lost `new-fc-beside-float-with-margin-rtl`. Its gains were `floats-wrap-bfc-with-margin-004/005/008/009`.
- **Closed outside the lane:** `0f8146cc` (on `main`) places a mid-line float only when the glued content after it fits, so the nowrap-float item is done (`float-nowrap-7` passes).
- Then: `normal-flow` (38 WPT), `margin-padding-clear` (28), `floats-clear` (23).

## Owned files

- Lite/Layout/BoxEngine.Block.cs
- Lite/Layout/BoxEngine.Floats.cs
- Lite/Layout/BoxDimensions.cs
- Lite/Layout/CssUnits.cs

## Opens with (parked findings)

- Clusters: `normal-flow` (43 WPT), `margin-padding-clear` (33), `floats` + `floats-clear` (43),
  `margin-collapse` + `margin-collapse-clear` (20), `css/CSS2/visudet` (10).
- **Stale notes from batches 1–2 (verified 23 November):** `margin-collapse-145..148`,
  `margin-collapse-132/133` and `margin-collapse-clear-000/004/006/010` are judge readings (see
  Handed in / J); the `float-nowrap-3/4/8/9` family and `c5525-fltinln/fltmrgn` now match their
  references here, so the T `ch` landing is unblocked and no `Drawer.cs` edit was needed.
- `margin-collapse-162`: the float inside a self-collapsing chain must ride the chain bottom, and
  the chain's escape value must span the joins across it.
- `no-clearance-due-to-large-margin` (+`-after-left-right`): a cleared first child whose
  hypothetical is past an *external* float must let its margin collapse through its parent's top
  edge; the chain walker severs a cleared child's margin unconditionally.
- `new-fc-separates-from-float-2/3` and `adjoining-float-nested-forced-clearance-002`: the
  "BFC that cannot fit separates like clearance" edge conditions.
- `margin-collapse-134` (table row 2) and `blocks-025` (percentage height in an auto-height
  cell) belong to Tb; the replaced/SVG family and the multicol cases are outside the lane.
- `hit-test-floats-003/005`: `elementFromPoint` over floats returns "error" (J).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `list-style-applies-to-017`, `list-style-image-applies-to-017`, `list-style-type-applies-to-017`,
  `list-style-position-applies-to-017` (WPT): the list item beside a block-level float keeps its
  full-width content box, so the marker paints off the left edge (lane G).
- `padding-left-applies-to-010` (official + WPT, on F.txt): after G's `71383010` the outside marker sits
  left of the blue border line in both test and reference, so only the vertical layout differs. The
  reference (`#div1 { display: list-item }` holding an empty block div) lays out an extra empty line
  above the block child, so its blue and orange lines start about 21px lower than the test's. The
  test's list item, which has padding and a border, gets no such line. §12.5.1 gives an outside
  marker no line box of its own when the first child is a block (lane G, batch 5).

- `float-nowrap-7` (WPT, 1): a right float inside nowrap text paints over the line instead of
  shortening it — the same float-in-nowrap bug as `float-nowrap-3/4/8/9` from the reverted `ch`
  fix (6.D). Fix this first; lane T then lands `ch` (the case also sizes its 10ch/5ch boxes with
  the `ch` unit, whose fix is parked on yours). From lane T.
- `css/CSS2/zorder/z-index-020.xht` and its official twin (on P.txt): what is left is the float's vertical position. After lane P's Appendix E step-10 outline change the fuchsia ring matches the reference exactly and so does every other box; the blue `.float` (`float: left; margin-left: 75px; margin-top: 0`) has the right left edge (86) but its top is 62 in the engine and 86 in the reference. Engine geometry, test container content origin (11,11): the `.outline` block occupies y 56..141 with `margin-bottom: -80px`; the aqua `.inline` inline-block (100px tall, `vertical-align: bottom`, `margin-bottom: -75px`) sits at y 61..161 in both images. Lane P's reading of the reference: its line box is 61..86 (25px — the inline-block's margin box) and the float, which does not fit beside the inline content of that line, goes below it; the engine makes the line 61..161 and puts the float at the line top. Two parts, the first lane T's: the height of a line box holding a bottom-aligned atomic inline with a negative bottom margin; then yours: a float that follows inline content on a line and does not fit beside it. (from lane P)
- `table-valign-001` (official) — float placement, not tables: four `float: left` tables (plus a
  10px control float) inside a shrink-wrap float container stack VERTICALLY instead of beside
  each other (geom: offsetTop 33.9/133.9/233.9 at offsetLeft 0). The container's shrink-to-fit
  width under-measures the float run, so each new float "wraps". The table boxes' own widths
  measure correctly (26.68/40.02); the wrap decision is the float-placement width code. — from Tb
- `line-height-oof-descendants-001` (WPT): under `p { font-size: 20px; line-height: 0 }` each paragraph's one line box is 0px tall but holds text, so it EXISTS (§9.4.2) and the paragraph's top and bottom margins do not adjoin: they must not collapse through it (§8.3.1). Both renders collapse them: the test stacks all four paragraphs at y=20 and the reference (plain `<p>Some paragraph</p>` x3 + one more) puts the last three at y=40. The collapse-through test in `BoxEngine.Block.cs` needs to treat a block with a text-bearing line box as non-empty even when its content height is 0. From lane T (batch 5).
- `c5525-fltwidth-003` (official + WPT): `p { float: left; width: 50% }` with `<p style="float: right">` inside `.b`, followed by an inline green image. Expected: the paragraph floats right (x 400-792) and the image sits at the top left. Lite lays the paragraph out at x 8-400 and the image at x 400, so the paragraph is placed as a LEFT float. Tb did not find a table cause or check whether the inline style loses in the cascade (S) or the float side is placed wrong (F). — from Tb (batch 5)

- `css/CSS2/normal-flow/canvas-paint-order.html` (WPT): passes after lane S batch 5 (`ead2225f`) - `<canvas>` is an inline replaced element sized by CSS (it was forced to `display: block` with the attribute size in the inline-style channel). That commit also adds `CANVAS` to `IsReplacedImage` in your `BoxEngine.Block.cs` (one line). `clear-on-replaced-element` and `intrinsic-size-with-anonymous-block` (your list) still fail with the canvas change. From lane S (batch 5).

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

## Batch 5 progress

Base `09f649f8`: lane list 0/62 official + 1/115 WPT (the 1 is the load-timeout case
`margin-collapse-through-for-various-height-values.tentative`, which passes run alone); route list 185
manual-pending + 8 unsupported. Builds and checks here run with `-f net8.0` on `Lite.Tests` and
`Lite.Conformance` (about 20 s) instead of the whole solution.

### Commit bef7cb1c — a zero-height block that holds a line box does not self-collapse

- **Moved (1):** WPT `visudet/height-applies-to-010a`.
- **What changed:** §8.3.1 makes a box's top and bottom margins adjoin only with "no in-flow children",
  and §9.4.2 keeps a line box with text as content. The layout fold treated every block whose border
  box came out 0px tall as self-collapsing, so a `height: 0` list item that still paints its "PASS"
  line let the next list's 48px top margin collapse through it with the 16px above (that list landed
  16px high, on top of the second one). The fold now also needs `HoldsInFlowContent` to be false:
  non-collapsible text, an atomic inline, a `<br>`, an inline with non-zero horizontal
  margin/padding/border, or a block child that is a BFC, has height, or itself holds content.
- **Checks:** units 908/0 (1 new test); gates css21 51 + 1 expected-fail, wpt 86 + 2; lane list
  0/62 + 2/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary 493/493 + 470/470.

### Commit d47b03cc — clearance decided at the hypothetical position lets the margin collapse through parents

- **Moved (2):** WPT `no-clearance-due-to-large-margin`, `no-clearance-due-to-large-margin-after-left-right`
  (the batch-3/4 "chain walker severs a cleared first child's margin" item).
- **What changed:** §9.5.2 tests clearance at the hypothetical position, where the box's margin has
  collapsed through every ancestor top edge §8.3.1 allows. The level that anchors a chain now hands the
  walk a `ClearanceProbe` (floats, the flow position the chain hangs from, the margins already
  collapsed above). A cleared descendant whose hypothetical border edge is at or past every float it
  names joins the chain, and the decision is recorded (`JoinedChainWithoutClearance`) so its own level
  places it as an uncleared first child on the escaped chain. The probe goes blind — the old severing
  reading — when a float sits in the walked chain (§9.5.1 rule 4 is then decided at layout, which keeps
  `margin-collapse-164` and the four negative-clearance cases where they were), when the anchoring child
  is itself cleared, and for siblings reached through a self-collapser's bottom margin.
- **Checks:** units 910/0 (2 new tests); gates css21 51 + 1, wpt 86 + 2; lane list 0/62 + 4/115;
  F-route 185 + 8, no new fail (`margin-collapse-164` still manual-pending); `F-pass.txt`
  1660/1660 + 1941/1941; canary 493/493 + 470/470.

### Commit 1485a925 — a float and later siblings in an escaped collapsing chain sit on the chain's origin

- **Moved (1):** WPT `adjoining-float-nested-forced-clearance-002`. `margin-collapse-162` (official +
  WPT) also gets its geometry right, but the catalog holds it manual-pending, so it stays on the route
  list with no new fail.
- **What changed:** §9.5.1 rule 4 positions a float between two collapsing margins as if an empty
  anonymous block took part, and §8.3.1 makes the whole set adjoining. When a first-child chain had
  already escaped through the parent's top edge, the direct-child float path still placed the float at
  `runY + the FULL pending chain`, and a block joining the chain descended by the chain's growth, so the
  float and a later 50px-margin sibling landed a chain-escape below the parent's top edge. `mc162`'s
  green float covered 54 of its 64px control box. The float paths now place at the chain's anchored
  bottom (`pending` minus the escaped share) and record that same offset for the fold's ride; a block
  joining the escaped chain sits at `runY`.
- **Checks:** units 911/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt 86 + 2;
  lane list 0/62 + 5/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary
  493/493 + 470/470.

### Commit c79cfac2 — a zero-width float absorbs an auto BFC's negative start margin

- **Moved (1):** WPT `floats/zero-width-floats-positioning.tentative`.
- **What changed:** §10.3.3 props an auto-width BFC's border box up to the containing-block width minus
  its inline margins, and §9.5 says a zero-width float cannot be overlapped and shortens no band. In a
  125px block with a 0x50 left float, a 25x50 right float and a BFC with `margin-left: -50px`, the
  propped 175px border box no longer fit over the BFC's 100px height and dropped below both floats
  (red). The negative start margin is now absorbed at the zero-width float's edge when the propped box
  would be pushed below a real float, so the BFC keeps the 100px band at the container origin.
  `zero-width-floats` (both margins negative, propping fits) stays green.
- **Checks:** units 912/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt 86 + 2;
  lane list 0/62 + 6/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary
  493/493 + 470/470.

### Commit 8efc3b0b — a BFC that cannot fit beside an adjoining float separates its top margin

- **Moved (2):** WPT `floats/new-fc-separates-from-float-2`, `-3`.
- **What changed:** §9.5 requires a BFC's border box to avoid every float and §9.5.2 separates a margin
  like clearance when the box is placed below a float. A BFC whose top margin was still in the open
  chain a float sits in (§9.5.1 rule 4) was placed at its margin-inflated hypothetical position, so
  `-2`'s 12345px margin pushed its green BFC far below the 200x150 float and `-3`'s inner 100px margin
  carried two wrappers to 100px instead of clearing the 50x30 float. Placement now probes the band at
  the chain bottom; when the margin would put the border box past that fit position the margin is
  severed and the box rides the float's bottom. A negative margin that leaves the box overlapping is
  left to `FitBfcBesideFloats` at its hypothetical position, and one that lifts it above the float is
  untouched (`floats-wrap-bfc-with-margin-010`). A borderless wrapper whose first in-flow block
  descendant is such a BFC does not pass that descendant's margin up when the BFC cannot fit. Probe
  calls use a copy of the float list because `FitBfcBesideFloats` retires floats it passes.
- **Checks:** units 914/0 (2 new tests, both fail on the pre-fix engine); gates css21 51 + 1, wpt 86 + 2;
  lane list 0/62 + 8/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary
  493/493 + 470/470.

### Handed out (batch 5)

- P: `block-in-inline-relpos-002` (official + WPT). The relpos float inside a relpos inline drops the
  inline's offset: `PropagateRelativeOffsets` (`BoxEngine.Normalize.cs`) returns early for a non-static
  hoisted box. Also `margin-collapse-clear-001/007` (official + WPT), the same 45px abs-pos marker-bar
  difference as `-002` against the shared reference.
- J: `floats-wrap-bfc-with-margin-006/007.tentative`. The tentative cases contradict the non-tentative
  `-001` (margins of -17px or less wrap on either side); proposed to hold them.

### Still fails, honestly (batch 5)

- **Owned, open:** `floats-line-wrap-shifted-001` (§9.5.1 rule 6: the float after a wrapped `<nobr>`
  line; the break re-entry is in T's `BoxEngine.Inline.cs`, and the case also sizes with `ch`).
  `margin-collapse-162` is geometrically right now but the catalog keeps it manual-pending, so it
  cannot flip on the lane list (route list, no new fail).
- **Closed in this batch (batch 5):** `no-clearance-due-to-large-margin` (+`-after-left-right`),
  `adjoining-float-nested-forced-clearance-002`, `zero-width-floats-positioning`,
  `new-fc-separates-from-float-2/3`.
- **Diagnosed, outside the lane (no lane owns the file):** `blocks-026` (official + WPT). The geometry
  is right (the `display: block` input is 592x500 with its 100px border); the input's author
  `background: green` does not paint over the native control face in `Drawer.cs`, so a white 392x300
  hole shows. For the integrator.
- **Not diagnosed:** `intrinsic-size-with-anonymous-block` (a `<canvas>` with `height: 100%` beside an
  anonymous block; canvas is not a replaced image to `IntrinsicSizer`, which lane T owns).
- **Bounced back by the splitter and already diagnosed in other lanes' notes:** the T-held
  `blocks-018/019`, `c42-ibx-*`, `c5505-imrgn`, `c5506-padn-t`, `margin-collapse-020/021`,
  `margin-right-114`, `block-in-inline-align-last-001`; the P-held `display-none-002`,
  `box-offsets-*-001`, `float-root`, `margin-collapse-clear-002/003/008/009`; the Tb-held table
  applicability cases (`float-applies-to-005/006/015`, `clear-applies-to-015`, `floats-wrap-bfc-006`,
  `*-applies-to-007/008/010/014/015`, `margin-collapse-134`, `blocks-025`); the J-held judge readings
  (`margin-collapse-145..148`, `margin-collapse-clear-000/004/006/010`, `margin-bottom-applies-to-012..015`,
  `padding-*-applies-to-008/010`, `hit-test-floats-003/005`); S's `blocks-001` and the `*-em-inherit`
  pair; the SVG/replaced family and the multicol cases.

## Batch 5 stop

Five engine commits on `css21/b5-f`, all in owned files (`BoxEngine.Block.cs`, `BoxEngine.Floats.cs`,
plus the shared unit file): lane list **7 new passes** (0/62 + 8/115, from 0/62 + 1/115). Losses: 0 on
every list. Cross-lane rule: the branch changes only F's block/float partials, `Lite.Tests/LayoutTests.cs`
and docs (the P and J hand-in lines), with no cascade, parser or `Drawer.cs` change, so `F-pass.txt` is
the only owning-lane list.

Each commit was read with units, both curated gates, the lane list, `F-route.txt`, `F-pass.txt` and
`canary.txt`; `floats-wrap-bfc-with-margin-010` caught the third engine change's negative-margin edge
mid-batch and stayed green in the final state. The unit suite stalled once in the unrelated
`ProfileReadiness_KeepsOtherStandardsOutOfEs2020Blockers` JSON path under machine load; the same run
completed 914/0 on retry.

## Batch 4 progress

Base `6c764fd3`: lane list 0/65 official + 0/127 WPT; route list 185 manual-pending + 8 unsupported.
Builds here need `-p:LiteQuickJsPrebuilt=true -p:LiteQuickJsPrebuiltSource=C:\Repos\Lite\Lite.QuickJs\runtimes\win-x64\native\litequickjs.dll`
(no MinGW gcc on this machine) and the `Lite.Conformance\vendor` junctions to the main checkout.

### Commit 641d2f4f — negative clearance re-landed, keeping margin-collapse-164

- **Moved (4):** WPT `adjoining-float-before-clearance`, `negative-clearance-after-adjoining-float`,
  `adjoining-float-new-fc`, `adjoining-float-nested-forced-clearance` (the reverted `25b4b754` gains).
- **Why 164 went red, and the rule now:** §9.5.2 permits two clearance amounts (the greater of
  float-bottom and hypothetical position, or "alternatively" exactly the float bottom). Hixie's
  `margin-collapse-164` assumes the first; the four mstensho WPT cases assume the second, and their
  structures are otherwise the same (a float and a cleared sibling inside a borderless box). The
  engine takes the alternative only where the chain is anchored at a BFC root's content edge or at
  preceding content; the new `TopChainHeldByAncestorEdge` keeps the first reading when an in-flow
  ancestor's top border or padding holds the chain. That is an engine policy between permitted
  readings, not a spec requirement. 164's cleared block now sits 48px below the bordered content
  edge, as in its in-page control, and both twins stay manual-pending.
- **Checks:** units 861/0 (2 new tests); gates css21 51 + 1 expected-fail, wpt 86 + 2; lane list
  0/65 + 4/127; F-route 185 manual-pending + 8 unsupported, no new fail; `F-pass.txt` 1657/1657 +
  1929/1929; `canary.txt` 490/490 + 473/473.

### Commit d53d71cc — BFC border-box fit re-landed, with negative margins toward a float absorbed

- **Moved (4):** WPT `floats-wrap-bfc-with-margin-004`, `-005`, `-008.tentative`, `-009.tentative`
  (the reverted `e8010ed8` gains). `new-fc-beside-float-with-margin-rtl` (Bd-pass) passes again.
- **Why the rtl case was lost, and the fix:** the batch-3 check laid the auto-width BFC's
  `margin-left: -20px` into the band, read a 20px overlap with the left float and pushed the box
  below it. An auto-width BFC fills the band, and a negative margin on a side a float bounds is now
  absorbed by the float's intrusion: the border edge stays on the band edge, and layout gets a band
  widened by the absorbed margin so §10.3.3 lands the box there.
- **Checks:** units 863/0 (2 new tests); gates css21 51 + 1, wpt 86 + 2; lane list 0/65 + 8/127;
  F-route no new fail (185 + 8); `F-pass.txt` 1657/1657 + 1929/1929; canary 490/490 + 473/473;
  `Bd-pass.txt` 129/129 + 141/141.

### Commit 0eb3873a — auto margins beside floats report used values to the containing-block edges

- **Moved (1):** WPT `auto-margins-used-values-with-floats.tentative` (6/6 subtests).
- **What changed:** §10.3.3 with §9.5 (CSSWG issue 9174): an `auto` margin of a BFC in the band
  beside floats resolves within the band, but its used value runs to the containing block's
  content edge, so the float's intrusion counts in it. Only the stored `Box.Margin` changes (what
  `getComputedStyle` reads); the box does not move.
- **Checks:** units 864/0 (1 new test); gates css21 51 + 1, wpt 86 + 2; lane list 0/65 + 9/127;
  F-route no new fail; `F-pass.txt` 1657/1657 + 1929/1929; canary 490/490 + 473/473.

### Handed out (batch 4)

- P: `margin-collapse-clear-002/003/008/009`, abs-pos marker bars paint 1px low against the
  reference; every box matches.
- J: `margin-bottom-applies-to-012..015`, the shared reference cannot match by construction.
- T: `intrinsic-size-float-and-line` and `table-valign-001`, max-content must sum floats beside
  each other and the line (`IntrinsicSizer.ContentMinMax`).

## Batch 4 stop

Three engine commits on `css21/b4-f` (all in owned files): lane list **9/192** (0/65 official +
9/127 WPT, from 0/192). Every commit was read with units, both gates, the lane list, F-route,
`F-pass.txt` and `canary.txt`; `Bd-pass.txt` was also read for the BFC re-land, which held Bd's
lost case. Cross-lane rule: the branch changes only `BoxEngine.Block.cs` and `BoxEngine.Floats.cs`
(F), the shared unit file and docs, so F-pass is the only owning-lane list; no `Drawer.cs` change.

**Still fails, honestly (owned):** `no-clearance-due-to-large-margin` (+`-after-left-right`; the
chain walker severs a cleared first child's margin before knowing whether clearance is needed),
`new-fc-separates-from-float-2/3`, `adjoining-float-nested-forced-clearance-002`,
`zero-width-floats-positioning` (the auto-BFC "props up" rule for a negative START margin pushes
it below; Chrome absorbs it at the zero-width float's edge), `floats-wrap-bfc-with-margin-006/007`,
`margin-collapse-162`. The SVG/replaced family, the multicol cases and the cross-lane items listed
under batch 3 stand.

## Batch 3 stop

Eight engine commits on `css21/b3-f` (the ninth is the outside-owned `IntrinsicSizer.cs` edit).
Lane list **22/216** pass (from 0/216): 7/77 official + 15/139 WPT. Every commit was read with
units, both curated gates, the lane list, `F-pass.txt` and `canary.txt`; no pass-list or canary
losses in the final state. Units need the `vendor/test262` and `vendor/html5lib-tests` junctions
to the main checkout (they are gitignored and absent from a fresh worktree).

**What moved:** `margin-bottom-103/104`, four `adjoining-float-*`/negative-clearance cases,
`block-non-replaced-width-001/004`, `block-in-inline-margins-002a/b`, four
`floats-wrap-bfc-with-margin-*`, `margin-right-007` (official+WPT twins where they exist).

**Out of the lane (not fixable here, listed for the integrator's regenerated list):**
- the SVG replaced family (`replaced-intrinsic-001/003/004/005`, `block-replaced-height-007`,
  `inline-block-replaced-height-007/008`, `inline-replaced-height-007`,
  `float-replaced-height-007`, `block-replaced-width-003/004`,
  `inline-block-replaced-width-002/003/004`, `inline-replaced-width-002/003/004`, the ten
  `visudet/replaced-elements-*` cases): SVG images are not decoded (6C's parked root cause) and
  §10.3.2's ratio rules are missing — media layer, integrator scope;
- `floats-clear-multicol-*` (4): CSS Multi-column Layout, outside CSS 2.1;
- judge readings and table/inline/font/positioning cases are in the other lanes' "Handed in"
  notes (J, Tb, T, P, S).


