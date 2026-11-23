# Lane J: judges and evidence (no engine changes) (batch 3)

Merges 6.M ([6M-judges.md](6M-judges.md)) and 6.X ([6X-evidence.md](6X-evidence.md)). Branch `css21/b3-j`, worktree `C:\Repos\Lite\.claude\worktrees\b3-j`.
Case list `Lite.Conformance/artifacts/lanes/J.txt` (pass list `J-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite.Conformance/Css21/VisualChecks.cs
- Lite.Conformance/Wpt/WptVisualPage.cs
- Lite.Conformance/Css21/SelfTestOracle.cs
- Lite.Conformance/Css21/AnimatedImageCheck.cs
- scripts/gen_css21_pass_conditions.py
- Lite.Conformance/Css21/css21-pass-conditions.json and css21-pass-condition-reviews.json (sole writer)
- Lite.Conformance/Css21/css21-applicability.json (sole writer, and only after the user rules)
- Lite.Conformance/Css21/OfficialCatalog.cs, scripts/restore-css21-*.py, the suite lock and catalog

## Opens with (parked findings)

Your list holds the failing cases whose render matches the sentence but whose check misreads it.
The splitter routes them here by name (`JUDGE_NAMES` in `scripts/split-css21-lanes.py`). The
diagnoses are in [6M-judges.md](6M-judges.md) under "Handed in". By the kind of judge fix:

- **Segmentation:**
  - touching same-colour 1px bars (`border-spacing-*`);
  - groove/ridge shades split in two;
  - nested dashed boxes, and parallel dashed lines merged into one;
  - dropped 1px/1pt lines (`*-width-092/014`);
  - the 50x8 line (`*-width-047`);
  - the `-applies-to-010` bullets beside borders;
  - 1px-tall `double` sub-lines.
- **Shape tests:**
  - the round-dot disc (`list-style-type-001` family): test corner emptiness instead;
  - `GradientLighter`'s hue band (`table-visual-layout-007/008`).
- **Container walks:**
  - `AlignCenter`'s parent walk (`text-align-bidi-002..004`);
  - `text-align-applies-to-007/012/013/015`. **Wait for lane Tb's table-width fix**: a judge-only
    change flips 12 passing siblings.
- **Text reads:**
  - two-line `PaintedOrder` (`direction-unicode-bidi-026..028`);
  - `painted-only` case and quote tokens (`content-142`, `quotes-applies-to-005/006`);
  - the needles of `content-008`, `content-counters-003` and `list-style-type-017`;
  - `hanging-indent` (`list-style-position-020/022`);
  - `text-band` needle targets (`c5518`/`c5520`);
  - the white caption (`table-height-algorithm-031/032`);
  - `outline-style-applies-to-008`;
  - `clipping-017`'s side-by-side bands;
  - `c5525-fltmult-000`, which needs `redScan: false` plus a two-region comparison.
- **Character category:** `first-letter-punctuation-184`. U+166D is `Po` in the suite's tables but
  `So` in .NET 8, so it needs a category override or a reviewed defect.

**Exclusion proposals.**
- A case that survives two batches in its engine lane comes to you with its diagnosis.
- Write a defective/optional proposal, with citation and replacement, for the user's ruling.
- Nothing goes into `css21-applicability.json` until the user rules.
- Already waiting: `s-11-1-1b-002/003/004` (defective upstream references), inline-svg (4 WPT cases)
  and `font-matching-rule-009`.

**Fail closed.**
- A judge change may only move a pass to unsupported or fail. It never manufactures a pass, unless the
  render is shown correct against the sentence.
- Every new check kind needs a unit test.
- `PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute` must hold.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

## Edits outside owned files

- `docs/css21-phase6/Tb-tables.md`, `G-generated.md`, `Bd-bidi.md`, `S-cascade.md`, `V-visual.md`:
  one "Handed in" block each (the engine causes below). No code outside the owned list.

## Progress

### 1. Judges read the border, spacing, list, bidi-line, alignment and table sentences

The queue is one family per kind of misread; each fix reads the render as the sentence states it and
was checked by eye against a dumped render. Nothing moved to pass without the render shown correct.

- **Segmentation (thin ink).** `Components` keeps 1px components on request (`keepThin`); `solid-line`
  (border-*-width-092/014, the 1px and 1pt lines), `border-sides` (the `double` 1px sub-lines), and
  `look-same` (the hollow counters) read them. `border-style-003/004/007/008` pass (the bottom `double`
  sub-lines and the template's `single` → `solid`), as do the counters (`content-counters-003`).
- **Segmentation (touching same-colour bars).** `bar-gap` splits a merged non-rectangular component
  into its column runs, recovering a 1px marker that fills a 1px gap: `border-spacing-003` (official +
  WPT).
- **Shade families.** `solid-line` and `one-shape` (with `shades`) merge touching bands of one hue:
  `border-{top,right,bottom,left}-style-007/008` and `border-style-rendering-001/002` (official + WPT).
  `solid-line` also reads the stated count and the `short` variant (`border-{left,right}-width-047`,
  `border-{top,bottom}-width-047`).
- **Rings.** `border-ring` splits two NESTED rings (outer segments touch the union extent, the inner
  ones sit inside it) and ignores ink strictly inside the ring (the "Filler Text" in a dotted outline):
  `border-016/017/018`, `border-left/right-016/017`, `border-bottom/top-017` (the dashed `line-pair`
  clusters the two parallel lines by row/column), and the outline's inner glyphs.
- **Marker bullets.** `line-marker` accepts a dashed/dotted line (a row of ≥3 dash/dot segments) and a
  bullet anywhere on the left, not vertically aligned (the sentence says so): `border-{top,bottom}-
  applies-to-010`, `border-{top,bottom}-color-applies-to-010`, `border-{top,left,right,bottom}-style-
  applies-to-010` (official + WPT).
- **Shape tests.** `round-dot` reads corner emptiness from the bitmap (the engine's 7px disc has a 5x5
  solid core whose bbox edges are all inked): `list-style-type-001`, `list-style-applies-to-005/006`,
  `list-style-type-applies-to-005/006` (official + WPT). `gradient-lighter` reads the nested fills of the
  black-bordered cells and perceived luminance over the blue–cyan band: `table-visual-layout-007`.
- **Container walks.** `align-center` walks to the nearest ancestor wide enough for the text (it used to
  skip the body via `parent.Parent`) and allows ~5px glyph side bearings: `text-align-bidi-002/003/004`
  (official + WPT).
- **Text reads.** `painted-order` compares each line of a multi-line reviewed needle in order
  (`direction-unicode-bidi-026/027`); `painted-only` folds case for the stated words and compares quote
  characters one by one (`content-142`, `quotes-applies-to-005/006`); a new `painted-bullet` reads the
  counter's square bullet glyph (`content-008`); a new `painted-columns` compares the paint log's TEXT
  per column (`list-style-type-017` — the columns' glyphs rasterize a subpixel apart, so a pixel read
  rejects the correct render); `hanging-indent` ignores the enclosing box border, finds the marker at
  the item's content edge and requires the second line under it (`list-style-position-020/022`);
  `text-band` targets only the innermost elements that render the word, and accepts the element's own
  border edge as the line "above" the word in a tall cell (`c5518-brdr-t-001`, `c5520-brdr-b-001`);
  `text-baseline` skips an explicitly white filler and reads only text ink inside the cell's border
  (`table-height-algorithm-031/032`); `lines-same` falls back to a column read for a side-by-side pair
  (`clipping-017`, with the crop's boundary row skipped).
- **A new route for a red-by-design page.** `cross-section` reads four colour blocks and the row of four
  bars below them, matching the colours in source order; the reviewed entry for
  `c5525-fltmult-000` sets `redScan: false` (the red block is the test) and names the check.
- **Not a pass, by eye.** Seven diagnoses were wrong about the render and stay failing, with hand-offs:
  `border-spacing-083/084` (ex resolves at 0.5em in `border-spacing` — 75px — while the marker div's ex
  is Ahem's 0.8em — 120px), `border-spacing-095.html` (a colspan cell paints 140px), `border-spacing-
  applies-to-015` (the orange caption paints nothing), `border-left-width-applies-to-010` (no marker
  paints), `direction-unicode-bidi-028` (line 1 is not overridden), `table-visual-layout-008` (rtl
  columns laid out ltr), `first-letter-punctuation-184` (only the symbol is green) and
  `outline-style-applies-to-008` (the dotted outline's right side is solid).
- **Still waiting.** `text-align-applies-to-007/012/013/015` stay as they are until lane Tb records in
  this file that the table-width fix landed. (Tb's own progress names the inline-table fix
  `d32b5ac2` and says 012/013/015 then need the judge's container read; the display:table siblings
  `…-006/008/009/010/011/014` are untouched by that fix, so a viewport→content-edge switch alone
  would still flip 12 passing cases. Nothing about the width fix has been handed in here yet.)
- **Exclusion proposals still waiting on the user:** `s-11-1-1b-002/003/004`, the four `inline-svg`
  WPT cases and `font-matching-rule-009`. Nothing was added to `css21-applicability.json`.
- **New check kinds:** `painted-bullet`, `painted-columns`, `cross-section` (unit tests
  `VisualChecks_PaintedBulletAndColumnsReadThePaintLog` and
  `VisualChecks_CrossSectionMatchesBarsToBlocksInSourceOrder`; `cross-section` registered in
  `PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute`).
- **Readings:** units 800/800; css21 gate 51 + 1 expected-fail; wpt 86 + 2 expected-fail; lane list
  64/76 official + 50/66 WPT (114/142, from 0); `J-pass.txt` 206/206 (141 + 65); canary 963/963
  (497 + 466); the 1,921-case affected-kind sweep (all cases using a changed kind) reports 0 new
  failures and 131 new passes.

### Case-by-case, final

- **Pass now (114).** `border-016/017/018`, `border-{left,right}-016/017`, `border-bottom-017`,
  `border-top-017`, `border-{top,right,bottom,left}-style-007/008`, `border-style-003/004/007/008`,
  `border-style-rendering-001/002`, `border-{top,bottom,left,right}-width-092`,
  `border-{top,bottom}-width-014` (official), `border-{top,bottom,left,right}-width-047` (WPT),
  `border-{top,bottom}-applies-to-010`, `border-{top,bottom}-color-applies-to-010`,
  `border-{top,left,right,bottom}-style-applies-to-010`, `border-spacing-003`,
  `border-spacing-applies-to-014`, `c5518-brdr-t-001`, `c5520-brdr-b-001`, `c5525-fltmult-000`,
  `clipping-017`, `content-008`, `content-142`, `content-counters-003`, `direction-unicode-bidi-026/027`,
  `list-style-type-001`, `list-style-applies-to-005/006`, `list-style-type-applies-to-005/006`,
  `list-style-type-017` (official), `list-style-position-020/022`, `quotes-applies-to-005/006`,
  `table-height-algorithm-031/032`, `table-visual-layout-007`, `text-align-bidi-002/003/004` — each in
  its official and/or WPT copy as the queue carries it.
- **Fail (28), by cause.** Engine, handed in: `border-left-width-applies-to-010` ×2 (G: no marker
  paints), `border-spacing-083/084` ×4, `border-spacing-095.html`, `border-spacing-applies-to-015` ×2
  (Tb: ex in `border-spacing`, colspan width, missing second caption), `direction-unicode-bidi-028` ×2
  (Bd: line 1 not overridden), `table-visual-layout-008` ×2 (Bd/Tb: rtl column order),
  `first-letter-punctuation-184` (S: first-letter extent), `outline-style-applies-to-008` ×2 (V: the
  dotted outline's right side is solid). Waiting: `text-align-applies-to-007/012/013/015` ×8 (lane
  Tb). Exclusion proposals waiting on the user: the four `inline-svg` WPT cases.

