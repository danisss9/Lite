# Lane R3: borders, outline, backgrounds and effects route queue (batch 7, wave 2)

Branch `css21/b7-r3`, worktree `.claude/worktrees/b4-p`, base `ff765717`. No engine changes.
Queue: `R3.txt`, 194 cases (84 official, 110 WPT). Regression list: `R3-pass.txt` (3,900).

## Owned files

- `Lite.Conformance/Css21/VisualChecks.Visual.cs`
- `scripts/css21_pass_conditions/visual.py`
- `Lite.Tests/Css21VisualRouteChecksTests.cs` (new; unit tests of R3's kinds)
- `docs/css21-phase6/R3-visual.md` (this file)

## Edits outside owned files (own commit)

- `VisualChecks.Core.cs`: one dispatch line, `_ when VisualKinds.Contains(check.Kind) => VisualRouteCheck(...)`
  (R1's hook pattern). Batch 2 passes the layout root through the same line (`VisualRouteCheck(check, bitmap, root, top)`).
- `Lite.Tests/Css21CoverageTests.cs` (batch 2): `WptRunner_ManualPendingRouteRunsTheOracleButCannotPass` used
  outline-019 as its sample manual-pending case; batch 2 reads outline-019, so the sample is now
  `outline-no-relayout-001.xht` (R3's own queue; it needs a click and stays manual-pending). `Lite.Tests/Css21CoverageTests.cs`: one line registers `VisualChecks.VisualKinds`.

## Check kinds (all templates mark `routeQueue`, orders 1600–1750)

| Kind | Reading |
| --- | --- |
| `subject-box` | the one stated box, optionally with its list-item marker (§12.5): exactly one small compact shape wholly left of the rest, centre beside / above / below the box per `side`. Subject variants: `box` (one rectangular component in the stated colour(s); `filled` ≥97% colour, `hollow` none in the central half; `square` ±2px; `narrow` < ¾ page), `ring` (the `border-ring` judge: dashed/dotted/uniform), `nested` (exactly N same-colour rings, each inside the last). Rings and bevels touching the page's left edge are unsupported (unreadable side). |
| `subject-box` element variants (batch 2) | read at the layout element the sentence names, colours from the pixels. `bordered`: the Filler Text element's border bands are solid `colorA` (≥95%), or dotted: dots plus `color` gaps, no canvas white (§14.2: the background extends under the border); padding area ≥60% `color`. `nested-fill`: outer element's border bands ≥95% outer colour, its padding area around the inner element ≥4px and ≥97% middle colour on every side, inner element ≥60% inner colour (`wide`: outer width ≥ 2× height). `text-within`: no canvas white within 3px of the instruction paragraph's ink. `page-box`: one `colorA` box (fills ≥60% of its bounding box, ≤3% page colour inside, not touching the page edge), the rest of the canvas ≥99.5% `color`; `mode: text`: the instruction ink inside the box. |
| `subject-box` `stack` / `word-in-box` / `small` | `stack`: exactly two shapes, `colors[0]` directly on `colors[1]` (touching, same left/right ±2px) and shorter. `word-in-box`: one filled `color` rectangle whose `colorA` pixels span ≥½ its width and ≥¼ its height, every other pixel the fill or a fill/ink blend, no `colorA` outside (letters touch, so the glyph count is not read; the glyphs are the image's content). `edge: small`: at most 48px a side. |
| `outline-pair` (batch 2) | outline-016/017/018 (`outline: inherit`): the innermost Filler Text element and its outermost ancestor each have an outline starting at the border edge (gap ≤1px) on all four sides, in the stated colour (and style); all eight sides share thickness (±1px), style class (solid ≥90% coverage, dotted/dashed 15–80%) and colour; no red anywhere. An outline run reaching the bitmap edge is unsupported. |
| `outline-overlap` (batch 2) | outline-overlap-001 (§18.4: outlines take no space): the outline's top lies above the bottom of the Filler Text run's line box, and in ≥10 columns the glyph ink runs straight into the outline (the covered glyph rows are hidden under it). |
| `bevel` | §8.5.3 inset/outset (one band per side, top/left darker/lighter than bottom/right) and groove/ridge (two bands per side, outer/inner ordered); `count: 2` + `identical`: equal thickness and colours. §17.6.2's collapsed inset=ridge / outset=groove gives the inset-002/outset-002 readings. |
| `lines-thicker` | exactly N horizontal lines stacked, each strictly thicker. |
| `edge-aligned` | ≥2 stacked colour-A bands whose outer edges sit on one colour-B box's top/bottom (±1px). |
| widened `solid-line` | `dimension`, `mode` thin (≤2px) / thick (≥4px), `span` wide (≥400px). |
| widened `line-style` | `count` rows, each read alone. |
| widened `line-marker` | `dimension` orientation. |

Batch 2 also maps "the background of the "Filler Text" below is orange" onto `text-on-background`
and outline-019 onto `outline-around` (outline-020's reading without the resize).

Templates also map onto existing kinds: `box-count` ("two solid green boxes"), `border-sides`
("a box with … borders" without "below"), `one-shape` ("there must be a green box below").

## Progress

### Commit: backgrounds and outline-text readings (batch 2)

`R3.txt`: **103 pass, 13 fail, 18 unsupported, 60 manual-pending** (batch 1: 75 / 13 / 14 / 92).

- **New passes (28):** background-body-002, background-cover-002/003/004, background-html-body-001,
  background-image-cover-003, background-root-003, background-transparency-001, outline-016, outline-019,
  outline-overlap-001, background-attachment-applies-to-008/010 (official and WPT copies each); WPT only:
  background-006a, background-position-applies-to-003a.
- **New unsupported (4):** outline-017/018 ×2: the parent's 10px/15px outline is cut off at the page's left edge
  (the box sits at the 8px body margin), so the outline pair cannot be compared on that side.
- Outside `R3.txt`, the new templates attach to 13 official cases on the R3/V pass lists
  (background-attachment-applies-to-001..007/009/012..015, background-root-002); their twin reftests still decide
  them, and all 13 pass.
- `word-in-box` (background-006a) does not count letters: the image's adjacent glyphs touch, and antialiased edges
  join the glyphs to the box in a connected-component read, so the reading is per pixel (ink extent, fill/ink blends
  only, no ink outside). The word's identity is the image's content; the engine's obligation is the colour and the
  image over it.

Readings (batch 2):
- units 1,075/1,075 (R3 kinds 13/13, each with deliberately broken renders);
- curated gates css21 52/0, wpt 86 + 2 expected-fail;
- the 45 newly checked cases: 41 pass, 4 unsupported (outline-017/018), 0 fail;
- `R3-pass.txt` 3,900/3,900, `canary.txt` 960/960: no loss;
- calibration corpus: one sentence hits a batch-2 template (`background-attachment-applies-to-014`, truth pass,
  decided by its twin); no known-fail or broken render carries a batch-2 sentence;
- negative control: none of the 45 newly checked cases is on an engine lane's failing list.

### Commit: route kinds and templates (first batch)

`R3.txt` (regenerated pass conditions, not committed): **75 pass, 13 fail, 14 unsupported, 92 manual-pending**
(was 0 pass / 182 manual-pending / 12 unsupported).

- **Pass (73):** border-applies-to-008/010, border-*-applies-to-010 (line + marker, 11 WPT), border-bottom/top-width-
  applies-to-008/010, border-color-applies-to-010, border-style-applies-to-010/013/014, border-width-applies-to-010,
  border-*-width-014/036/047/092/093/094, border-style-001..009, border-style-inset/outset-001/002 (both copies),
  border-top-016/017, border-width-comparison-001, double-border-width-001, clip-inherit-001, outline-style-002/003,
  outline-color-176, outline-width-applies-to-008 (both), background-repeat-applies-to-010 (official and WPT copies
  where present).
- **Fail (13), handed in below.**
- **Unsupported (14):** outline-style-010 ×2 (outline painted past the left page edge), outline-width-039/040/061/062
  ×2 (content past the viewport), and the 4 same-color cases (unchanged, handed to J).

Readings:
- units for R3 kinds 8/8 (`Css21VisualRouteChecksTests`, each with deliberately broken renders);
- units 1,070/1,070; curated gates css21 52/0, wpt 86 + 2 expected-fail;
- `R3-pass.txt` 3,900/3,900 (2,366 official, 1,534 WPT), `canary.txt` 960/960: no loss;
- cross-family: 61 cases outside R3 gain a check (JSON diff). Run: 55 pass, 4 fail. Every case on a pass list
  (R3/V/F/FP/P/R4/T/R2-pass) still passes; `replaced-intrinsic-004/005` (F's failing list) still fail on their
  twin; `table-valign-001` ×2 (R1's queue) now **fail** honestly (handed to TbG). Newly passing route cases of
  other lanes: `cascade-008` ×2, `numbers-units-002` ×2, `positive-integer-001`, `double-border-width-001`
  official (R5); `block-non-replaced-width-008` ×2, `min-height-014`, `min-height-applies-to-010` (R4);
  `clip-rect-001` ×2. R4/R5: expect these sentences already decided.
- calibration corpus: 6 sentences hit the new templates, all known-fail via twin or red scan
  (`border-001`, `border-applies-to-004`, `replaced-intrinsic-004/005`, `table-valign-001` ×2). The table-valign
  render fails the check (red, non-rectangular); the other four renders satisfy their weaker sentence
  ("a hollow box", "a green box") and fail only the twin pixel match, which still decides them. No broken
  render in the corpus carries an R3 template sentence.
- negative control: no case on an engine lane's batch-7 failing list passes on an R3 check.

## Handed in

V's files have no lane this batch (Drawer border/outline painting):
- `outline-applies-to-010`, `outline-color-applies-to-010`, `outline-style-applies-to-010`,
  `outline-width-applies-to-010` (×2 each): no outline paints on a `display: list-item` box (§18.4: outlines apply
  to all elements); only the marker renders.
- `outline-style-005` ×2: a `double` outline paints solid (one 3px ring). Also, a double border's bands cross
  at the corners, so the two rings join.
- `outline-style-hidden-001` ×2: `outline-style: hidden` is not a legal value (§18.4), so the earlier `solid`
  must stand; Lite paints no outline (the parser accepts `hidden`; S/cascade).
- `border-style-010`: groove with `border-radius` paints solid black (no bands).
- TbG: `table-valign-001` ×2: the blue tables do not form one rectangle (one table is 118px tall, not 100px).

## Exclusion proposals (residue)

- `border-color-applies-to-008`: "a hollow green square" for an inline "Filler Text" box; every conforming render
  is a 76x24 rectangle. Tried: `subject-box` hollow square. The template is excluded for this sentence.
- `outline-style-010` ×2: the 15px dotted outline extends past the page's left edge; the clipped side cannot be
  read as dotted. Tried: `border-ring`, `subject-box` ring.
- `outline-width-039/040/061/062` ×2: the outlines (2in/5cm) extend past the 800x600 viewport. Tried: `same-dimension`.
- `outline-017`, `outline-018` ×2: the parent's outline (10px / 15px) extends past the page's left edge, so its left
  side cannot be compared with the child's. Tried: `outline-pair` (unsupported, honestly).
- `outline-003` ×2: the 15px outline around a full-width box extends past both page edges. Not templated.
- `background-position-201` ×2: an animation (time-varying motion).
- `ltr-borders-001`: compares with a reference image "at any scale".

## Handed to J (ledger / core)

- Stale entries with no sentence where the vendored page states one: `outline-color-001/002`,
  `border-bottom-color-057` ("the boxes below are the same color").
- Prose outside `<p>` that `pass_sentence` does not read: `background-table-001..003` ×2 ("This text should have
  a green background"), `background-color-176` ×2 ("1 (and only 1) wide orange rectangle"),
  `background-attachment-004..008` ×2 (interactive scroll prose), `background-alpha-001..005` ×2,
  `background-iframes-001` ×2.
- Same-color sentences without a `#test/#reference` pair (`border-color-shorthand-001`, `outline-layout-005` ×2,
  `background-color-139`): the driver attaches checks only for visual/compound-no-red, and `RunSelfTest`
  requires the pair. `subject-box`/`border-ring` uniform could read the first three.

## Remaining queue (not worked yet)

Backgrounds: `background-position-202/203` (a ring around each fuchsia diamond), `-position-applies-to-010`
(corner + marker), `-image-applies-to-008` (official "a box below" is an older non-route `one-shape`
match; WPT "a short black stripe"), `-root-014/014a` (window resize), `-bg-pos-205` (scroll to the corner),
xml `background-18/20`. Outline: `outline-color-174` / `outline-width-095` (`invert`: "yellow or black"),
`outline-layout-004` (non-rectangular outline around wrapped text), `outline-no-relayout-001` (needs a click:
InteractionSpec route). The J hand-offs and residue above stay as listed.
