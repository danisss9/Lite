# Batch 7 ruling sheet (8 December 2026)

> **Ruled 9 December 2026.** The user delegated every row ("choose what you think best for each"). The
> choices are under [Rulings, 9 December](#rulings-9-december-2026) at the end of this file. Lane J
> records them in `css21-applicability.json`.

This sheet holds every ruling the lane notes are still waiting on, so you can rule on all of them in one
sitting. Each row gives a recommendation and one alternative. Mark each row **R** (take the
recommendation), **A** (take the alternative) or write your own ruling. After you rule, lane J records the
rulings in `Lite.Conformance/Css21/css21-applicability.json`, and the integrator re-splits the lane lists.
Nothing below has been written to that file yet. Nothing in the engine has changed.

**Evidence.** Each case below was checked in the wave-2 baseline shards at
`p6-integ/Lite.Conformance/artifacts/baseline-e5b48342/css21-full-screen-*-of-10.json` (merge head
`e5b48342`; 17,869 cases; 244 fail). Each case's outcome is given as it reads there. The rows cover
**68 of the 244 failing cases**. They also cover 7 passing cases that a ruling would move.

**Spec quotes.** Spec quotes come from the 2011-06-07 REC and were re-read for this sheet. Two of them
correct earlier lane notes:
- §10.6.4 has **no** "unless this would make them negative" clause. That clause is in §10.3.7 only.
  Row 19 follows from this.
- §5.12.1's `:first-line` list does **not** include `vertical-align`. Row 28 follows from this.

**What a defective ruling needs.** The inventory validator (`Css21Inventory.ValidateReplacements`) accepts
a `defective` row only if every replacement:
- is an `applicable` case in its own suite;
- covers the same media;
- shares at least one obligation id;
- passes.

Every replacement named below meets all four today, except where the row says it passes only after a lane
lands its fix.

## One question first: the REC against its maintained twin

Several rows ask the same question. When the 2011 REC text and its maintained WPT twin disagree, and
browsers follow the twin, which one does the profile follow? Your earlier rulings point both ways:
- **2026-11 at-charset rulings:** the official copies of `at-charset-029/030/042/043/045..048/060` and
  `utf16-*` became `superseded-in-profile`. There the profile took the modern reading.
- **`inherit-computed-001` and `inline-block-baseline-003..006`:** these went to `later-feature` (CSS 2.2
  changes). There the profile kept the REC.

A single answer settles rows 5, 11, 26 and 27. This sheet recommends **follow the maintained twin when
browsers agree with it** (the at-charset precedent), and each of those rows is written that way. If you
rule "keep the REC" instead, take the alternative in each of those rows.

## Index

"Clear" means the spec text settles the row and it only needs your confirmation. "Choice" means a real
judgement call. "Moves" counts the cases that leave the failing list; "+p" counts the passing cases that
would also leave (excluded) or change.

| # | Item | Recommendation | Moves | Kind of ruling |
|---|---|---|---|---|
| 1 | `margin-bottom-applies-to-012..015` | WPT ×4 defective `self-contradiction`; official ×4 judged by their stated check | 8 | Clear |
| 2 | `table-sizing-with-adjacent-floats` | `optional` (§17.5.2.2 auto layout is not normative) | 1 | Clear |
| 3 | `table-anonymous-objects-211` | `later-feature` (CSS Display 3 §2.4) | 1 | Choice |
| 4 | `floats-wrap-bfc-with-margin-006/007.tentative` | `later-feature` (tentative, not interoperable) | 2 | Choice |
| 5 | `border-width-011/012`, `outline-width-096` (official) | defective `superseded-in-profile` → WPT twins | 3 | Precedent |
| 6 | `pseudo-007` (WPT) | defective `self-contradiction` → official copy | 1 | Clear |
| 7 | `first-letter-punctuation-184` (official) | defective `superseded-in-profile` (Unicode 12) | 1 | Clear |
| 8 | `inline-svg-*` ×4 | keep applicable → lane F | 4 | Choice |
| 9 | `s-11-1-1b-002/003/004` | defective `self-contradiction` → `-001/005..009` | 3 | Clear |
| 10 | `font-matching-rule-009` | `optional` (initial `font-family` is UA-dependent) | 2 | Choice |
| 11 | `bidi-003` against the logical-collapse cases | `bidi-003` ×2 defective `contradicts-target`; Bd lands the logical collapse | 4 +2p | Choice |
| 12 | `replaced-intrinsic-001..005` | 001/002 defective `superseded-in-profile`; F restores `<object>` SVG | 8 +2p | Choice |
| 13 | `float-percentage-resolution-quirks-mode` | `later-feature` (quirks mode) | 1 | Clear |
| 14 | `floats-clear-multicol-*` | `later-feature` (CSS Multi-column) | 4 | Clear |
| 15 | `bidi-alt-001` | `optional` (replaced content is out of scope) | 2 | Choice |
| 16 | `letter-spacing-080` | defective `self-contradiction` → `letter-spacing-007` | 2 | Clear |
| 17 | `content-inherit-002` | `later-feature` (`content` on elements) | 1 | Clear |
| 18 | `content-counter-004` | keep applicable → lane G (one `square` figure) | 2 | Choice |
| 19 | `absolute-non-replaced-height-013` | keep applicable → lane P (engine bug) | 1 | Clear |
| 20 | `position-relative-035` | defective `self-contradiction` → `-034/036` | 2 | Clear |
| 21 | `z-index-abspos-009` | defective `self-contradiction` → `-001` | 2 | Choice |
| 22 | `border-collapse-offset-001/002` | adopt the corrected official reference → lane Tb; WPT 001 `superseded-in-profile` | 3 +1p | Choice |
| 23 | `border-conflict-element-001d` | defective `contradicts-target` → `-001/001a..c` | 1 | Clear |
| 24 | `first-child-selector-003` | `later-feature` (Selectors 4 root matching) | 1 | Clear |
| 25 | `colors-007` (WPT `syntax/`) | `later-feature` (CSSOM serialization, Color 4) | 1 | Clear |
| 26 | Encoding twin conflicts | follow the twins: lane S goes BOM-first; official twins `superseded-in-profile` | 4 +2p | Precedent |
| 27 | `text-indent-percent-001` (official) | defective `superseded-in-profile` → WPT twin | 1 | Precedent |
| 28 | `first-line-pseudo-012/013` (official) | `optional` (§5.12.1 "UAs may apply other properties") | 2 | Clear |
| — | `margin-collapse-clear-*` | no ruling: engine work with lane S | 0 | — |

No row recommends the `print` medium: none of these cases depends on paged media.

## Rows

### 1. `margin-bottom-applies-to-012..015`

- **Cases (8, all fail):** `css/CSS2/margin-padding-clear/margin-bottom-applies-to-012..015.xht`, and
  `css21-official/html4/margin-bottom-applies-to-012..015.htm`. The official copies fail only through the
  WPT twin's reftest. Their own diagnostic is clean.
- **Proposal:**
  - **WPT ×4:** defective, `self-contradiction`. Replacements: the four official copies,
    `authored-equivalent`, `css21.8.3`.
  - **Official ×4:** stay applicable. J adds a reviewed `twinDefect` entry for each in
    `css21-pass-condition-reviews.json`, as for official `pseudo-007` in batch 5. The stated condition
    then decides them through `lines-spaced`, which has read horizontal lines since batch 6. That makes
    them pass, and only then are they valid replacements. This is a J route change, not an applicability
    change.
- **Citation:** §8.3 (`margin-bottom` applies to `inline-block`, `table`, `inline-table` and
  `table-caption`). All four tests link `margin-bottom-applies-to-009-ref.xht`, a full-width 10px orange
  bar. The tests themselves draw a 200px box with a 10px bottom border. No conforming render matches that
  reference. Lite's render (J, batch 6) puts the 50px gap between the lines, which is the stated
  condition.
- **Alternative:** exclude all 8 as defective. The official copies have no other passing equivalent with
  their exact shape, so `margin-bottom-applies-to-009` would be the replacement.
- **Moves:** 8 failing (4 excluded, 4 to pass).

### 2. `table-sizing-with-adjacent-floats`

- **Cases (1, fails):** `css/CSS2/floats/table-sizing-with-adjacent-floats.html`.
- **Proposal:** `optional`. `permits`: §17.5.2.2: "UAs are not required to implement this algorithm to
  determine the table layout in the case that 'table-layout' is 'auto'; they can use any other algorithm
  even if it results in different behavior."
- **Detail:**
  - The reference shrinks a table, whose only cell has `width: 100px`, to the 50px gap beside the floats.
  - Lite applies the cell's specified width as its minimum width ("If the specified 'width' (W) of the
    cell is greater than MCW, W is the minimum cell width"). The table therefore goes below the floats
    (§9.5). The test's own sentence still holds.
  - The rule the reference breaks sits in §17.5.2.2's non-normative part, so both renders conform.
- **Alternative:** keep it applicable → lane Tb as browser-compat work. Lite would size the table the way
  browsers do.
- **Moves:** 1 failing.

### 3. `table-anonymous-objects-211`

- **Cases (1, fails):** `css/CSS2/tables/table-anonymous-objects-211.xht`. It conflicts with
  `table-cell-002` (official + WPT, both pass).
- **Proposal:** `later-feature`.
  - 211 needs `<img class="table-cell">` to act as inline content in an anonymous cell. That is CSS
    Display 3 §2.4: a layout-internal display on a replaced element computes to `inline`.
  - `table-cell-002` needs the same `img { display: table-cell }` to be a 15px cell (CSS 2.1 §17.2).
  - Lane Tb tried the Display 3 mapping in batch 5. It passed 211 and lost both `table-cell-002` copies.
  - wpt.fyi (1 December): 211 passes only in Firefox 161.
  - Precedent: `max-height-separates-margin` went to `later-feature` as mutually exclusive with a passing
    CSS 2.1 case.
- **Alternative:** keep 211. Exclude `table-cell-002` ×2 instead (defective, `superseded-in-profile`),
  and Tb widens the mapping to every table-internal keyword.
- **Moves:** 1 failing.

### 4. `floats-wrap-bfc-with-margin-006/007.tentative`

- **Cases (2, fail):** `css/CSS2/floats/floats-wrap-bfc-with-margin-006.tentative.html`,
  `-007.tentative.html`.
- **Proposal:** `later-feature` (the rule is not yet specified).
  - The `.tentative` cases want an auto-width BFC with `margin-left: -50px` in a 50px wrapper to stay
    beside a 25px float.
  - The non-tentative `floats-wrap-bfc-with-margin-001` asserts the opposite: a negative margin of −17px
    or less wraps the BFC below the float. `-001` passes now (lane F, batch 6, Gecko's placement rule), as
    do `-001a/002/003.tentative`.
  - Under that rule, 0 + 50 + 25 exceeds the 50px lower bound, so the BFC goes below the float. The
    cases' own assertion forbids that.
  - CSS 2.1 §9.5 and §10.3.3 do not fix a threshold.
- **Alternative:** rule for 006/007 over `-001`. That loses `-001` (the curated css21 gate case) and its
  three passing tentative siblings.
- **Moves:** 2 failing.

### 5. `border-width-011/012`, `outline-width-096` (official)

- **Cases (3, fail):** `css21-official/html4/border-width-011.htm`, `-012.htm`, `outline-width-096.htm`.
  The WPT twins pass.
- **Proposal:** defective, `superseded-in-profile`. Replacements:
  `css/CSS2/borders/border-width-011.xht`, `-012.xht` and `css/CSS2/ui/outline-width-096.xht`, each
  `maintained-twin`. They share `css21.8.5.1` and `css21.18.4`.
- **Citation:**
  - The REC's §8.5.1 computed value is "absolute length; '0' if the border style is 'none' or 'hidden'".
    §18.4 reads "'0' if the outline style is 'none'".
  - The CSS2 errata (`#s.6.2.1`) and CSSWG issues w3c/csswg-drafts#2768 and #11494 withdrew that rule.
  - The maintained twins cite the errata, and their references draw the full border and outline.
  - The official copies paint the border red and assert "no red". No render can satisfy both copies.
- **Alternative:** keep the REC. Lane V makes the computed width 0 for `none`/`hidden`, and the three WPT
  twins (passing) become `later-feature`.
- **Moves:** 3 failing.

### 6. `pseudo-007` (WPT)

- **Cases (1, fails):** `css/CSS2/selectors/pseudo-007.xht`. The official copy passes on its stated check.
- **Proposal:** defective, `self-contradiction`. Replacement: `css21-official/html4/pseudo-007.htm`,
  `authored-equivalent`, `css21.5.12.1`.
- **Citation:** §5.11.1 and §4.1.3. The test sets `div:fiRsT-cHiLd { color: green }` and states "the
  Filler Text above is green". But it links `universal-selector-002-ref.xht`, the blue-border reference
  of another test.
- **Alternative:** none worth taking. The reference belongs to a different test.
- **Moves:** 1 failing.

### 7. `first-letter-punctuation-184` (official)

- **Cases (1, fails):** `css21-official/html4/first-letter-punctuation-184.htm`. WPT has no twin.
- **Proposal:** defective, `superseded-in-profile`. Replacements:
  `css21-official/html4/first-letter-punctuation-183.htm` and `-185.htm`, `authored-equivalent`,
  `css21.5.12.2`. Both pass.
- **Citation:**
  - §5.12.2 includes the punctuation classes Ps, Pe, Pi, Pf and Po in `:first-letter`.
  - Unicode 12.0 moved U+166D from Po to So. .NET 8 and Python 3.13 both report So.
  - WPT deleted the twin for this reason (`680484ac6f`, 2019-04-25).
- **Alternative:** J overrides the character category in the judge, pinning Unicode < 12. No current
  engine renders it that way.
- **Moves:** 1 failing.

### 8. `inline-svg-*` (4 WPT; a re-ask)

- **Cases (4, fail):**
  - `css/CSS2/inline-svg-100-percent-in-body.html`;
  - `css/CSS2/inline-svg-intrinsic-size-100-percent-1.html` and `-2.html`;
  - `css/CSS2/inline-svg-margin-padding-border.html`.
- **Background:** your 20 November ruling was "keep applicable, engine queue". No lane has owned these
  since, so they have survived batches 3–6.
- **Proposal:** keep applicable → lane F.
  - F made the root `<svg>` a replaced element that takes `display` from the cascade (`b4767c27`).
  - F also owns replaced sizing (§10.3.2, §10.6.2).
  - `-margin-padding-border` asserts only §8.3–§8.5 on a replaced box.
- **Same gap elsewhere:** `css/CSS2/positioning/absolute-replaced-width-030/031/032.xht` (3 WPT cases,
  failing, on P's list) render no inline SVG. They should follow this ruling: to F with the four, or out
  with them.
- **Alternative:** the three sizing cases go `later-feature`. Their sizing comes from SVG 1.1
  §IntrinsicSizing, which their help links cite. `-margin-padding-border` stays applicable → F.
- **Moves:** 4 failing, as engine work. Not guaranteed in batch 7.

### 9. `s-11-1-1b-002/003/004`

- **Cases (3, fail):** `css/CSS2/css21-errata/s-11-1-1b-002.html`, `-003.html`, `-004.html`.
- **Proposal:** defective, `self-contradiction`. Replacements: `s-11-1-1b-001`, `-005`, `-006`,
  `-008`, `-009` (all pass, `css21.11.1.1`), `authored-equivalent`.
- **Detail:** the engine follows §11.1.1 and erratum s.11.1.1b, and Chromium fails the same comparisons
  (6.E, 6.X):
  - 002's square renders at y 50..74, but 002-ref places the table at `margin-top: 60px`.
  - 003 and 004 have no caption, yet they link the captioned 001-ref, whose square sits 25px lower.
- **Alternative:** keep them applicable as Tb work, chasing references that browsers fail too.
- **Moves:** 3 failing.

### 10. `font-matching-rule-009`

- **Cases (2, fail):** `css/CSS2/fonts/font-matching-rule-009.xht`,
  `css21-official/html4/font-matching-rule-009.htm`.
- **Proposal:** `optional`. `permits`: §15.3, `font-family` "Initial: depends on user agent".
  - The test uses `font-family: serif`. Its reference declares no family.
  - The pair matches only if the UA's default family is its serif face. Lite's default is Arial, which
    is legal.
- **Alternative:** switch the UA default to the serif face (6.J batch 2, option b).
  - About 62% of the passing corpus renders with no declared family, so this means a whole-suite
    re-baseline with re-triaged losses.
  - Lane T's css1 "HI" twins (8) also wait on this choice.
- **Moves:** 2 failing.

### 11. `bidi-003` against the logical space collapse (contested)

- **Cases:**
  - **Failing (4):** `white-space-bidirectionality-001` (official + WPT);
    `css/CSS2/text/white-space-collapsing-bidi-001.xht` and `-002.xht`.
  - **Passing (2):** `bidi-003` (official + WPT), on Bd-pass and the canary.
  - The official `white-space-collapsing-bidi-001/002` are already `informative`.
- **Proposal:**
  - `bidi-003` ×2 → defective, `contradicts-target`. Replacement: `white-space-collapsing-bidi-003`
    (official + WPT, both pass, `css21.16.6.1`), `authored-equivalent`.
  - Then lane Bd (folding into T) lands the logical collapse:
    `bd-b6-logical-space-collapse.patch` in the batch-6 shared notes folder.
- **Citation:**
  - `white-space-bidirectionality-001` is §16.6.1's own example: `<bdo dir=ltr>A <bdo dir=rtl> B </bdo>
    C</bdo>` gives 'A  BC'. It needs the cross-boundary collapse to run in logical order, before the
    reordering.
  - `bidi-003`'s reference holds only with a collapse in visual order. With the logical collapse, the
    same glyphs shift one space within their boxes.
  - wpt.fyi stable, Edge 158 (8 December): `bidi-003` FAIL, `white-space-collapsing-bidi-001` FAIL,
    `-002` PASS, `white-space-bidirectionality-001` PASS.
- **Alternative:** keep `bidi-003`. The four failing cases then need their own exclusion: defective
  `contradicts-target` with `bidi-003` as replacement. That excludes the REC's own example, so it is not
  recommended.
- **Moves:** 4 failing (to pass with the patch) and 2 passing (excluded).

### 12. `replaced-intrinsic-001..005`

- **Cases:**
  - **Failing (8):** `001`, `003`, `004`, `005`, each official + WPT.
  - **Passing (2):** `002` official + WPT.
  - WPT paths are `css/CSS2/normal-flow/replaced-intrinsic-00N.xht`.
- **Proposal:**
  - `001` ×2 and `002` ×2 → defective, `superseded-in-profile`. Replacement:
    `css/CSS2/visudet/replaced-elements-all-auto.html` (passes; shares `css21.10.3.2`),
    `authored-equivalent`.
  - Lane F restores `<object>` SVG support (`e1911cb3`..`bbf9886a`). That passed 004 and 005 on F's
    branch. 003 needed Tb's reference fix too, which landed in `091aaf10`. Whether 003 passes with
    `<object>` SVG back has not been checked.
- **Citation:**
  - 001 and 002 want an SVG with no width, height or viewBox, inside an `<object>`, sized to its 150x150
    containing block. That is the SVG 1.1 reading of 100%x100%.
  - §10.3.2 ("the used value of 'width' becomes 300px") and §10.6.2 (the 2:1 rectangle no taller than
    150px) give 300x150. Browsers give that too: Edge 158 fails 001 and 002.
  - `replaced-elements-all-auto` pins 300x150 for the same SVG in an `<img>`.
  - 002 passes today only because the `<object>` is not rendered.
- **Alternative:** keep 001/002. `<object>` SVG stays unrendered, and 003/004/005 ×2 stay failing.
- **Moves:** 8 failing (2 excluded, 6 to pass with F's change, 003 not checked) and 2 passing (excluded).

### 13. `float-percentage-resolution-quirks-mode`

- **Cases (1, fails):** `css/CSS2/normal-flow/float-percentage-resolution-quirks-mode.html`.
- **Proposal:** `later-feature`.
  - The page has no doctype. Its title states a quirks-mode rule: "a float should resolve its percentage
    height against its first ancestor with a defined height".
  - Quirks mode is the Quirks Mode Standard, not CSS 2.1. The help link is CSS 2.2. The engine has no
    quirks mode.
- **Alternative:** keep it applicable and add a quirks mode (engine and parser work, owned by no lane).
- **Moves:** 1 failing.

### 14. `floats-clear-multicol-*`

- **Cases (4, fail):** `css/CSS2/floats-clear/floats-clear-multicol-000.html`, `-001.html`,
  `-balancing-000.html`, `-balancing-001.html`.
- **Proposal:** `later-feature`. They lay out CSS Multi-column boxes (`column-width`, `column-gap`,
  `column-fill`), outside CSS 2.1.
- **Siblings:** four passing siblings (`-002`, `-003`, `-balancing-002`, `-balancing-003`) use the same
  properties. Say whether they follow. That moves no failing case.
- **Alternative:** keep them applicable. This needs a multi-column engine.
- **Moves:** 4 failing (plus 4 passing if the siblings follow).

### 15. `bidi-alt-001`

- **Cases (2, fail):** `css21-official/html4/bidi-alt-001.htm`, `css/CSS2/bidi-text/bidi-alt-001.xht`.
- **Proposal:** `optional`. `permits`: §3.1, replaced element: "An element whose content is outside the
  scope of the CSS formatting model, such as an image".
  - The test needs a broken `<img>` (`src=""`, `width=0`) to render its `alt` text as inline text that
    the override then reorders.
  - Rendering alt text is HTML's business. The test says so itself: "The rendering of replaced content is
    out-of-scope for CSS".
  - Lite paints no alt text.
- **Alternative:** keep it applicable → the HTML track (render broken-image alt text inline).
- **Moves:** 2 failing.

### 16. `letter-spacing-080`

- **Cases (2, fail):** `css21-official/html4/letter-spacing-080.htm`,
  `css/CSS2/text/letter-spacing-080.xht`. The official copy fails through the WPT twin's reftest.
- **Proposal:** defective, `self-contradiction`. Replacements: `letter-spacing-007` (official + WPT, both
  pass, `css21.16.4`), `authored-equivalent`.
- **Detail:** the test renders two 20px Ahem boxes 120px apart (`margin-left: 6em` at 20px). The control
  and test rows match. Its linked `letter-spacing-007-ref.xht` sets `margin-left: 96px`. That is lane
  T's reading in batch 6; this sheet has not re-rendered it.
- **Alternative:** a reviewed `twinDefect` for the official copy, so its stated check decides it. Only
  the WPT copy would then be excluded.
- **Moves:** 2 failing.

### 17. `content-inherit-002`

- **Cases (1, fails):** `css/CSS2/generated-content/content-inherit-002.xht`.
- **Proposal:** `later-feature`.
  - The test and reference put `content: 'PASSED'` on `td` and `tr`, then `content: inherit` on
    `td:after` and on `td`. The reference shows "PASSED" in both rows.
  - §12.2: `content` applies to ":before and :after pseudo-elements". Its computed value "On elements,
    always computes to 'normal'". So under CSS 2.1, `td:after` inherits `normal`, which computes to
    `none`.
  - The reference depends on `content` applying to elements (CSS Content 3).
  - `content-inherit-001` is manual-pending, so it cannot stand as a replacement for a defective ruling.
- **Alternative:** defective, `contradicts-target`, with a passing `css21.12.2` case such as
  `content-counter-003` as replacement. That case is a loose equivalent.
- **Moves:** 1 failing.

### 18. `content-counter-004`

- **Cases (2, fail):** `css21-official/html4/content-counter-004.htm`,
  `css/CSS2/generated-content/content-counter-004.xht`. Both hinge on the WPT twin's reftest. The
  official copy's own check passes.
- **Proposal:** keep applicable → lane G.
  - The reference draws twelve `list-style-type: square` markers; the page draws twelve `counter(c,
    square)` symbols. The engine paints the marker as a figure (6×7px) and the counter symbol as the
    font's U+25AA (3×4px).
  - Recommended calibration: paint `counter(…, square)` with the marker's figure.
  - Every `list-style-type: square` case already passes with the figure. G found no case that pins the
    counter glyph: 14 pages use `counter(…, square)`, and none carries a literal ▪.
- **Alternative:** paint the `square` marker as the font glyph instead. It then differs from the
  `disc`/`circle` figures and follows the page's font.
- **Moves:** 2 failing (to pass with G's calibration).

### 19. `absolute-non-replaced-height-013`

- **Cases (1, fails):** `css/CSS2/positioning/absolute-non-replaced-height-013.html`.
- **Proposal:** keep applicable → lane P, as an engine bug. The reference is right.
  - The test sets `top: 50%; bottom: 50%; height: 100px; margin: auto` in a 100px containing block.
  - §10.6.4, "If none of the three are 'auto'": "If both 'margin-top' and 'margin-bottom' are 'auto',
    solve the equation under the extra constraint that the two margins get equal values."
  - Unlike §10.3.7, there is **no** "unless this would make them negative" clause. So the margins are −50
    each and the box sits at 0..100, which is what the reference and browsers show.
  - The engine applies the horizontal clause and lands at 50..150. Lane P's note had the clause the
    wrong way round.
- **Alternative:** none conforming.
- **Moves:** 1 failing (to pass with P's fix).

### 20. `position-relative-035`

- **Cases (2, fail):** `css21-official/html4/position-relative-035.htm`,
  `css/CSS2/positioning/position-relative-035.xht`.
- **Proposal:** defective, `self-contradiction`. Replacements: `position-relative-034` and `-036`
  (official + WPT, all pass, `css21.9.8.2`), `authored-equivalent`.
- **Citation:**
  - §9.4.3: "A relatively positioned box keeps its normal flow size, including line breaks and the space
    originally reserved for it". Also: "Offsetting a box (B1) in this way has no effect on the box (B2)
    that follows".
  - The test asserts exactly that, and the engine paints it: the black box at `top: 16px` covers the top
    of the following orange line (Appendix E step 8 over step 3).
  - The reference instead gives the black box a real `margin-top: 2em`. That pushes the orange line below
    it, so the reference takes up the space the test says is kept.
- **Alternative:** none conforming.
- **Moves:** 2 failing.

### 21. `z-index-abspos-009`

- **Cases (2, fail):** `css21-official/html4/z-index-abspos-009.htm`,
  `css/CSS2/zindex/z-index-abspos-009.xht`. Each fails with 216 red pixels.
- **Proposal:** defective, `self-contradiction`. Replacements: `z-index-abspos-001` (official + WPT,
  both pass, `css21.9.9.1` and `css21.E.2`), `authored-equivalent`.
- **Detail (lane P's arithmetic, not re-derived here):**
  - The red is a one-pixel ring of the root's own red border. The page geometry leaves the root 55x55
    and the `z-index: -1` div 53x53, one pixel inside it on every side: 4 × 55 − 4 = 216 pixels.
  - Appendix E paints the root's border in step 1, under the step-2 div. No conforming paint order can
    hide it, so "completely-filled green square and no red" cannot hold.
- **Alternative:** J tolerates a one-pixel root-border ring in the red scan for this case. That is a
  judge route, not an exclusion, and it needs your OK because it widens a red scan.
- **Moves:** 2 failing.

### 22. `border-collapse-offset-001/002`

- **Cases:**
  - **Failing (3):** `css21-official/html4/border-collapse-offset-001.htm`, `-002.htm`, and
    `css/CSS2/tables/border-collapse-offset-002.xht`.
  - **Passing (1):** `css/CSS2/tables/border-collapse-offset-001.xht`.
- **What the two corpora assert:**
  - The maintained official reference was corrected to `height: 34px` for the 30px collapsed cell.
    Under it, "a collapsed cell's specified height also covers its half-borders".
  - The WPT checkout's reference is the stale Mozilla original (`height: 30px`).
  - §17.6.2 says nothing about cell height and half-borders. It covers widths only: "the width of the
    table includes half the table border".
- **Proposal:**
  - Adopt the corrected official reading. Lane Tb lands the half-border height rule, which renders the
    official 001 with 0 diff on Tb's branch.
  - WPT 001 → defective, `superseded-in-profile`. Replacement: the official 001 (`maintained-twin`,
    `css21.17.6.2`), valid once it passes.
  - The 002 pair stays applicable → Tb re-diagnoses after the rule lands. Its expected row is 2px
    shorter than 001's identical cell, and Tb found no single rule that produces both.
- **Alternative:** keep today's rule. The official 001/002 → defective `superseded-in-profile`, with WPT
  001 as replacement. WPT 002 stays for diagnosis.
- **Moves:** 3 failing (official 001 to pass; 002 ×2 pending re-diagnosis) and 1 passing (excluded).

### 23. `border-conflict-element-001d`

- **Cases (1, fails):** `css/CSS2/tables/border-conflict-element-001d.xht`.
- **Proposal:** defective, `contradicts-target`. Replacements: `border-conflict-element-001`, `-001a`,
  `-001b`, `-001c` (WPT, all pass, `css21.17.6.2.1`), `authored-equivalent`.
- **Citation:**
  - §17.6.2: "Borders are centered on the grid lines between the cells". Shared borders are halved.
  - The page is a Mozilla-era pattern test. It needs a collapsed grid and a separated grid to be pixel
    identical, with every edge band at its full 20px.
  - Under half-border geometry the two grids cannot match. The engine's half-model matches Gecko's
    `border-collapse-dynamic-row-001` reference (0-diff, `8a226224`).
- **Alternative:** keep it applicable as Tb work. The page then asks for full-width edge bands, against
  §17.6.2.
- **Moves:** 1 failing.

### 24. `first-child-selector-003`

- **Cases (1, fails):** `css/CSS2/selectors/first-child-selector-003.xht` (`:root:first-child`).
- **Proposal:** `later-feature`.
  - §5.11.1: ":first-child pseudo-class matches an element that is the first child element of some other
    element". The root's parent is the document, not an element, so under CSS 2.1 it does not match.
  - Selectors 4 drops the parent requirement, and the test expects that.
- **Alternative:** keep it applicable → lane S: change the core fork's `IsFirstChild` to the Selectors 4
  rule.
- **Moves:** 1 failing.

### 25. `colors-007` (WPT `syntax/`)

- **Cases (1, fails):** `css/CSS2/syntax/colors-007.html`, a testharness page (904 of 1,192 subtests
  fail). Not to be confused with `css/CSS2/colors/colors-007.xht` and the official `colors-007`, which
  both pass.
- **Proposal:** `later-feature`.
  - It asserts CSSOM canonical colour serialization (`#000000` reads back as `rgb(0, 0, 0)`).
  - It also asserts `#1000` as 4-digit RGBA (Color 4). That conflicts with fork patch 011's CSS 2.1
    rejection of 4-digit hex, which the passing `color-030` family needs.
- **Alternative:** none: the two readings of 4-digit hex cannot both pass.
- **Moves:** 1 failing.

### 26. Encoding twin conflicts

- **Cases:**
  - **Failing (4, WPT):** `css/CSS2/syntax/at-charset-001.xht`,
    `css/CSS2/i18n/syndata/character-encoding-018.xht`, `…/character-encoding-028.xht`,
    `css/CSS2/syntax/character-encoding-041.xht`.
  - **Passing (official, on S-pass):** `character-encoding-018`, `character-encoding-028` and
    `at-charset-001`. They pin the opposite reading of the same bytes.
  - `at-charset-041`, listed in S's batch-4 notes, now passes in both corpora and drops out.
- **The conflict:**
  - REC §4.4 puts "An HTTP "charset" parameter in a "Content-Type" field" above "BOM and/or @charset",
    and says "User agents must ignore style sheets in unknown encodings". The official copies follow it.
  - The WPT copies assert the modern algorithm: a BOM overrides HTTP, and an unknown `@charset` label is
    ignored while the sheet still applies. `character-encoding-041` cites the CSS 2.2 change to §4.4.
- **Proposal (the at-charset precedent):**
  - Follow the twins. Lane S makes the BOM override a UTF-* transport charset, and treats an unknown
    `@charset` label as ignored rather than discarding the sheet.
  - The official `character-encoding-018` and `-028` → defective, `superseded-in-profile`. Replacements:
    their WPT twins (`maintained-twin`, `css21.4.4`), valid once they pass.
  - Official `at-charset-001` follows the same route if S's change turns it red. Whether it does has not
    been checked: today it passes by matching the WPT reference.
- **Alternative:** keep the REC. The four WPT cases → `later-feature`. No engine change; S-pass is
  untouched.
- **Moves:** 4 failing (to pass with S's change) and 2–3 passing (excluded).

### 27. `text-indent-percent-001` (official)

- **Cases (1, fails):** `css21-official/html4/text-indent-percent-001.htm`. The WPT twin passes.
- **Proposal:** defective, `superseded-in-profile`. Replacement:
  `css/CSS2/text/text-indent-percent-001.xht` (`maintained-twin`, `css21.16.1`).
- **Citation:**
  - §16.1: "The indentation is a percentage of the containing block width" (Percentages: "refer to width
    of containing block"). The official reference indents 50px (10% of the 500px div).
  - The WPT twin cites CSS Text 3, and its reference was changed to 30px (10% of the 300px box itself).
  - Lite follows CSS Text 3 today.
- **Alternative:** keep the REC. Lane T resolves against the containing block, and the WPT twin (passing)
  becomes `later-feature`. The net count is 0, at the cost of an engine change.
- **Moves:** 1 failing.

### 28. `first-line-pseudo-012/013` (official)

- **Cases (2, fail):** `css21-official/html4/first-line-pseudo-012.htm`, `-013.htm`. They test
  `vertical-align` on `:first-line`.
- **Proposal:** `optional`. `permits`: §5.12.1, "UAs may apply other properties as well".
  - §5.12.1's list of properties that apply to `:first-line` (font, color, background, `word-spacing`,
    `letter-spacing`, `text-decoration`, `text-transform`, `line-height`) does not include
    `vertical-align`.
  - Their WPT twins are already `optional` (flags `ahem may`). This aligns the two corpora.
- **Alternative:** keep them applicable → lane T, implementing `vertical-align` on `:first-line`.
- **Moves:** 2 failing.

### `margin-collapse-clear-*`: no ruling needed

- The `margin-collapse-clear-000/004/006/010` judge cases passed in batch 6, wave 1.
- Still failing: `margin-collapse-clear-001/002/003/007/008/009` (official + WPT, 12 cases). Their
  references need the HTML UA's `vertical-align: middle` rows for table parts. That is cascade work
  already handed to lane S (Tb-tables.md, batch 6).
- None of the notes lists any of them as a ruling.

## Cases that move, per outcome (if every recommendation is taken)

"Failing" counts cases that leave the failing list. "Passing" counts passing cases that a ruling would
exclude or reroute.

| Outcome | Rows | Failing | Passing |
|---|---|---|---|
| `optional` (with `permits`) | 2, 10, 15, 28 | 7 | 0 |
| `later-feature` | 3, 4, 13, 14, 17, 24, 25 | 11 | 0 (4 if row 14's siblings follow) |
| defective `superseded-in-profile` | 5, 7, 12, 22, 26, 27 | 7 (3 + 1 + 2 + 1, from rows 5, 7, 12 and 27) | 5 (12's `002` ×2, 22's WPT 001, 26's officials ×2), +1 if official `at-charset-001` turns red |
| defective `self-contradiction` | 1, 6, 9, 16, 20, 21 | 14 | 0 |
| defective `contradicts-target` | 11, 23 | 1 | 2 (`bidi-003` ×2) |
| keep applicable → lane (expected to pass after the fix) | 1 (J route), 11 (Bd/T), 12 (F), 18 (G), 19 (P), 22 (Tb), 26 (S) | 22 (4 + 4 + 6 + 2 + 1 + 1 + 4) | 0 |
| keep applicable → lane (open engine work) | 8 (F), 22's `002` pair (Tb) | 6 | 0 |
| **Total** | | **68** | **7** (8 with `at-charset-001`) |

Excluded by an applicability ruling alone: 40 failing cases (7 optional, 11 later-feature, 22 defective).
The other 28 need lane work, recorded once you rule.

## Rulings, 9 December 2026

The user delegated every row to this sheet's judgement ("choose what you think best for each"). Each
choice below is the row's recommendation, except row 14, which also settles the open sibling question.

**The REC against its maintained twin:** follow the maintained twin when browsers agree with it. This
extends the 2026-11 at-charset precedent. `inherit-computed-001` and `inline-block-baseline-003..006`
stay as ruled: there the twins encode a CSS 2.2 proposal that browsers do not all share.

| # | Ruling |
|---|---|
| 1 | WPT `margin-bottom-applies-to-012..015` → defective `self-contradiction`. The official copies stay applicable and J gives them a reviewed `twinDefect`. |
| 2 | `table-sizing-with-adjacent-floats` → `optional`, permits §17.5.2.2 (UAs may use another auto-layout algorithm). |
| 3 | `table-anonymous-objects-211` → `later-feature`; `table-cell-002` stays. |
| 4 | `floats-wrap-bfc-with-margin-006/007.tentative` → `later-feature`. |
| 5 | Official `border-width-011/012`, `outline-width-096` → defective `superseded-in-profile`, WPT twins as replacements. |
| 6 | WPT `pseudo-007` → defective `self-contradiction`, official copy as replacement. |
| 7 | Official `first-letter-punctuation-184` → defective `superseded-in-profile`, `-183/185` as replacements. |
| 8 | `inline-svg-*` ×4 stay applicable → lane F. `absolute-replaced-width-030/031/032` (WPT) go to F with them. |
| 9 | `s-11-1-1b-002/003/004` → defective `self-contradiction`, `-001/005/006/008/009` as replacements. |
| 10 | `font-matching-rule-009` ×2 → `optional`, permits §15.3 (initial `font-family` depends on the UA). The UA default stays Arial. |
| 11 | `bidi-003` ×2 → defective `contradicts-target`, `white-space-collapsing-bidi-003` ×2 as replacements. Bd/T lands `bd-b6-logical-space-collapse.patch`. |
| 12 | `replaced-intrinsic-001/002` ×2 → defective `superseded-in-profile`, `replaced-elements-all-auto` as replacement. F restores `<object>` SVG (`e1911cb3`..`bbf9886a`) and re-checks 003. |
| 13 | `float-percentage-resolution-quirks-mode` → `later-feature`. |
| 14 | `floats-clear-multicol-000/001/balancing-000/001` → `later-feature`. **The four passing siblings follow** (`-002`, `-003`, `-balancing-002`, `-balancing-003`): they test CSS Multi-column too, and an applicable row should not rest on a feature outside the target. |
| 15 | `bidi-alt-001` ×2 → `optional`, permits §3.1 (replaced content is outside the CSS formatting model). |
| 16 | `letter-spacing-080` ×2 → defective `self-contradiction`, `letter-spacing-007` ×2 as replacements. |
| 17 | `content-inherit-002` → `later-feature`. |
| 18 | `content-counter-004` ×2 stay applicable → lane G: `counter(…, square)` paints the marker's figure. |
| 19 | `absolute-non-replaced-height-013` stays applicable → lane P: §10.6.4 gives equal margins even when negative. |
| 20 | `position-relative-035` ×2 → defective `self-contradiction`, `-034/036` as replacements. |
| 21 | `z-index-abspos-009` ×2 → defective `self-contradiction`, `z-index-abspos-001` ×2 as replacements. No red-scan tolerance is added. |
| 22 | The corrected official reference governs: lane Tb lands the half-border height rule. WPT `border-collapse-offset-001` → defective `superseded-in-profile`, official 001 as replacement. The 002 pair stays applicable → Tb re-diagnoses. |
| 22 (revised 11 Dec) | **Reversed on lane TbG's evidence.** The half-border height rule passed official 001 but lost 42 passing cases in both suites (`border-applies-to-001..007`, `border-color-applies-to-001..007`, `border-width-applies-to-001..006`, `blocks-025`) and WPT 001, so TbG backed it out (`bfa7ff97`). The official references also disagree with each other (001 needs +4px, 002 +2px), while both WPT references agree with the test and the border-*-applies-to squares. Official `border-collapse-offset-001/002` → defective `superseded-in-profile`, WPT twins as replacements (both pass). |
| 23 | `border-conflict-element-001d` → defective `contradicts-target`, `-001/001a/001b/001c` as replacements. |
| 24 | `first-child-selector-003` → `later-feature`. |
| 25 | `css/CSS2/syntax/colors-007.html` → `later-feature`. |
| 26 | Follow the twins: lane S makes a BOM override a UTF-* transport charset, and ignores an unknown `@charset` label instead of the sheet. Official `character-encoding-018/028` → defective `superseded-in-profile`, WPT twins as replacements. The same applies to official `at-charset-001` if S's change turns it red. |
| 27 | Official `text-indent-percent-001` → defective `superseded-in-profile`, WPT twin as replacement. |
| 28 | Official `first-line-pseudo-012/013` → `optional`, permits §5.12.1 ("UAs may apply other properties as well"). |

**Order of recording (for lane J).** A defective row's replacement must pass, or the profile reports
`css21-defective-without-passing-replacement`. So:
- **Record now:** rows 2–7, 9–11, 13–17, 20, 21, 23–25, 27 and 28. Their replacements pass in the
  `e5b48342` baseline, or they need none. Row 11's replacement passes today; Bd's patch only moves the
  other four cases.
- **Record after a lane fix:**
  - row 1's WPT rows, after J's `twinDefect` route makes the official copies pass;
  - row 12's rows, together with F's `<object>` change, which turns `002` red;
  - row 22's WPT 001, after Tb's rule makes the official 001 pass;
  - row 26's official rows, after S's change makes the WPT twins pass.
- **No applicability change:** rows 8, 18 and 19 (engine work only).

Each recorded row keeps the existing rationale and appends "Reviewed 2026-12-09 (user ruling, batch 7
sheet): …", as the 2026-11-20 and 2026-11-21 rulings did. For `later-feature` and `optional` rows,
`media` and `requirementIds` are cleared, as `c5504-mrgn-l-002` was.

**Recorded at the wave-2 merge (11 December, by the integrator; lane J's session had ended).**
- Row 12: official and WPT `replaced-intrinsic-001/002` → defective `superseded-in-profile`, `replaced-elements-all-auto` as replacement. With lane FP's `7c746814` (`<object>` SVG restored), `003/004/005` ×2 pass and `002` ×2 turns red, as the row expected.
- Row 22, as revised above: official `border-collapse-offset-001/002` → defective `superseded-in-profile`, WPT twins as replacements. The WPT pair stays applicable.

