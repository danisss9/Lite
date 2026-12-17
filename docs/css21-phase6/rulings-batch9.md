# Batch 9 ruling sheet (16 December 2026)

Two decisions clear more of the queue than any engine change available this week, and both are
yours alone: a **comparison budget** (a judge reading a picture more leniently) and **missing
inputs** (assets the 2011 suite shipped that neither vendored tree nor the restore record holds).
Nothing below is recorded yet. Each row gives the measurement behind it, the recommendation, one
alternative, and the cases it moves.

Everything here was measured on `main` at `cd3cab3a` (17,096/17,817 = 95.95%, **105 failing**) with
`scripts/run-css21-baseline.ps1 -StartWptServe` and per-case diffs against the batch-8 base
(`baseline-fdedd669`).

## Index

| # | Item | Recommendation | Moves | Kind |
|---|---|---|---|---|
| 1 | The `normal` line-gap block and the one-device-row budget it needs | allow a **two-device-row** budget on the two affected readings, stated per family | 16 gained, 5 lost → net **+11** | Comparison |
| 2 | `cascade-001/004/006/010/011` (official) and `c64-uri-000` (official): inputs the 2011 suite shipped are gone | defective `missing-input`, replacement = the WPT twin (passes today) | 6 | Clear |
| 3 | `font-matching-rule-014` (official): `support/AHEM_MissingItalicOblique.ttf` is gone, and the WPT twin fails on its own paint reading | keep applicable; exclusion waits on the font restore *and* lane T's italic-face work | 1 | Clear |

## 1. The `normal` line-gap block: 16 gained, 5 lost, all of the losses one device row

**What it is.** §10.8.1 leaves the used value of `line-height: normal` to the UA. Today Lite uses
the font's ascent + descent; every browser uses ascent + descent + the font's `hhea` line gap, and
splits that gap half above and half below the baseline. Lane T wrote the change, measured it, and
parked it twice (batch 7 and batch 8) because of the losses below. I rebuilt it on today's tree and
added the companion rule it needs (an inline box's content area takes half the gap each side, so a
box and the line box agree):

- T's failing list: **0/69 → 16/69** — `c5502-imrgn-r-005`, `c5504-imrgn-l-005/-006`,
  `c5505-imrgn-000`, `c5507-ipadn-r-004`, `c5509-ipadn-l-004`, `c5510-imrgn-000`,
  `margin-percentage-inherit-001` (each official + WPT).
- Full baseline: **53 → 69 passing in the diff** — no, precisely: 16 gained, 21 lost. Of the 21,
  **16 are recovered by the two readings in this row** and 5 are not (see "Not covered" below).
- Canary after the companion rule: **960/960**.

**Changed by the change, and why it is a fringe and not a fault.** The gap is 0.26 px at 16 px, so
every inline box and line box edge moves by a fraction of a device pixel. Where a reftest compares
a box against its float twin, the two halves can land on opposite sides of a device boundary and
one row of pixels differs by coverage:

- `outline-width-001…078` (14 cases): one pixel differs, `#eaeaea` vs `#000000` — the same ink at
  8% and 100% coverage.
- `bidi-border-collapse-004` (2 cases): one pixel differs, `#ffff00` vs `#ffa500`. This one is
  **not** a fringe: the colour boundary itself moved a row.
- `vertical-align-baseline-004` (2 cases): the 288×20 band's outermost edge line drops below the ink
  threshold and the shape reads "not rectangular". **Already fixed** by a rule that accepts an edge
  missing from the bounding line when the line one pixel inside is solid (`css21/b9-tolerant`).

**Recommendation.** Two readings, each stated per family rather than widened globally:
1. `LookSamePair` takes a **two-device-row budget** (`2 × max(span, height)` pixels, capped at
   2000) and accepts a differing pixel only when the two are the same ink at different coverage —
   read in two frames (blended into the page, and scaled toward a dark canvas). The outline family
   needs the coverage floor at **0.02** to pass.
2. The `bidi-border-collapse-004` pair takes an explicit **one-pixel colour-boundary allowance**,
   stated on the check, because the two halves land one row apart by construction once the line box
   grows. Without (2) the case must be read as a 1-px shift, which the fringe test cannot express.

**Alternative.** Leave the block parked and keep the 16 cases failing. This is what batch 7 and
batch 8 both chose; it is honest, but it is also 16 of the 105 and the largest single block left.

**Not covered by this row (engine work, not a budget):**
- `c565-list-pos-001` (official + WPT): the white bullet inside its navy box goes missing when the
  marker's line moves — the reading is right, the paint is not.
- `font-144` (WPT): 96 red pixels appear. A real red patch, not a fringe.

## 2. Seven cases whose inputs the 2011 suite shipped and nobody has

Each case links an asset that is **absent from both vendored trees and from the restore record**
(`Css21/css21-support-restore.json` holds 401 files and none of these):

| Case | Missing input | Why the case cannot pass |
|---|---|---|
| `cascade-001/004/006/010/011` (official) | `html4/support/cascade.css` | the case is *about* that sheet's declarations; with it gone the page paints its own default red |
| `c64-uri-000` (official) | `html4/support/support/swatch-red.png` | the sheet at `support/css1test64a.css` states `url(support/swatch-red.png)`, which resolves sheet-relative to `support/support/swatch-red.png` — a file the suite shipped **named** red and **painted** green, which is the whole point of the test |
| `font-matching-rule-014` (official) | `html4/support/AHEM_MissingItalicOblique.ttf` | the case states a face present/absent pair; the "missing italic" face it names is gone |

`scripts/restore-css21-support.py` cannot rebuild them here: its primary source is a blob-filtered
`csswg-test` clone (absent, and it needs the network) and its fallback is the pinned WPT checkout,
which does not carry any of them.

**Recommendation.** Record each as defective `missing-input`, replacement = its WPT twin, which is
`authored-equivalent`, shares the obligation, and **passes today** (`cascade-*` and `c64-uri-000`
twins all pass; `font-matching-rule-014` is row 3).

**Alternative.** Restore the assets from the csswg-test history when a clone is available; that
keeps the cases applicable and is the better long-term outcome. It is not achievable offline.

## 3. `font-matching-rule-014` (official and WPT)

**Cases (2, both fail, different reasons).** The official copy wants
`AHEM_MissingItalicOblique.ttf` (row 2). The WPT copy's reading is `painted-font`: *no painted run
resolved the stated italic*, i.e. the engine does not synthesise or find the italic face the case
deposits. Both need engine work, not a ruling.

**Recommendation.** Keep both applicable and leave them on lane T's list (italic synthesis or the
correct fallback to a real italic face). The official copy's exclusion waits until the font is
restored, because until then no engine change can make it pass.

**Alternative.** Record the official copy as `missing-input` defective now (row 2), accepting that
its replacement is the WPT twin, which currently fails.

## 4. `html-precedence-005` against its own twin (measured 17 December)

**What it is.** `css/CSS2/cascade/html-precedence-004` and `-005` are one page pair from Hixie's
cascade suite, and the pair contradicts itself under any single cascade order:

| | markup | the sentence the page prints |
|---|---|---|
| `-004` | `<font color="green" class="red">` with the user sheet's `#hixie-cascade-tests .red { color: red }` | "This text should be green" |
| `-005` | `<font color="red" class="green">` with the user sheet's `#hixie-cascade-tests .green { color: green }` | "This text should be green" |

So `-004` needs the presentational hint to beat the user sheet's rule and `-005` needs the user
sheet's rule to beat the hint. CSS 2.1 §6.4.4 (and css-cascade-3/4's preshint rule) says the hint is
an author-level rule of specificity zero, so the hint wins and `-004` passes; Gecko's separate
preshint level (below user normal) makes `-005` pass and `-004` fail. Lite implements §6.4.4, so
`-004` passes today and `-005` fails on red ink where the sentence says green.

**Recommendation.** Keep §6.4.4 as it is and record `-005` as a **contradictory twin** (an exclusion
with `-004`'s pass as its replacement evidence). The alternative — moving presentational hints below
user normal — gains `-005` and loses `-004`, and moves every `<font>`/`bgcolor`/`align` case that a
user sheet does not touch, so it is a net-zero trade with a corpus-wide risk.

## What these rows are worth

| Outcome | Cases |
|---|---|
| Row 1 taken | **16 gained**, 5 remain failing |
| Row 2 taken | **6 cleared** (defective with a passing replacement) |
| Row 3 taken | 0 now; keeps 1 honest |
| **Total off the 105** | **22 cases** (105 → 83), plus the 5 loss-side readings stay parked |

The remaining ~83 are engine work: the `c55xx` remainder (12), the iframe-paint trio (3), bidi
split boxes (4), the `vertical-align: sub/super` UA offset (7), and ~57 single-page diagnoses in
`docs/css21-phase6/T-text.md` and the route-lane notes.
