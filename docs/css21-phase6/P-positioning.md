# Lane P: positioning and viewport (batch 3)

Merges 6.D ([6D-positioning.md](6D-positioning.md)). Branch `css21/b3-p`, worktree `C:\Repos\Lite\.claude\worktrees\b3-p`.
Case list `Lite.Conformance/artifacts/lanes/P.txt` (pass list `P-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 7 (lane FP)

Lanes F and P are folded in batch 7: the notes, commits and readings are in
[F-flow.md, "Batch 7 (lane FP)"](F-flow.md#batch-7-lane-fp). Positioning commits there: `b004bb56`
(§10.6.4 equal negative auto margins, ruling 19) and `91f16a42` (§10.3.7 static position follows the
parent's direction). Still failing on the positioning side: `abspos-024` (bidi, to Bd) and
`inherit-static-offset-003` (cascade, to S).

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-p`, worktree `C:\Repos\Lite\.claude\worktrees\b4-p` (reused). Queue: `P.txt` (65 failing). Route list: `P-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). New on `P.txt`, already diagnosed under your "Handed in" (from F): `display-none-002`, `box-offsets-abs-pos-001`, `box-offsets-rel-pos-001`, `float-root`, `margin-collapse-clear-001/002/003/007/008/009`, `block-in-inline-relpos-002` (`PropagateRelativeOffsets` returns early for a non-static hoisted box), `margin-percentage-inherit-001`.
- **Hit testing and DOM geometry (new to P):** `hit-test-floats-003/005` and `block-in-inline-client-rects-001`, `block-in-inline-hittest-002`, `-hittest-float-002`, `-hittest-margin`, `-hittest-relpos-zindex` (WPT). Lane J found the renders right: `elementFromPoint` over floats returns "error", `getBoundingClientRect` reads 0 for the block-in-inline pieces, and `elementsFromPoint` misses their margins. The hit-test walk should follow the paint order you own; script-side files are edits outside owned files (own commit; the HTML5 track shares them).
- Then: `positioning` (10 WPT), `box-display` (8).

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-p`, worktree `C:\Repos\Lite\.claude\worktrees\b4-p` (reused). Queue: `P.txt` (51 failing). Route list: `P-route.txt` (run it, no new fail). Read "Handed in" first.

- Then: `positioning` (13), `box-display` (6), `abspos` (4) and `abspos-containing-block-initial` (4).

Status at open: 41 of the 51 are already diagnosed and handed to other lanes or to J (see "Remaining"
below); they stay on P.txt because the splitter routes by stem. The P-owned causes left were the
fixed-box paint order, the `display: table` root height, and `absolute-non-replaced-width-028`.

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-p`, worktree `C:\Repos\Lite\.claude\worktrees\b4-p`. Queue: `P.txt` (65 failing). Route list: `P-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- Then: `positioning` (20), `abspos` (7), `box-display` (6).

## Owned files

- Lite/Layout/BoxEngine.Positioned.cs
- Lite/Layout/Viewport.cs
- Lite/Layout/ElementScrollState.cs
- Lite/Drawer.cs: the stacking-context walk (`PaintChildrenSorted`, `CollectStackingItems`,
  `EstablishesStackingContext`, `PaintThroughClippers`) and the scrollbar painters

## Opens with (parked findings)

- Clusters: `positioning` (23), `abspos` (7), `box-display` (6), `visufx` (5), `overflow-applies-to`.
- The viewport scrollbar's own gutter (`background-bg-pos-207`). It changes the initial containing
  block of every tall page, so run the whole canary before and after.
- Vertical scrolling for `max-height`-clamped `auto` boxes.
- `containing-block-017/018`: a large red box is visible. The cause is abs-pos containing-block
  placement, at the inline fragments' padding-edge corners (6M → 6D).
- `outline-layout-002`, `content-177`: Appendix E paint order for outlines and stacked abs-pos boxes.
- `top/left/right/bottom/position-applies-to-005/006/015`: lane Tb owns the table-display variants (6E
  took them). Hand on any that are still on this list.

Status at open (23 November): the viewport gutter and the `max-height` scroll items were already in
this branch (`3de075c2`, `7a30ea2d`; `background-bg-pos-207` is on `V-pass.txt`). `outline-layout-002`
is on V.txt and `content-177` on G.txt. Both were worked here: `outline-layout-002` is fixed
(75d0ad8d) and shows as a gain on V's list; `content-177`'s paint order is right but its ::before is
a positioned box of its own, handed to G. `top/left/right/bottom/position-applies-to-005/006/015`
are not on P.txt.

## Worktree

- `Lite.Conformance/vendor/{acid,html5lib-tests,manifest-venv-3.15,test262,wpt}` were absent from
  `b3-p` (they are git-ignored, so a fresh worktree does not get them). Without them units read
  767/24 and every official case's WPT twin fails with a 404. Junctions to the main checkout's
  directories were created as the sibling worktrees have them. Nothing is written under `vendor/`.
- **Do not use `git stash` in these worktrees.** The stash stack is shared by every worktree of the
  repository. A `git stash push` / `pop` here raced with lane G's at 13:22: lane G popped lane P's
  edit and lane P popped lane G's `Drawer.cs` hunk. Both were restored without loss (see the notice
  in [G-generated.md](G-generated.md)). To read a test against pre-fix code, swap the file from a
  saved copy instead (`artifacts/b3p/units.sh --pre`).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `cross-domain-iframe-paint-order.sub.html` (WPT, on F.txt): the test wants an iframe's CONTENT to paint above a later in-flow block's background while the iframe's own red background stays below it (reference: a lime 30px frame around a green 40x40 centre; Appendix E). Lite's test render is solid lime: the `#negative-margin` box (`margin-top: -100px`) covers the whole 100x100 iframe. `Drawer.PaintIframe` paints the child page in the iframe's own pass, before that box. The child page cannot be checked locally until the cross-origin src is substituted (see J's notes). From lane F (batch 6).
- `content-177` (WPT): two absolutely positioned spans overlap and the later red box paints over
  the green control, against the reference's order (lane G).

- `box-offsets-abs-pos-001`, `box-offsets-rel-pos-001` (official html4 + WPT, from F): the stated
  corner squares are found 10 times where 4 are expected — the absolute/relative corner offsets
  duplicate in the render (or the detector counts the pairs); layout, not flow.
- `display-none-002` (official html4 + WPT, from F): a `display:none; position:fixed` div still
  paints its red background. §9.7: "'display' has the value 'none' ... the element generates no
  box" — the fixed-position pass must skip display:none before the positioned layout.
- `margin-percentage-inherit-001` (official html4 + WPT, from F): the percentages, inherit and
  positions are right; the only pixels are one bottom row of the green rectangle (y=282 vs 281,
  200 px) — a subpixel height/background rounding.
- `float-root` (WPT, from F): `:root { float: right }` — the root float is ignored; the reference
  floats the body right with `margin-top: 0`. §9.5.1 says a UA MAY treat the root float as none;
  the suite asks for the other reading, so the root/body float has to be routed.
- `zero-width-floats-positioning.tentative` (WPT, from F): a BFC with `margin-left: -50px` beside
  a zero-width left float and a 25px right float: ours paints green from the viewport edge
  (border box -50..100) where the reference starts at the body content edge (an 8px strip). The
  border-box position of a float-adjacent BFC with a negative start margin.
- `auto-margins-used-values-with-floats.tentative` (WPT, from F/6C): parked — tentative
  (csswg#9174); needs the band-aware §10.3.3 auto-margin solve (start side against the float
  band, end side against the full containing block).

- From lane V (batch 3), `outline-layout-002` (official + WPT): verified with a semi-transparent
  20px outline — the outline is painted after the span's own text but BEFORE the following inline's
  text, so the red `FAIL` is visible on top of the white outline. CSS 2.1 Appendix E step 10 draws
  outlines last in the stacking context; this needs the deferred outline pass in the Drawer
  stacking walk. (No engine border bug: the outline is present and correctly sized.)
- `margin-collapse-clear-002/003/008/009` (WPT, on F.txt): every box matches the table reference (`--geom`: the bars and boxes share y 34.875 in both documents), but the absolutely positioned marker bars (`position:absolute; top:0/50/100` in a `position:relative` container with a thin border) paint one pixel row LOWER than the reference's in-flow bars; the in-flow boxes paint identically. Abs-pos paint snapping at a fractional y, not flow. (from F)
- `margin-collapse-clear-001/007` (official html4 + WPT, on F.txt): the same 45-pixel difference as `-002` against the shared `margin-collapse-clear-002-ref` (the abs-pos marker bars in the thin-bordered `position: relative` container); the boxes match. (from F, batch 5)
- `block-in-inline-relpos-002` (official html4 + WPT, on F.txt): §9.2.1.1 with §9.4.3 — the relative offset of an inline (`left: 2em`) also moves the block-level boxes it contains, floats included. The `float: right` box that carries its OWN `position: relative; right: 4em` gets only its own offset: it paints at x -9..31 (outside the silver box) where the reference has it at 31..71. `PropagateRelativeOffsets` (`BoxEngine.Normalize.cs`) returns early for a hoisted float whose position is not static, so the inline's offset is dropped; the two offsets have to add (the left float, static, does get the inline's offset and matches). (from F, batch 5)

- `dynamic-top-change-005`, `-005a` (official + WPT): fixed on lane S batch 5 (`3e77ef9c`) - a script-set property now reaches the descendants that declare `inherit` for it (§6.2.1), so `#red { top: inherit }` follows `parent.style.top`. From lane S (batch 5), for your list.

## Edits outside owned files

- Batch 6, dbf915b4: `Lite/Layout/BoxEngine.Normalize.cs` (lane Tb): `HoistFloat` gives the hoisted float
  `PropagateRelativePosition` and `SplitFrom` like a hoisted block, so its own relative offset and the
  inline's add (`RelativeOffset` sums the split-inline chain); `PropagateRelativeOffsets` is gone.
  `Tb-pass.txt` 1860/1860.
- Batch 6, 1dc479c1 and b2fa3677: script side, shared with the HTML5 track (the HTML5 gate was not run,
  per the lane rules): `Lite/Scripting/Dom/JsDocument.cs` (`elementsFromPoint` calls
  `Viewport.HitTest`; `NodeAtPoint` removed), `JsElement.cs` (`getBoundingClientRect` uses
  `Viewport.BorderBoxForClientRects`), `JsStyle.cs` (`cssText` serializes inline declarations only,
  tracking `removeProperty`). Known gap: a `setAttribute('style', …)` after `removeProperty(p)` keeps
  `p` hidden through the cached `JsStyle`.
- Batch 6, 8de56f69: `Lite/Layout/BoxEngine.cs` (no lane): `Layout()` lays a floated root element out
  with `LayoutFloat` in the initial containing block. Every lane's pass list ran.

- Batch 5, ed1e16f9: `Lite/Layout/TableEngine.cs` (lane Tb): the §17.5.3 row stretch subtracts the
  table's border and padding from 'height' only for an HTML `TABLE` (or `box-sizing: border-box`); a
  generic `display: table` box is content-box sized, the same tag rule as the width paths. `Tb-pass.txt`
  1847/1847.
- Batch 4, fb7ca708: `Lite/Layout/BoxEngine.Normalize.cs` (lane Tb): `PropagateRelativePosition` no longer
  copies the inline's offsets onto a hoisted block; it gives a static block the inline's 'position' and
  'z-index' and sets the new `LayoutNode.PositionFromSplitInline` (`Lite/Models/LayoutNode.cs`). Floats keep
  the old offset copy (`PropagateRelativeOffsets`). `Tb-pass.txt` 1823/1823.
- Batch 4, 3b779656, 28021fee, 611ef4ee: `Lite/Layout/BoxEngine.Block.cs` (lane F): the run's "has inline
  content" test reads U+00A0 as content (`IsCssWhiteSpaceOnly`, one line), and the run's block-level
  static-position fix-up became a walk (nested inlines, content edge past floats, rtl line start, an
  inline's non-zero start edge counts as content; helper `InlineStartEdgeIsNonZero`). `F-pass.txt`
  3586/3586.

## Remaining after this batch (65 fail, 3 manual-pending)

_Batch 6: 53 of 65 still fail; the current list with causes is under the 3 December Progress entry. The groups below are the batch-4 reading._

Grouped by cause; the ones handed elsewhere are also in the other lane's notes.

- **Inline containing blocks / block-in-inline static positions (14 lane entries, 8 test stems):**
  `abspos-007`, `abspos-block-level-001`, `abspos-inline-007`,
  `toogle-abspos-on-relpos-inline-child`, `between-float-and-text`,
  `static-inside-inline-002`, `abspos-float-with-inline-container`,
  `zindex-affects-block-in-inline`. The abs box's static position inside a line box, and the
  z-order of a block hoisted out of a positioned inline, are the two shared causes; neither is a
  one-line change.
- **Fixed boxes paint after everything (4):** `left-offset-position-fixed-001`,
  `right-offset-position-fixed-001` (official + WPT). Geometry fixed in 37f4ecc8; the paint pass
  (`PaintFixedNodes`) still runs after the tree walk, contrary to Appendix E step 8 tree order.
- **Percentage/auto-size interactions (8):** `top-115` (percentage 'top' against an auto-height
  containing block must compute to auto), `dynamic-top-change-005/005a/005b` (a relpos inline's
  inherited 'top' and an inline's width/height), `absolute-non-replaced-width-028` (percentage
  height inside an abs scroll container must resolve against the scrollport, not the full box),
  `absolute-non-replaced-max-001`/`-min-001` (percentage children of a min/max-clamped abs box).
- **Spec/reference tension, sent to J:** `absolute-non-replaced-height-013` (negative auto
  margins; see [J-judges.md](J-judges.md)).
- **Serving divergence, sent to J:** `abspos-001`, `abspos-non-replaced-width-margin-000`,
  `abspos-replaced-width-margin-000`.
- **HTML `dir` attribute missing, sent to Bd:** `abspos-024`, `abspos-027`.
- **Judge misread, sent to J:** `viewport-002`, `viewport-003` (matches the quoted needle inside
  the instruction paragraph).
- **Unsupported features, sent to J/6.X:** `absolute-replaced-width-030/031/032` (inline SVG),
  `root-canvas-001` (embedded document in `<object>`).
- **Other lanes:** `containing-block-017/018` (T, official 018 also Bd),
  `abspos-containing-block-initial-004c/d/005b/d` (Tb), `root-box-002` (Tb + G),
  `z-index-020` (F), `content-177` (G), `position-relative-035` and `z-index-abspos-009` (J).
- **Manual-pending (not failures):** `containing-block-031`, `visibility-descendants-001`
  (official + WPT).

## Progress

### 3 December 2026 — commits 27bae73b, dbf915b4, 876235d5, 1dc479c1, b2fa3677, 8de56f69 (batch 6)

Base `67ef22a8`: lane list 0/65 (24 official, 41 WPT).

- **27bae73b — §9.2.4 / §9.7, a `display: none` box is not painted by the fixed pass** (`Drawer.cs`).
  `PaintFixedNodes` walked the whole tree and painted a `display: none; position: fixed` div (and a
  fixed box under a `display: none` ancestor). Moved (2): `display-none-002`, official + WPT.
- **dbf915b4 — §9.2.1.1 / §9.4.3, a float hoisted out of a relative inline adds the inline's shift to
  its own** (lane Tb's `BoxEngine.Normalize.cs`). The hoisted float now gets `SplitFrom` and
  `PropagateRelativePosition` like a hoisted block; `PropagateRelativeOffsets`, which returned early
  for a non-static float, is gone. Moved (2): `block-in-inline-relpos-002`, official + WPT.
- **876235d5 — CSSOM View §5, hit testing in Appendix E paint order** (`Viewport.cs`).
  `Viewport.HitTest` walks the tree as the painter stacks it: negative z-index contexts under in-flow
  blocks, floats over blocks, inline content, positioned boxes by z-order, fixed boxes last; relative
  offsets, 'clip', overflow clips and scroll offsets apply. A block broken out of an inline sits in an
  anonymous wrapper owned by the inline (§9.2.1.1), so its margin area hits the inline, also when the
  block paints at step 2. `Viewport.BorderBoxForClientRects` unions a split inline's non-empty fragments
  (CSSOM View §6).
- **1dc479c1, b2fa3677 — script wiring** (outside owned files, own commits): `elementsFromPoint` uses
  the walk and lists DOM ancestors; `getBoundingClientRect` uses the fragment union; `style.cssText`
  serializes inline declarations only (CSSOM §6.6.1; `-hittest-relpos-zindex` rewrites it).
  Moved (7, WPT): `hit-test-floats-003/005`, `block-in-inline-client-rects-001`,
  `block-in-inline-hittest-002`, `-hittest-float-002`, `-hittest-margin`, `-hittest-relpos-zindex`.
- **8de56f69 — §9.5 / §9.7, a floated root element is a float in the initial containing block**
  (`BoxEngine.cs`, no lane). Moved (1): `float-root` (WPT).
- Readings on 8de56f69 (the hit-testing commits were read together first, with the same lists green):
  units 965/0 (each new test fails on the pre-fix code); css21 51 + 1 expected-fail; wpt 86 + 2
  expected-fail; lane list 0 → 12 pass of 65, 0 losses; `P-pass.txt` 1288/1288; `canary.txt` 963/963;
  `P-route.txt` 78/78 still manual-pending (no new fail). `Drawer.cs`, `BoxEngine.cs` and the
  normalizer are shared, so every lane's pass list ran on 27bae73b, on the hit-testing commits and on
  8de56f69: F 3610, T 2037, Tb 1860, G 1862, Bd 305, S 1216, V 3782, J 370, all passing.
- Not run, per the lane rules: the HTML5 gate (the script-side commits touch files it shares).

Still failing (53), with causes:
- Handed in this batch: `margin-collapse-clear-001/002/003/007/008/009` (12 entries) to Tb — the test
  renders are right, the table references need the UA sheet's `vertical-align: middle` rows (lane F's
  abs-pos snapping reading was wrong); `box-offsets-abs-pos-001`, `box-offsets-rel-pos-001` (4) to J —
  the render is right, the `corners` judge counts the glyph-split squares; `margin-percentage-inherit-001`
  (2) to T — the strut's half-leading below the baseline is missing from a line raised by an image
  (103.39px line box where browsers give 104).
- Unchanged and already handed (batch 3-5 diagnoses stand): `absolute-non-replaced-width-028` (T),
  `overflow-propagation-001b/c` (WebIDL `[PutForwards=cssText]`, script side, needs the HTML5 gate),
  `containing-block-017/018` (T, Bd), `root-box-002` (Tb, G), `z-index-020` (F + T),
  `abspos-float-with-inline-container`, `abspos-inline-007` (T), `abspos-024` (Bd/S, the `dir`
  attribute), `position-relative-035`, `z-index-abspos-009`, `absolute-non-replaced-height-013`,
  `abspos-001`, `abspos-*-width-margin-000`, `viewport-002/003` (J),
  `absolute-replaced-width-030/031/032` and `root-canvas-001` (unsupported: inline SVG, embedded
  documents).

### 27 November 2026 — commits ed1e16f9, 836968f3 (batch 5)

Base `09f649f8`: lane list 0/51 (20 official, 31 WPT).

- **ed1e16f9 — §10.6 / §17.5.3, a `display: table` box's 'height' is its content height** (lane Tb's
  `TableEngine.cs`). The row stretch took every table's 'height' as a border-box size, so the
  bordered `display: table` root of `abspos-containing-block-initial-004c/d, 005b/d` was 80px tall
  inside its 10px border (the reference's box is 100px). The anonymous row/cell borders that the
  batch-3 hand-in to Tb named were already gone at this base; this height was the last cause. Moved
  (8): `abspos-containing-block-initial-004c`, `-004d`, `-005b`, `-005d`, official + WPT.
- **836968f3 — Appendix E step 8, a position:fixed box paints in tree order in the root stacking
  context** (`Drawer.cs`). Fixed boxes painted in a post-pass after the whole tree, so the red fixed
  square of `left/right-offset-position-fixed-001` covered the green absolute square that follows it.
  The root context now collects a fixed box as an atomic stacking item (its z-index layer, or step 8
  tree order for 'z-index: auto') and `PaintFixedItem` paints it under the viewport's own matrix (no
  scroll or relative offset; abs/fixed ancestors' 'clip' still applies). A fixed box under any other
  stacking context, or inside another fixed box, keeps the post-pass: a nested context may sit under
  an overflow clip the fixed box escapes (§11.1.1, clipping-006), and a Skia clip cannot be lifted
  mid-paint. Moved (2): `left-offset-position-fixed-001`, `right-offset-position-fixed-001` (WPT).
- Readings on 836968f3 (ed1e16f9 was read on its own first, with the same results for its lists):
  units 909/0 committed (each new test fails on the pre-fix engine); css21 51 + 1 expected-fail; wpt
  86 + 2 expected-fail; lane list 0 → 10 pass of 51, 0 losses; `P-pass.txt` 1272/1272; `canary.txt`
  963/963; `P-route.txt` 78/78 still manual-pending (no new fail). `Drawer.cs` is shared paint and
  `TableEngine.cs` is Tb's, so every lane's pass list ran on 836968f3: Tb 1847, F 3601, T 2010, G 1847,
  Bd 296, S 1213, V 3782, J 340, all passing.

Still failing (41), with causes; none has a P-owned engine fix left that I could make:
- `absolute-non-replaced-width-028` (WPT): the image's `height: 100%` against the definite height is
  ignored by the intrinsic width measure (`IntrinsicSizer`, lane T); the float and inline-block siblings
  have the same wrong geometry and pass only because they keep no scroll state. Handed to
  [T-text.md](T-text.md). Once T's measure is right, P lays the abs children out against the
  scrollport height.
- `overflow-propagation-001b/c` (WPT): `b.style = "…"` needs WebIDL `[PutForwards=cssText]`
  (`Lite/Scripting`, no lane, needs the HTML5 gate). Still for the integrator.
- Unchanged and already handed (batch 3/4 diagnoses stand): `containing-block-017/018` (T, Bd),
  `root-box-002` (Tb, G), `z-index-020` (F + T), `dynamic-top-change-005/005a` (S),
  `abspos-float-with-inline-container` and `abspos-inline-007` (T), `abspos-024/027` (Bd/S, the `dir`
  attribute), `position-relative-035`, `z-index-abspos-009`, `absolute-non-replaced-height-013`,
  `abspos-001`, `abspos-*-width-margin-000`, `viewport-002/003` (J),
  `absolute-replaced-width-030/031/032` and `root-canvas-001` (unsupported: inline SVG, embedded
  documents).
- The fixed-box post-pass still covers later boxes for a fixed box under a NESTED stacking context
  (e.g. a fixed child of a `z-index: 1` relative box): no listed case needs it yet.

### 26 November 2026 — commits 31095d2a, 3b779656, 28021fee, fd5aaded, 611ef4ee (batch 4)

- **31095d2a — §10.3.7, an rtl abs box with auto offsets shrinks to the space left of its static
  position.** StaticX is the right edge under rtl, but the available width was taken as for ltr.
- **3b779656 — §16.6.1 / §9.4.2, a line of only no-break spaces is inline content** (`Trim()` stripped
  U+00A0; lane F's file).
- **28021fee — §10.3.7 / §10.6.4, block-level abs static positions after nested inline content and
  under rtl** (lane F's file): the fix-up walks into inlines, starts the hypothetical block at the
  content edge (blocks ignore floats, §9.5), and anchors an rtl one before any content at the right edge.
- **fd5aaded — §9.3.2 / §10.5, a percentage top/bottom under an auto-height containing block computes
  to auto.**
- **611ef4ee — §9.4.2, an inline's non-zero start edge comes before a nested abs block** (lane F's file).
- Moved: `abspos-007` official + WPT, `abspos-negative-margin-001`, `between-float-and-text`,
  `abspos-block-level-001`, `top-115`, `static-inside-inline-002`. With the first three commits:
  **14 of 65 pass, 0 losses.**
- Readings on 611ef4ee: units 869/0 (each new test fails on the pre-fix engine); css21 51 + 1
  expected-fail; wpt 86 + 2 expected-fail; lane list 14 pass / 51 fail, 0 losses; `P-pass.txt`
  1258/1258; `canary.txt` 963/963; `P-route.txt` 78/78 still manual-pending (no new fail);
  `F-pass.txt` 3586/3586; `Tb-pass.txt` 1823/1823. No `Drawer.cs` change on this branch, so the
  other lanes' pass lists were not required.

Still failing in this lane, with causes:
- `dynamic-top-change-005`, `-005a` (official + WPT): `top: inherit` not re-resolved after a script
  change (S). 005 went 10000 → 5000 red; its block-in-inline part is fixed.
- `left/right-offset-position-fixed-001` (WPT): fixed boxes still paint after the whole tree
  (`PaintFixedNodes`). Painting them in tree order (Appendix E step 8) means: collect a fixed box as an
  atomic stacking item, paint it through `PaintNodeInner` with the scroll translation undone, past its
  ancestors' overflow clips and relative shifts (keeping an abs/fixed ancestor's 'clip'), with nested
  fixed boxes not compensated twice. `Drawer.cs`, so every lane's pass list; left for a dedicated pass.
- `overflow-propagation-001b/c` (WPT): `b.style = "…"` is ignored. WebIDL `[PutForwards=cssText]`
  is missing: `JsElement.style` is getter-only and `QuickJsInterop` has no PutForwards. With
  `setAttribute("style", …)` the page matches its reference. `Lite/Scripting` belongs to no lane and
  needs the HTML5 gate, so it is for the integrator.
- `absolute-non-replaced-width-028` (WPT): an `overflow: scroll` abs box must lay its content out in
  the scrollport (the 100% image height against 100px minus the bar) and size the image width from
  that (T's `IntrinsicSizer`); plus J's serving divergence.
- `abspos-float-with-inline-container` (WPT): handed to [T-text.md](T-text.md) (no fragment for a
  span holding only a float).
- `abspos-inline-007` (WPT): the test render loses the relative spans' borders and wraps the first
  line where the reference keeps it on one line — a line-layout cause; handed to T.
- Unchanged and already handed: `containing-block-017/018` (T, Bd), `abspos-containing-block-initial-*`
  and `root-box-002` (Tb, G), `z-index-020` (F), `position-relative-035`, `z-index-abspos-009`,
  `absolute-non-replaced-height-013`, `abspos-001`, `abspos-*-width-margin-000`, `viewport-002/003`
  (J), `abspos-024/027` (Bd), `absolute-replaced-width-030/031/032`, `root-canvas-001`
  (unsupported).
- Parked items: the viewport scrollbar gutter landed in batch 3 (`background-bg-pos-207` is on
  `V-pass.txt`); `containing-block-017/018` and `z-index-020` are other lanes' causes (above).

### 26 November 2026 — commits 4a9dc081, f3e72988, fb7ca708 (batch 4)

Setup: the fresh worktree needed the vendor junctions again, and the build needs
`-p:LiteQuickJsPrebuilt=true -p:LiteQuickJsPrebuiltSource=C:\Repos\Lite\Lite.QuickJs\runtimes\win-x64\native\litequickjs.dll`
(no MinGW here). Base readings at `794aaf56`: units 859/0, lane list 0/65.

- **4a9dc081 — §10.7, an abs box's min/max-height clamps the height its children see.** The clamp ran
  after the children's layout, so a percentage child resolved against the unclamped height. Moved:
  `absolute-non-replaced-max-001`, `-min-001` (WPT).
- **f3e72988 — §10.1, an inline holding only an abs child is a containing block at its line point.**
  A relative span with only white space and an abs child records no fragment; the abs box was placed
  from the page origin. Moved: `toogle-abspos-on-relpos-inline-child` (WPT).
- **fb7ca708 — §9.2.1.1, a block broken out of a positioned inline moves, stacks and contains with
  it.** The relative inline chain's offsets now add to the hoisted block's own (`RelativeOffset`),
  a static block takes the inline's 'z-index', and the block's abs descendants take the inline's §10.1
  box built from its pieces' first and last fragments. Moved: `dynamic-top-change-005b` official + WPT,
  `abspos-in-block-in-inline-in-relpos-inline`, `zindex-affects-block-in-inline`.
- Still failing from this cluster: `dynamic-top-change-005` and `-005a` (official + WPT). `top: inherit`
  is stamped once by `StyleResolver.ResolvePendingCssWideKeywords` and is not re-resolved when a
  script changes the parent's 'top'; handed to [S-cascade.md](S-cascade.md).
- Readings, on fb7ca708 (the first two commits were read on the same combined tree): units 864/0 (each
  new test fails on the pre-fix engine); css21 51 + 1 expected-fail; wpt 86 + 2 expected-fail; lane list
  65 → 7 pass, 0 losses; `P-pass.txt` 1258/1258; `canary.txt` 963/963; `P-route.txt` 78/78 still
  manual-pending (no new fail); `Tb-pass.txt` 1823/1823.

### 23 November 2026 — commit 288e6d0d (batch 3)

**288e6d0d — an over-constrained rtl abs box keeps 'right' and ignores 'left'.** §10.3.7 rule 2
(and §10.3.8 for a replaced box): with 'left', 'width' and 'right' all given and no auto margin the
equation is over-constrained, and "the value for 'left' … is ignored if the 'direction' property of
the containing block is 'ltr'; the value for 'right' … is ignored if 'direction' is 'rtl'".
`ResolveAbsoluteBox` always honoured 'left', so the blue images of
`absolute-replaced-width-071/076` sat one 'margin-left' (48px) right of the reference (107..203
instead of 59..155). The `overConstrained` guard now skips the 'left' branch under rtl; the
auto-margin branch above it still solves through the margin, as before.
- Moved (4, 0 losses): `absolute-replaced-width-071` and `-076`, official + WPT twin.
- Readings: units 801/0 (`AbsPosContainingBlockTests.OverConstrainedAbsPos_UnderRtlKeepsRightAndIgnoresLeft`
  fails pre-fix: right edge 74 instead of 176); css21 51 + 1; wpt 86 + 2; lane list 86 —
  18 pass / 65 fail / 3 manual-pending against the batch's base, 4 gains on this commit, 0 losses;
  `P-pass.txt` 1240/1240; `canary.txt` 963/963.

### 23 November 2026 — commit 0a58a229 (batch 3)

**0a58a229 — 'overflow' does not clip a table's row groups and rows.** §11.1.1: the property
"specifies whether content of a block container element is clipped"; §17.4 gives the table itself
the 'overflow'. `PaintNodeInner` derived its clip from the used 'overflow' value alone, so
`tbody, tr { overflow: hidden }` clipped the cell's overflow and the green bar of
`overflow-applies-to-001..004` vanished. `OverflowAppliesTo` now guards the clip and
`HasScrollMechanism`; the table's own clip (`TableEngine.OverflowClipPath`, §11.1.1 erratum
s.11.1.1b) is unchanged.
- Moved (8, 0 losses): `overflow-applies-to-001` (row group), `-002` (header group), `-003`
  (footer group), `-004` (row), each official + WPT.
- Readings: units 799/0 (`LayoutTests.Overflow_DoesNotClipTableRowGroupOrRow` fails pre-fix);
  css21 51 + 1; wpt 86 + 2; lane list 86 — 14 gains, 0 losses; `P-pass.txt` 1240/1240;
  `canary.txt` 963/963; `Tb-pass.txt` 1788/1788.

### 23 November 2026 — commit 37f4ecc8 (batch 3)

**37f4ecc8 — a fixed box's auto offsets take the shifted static position.** §9.3.2/§10.1: 'left'
and 'top' at 'auto' are the static position, but a fixed box's containing block is the viewport,
so a relatively positioned ancestor's §9.4.3 paint-time shift never reaches it.
`ResolveAbsoluteBox` now adds `AncestorRelativeShift` (relative offsets up to the nearest fixed
ancestor, whose box is already in viewport coordinates) to a fixed box's static position.
- Moved 0. `left/right-offset-position-fixed-001` (official + WPT) now resolve exactly onto the
  shifted column (probe: fixed red content 400..500 = green abs box 400..500) but still fail for a
  second cause: every fixed box is painted in a separate post-pass after the tree walk
  (`PaintFixedNodes`), so the red fixed box covers the later green absolute box. Appendix E step 8
  paints both in tree order in the same stacking context. Fixing that means painting fixed boxes
  in-tree at a scroll-compensated viewport anchor — left for the next batch.
- Readings: units 800/0 (`RelativePositioningTests.FixedAutoLeft_TakesTheShiftedStaticPositionOfItsFlowColumn`
  fails pre-fix); css21 51 + 1; wpt 86 + 2; lane list 0 gains, 0 losses; `P-pass.txt` 1240/1240;
  `canary.txt` 963/963.

### 23 November 2026 — commit 8e07c972 (batch 3)

**8e07c972 — a `visibility: hidden` inline paints nothing of its own.** §11.2: the box is invisible
but keeps its layout. `PaintNodeContentBody` suppressed a hidden box, but Appendix E step-5 inline
content is collected and painted through `PaintInlineContent`, past that check — so a hidden
inline's red background and glyphs painted (`visibility-005`, `visibility-applies-to-008`, and the
reference of `position-relative-032`, whose hidden spans drew the text they reserve space for).
`PaintInlineContent` now skips the hidden box's own paint and still visits inline-level
descendants, so a `visibility: visible` descendant paints.
- Moved (6, 0 losses): `visibility-005` official + WPT (10000 red → pass), `visibility-applies-to-008`
  official + WPT (936 red → pass), `position-relative-032` official + WPT (no reference path → pass).
- `visibility-descendants-001` official + WPT: 462 red removed; now manual-pending (its stated
  condition needs native evidence), not a pass.
- Still failing: `position-relative-035` official + WPT — the test's relpos black box paints over
  the following orange line (Appendix E step 8 over step 3), while its reference pushes the line
  below a real 2em margin. The test and its reference disagree; sent to [J-judges.md](J-judges.md).
- Readings: units 798/0 (the new `LayoutTests.VisibilityHidden_InlineContentPaintsNothingButAVisibleDescendantDoes`
  fails pre-fix with 2332 red); css21 51 + 1; wpt 86 + 2; lane list 86 — 6 gains, 0 losses;
  `P-pass.txt` 1240/1240; `canary.txt` 963/963; `V-pass.txt` was 3600 cases 0 failures when machine
  contention forced it to stop (the rest are `ui/outline-color-*` onward; the canary samples them).

### 23 November 2026 — commit 75d0ad8d (batch 3)

**75d0ad8d — outlines paint at the end of their stacking context.** Appendix E step 10 draws "all
outlines" after step 9. `DrawOutline` ran with each box's own decorations, so span1's white outline
painted under span2's red text and an in-flow block's outline under the float and positioned boxes
that follow it. `PaintNodeInner` opens an outline phase for the document root, every stacking
context and every positioned `z-index: auto` box (step 8 paints those as if they made a context);
`PaintOutline` queues the box with the canvas state it was due under and the phase replays the queue
after the content. Seven call sites in `Drawer.cs` go through it; the eighth (`Drawer.Text.cs` 52,
the P/H/LABEL text path, lane T's file) is requested in [T-text.md](T-text.md).
- Moved off this lane's list: `outline-layout-002` official + WPT (on V.txt) fail → pass.
- Still failing: `z-index-020` official + WPT — its paint order is now pixel-right; the rest is
  lane F's float position (float after inline content that does not fit beside the line), handed
  to [F-flow.md](F-flow.md). `content-177` — paint order is right; its ::before is laid out as a
  positioned box because it copies the host's style, handed to [G-generated.md](G-generated.md).
  `z-index-abspos-009` official + WPT — the 216 red pixels are the root's own border ring under the
  z-index:-1 box; no conforming paint order hides it, so it went to [J-judges.md](J-judges.md) for
  a ruling. `abspos-001` + `absolute-non-replaced-width-028` + `abspos-replaced-width-margin-000`
  divergences from the test source (HTML serving of XHTML) are in [J-judges.md](J-judges.md).
- Readings: units 797/0 (the three new `StackingContextTests.Outline_*` tests fail on the pre-fix
  `Drawer.cs`); css21 51 + 1 expected-fail; wpt 86 + 2 expected-fail; lane list 86 — 0 gains,
  0 losses, 1 manual-pending, 3 with less red; `P-pass.txt` 1240/1240; `canary.txt` 963/963;
  `V-pass.txt` 3769/3769; `T-pass.txt` 1982/1982; `F-pass.txt` 3562/3562.

### 23 November 2026 — commit 73f2d95d (batch 3)

**73f2d95d — a split inline's containing block takes its first and last fragments.** §10.1: the
containing block of an abs-pos box whose ancestor is an inline is "the bounding box around the
padding boxes of the first and the last inline boxes generated for that element". `ContainingBlockOf`
took the union of every text fragment under the inline and laid the border outside it, so for an
inline split over lines the corner-anchored boxes landed on the corners of all its lines (60px left
and 209px right of the fragment edges §10.1 names). It now runs from the first line fragment's start
padding edge to the last fragment's end padding edge (start and end under the inline's own
'direction'), between the first fragment's top and the last fragment's bottom.
- Moved: `containing-block-031` (official) — 40000 red pixels → no failure red. It is routed to
  manual-pending ("four distinct green squares" needs recorded evidence), so it is not a pass.
- Still failing, less red: `containing-block-017` (official + WPT) 3775 → 2100; `containing-block-018`
  (WPT) 3900 → 2100; `containing-block-018` (official) unchanged at 3900. The squares now sit where
  §10.1 puts them; the red left is lane T's (an inline fragment with a negative margin is 35px too
  wide) and, for the official 018, lane Bd's (the inline boxes of an rtl line stay left-to-right).
- Handed to other lanes: `containing-block-017/018` + twins and the rtl fragment boxes to
  [T-text.md](T-text.md); the official `containing-block-018` to [Bd-bidi.md](Bd-bidi.md);
  `abspos-containing-block-initial-004c/d/005b/d` + twins (anonymous table wrappers paint a
  `display:table` root's border) to [Tb-tables.md](Tb-tables.md); the stash notice to
  [G-generated.md](G-generated.md).
- Readings: units 794/0 (793 committed tests + one uncommitted local probe; the two new
  `SplitInlineContainingBlock_*` tests fail on the pre-fix code); css21 51 + 1 expected-fail;
  wpt 86 + 2 expected-fail; lane list 86 cases — 0 gains, 0 losses, 1 to manual-pending, 4 with
  less red; `P-pass.txt` 1240/1240; `canary.txt` 963/963.
