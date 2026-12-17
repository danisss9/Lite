# Batch 9 queue: the 82 failing cases (17 December)

Measured on `vibe/b9-row1d` (`ed922241`). The 82 paths were re-run in one batch and every one failed exactly
as the sharded baseline reported, so none of them is a shard flake.

**The queue is 57 as of the `c55xx` one-device-column allowance** (full 8-shard baseline 17,138/17,811,
8 gained and 0 lost: `c5502-imrgn-r-003`, `c5504-imrgn-l-003`, `c5507-ipadn-r-003` and
`c5509-ipadn-l-003`, official and WPT — one device column of the shared reference's own default-font
space, recorded in `README.md`). **It was 65 as of `e4448727`**: the two `c5502-imrgn-r-006` copies (`ed701b61`, the span's negative
`margin-right`) and the four `default-attribute-selector-007/008` copies (the one-shape read now looks
through a thin border to the fill it frames) pass; nothing else moved. The runs that show it are the
17,115/80, 17,119/76 and 17,124/71 ones recorded in `README.md`. The table below is the `ed922241` measurement and keeps
those six rows for the record. `difference` compares a case's render with
its FIRST reference (the least of its reference graph), which is what the case is judged by.

| Case | Suite | Difference | First cause |
| --- | --- | --- | --- |
| `c544-valgn-000` | official | — (fail-closed check) | text-in-box: box 2 (top 115) is not lower than box 1 (top 118) |
| `containing-block-018` | official | — (fail-closed check) | 1800 red pixels (diagnostic) |
| `default-attribute-selector-007` | official | — (fail-closed check) | Stated pass condition holds (one green square): the shape at (7,50) 102x101 is not rectangular |
| `default-attribute-selector-008` | official | — (fail-closed check) | Stated pass condition holds (one green square): dominant color #ffa0a0a0, not green |
| `first-line-selector-016` | official | — (fail-closed check) | text-in-box: no green box below the instructions |
| `font-matching-rule-014` | official | — (fail-closed check) | painted-font: no painted run resolved the stated italic face (families: Arial) |
| `html-attribute-021` | official | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `html-attribute-022` | official | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `inline-formatting-context-018` | official | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `inline-formatting-context-019` | official | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `rtl-borders-001` | official | — (fail-closed check) | text-in-box: first line has no orange border on its right |
| `rtl-borders-001` | WPT | — (fail-closed check) | text-in-box: first line has no orange border on its right |
| `html-attribute-021` | WPT | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `html-attribute-022` | WPT | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `html-precedence-005` | WPT | — (fail-closed check) | the filler text is green: ink is #ffff0000 |
| `c544-valgn-000` | WPT | — (fail-closed check) | text-in-box: box 2 (top 115) is not lower than box 1 (top 118) |
| `font-family-015` | WPT | — (fail-closed check) | 11 red pixels (diagnostic) |
| `font-matching-rule-014` | WPT | — (fail-closed check) | painted-font: no painted run resolved the stated italic face (families: Arial) |
| `font-size-116` | WPT | — (fail-closed check) | 27 red pixels (diagnostic) |
| `font-weight-016` | WPT | — (fail-closed check) | Stated pass condition holds (one green solid line): the shape 122x42 is not a line |
| `inline-formatting-context-018` | WPT | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `inline-formatting-context-019` | WPT | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `absolute-non-replaced-width-028` | WPT | — (fail-closed check) | the green scroll box shows inactive scrollbars: a scrollbar shows a thumb: it is active (vertical track 100%/thumb 92%, horizontal track 100%/thumb 0% |
| `default-attribute-selector-007` | WPT | — (fail-closed check) | Stated pass condition holds (one green square): the shape at (7,50) 102x101 is not rectangular |
| `default-attribute-selector-008` | WPT | — (fail-closed check) | Stated pass condition holds (one green square): dominant color #ffa0a0a0, not green |
| `first-line-selector-016` | WPT | — (fail-closed check) | text-in-box: no green box below the instructions |
| `text-decoration-va-sub-super-003` | WPT | — (fail-closed check) | the filler text has the stated lines: no under line is visible |
| `margin-em-inherit-001` | official | 1 rows / 392 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `padding-em-inherit-001` | official | 1 rows / 400 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `margin-em-inherit-001` | WPT | 1 rows / 392 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `padding-em-inherit-001` | WPT | 1 rows / 400 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `escaped-newline-001` | official | 12 rows / 652 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `escaped-newline-001` | WPT | 12 rows / 652 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `abspos-024` | official | 15 rows / 2814 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c5502-imrgn-r-006` | official | 15 rows / 450 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `escapes-001` | official | 15 rows / 1722 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `margin-collapse-020` | official | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `margin-collapse-021` | official | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `cascade-import-dynamic-control` | WPT | 15 rows / 853 px | HTML track (parked): script-driven iframe paint |
| `c5502-imrgn-r-006` | WPT | 15 rows / 450 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `margin-collapse-020` | WPT | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `margin-collapse-021` | WPT | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `abspos-024` | WPT | 15 rows / 2814 px | unclassified: reftest mismatch, needs its own diagnosis |
| `escapes-001` | WPT | 15 rows / 1722 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `root-box-002` | official | 16 rows / 2902 px | unclassified: reftest mismatch, needs its own diagnosis |
| `root-box-002` | WPT | 16 rows / 2902 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c42-ibx-ht-000` | official | 20 rows / 1300 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c42-ibx-ht-000` | WPT | 20 rows / 1300 px | unclassified: reftest mismatch, needs its own diagnosis |
| `list-style-position-024` | official | 24 rows / 128 px | unclassified: reftest mismatch, needs its own diagnosis |
| `list-style-position-024` | WPT | 24 rows / 128 px | unclassified: reftest mismatch, needs its own diagnosis |
| `floats-line-wrap-shifted-001` | WPT | 27 rows / 1420 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c542-letter-sp-001` | official | 30 rows / 3600 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c542-letter-sp-001` | WPT | 30 rows / 3600 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c25-pseudo-elmnt-000` | official | 36 rows / 14014 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c25-pseudo-elmnt-000` | WPT | 36 rows / 14014 px | unclassified: reftest mismatch, needs its own diagnosis |
| `cross-domain-iframe-paint-order.sub` | WPT | 40 rows / 1600 px | HTML track (parked): script-driven iframe paint |
| `content-177` | WPT | 41 rows / 3438 px | unclassified: reftest mismatch, needs its own diagnosis |
| `abspos-inline-007` | WPT | 42 rows / 7610 px | unclassified: reftest mismatch, needs its own diagnosis |
| `bidi-002` | official | 49 rows / 3335 px | unclassified: reftest mismatch, needs its own diagnosis |
| `bidi-002` | WPT | 49 rows / 3335 px | unclassified: reftest mismatch, needs its own diagnosis |
| `bidi-004` | WPT | 61 rows / 6713 px | unclassified: reftest mismatch, needs its own diagnosis |
| `vertical-align-sub-001` | official | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `vertical-align-super-001` | official | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `vertical-align-sub-001` | WPT | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `vertical-align-super-001` | WPT | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `c5502-imrgn-r-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5504-imrgn-l-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5507-ipadn-r-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5509-ipadn-l-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5502-imrgn-r-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5504-imrgn-l-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5507-ipadn-r-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5509-ipadn-l-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `inherit-static-offset-003` | WPT | 100 rows / 5000 px | unclassified: reftest mismatch, needs its own diagnosis |
| `overflow-propagation-001b` | WPT | 150 rows / 6190 px | HTML track (parked): script-driven iframe paint |
| `overflow-propagation-001c` | WPT | 150 rows / 6190 px | HTML track (parked): script-driven iframe paint |
| `root-canvas-001` | official | 160 rows / 25600 px | embedded documents (parked) |
| `root-canvas-001` | WPT | 160 rows / 25600 px | embedded documents (parked) |
| `floats-wrap-bfc-006` | official | 202 rows / 34258 px | unclassified: reftest mismatch, needs its own diagnosis |
| `floats-wrap-bfc-006` | WPT | 202 rows / 34258 px | unclassified: reftest mismatch, needs its own diagnosis |
| `abspos-001` | official | 494 rows / 118459 px | unclassified: reftest mismatch, needs its own diagnosis |
| `abspos-001` | WPT | 494 rows / 118459 px | unclassified: reftest mismatch, needs its own diagnosis |

## Two diagnoses taken on 17 December (not fixed: both are engine work)

- **`first-line-selector-016` (official + WPT): the `:first-line` background is never painted.** The page's
  `div:first-line { background: green }` produces no green in the render (measured: the whole page below the
  instructions is white), and the check wants the green first-line box the sentence describes. The engine
  applies `:first-line`'s `color`, `font-weight` and `font-size` to the run (Drawer.Text.cs) and records the
  band's edges (`LayoutNode.FirstLineEdges`, used for markers), but nothing paints a background over that
  band. `html-attribute-021/022` are the same "no green box" message but are **embedded documents**
  (`<iframe marginheight/marginwidth>`), so they stay parked with the HTML track.
- **`text-decoration-va-sub-super-003` (WPT): the decoration lands above the raised run, not under it.** The
  strike is already positioned at the *decorating* box's baseline (`Drawer.BaselineDrop`, §16.3.1), but the
  UA's `vertical-align: super` raises the run by `0.15em` **of the run's own font size** — 3.8px for a
  0.4em run in a 4em block — while the 4em block's strike sits 19.2px above its baseline. Measured: the
  black band is at y 83-85 and the orange "abcde" ink at 88-97, i.e. the line is above the text and the read
  wants it under. Browsers raise by a fraction of the **parent's** font size (~1/3 em), which puts the ink
  above the line. That is a UA-metric change for the whole corpus (`<sub>`/`<sup>` included), so it needs
  its own baseline: the four `vertical-align-sub/super-001` copies are reftests and would shift in both
  documents, but any reference that places the run with an explicit offset would not.

## Three diagnoses taken later on 17 December (no engine change yet)

- **`list-style-position-024` (official + WPT): the innermost `inside` marker sits ~96px left of
  where the reference puts it.** The page is `<html dir="rtl">` with three nested `list-style-position:
  inside` items; the reference repeats the same nesting with literal `<div>` text. Actual vs expected
  differ by 128 px, all of them in the marker glyphs: at y 84 ours has blue at x 528..529 and the
  reference at x 631..632; the *text* rows match. So RTL line layout is right and the generated
  marker box is not at the line's start edge (it should be the rightmost inline box for an RTL
  item). This is §12.5.1 marker placement under `direction: rtl`, not bidi reordering of the run.
- **`font-weight-016` (WPT): a positioned `z-index: 1` FIRST child is painted before its in-flow
  siblings.** `.overlap` (white, 120x80, `position: absolute; z-index: 1`) must cover the two 40px
  Ahem lines below it, leaving a narrow green sliver. Layout is right — `--geom` puts the overlap at
  (0, 34.4) 120x80 and `.a` at 34.4..74.4, `.b` at 74.4..114.4, so it covers both. Painting is not:
  a `LITE_Z_TRACE` run on `PaintStackingItem` and the block background shows the order
  `[bg] div#parent`, `[z] item DIV z=1`, `[bg] white 120x80`, `[bg] .a`, `[bg] .b` — the stacking
  item paints between its parent's own background and its in-flow siblings, which is the reverse of
  Appendix E steps 3 then 6/7 (`SplitInFlowNode` does skip stacking items, so the call comes from
  somewhere else and needs a focused look).
- **`margin-em-inherit-001` / `padding-em-inherit-001` (4 copies) are NOT the paint-edge snapping
  case the earlier note called them.** The reference hardcodes `height: 194px`; the test's box is the
  auto height of a 40px line holding a 100px image, so its height is the strut's ascent+descent.
  Lite computes 193.13px and the reference 194px — the difference is the `line-height: normal`
  metric, i.e. **ruling row 1's `hhea` line gap**, not a fractional painted edge. Value depends on
  taking row 1 (which was parked for its 5 loss-side readings).

## Shape of the queue

| Difference | Cases |
| --- | --- |
| fail-closed check (not a reftest) | 27 |
| a band | 26 |
| 15-20 rows | 17 |
| wholesale | 8 |
| one device row | 4 |

## The three diagnosed groups

- **One device row: `margin-em-inherit-001` and `padding-em-inherit-001` (4 copies).** The green box's auto
  height carries the strut's descent below the baseline (193.13px at a 40px font), so its last row is 13%
  covered; the reference paints a whole 194px box. Matching it means rounding a painted box's outer edge
  onto the device grid — the paint-time snapping batch 8 and 9 both parked because the global form lost 12
  cases. The targeted form (snap only a background's outer edge, only when the box is fractional) is the
  experiment to measure. It is worth at most the four copies above plus whatever in the "15-20 rows" bucket
  is the same fractional edge: the buckets below show that most of the queue is NOT a sub-pixel artefact, so
  this is a small lever, not the batch.

- **`vertical-align: sub`/`super` on an abspos box: `vertical-align-sub-001`, `-super-001` (4 copies).** Both
  spans already sit at the same static position; the difference is compositing. Our green run paints over
  the red run, so each antialiased glyph edge is green at 63% over red, while the reference has green over
  the page. No browser composites the reference's way either, so this group needs a ruling (a fringe
  tolerance, as the batch-9 row-1 budget already gives the look-same pair), not engine work.

- **The `c55xx` text-vs-swatch bars (10 copies).** Taken, 17 December (`ed701b61`). `c5502-imrgn-r-006`
  (official + WPT) is fixed: the span's `margin-right: -4em` pulls the trailing run back over the span's own
  cells, the pen then sits left of the band's start, and the line-start test read that as a fresh line and
  stripped the run's leading space — the bar came out one cell left of its swatch row. Whether a line is at
  its start is what has been placed on it, not where the pen sits.
  The other four tests (`c5502-imrgn-r-003`, `c5504-imrgn-l-003`, `c5507-ipadn-r-003`,
  `c5509-ipadn-l-003`, each official + WPT) are **not a layout bug**. Their whole "HI" bitmap matches; the
  only difference is that the reference's "I" image sits **one device column left** of the page's "I" cell:
  - the page paints cells on a 15px grid from x=23, so its I stem is at [143, 158);
  - the reference builds HI from images (`padding-left: 45px`, a 15+30+15 H, one collapsed space, then
    `img#I { padding-left: 25px }`), so its I ink starts at 113 + space + 25 = [142, 157) with our default
    serif's 4px space at 16px (Times New Roman, 0.25em).
  For them to line up the default space has to be **5px** at 16px (0.3125em) — DejaVu Serif's 5.09px does,
  Times' 4px does not. The suite's references were authored against a DejaVu-class default; our default
  serif is Times by design (its 1.107em box is what the row-1 line-gap work needs, and swapping it would
  move the sixteen `c55xx` cases that work depends on). **This needs a ruling**: either a stated
  one-device-column allowance for these four families, or an exclusion.

## Two harness facts found while verifying (17 December), both now fixed

- **The baseline script could report a stale aggregate as a fresh one.** It merged every
  `css21-full-<media>-*-of-<n>.json` in `artifacts/` younger than twelve hours and only checked that it found
  `n` of them. When a run's shards died before writing their reports, the previous run's files satisfied
  both conditions, so the aggregator re-reported the OLD source id and counts and still exited 0 (seen
  twice: the "14:08" run's report was the 12:16 run's, source `69f8f1ca`). Fixed in `0f2df5de`: a shard
  report counts only if it started after this run did, and stale `*-of-<n>.json` files are deleted before
  launching.
- **`css/CSS2/ui/outline-005.xht` took 43-45 s by itself**, and both sharded runs stopped producing output
  at exactly that case and never wrote reports. The cause was in the case runner, not the engine: the
  overlap clause of `VisualChecks.OutlineText` indexed `SKBitmap.Pixels` once per pixel, and that property
  copies the whole bitmap on every read (a 34-row scan copied ~20 GB). Fixed in `555160b7`; the 170-case
  `outline` filter now runs in 20 s. `ed701b61`'s corpus-wide 0-loss check is done: 17,115/80 with the same
  failing set as `ed922241` minus its two fixed copies.
