# Rulings — batch s7-3 (complete rendering-slice measurement)

Date: 2026-12-21 (post Integration Window 1, main `7a4d2583`)
Agent: S7 (Layout & rendering). Scope: `html/rendering/**`, `html/obsolete/**` layout/paint residue.
Naming: post-window convention `rulings-batch-s7-N.md` (coordinator broadcast).

## 1. What this batch is

Batch 1 (rulings-batch-7.md) measured a 338-term manifest-walk slice and missed 188
tree pages (coverage defect, addendum recorded). Batch 3 re-measures the **complete
tree-derived slice**: `Lite.Conformance/artifacts/s7-rendering-terms-v2.txt` (519 terms)
against the integrated main `7a4d2583`, chunked with `artifacts/s7-run-chunks.sh`
(9 chunks × 60 terms, fresh output dir `artifacts/s7-b3-complete/`).

This is a **measurement + routing** batch: no engine code changed. Rulings below route
each newly-measured failure family to its owner (S1 UA-sheet/hints, S2 DOM exposure,
joint batch 16 rendered-legend, post-target, harness/integrator).

## 2. Complete-slice numbers (authoritative)

519 terms → **435 measured tests**:

| Outcome | Count |
|---|---|
| pass | 251 |
| fail | 164 |
| unsupported | 12 |
| timeout | 7 |
| empty | 1 |

- Baseline (`artifacts/lanes/html5/C-pass.txt`) **held in all 9 chunks**:
  23+31+32+21+33+14+16+14+13 in-scope paths, **0 regressed, 0 missing** in every chunk.
- **302-path subset stability**: the post-window 302-path measurement
  (`artifacts/s7-postwin-chunks/`) vs the same paths inside this complete run →
  299 common paths, **0 diffs** (the 3 non-common are the excluded hangers).
  Pre-window vs post-window 302 was already 0 diffs → the integration window changed
  **nothing** in my slice.
- **No new hangers**: all 9 chunks completed first-attempt, exit 0. The 7 timeouts are
  the previously reviewed-budget pages (dimension-attributes etc.). The 2 known hangers
  (marquee, dialog) remain excluded from the term file.
- **136 newly-covered paths first-measured**: 55 pass / 79 fail / 1 timeout / 1 empty.

## 3. First-measurement highlights (routing)

### 3.1 Confirmed post-target / already-fixed by merged work (no action)

- `hidden-elements.html`: now **4/20 failing** (was 11/20 in batch-1's killed partial
  run). S1's completed UA `[hidden]` list fixed 7 subtests. The remaining 4 are exactly
  the post-target `source`/`track` + `embed` subtests — ruling stands (HTML 5.1+ elements).
- `hr.html`: **1/18 failing** — only the `overflow` subtest (expected "hidden", got ""),
  which is the post-target UA-default subtest ruled in batch 1. All 17 other computed-style
  subtests pass.
- `setting-overflow-visible.html`: 1/2 failing — the **control** subtest (depends on the
  post-target `overflow:hidden` UA default for `hr`); the actual `overflow:visible`
  subtest passes. Consistent with the batch-1 ruling.
- `unicode-bidi-ua-rules.html`: 130/130 failing — post-target `isolate`/`plaintext`
  (CSS Writing Modes L3) + S2 exposure items; not HTML 5.0 target.

### 3.2 S1-routable (UA sheet / presentational hints — Parser.cs, S1 custody)

First-measured failing families, all consistent with missing UA-sheet or
presentational-hint mappings (S1's `ApplyPresentationalHints` / UA sheet):

| Path | Failing | Family |
|---|---|---|
| `non-replaced-elements/font-element/font-size.html` | 28/28 | `<font size>` hint → computed font-size |
| `non-replaced-elements/tables/form-in-tables.html` | 10/10 | form-in-table display mapping |
| `non-replaced-elements/tables/hidden-attr.html` | 10/10 | `hidden` on table elements |
| `non-replaced-elements/tables/table-attribute.html` | 29/58 | table presentational attributes (bordercolor etc.) |
| `non-replaced-elements/iframe-frameborder.html` | 13/13 | iframe `frameborder` hint |
| `non-replaced-elements/align.html` | 16/23 | `align` on non-replaced elements |
| `embedded-and-images-presentational-hints-ascii-case-insensitive.html` | 3/3 | absbottom/middle keyword casing |
| `non-replaced-elements/iframe-marginwidth-marginheight.html` | TypeError | marginwidth/marginheight hints (already in S1 batch-15 queue) |
| `non-replaced-elements/pixel-length-attributes.html` | 85/84 | harness TypeError (body of null) — see 3.4 |

Action: patch request to S1 (extends their batch-15 queue). REC basis to be verified
in S1's ruling sheet before code, per truth rules §4.6.

### 3.3 Joint batch 16 scope (rendered legend — S7 + S1)

Newly-measured CSSOM-geometry tests of the rendered legend, all failing because the
engine has **zero rendered-legend code** (deferred feature, batch-2 ruling):

- `fieldset/legend.html` 19/56, `legend-display.html` 36/80, `fieldset-display.html` 10/15,
  `fieldset-percentage-block-size.html` 9/10, `legend-grid-flex-multicol.html` 3/5,
  `legend-sans-fieldset-display.html` 7/9, `flex/legend-float-abspos.html` 4/4,
  `flex/legend-margin-inline.html` 4/4, `legend-align-*` family, `min-inline-size.html` 6/6,
  `legend-block-formatting-context.html` 4/4.
- Split confirmed with S1: S1 = UA sheet half (fieldset border/padding, REC §14.3.13,
  Parser.cs); S7 = `BoxEngine.LayoutChildrenImpl` + `Drawer.DrawBorders` (border-gap paint).
- Canary: the 26 currently-passing fieldset/legend paths from `s7-b2-afterS1.json` —
  zero regressions required before any WPT flip is claimed. Unit pins with explicit CSS
  first, then S1's UA half, then joint WPT measurement on one identity.

### 3.4 Harness / integrator-routable

- `pixel-length-attributes.html`: 85 pass / 84 fail with **TypeError (body of null)** —
  harness-side defect (testharness.js DOM access), not an engine layout failure. Route to
  integrator/harness owner.
- `video-aspect-ratio.html`: harness status 2 — media decoder dependency (not layout).
- `img-aspect-ratio.html` 38/41: remainder includes `'Image' constructor` exposure (S2/P7)
  — verify subtest-level before routing.

### 3.5 Media / canvas aspect-ratio family

`img-aspect-ratio`, `video-aspect-ratio`, `canvas-aspect-ratio` (11/13) — aspect-ratio
from dimension attributes is layout-coupled (my custody) but gated on media decoder /
canvas script surface (S8) and `Image` constructor (S2). Subtest-level routing required
before any S7 code; tracked as batch-4 candidate.

## 4. Baseline & canary status

- C-pass.txt baseline: held (0 regressed) in all 9 chunks of this run.
- css21 gate: 52/52 (verified post-window, before this measurement batch).
- Media canary (6 css/CSS2 `<video>` fixtures): 4/4 applicable pass (2 unsupported on
  this platform) — verified post-window.
- No Layout/Drawer code touched in this batch → canary not re-triggered by code change;
  gates above are the post-window verification baseline.

## 5. Batch exit criteria status

- [x] Complete slice measured on integrated main, chunked, no hangers.
- [x] 302-subset stable across window (0 diffs pre/post, 0 diffs vs complete run).
- [x] Baseline held, zero regressions.
- [x] First-measurement families routed (S1 / joint-16 / post-target / harness).
- [ ] S1 batch-15 lands (li mapping + marginwidth/height hints) → re-run
      `^html/rendering/non-replaced-elements/lists/` slice, verify flips (awaiting S1 commit hash).
- [ ] Joint batch 16 evidence window (awaiting S1 proposal).
- [ ] Patch request to S1 for §3.2 families; harness TypeError to integrator (§3.4).
