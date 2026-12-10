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
  (R1's hook pattern). `Lite.Tests/Css21CoverageTests.cs`: one line registers `VisualChecks.VisualKinds`.

## Check kinds (all templates mark `routeQueue`, orders 1600–1680)

| Kind | Reading |
| --- | --- |
| `subject-box` | the one stated box, optionally with its list-item marker (§12.5): exactly one small compact shape wholly left of the rest, centre beside / above / below the box per `side`. Subject variants: `box` (one rectangular component in the stated colour(s); `filled` ≥97% colour, `hollow` none in the central half; `square` ±2px; `narrow` < ¾ page), `ring` (the `border-ring` judge: dashed/dotted/uniform), `nested` (exactly N same-colour rings, each inside the last). Rings and bevels touching the page's left edge are unsupported (unreadable side). |
| `bevel` | §8.5.3 inset/outset (one band per side, top/left darker/lighter than bottom/right) and groove/ridge (two bands per side, outer/inner ordered); `count: 2` + `identical`: equal thickness and colours. §17.6.2's collapsed inset=ridge / outset=groove gives the inset-002/outset-002 readings. |
| `lines-thicker` | exactly N horizontal lines stacked, each strictly thicker. |
| `edge-aligned` | ≥2 stacked colour-A bands whose outer edges sit on one colour-B box's top/bottom (±1px). |
| widened `solid-line` | `dimension`, `mode` thin (≤2px) / thick (≥4px), `span` wide (≥400px). |
| widened `line-style` | `count` rows, each read alone. |
| widened `line-marker` | `dimension` orientation. |

Templates also map onto existing kinds: `box-count` ("two solid green boxes"), `border-sides`
("a box with … borders" without "below"), `one-shape` ("there must be a green box below").

## Progress

### Commit: route kinds and templates (first batch)

`R3.txt` (regenerated pass conditions, not committed): **73 pass, 13 fail, 16 unsupported, 92 manual-pending**
(was 0 pass / 182 manual-pending / 12 unsupported).

- **Pass (73):** border-applies-to-008/010, border-*-applies-to-010 (line + marker, 11 WPT), border-bottom/top-width-
  applies-to-008/010, border-color-applies-to-010, border-style-applies-to-010/013/014, border-width-applies-to-010,
  border-*-width-014/036/047/092/093/094, border-style-001..009, border-style-inset/outset-001/002 (both copies),
  border-top-016/017, border-width-comparison-001, double-border-width-001, clip-inherit-001, outline-style-002/003,
  outline-color-176, background-repeat-applies-to-010 (official and WPT copies where present).
- **Fail (13), handed in below.**
- **Unsupported:** outline-style-010 ×2 (outline painted past the left page edge), outline-width-039/040/061/062 ×2
  (content past the viewport), outline-width-applies-to-008 ×2 was a pass in the first run and must be re-read
  after the left-edge guard was narrowed to rings/bevels; the 4 same-color cases (unchanged).

Readings:
- units for R3 kinds 8/8 (`Css21VisualRouteChecksTests`, each with deliberately broken renders);
- full units, gates, `R3-pass.txt` and `canary.txt`: **run started, result not yet recorded** (log
  `verify1.log` in the session scratchpad) — the integrator must re-run them before merging;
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

Backgrounds: `background-006a`, `-attachment-applies-to-008/010`, `-body-002`, `-cover-002/003/004`,
`-html-body-001`, `-image-applies-to-008`, `-image-cover-003`, `-position-202/203`, `-position-applies-to-003a/010`,
`-root-003/014`, `-transparency-001`, `-bg-pos-205`, xml `background-18/20`. Outline: `outline-003`, `-016/017/018`,
`-019` (the existing `outline-around` reading needs a `routeQueue` rule), `-color-174`, `-layout-004`, `-overlap-001`,
`-width-095`, `-no-relayout-001`. Plans for each are in the session notes. Most map to `subject-box` variants
using the layout tree (`bordered`, `nested-fill`, `element-fill`, `stack`, `corner`).
