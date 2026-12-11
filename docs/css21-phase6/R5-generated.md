# Lane R5: generated content, lists, selectors and cascade route queue (batch 7)

Route lane R5 of batch 7 ([README](README.md#batch-7-from-8-december)): the manual-pending and unsupported
cases of generated content, lists, selectors, cascade and the rest, decided by machine checks only. No engine
changes. Branch `css21/b7-r5`, worktree `.claude/worktrees/b4-t`, base `ff765717`.

Queue: `Lite.Conformance/artifacts/lanes/R5.txt`: 190 cases (98 official, 92 WPT). Regression list:
`R5-pass.txt` (3,322 cases).

## Owned files

- `Lite.Conformance/Css21/VisualChecks.Generated.cs`
- `scripts/css21_pass_conditions/generated.py`
- `Lite.Tests/Css21GeneratedRouteChecksTests.cs` (new; the unit tests of R5's kinds)
- `docs/css21-phase6/R5-generated.md` (this file)

## Edits outside owned files

One commit, kept minimal (the same shape as R1's `d2da830b`):

- `Lite.Conformance/Css21/VisualChecks.Core.cs` (lane J's): one line in `Evaluate`'s dispatch,
  `_ when GeneratedKinds.Contains(check.Kind) => GeneratedCheck(...)`, so R5's kinds dispatch inside the
  Generated file.
- `Lite.Tests/Css21CoverageTests.cs`: one line registers `VisualChecks.GeneratedKinds` as known kinds.

The route mechanism is R1's `routeQueue` marker; R5's templates use it (`_r5`) and add nothing to the driver.

## Check kinds added (VisualChecks.Generated.cs, generated.py)

Every template matches the whole normalised sentence of a queue case (exact strings or tight patterns, rule
`('sentence', 5)`), so it reaches no unrelated sentence. Every kind fails closed: no paint log, a clipped
render or a missing structure gives unsupported, never pass.

| Kind | Reads | Sentence family |
|---|---|---|
| `painted-exact` | the paint log's text below the instructions, joined into tokens in visual order, equals the stated marker/content text; each glyph must exist in the face that painted it (a missing-glyph box fails). Variants: `above` (one painted line above the instructions), `digits`, shape `box` (the text sits inside the one box) | "the marker is 'ა.'", "01.", "PASS PASS PASS", "■.■" |
| `marker-text-match` | each list item's marker run (left of the content edge) minus its '.' equals the item's own text | "two columns … identical" (armenian, georgian, lower-greek) |
| `marker-left` | ink left of "Filler Text" on its first line: none, or a number | list-style-image-003, list-style-type-015 |
| `marker-aligned` | the painted markers are exactly the stated ones and their ink shares a left or right edge | list-alignment-001 |
| `boxes-text-match` | the characters painted inside the two coloured rings are equal | quotes-page-001 |
| `marker-background` | the item's box is the stated colour; one bullet left of its first line sits on the marker's stated colour | lists-backgrounds-001 |
| `text-color-marker` | text-colour read of the filler plus one bullet of the stated colour left of it | color-applies-to-010 |
| `hollow-shape` / `filled-shape` | one rectangular shape of the stated colour; hollow: interior is the page; filled: 97% its own colour; square within 1px | cascade-008, numbers-units-002 |
| `page-bar` | no failure red; one rectangle ≥ 0.9 page width and wider than 4× its height | default-attribute-selector-006 |
| `figure-layout` | named boxes, bullets and letters of stated colours, each exactly one, in the stated relations (left-of, right-of, below, outside-left, inside-left, inside, at-left/at-right) | list-style-position-001..017, c565-list-pos-001 |

Bullets are small, about square, round against the colour they sit on (a marker may sit on its own background)
and filled (a disc covers ~78% of its box; the ring of a round letter far less).

The text-colour route of "this should be green" sentences (at-keywords, at-rules, ident, import, strings,
color-000 …) takes a `near` variant: CSS 2.1 §4.3.6 lets `rgb(0%,49.99%,0%)` round to one step off `green`, so
the colour may be within 2 per channel of the keyword, and no further (`rgb(0,100,0)` fails).

## Queue outcomes (190 cases; case names cover both suites)

**Machine-checked, pass: 76 cases (41 names).** cascade-008, color-000, color-applies-to-010, content-024,
content-applies-to-001, content-attr-002, content-counters-004, core-syntax-003, default-attribute-selector-006,
default-stylesheet-001, first-letter-selector-018, ident-020, list-alignment-001, list-style-image-003,
list-style-image-available-001, list-style-position-001/002/006/007/010/013/017, list-style-position-inside-002,
list-style-type-005/006/007/008/011/015/017, list-style-type-armenian-001, list-style-type-georgian-001,
list-style-type-lower-greek-001, lists-alpha-wrap-001, lists-backgrounds-001, numbers-units-002,
positive-integer-001, quotes-033, quotes-applies-to-010, quotes-negative-001, quotes-page-001.

**Machine-checked, fail: 14 cases (7 names).** All handed in below.

**Unsupported: 2 cases.** `content-counter-001` (.htm and .xht): its twin reftest needs an external reference
origin, so the failure is in the harness's serving setup, not a missing check (for the integrator / lane J).

**Still manual-pending: 98 cases (56 names).** Grouped below: hand-ins found by reading the render,
exclusion proposals, and cases left open for a next batch with the check they need.

## Handed in

### To TbG (generated content and lists)

Decided by R5's checks:

1. `css/CSS2/css1/c565-list-pos-001.xht`, `css21-official/html4/c565-list-pos-001.htm`: `figure-layout`
   finds no white bullet inside the navy box. An inside marker is not painted when the list item has its own
   background (a unit fixture shows the same: `li { background: navy; list-style-position: inside }` paints
   the item but no marker).
2. `list-style-position-011`, `-012`, `-015` (both suites): the blue bullet is missing or drawn only in part.
3. `list-style-position-014` (both): the blue letter overlaps the yellow letter instead of standing right of it.
4. `list-style-position-016` (both): the yellow letter is missing.
5. `list-style-type-012` (both): the Georgian marker 'ა' paints as a missing-glyph box in Arial: markers are
   drawn without the per-character font fallback that text gets (shared with lane T).

Found by reading the render (no R5 check reads these yet; the owning lane should confirm with a check):

6. `content-160` (both): paints the literal word "inherit" twice; the sentence allows nothing or "TEXT TEXT".
7. `c23-first-line-000` (both): every line of each paragraph is green, not only the first; the second and
   third paragraphs' first lines are neither larger nor small-caps.

### To S (selectors and cascade)

Found by reading the render:

1. `html-attribute-001` (both): "Bottom" is right-aligned in the box, not centred.
2. `html-attribute-010`, `html-attribute-025` (both): the `textarea` keeps its own grey frame. The test's
   `* { border: 1px solid blue }` is ignored, so there is no blue box to compare with the orange bar.

## Exclusion proposals

- `inline-block-004`, `inline-block-005`: "Try resizing the window …". The condition is about window
  resizes, which a fixed-viewport render cannot perform. The ledger already keeps them manual on purpose.
- `link-visited-selector-002`: "no red … even after navigating to the 'Filler Text' link". It needs a visit
  in browsing history, and `:visited` styling is not exposed to any read the harness has. Tried: none of the
  render-time kinds; there is no navigation step in the route.

## Left open (next batch), with the route each needs

- **Interaction (InteractionSpec route):** active-selector-002, dom-hover-001/002, content-178,
  first-letter-selector-029.
- **Prose only, no sentence (needs a reviewed sentence first):** c26-psudo-nest-000, c543-txt-decor-000,
  c566-list-stl-001, inline-block-001, list-style-image-006, list-style-position-025, list-style-type-018,
  quotes-repeat-001, cascade-import-002, content-inherit-001.
- **Text-style reads (colour plus decoration, weight, style, variant, alignment):** c13-inh-underlin-000,
  html-precedence-003, c522-font-family-000, c523-font-style-000, c524-font-var-000, c525-font-wt-000,
  c546-txt-align-000, first-letter-000, inherit-004, inherit-border-padding-000.
- **Geometry against named boxes:** c63-color-000, double-border-width-001, html-attribute-006/008/011/013/024,
  inherit-002, inherited-value-002, missing-cell-rendering-001, ltr-borders-001, list-style-position-019.
- **Glyph and content reads:** combining-characters-002, content-140, content-uri-001,
  control-characters-001/002, counters-order-001, first-letter-selector-009/010/015.
- **Render looks right, check not yet written:** first-letter-selector-006 (green F's, matching bullets) and
  list-style-position-021 (lines lined up, one bullet).

## Readings

- **Units:** 1073/1073, including the 11 `GeneratedRoute_*` tests. Each test passes a correct render and
  fails deliberately broken renders of its own family (wrong glyphs, missing marker, wrong colour, square
  marker, marker moved outside, a round letter in place of a bullet, rgb(0,100,0) against green).
- **Curated gates:** css21 52/0; wpt 86 passed with 2 expected-fail.
- **`R5.txt`:** 76 pass, 14 fail, 2 unsupported, 98 manual-pending (first run before the fixes below: 68 / 22 /
  2 / 98).
- **`R5-pass.txt`:** 3,322/3,322 (1,701 official, 1,621 WPT): no loss.
- **`canary.txt`:** 960/960.
- **Negative control** (`TbG.txt` + `S.txt`, 47 cases): 0/47 pass. None of them receives an R5 check.
- **Calibration corpus** (`css21-llm-calibration`, 641 cases): one sentence maps to an R5 template, `ident-002`
  ("this should be green", truth pass); no known-fail case maps. As for R1, the corpus cannot exercise these
  kinds, so the no-false-pass evidence is the unit tests' broken renders.
- **Outside the queue:** the templates also give a check to 29 official cases that had none at HEAD
  (at-keywords-000..002, at-rules-000..004, c32-cascading-000, ident-000..013, import-000/001,
  selectors-parsing-001 and strings-000 take text-colour `near`; border-left-width-095 takes `filled-shape`;
  counter-reset-increment-002 takes `painted-columns`). All 29 pass, and their twin reftests still decide
  them. `S-pass.txt` (which holds 24 of them): 1,229/1,229. The others sit in `R5-pass.txt` and the
  canary, both clean.

Two false passes were caught before commit. `figure-layout` read an 'e' in item text as a bullet, so bullets
must now be filled. A unit fixture also put the inside marker on a list item with its own background, and Lite
paints no marker there (hand-in TbG 1). The fixture now carries the navy on the list's box.

## Progress

- `a2ffd9a7`: dispatch hook and coverage registration (outside owned files). It names `GeneratedKinds`,
  which the next commit defines, so it builds only together with it (same shape as R1's pair).
- `8f9725db`: the eleven kinds, the `near` variant, the route templates and the unit tests.
- This file.
