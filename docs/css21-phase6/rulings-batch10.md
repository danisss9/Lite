# Batch 10 ruling sheet (18 December 2026)

Five rows needed a decision only the user can make: **exclusions** (cases whose feature belongs to
another track) and **comparison allowances** (a judge reading a picture more leniently). **All five
were ruled on 2026-12-18.** Rows 1 and 4 are recorded in `css21-applicability.json` (row 1 as
`no-machine-oracle` residue entries, row 4 as a `defective` self-contradiction with `html-
precedence-004` as its passing replacement). Rows 2 and 3 are ruled but their **judge-code
implementation is pending** — the acceptance criteria are specified below; until the judges
implement them those 5 cases keep failing. Row 5 needed no decision.

Everything here was measured on `vibe/b9-row1d` at `e91344f4` (17,144/17,811 passing, **51
failing**) with `scripts/run-css21-baseline.ps1 -ShardCount 8 -StartWptServe`; per-case pixel
diffs against the saved baselines (`b10-baseline-pristine` → `b10-baseline-b1`).

Two engine clusters landed this batch instead of rulings: `abspos-001` ×2 (the injected UA sheet
painting itself as a page of text — commit `e91344f4`) and the batch's earlier `list-style-
position-024`/`abspos-024` ×4 (`28f57f98`). A UA-default-font experiment (Arial → the serif
generic) was measured and **reverted**: +10 gained but 35 lost (net −25), the losses being
self-describing judges whose expected geometry is tuned to the current default font's metrics.

## Index

| # | Item | Recommendation | Moves | Kind |
|---|---|---|---|---|
| 1 | The parked 10: iframe/embedded-document cases | exclude with reason "HTML track / embedded documents" | 10 | Clear |
| 2 | `vertical-align-sub-001`/`super-001` ×4: text-over-text AA fringe | coverage reading on the pair judge, or exclude | 4 | Comparison |
| 3 | `font-weight-016` (WPT): Skia faux-bold paints a symmetric fringe | fringe allowance on the check, or exclude | 1 | Comparison |
| 4 | `html-precedence-005` (WPT): contradictory twin of `-004` | record as contradictory twin (batch 9 row 4, still open) | 1 | Clear |
| 5 | `font-matching-rule-014` ×2: missing italic face | keep applicable; waits on the font restore + italic work (batch 9 row 3) | 2 | Clear |
| 6 | `floats-wrap-bfc-006` ×2: reference encodes pre-CAPMIN caption behavior | exclude with recorded reason (no-machine-oracle) | 2 | Comparison |
| 7 | `c42-ibx-ht-000` ×2: reference expects legacy paint order over descendant text | exclude with recorded reason (no-machine-oracle) | 2 | Comparison |
| 8 | `content-177` (WPT): text-over-text AA fringe, phase-aligned (row-2 shape) | extend the row-2 coverage allowance to its reference | 1 | Comparison |
| 9 | `numbers-units-011` ×2: one-device-row ink shift at a fractional line top (designed-metrics fix) | governed one-row shift allowance on its reference | 2 | Comparison |
| 10 | `c542-letter-sp-001` ×2: maintained ref encodes css-text-3 percentage letter-spacing | reclassify later-feature (CSS 2.1 §16.4 invalid) | 2 | Comparison |
| 11 | `containing-block-018` (official): modern Edge fails the official wrap-split test too; WPT <br> twin carries the obligation | reclassify defective (contradicts-target, browser-divergent) | 1 | Comparison |
| 12 | `font-family-015` (WPT): 11 red px from a spec-correct §10.8.1 mixed-font spread; Edge fails it worse (215 red) | disable the red-scan oracle for the entry (records manual-pending) | 1 | Comparison |
| 13 | default-font group ×10: UA default was Arial; every major browser defaults to serif (§15.3) | approve serif default + VisualChecks retune; commit accepted with 4 documented losses (net −6) | 10 | Comparison |
| 14 | `bidi-border-collapse-003` ×2: TNR fractional line height → baseline snap 1 row apart; direction exonerated by controls | governed path-scoped look-same allowance (fails closed) | 2 | Comparison |
| 15 | `white-space-collapsing-breaks-001` ×2: hinted-glyph rasterization fringe (1 faint pixel); layout provably identical | new governed faint-fringe-edge allowance shape (fails closed) | 2 | Comparison |
| 16 | `bidi-002` ×2 + `bidi-004`: wrapping bidi runs kept logical order (single-line gate); no per-line L2 reorder at layout | per-line reorder implemented (UAX#9 L1/L2 + §8.6), risk-scoped to explicit-format runs | 3 | Comparison |

## 1. The parked 10: iframe and embedded-document cases

| Cases | Count | Why they cannot pass on this track |
|---|---|---|
| `html-attribute-021`/`022` (official + WPT) | 4 | iframe `marginheight`/`marginwidth` presentational hints — an HTML-track feature; the fail-closed text-in-corner check never sees its green box |
| `overflow-propagation-001b`/`001c` (WPT) | 2 | script-driven iframe paint: overflow propagating out of an embedded document (6,190 px each) |
| `root-canvas-001` (official + WPT) | 2 | root-canvas background propagation with embedded documents (25,600 px each) |
| `cascade-import-dynamic-control` (WPT) | 1 | script-driven iframe paint |
| `cross-domain-iframe-paint-order` (WPT) | 1 | script-driven iframe paint |

**Recommendation.** Record all 10 as excluded with the reason "HTML track / embedded-document
painting", the same disposition prior batches gave the iframe cases. **Alternative.** Leave them
failing — honest, but 10 of the remaining 51 and none is reachable by CSS 2.1 engine work.

## 2. `vertical-align-sub-001`/`super-001` ×4: the text-over-text AA fringe

**What it is.** Both spans are absolutely positioned at the same static position with the same
96 px font; the green second span must cover the red first. Pixel decomposition of the diff:
actual = red text at coverage ≈0.70 with green text at ≈0.80 composited **over** it; expected =
green over white only. The red channel is identical in both (red and white share r=255); green and
blue are lower in the actual by exactly the red underlayer's contribution. Where the green glyph's
antialiased edge has partial coverage, src-over compositing lets the red underneath show through.
**Text painted over text cannot reproduce the reference's green-over-white edges — no browser
composites the reference's way either** (batch-9 queue note). 1,466–1,578 differing pixels per
case, every one at a glyph edge; the static positions and glyph shapes agree.

**Recommendation (ruled 2026-12-18: coverage allowance — judge implementation pending).** A
coverage reading on the pair judge for these 4 cases. Acceptance criterion, from the pixel
decomposition: at every differing pixel the actual is the expected darkened by an underlayer
showing through the covering ink's partial coverage — channel-wise `actual ≤ expected`, the
difference vector `(expected − actual)` is non-negative in every channel and zero wherever the
covering ink has full coverage, and the differing pixels all sit at glyph edges of an otherwise
identical shape. A pixel that is brighter than the expected in any channel, or a differing pixel
inside a full-coverage glyph interior, still fails. **Alternative (not taken).** Exclude the 4 with
the reason "reference unattainable by antialiased text-over-text compositing".

## 3. `font-weight-016` (WPT): Skia faux-bold paints a symmetric fringe

**What it is.** The paint order is correct (traced: the white `z-index:1` box paints last through
the root's non-negative-z pass). The judge's render shows the red fully covered (0 px) and the
green as a **U-shaped faux-bold fringe, 204 px**: two 1 px vertical slivers at x=7 and x=128
(y 89..129) plus a bottom connector row (y=130) — one connected component of bbox 122×42, which
the solid-line judge rejects (thin=42 > 30). Skia's faux-bold extends ink symmetrically on all
sides (green ink 122×42 vs the red's 120×39); the 2012-era browsers this suite was written
against produced a single asymmetric line. This is a judge-vs-render mismatch, not an engine bug —
changing faux-bold engine-wide would move every bold reading.

**Recommendation (ruled 2026-12-18: fringe allowance — judge implementation pending).** A fringe
allowance stated on this check: accept the symmetric-extension fringe around an otherwise-covered
glyph run — concretely, when the covered (red) ink reads 0 px and the covering (green) ink's
connected components differ from the reference's only by a thin symmetric extension (≤ 2 device
columns on any side) around an otherwise matching shape. **Alternative (not taken).** Exclusion
with the reason recorded.

**Operationalization (user ruling 2026-12-18, corrected after the layout trace; implemented).**
The trace showed the red (`.a`, line y 50..90) and green (`.b`, line y 90..130) runs sit on
**different lines**, so the first wording ("within the covered red element's box + 2 px") compared
sizes only and could not fire positionally. Measured geometry: the white `.overlap` box is
(8,50) 120×80; the red run's ink is 120×40, fully inside it (0 px visible); the green run's
faux-bold ink is 122×42, visible only as the U-fringe (x=7 column, x=128 column, y=130 row =
204 px, one component, bbox (7,89) 122×42, all pure #008000). The user ruled on the corrected
options: **(a)** the covered red ink reads 0 px (no saturated red-hue pixel anywhere in the
render); **(b) size match** — exactly one red own-text run exists in the layout tree and every
green component's bbox fits within that run's ink dimensions (advance width × content-box height,
120×40) + 2 device columns per side (≤ 124×44), position-independent; **(c) thin symmetric
frame** — every ink pixel of each green component within 2 columns/rows of its bbox's
left/right/bottom edge, the left and right sliver columns (carrying ink above the bottom band)
equal in width and non-zero, no non-green ink inside the frame, and every component below the
instructions green. Scoped by exact path `css/CSS2/fonts/font-weight-016.xht` in
`VisualChecks.TryRulingAllowance` (`VisualChecks.Allowances.cs`), wired through `ComponentCheck`
with the layout root; fails closed on any gate. Pin:
`ConformanceTests.FauxBoldFringeAllowance_AcceptsOnlyTheRuledSizeMatchedSymmetricFrame`.

## 4. `html-precedence-005` (WPT): the contradictory twin — still open from batch 9

Batch 9 row 4 recommended keeping §6.4.4 and recording `-005` as the contradictory twin of
`-004` (the two cases assert opposite precedence for the same construct; both cannot pass). The
ruling was never recorded. **Recommendation.** Record it now. **Alternative.** Leave both failing.

## 5. `font-matching-rule-014` ×2: waits on inputs, not on a ruling to fail

Batch 9 row 3: the official copy names `support/AHEM_MissingItalicOblique.ttf`, which neither
vendored tree nor the restore record holds, and the WPT twin fails on its own paint reading
(italic-face work). **Recommendation.** Keep applicable; revisit when the font restore and the
italic-face work land. No decision needed this batch — listed so the queue accounting stays
honest.

## 6. `floats-wrap-bfc-006` ×2: the reference encodes pre-CAPMIN caption behavior

**What it is.** Four outer tables, each a 30-bar left-float staircase (150px…5px, 1px rows,
`clear:left`) plus a nested table (purple grid box, yellow caption). §9.5: the nested table's
wrapper must not overlap the floats, so it steps down to the first staircase row whose band
fits the wrapper width (grid + caption). Two engine behaviors were involved. (a) The §9.5 fit
check ignored the caption width, placing caption-wider-than-grid tables at staircase row 1
where the caption then widened the laid-out table past the containing block's edge — fixed and
verified (diff 34,258 → 5,460 px), then reverted with the rest per this ruling. (b) The grid
box's width solve floors it by the caption's SPECIFIED width (CAPMIN, css-tables-3 §3.9.3 —
Chrome behavior), so the purple background paints the caption's width at the cell row. The
reference encodes the opposite, 2012 CSS 2.1 intent: grid box at grid width, caption
overflowing it. `floats-wrap-bfc-006` is a known Chromium [Failure] — no modern browser
passes it.

**The conflict.** `anonymous-table-box-width-001` (currently passing, WPT route) needs exactly
that specified-width floor: an empty caption with `width:100px` over an empty grid must widen
the grid box to 100px or its green border-bottom paints nothing. Chrome passes it via CAPMIN;
Firefox fails it (bug 674520, ignores CAPMIN). The two tests cannot both pass under one uniform
caption-floor rule.

**Ruling (2026-12-18).** Exclude both routes (`css/CSS2/floats/floats-wrap-bfc-006.xht`,
`css21-official/html4/floats-wrap-bfc-006.htm`) as no-machine-oracle residue with the reason
recorded in `css21-applicability.json`; the engine stays Chrome-matching on caption floors and
all engine changes are reverted. Verified full-baseline data for the declined alternative
(intrinsic-only grid floor, caption measured as if `width:auto`): +2 gained (this pair), −1
lost (`anonymous-table-box-width-001`), net +1, no other change across 17,800 cases.

## 7. `c42-ibx-ht-000` ×2: the reference expects a legacy paint order

**What it is.** A span with a 10px lime border and 2px vertical padding wraps across lines
2–4 beside red `<em>` text (`font:10px/12px Ahem` div, `em { font:1em/1 Ahem; color:red }`).
Because border+padding (12px) exactly equals the line-height (12px), each line fragment's
border band tiles exactly over the previous line's content area — the test is constructed so
the borders cover the content areas. The layout trace shows the red em's glyphs sitting
exactly in the span's per-line content areas (same font, same baseline), with the covering
lime in the reference coming from adjacent fragments' border bands reaching into those
content areas. Diff: 1,300 px = 13 red Ahem glyph squares (10×10 each).

**The conflict is paint order.** This engine paints standard CSS 2.1 Appendix E tree order —
an inline box's borders paint when the box is visited, before its descendants' text — so the
red em glyphs paint ON TOP of the span's lime bands. The reference expects the span's
borders to paint OVER the em's text but UNDER the span's later green text: an order between
the span's own two children that no standard tree-order or per-line walk produces. The ref
appears to encode legacy IE5-era paint order (the CSS1 test suite predates modern painting
models); modern browsers paint tree order and would show the red too. Same pattern as row 6.

**Ruling (2026-12-18).** Exclude both routes (`css/CSS2/css1/c42-ibx-ht-000.xht`,
`css21-official/html4/c42-ibx-ht-000.htm`) as no-machine-oracle residue with the reason
recorded in `css21-applicability.json`; the engine keeps standard Appendix E tree-order
painting. An engine paint-order change was considered and declined: it contradicts
Appendix E, would also cover the span's later green text if borders painted last, and
carries suite-wide regression risk.

## 8. `content-177` (WPT): the text-over-text AA fringe, phase-aligned — row 2's shape

**What it is.** Single WPT route (no official twin). `div { position:relative; font:3em
sans-serif; color:red }`, both spans `position:absolute; top:0; left:0`: `span.test` (red)
carries `::before { content:'TEST &#x46;&#x41;&#x49;&#x4c;' }` plus its own `ED`; `span.control`
(green, later in tree order) carries the same 32-character literal string — CSS content
strings do not decode HTML entities, which is what the case verifies. The reference is a
plain static `div` with the green string alone. The entity-literalness aspect was fixed in an
earlier session (Parser CDATA guard + pin `XhtmlStyleCdata_KeepsCharacterReferencesLiteral`);
the remaining fail is purely visual.

**Pixel decomposition (verified on the saved render pairs).** 3,438 differing pixels, every
one the expected darkened channel-wise at a glyph edge, off the page background, outside
full-coverage interiors — all satisfy `PixelDiff.CompareCoverageUnderlayer`. Zero differing
pixels sit on the background, which proves no red ink extends beyond the green ink: the red
runs are phase-aligned with the green run (any sub-pixel misalignment would leave red slivers
on the background at tolerance 0). The earlier open-work note attributing this fail to the
runs rasterizing at different sub-pixel positions was wrong. Sampled edge pixel: expected
(129,192,129) ≈ 50% green over white; actual (129,142,79) = the same green coverage
composited over the red underlayer (R unchanged — red and white share R=255; G and B lowered
by the underlayer's contribution through the covering ink's partial coverage).

**Ruling (2026-12-18).** Extend the row-2 governed coverage-underlayer allowance to this
reference: `css/CSS2/generated-content/content-177-ref.xht` joins
`WptRefTestRunner.CoverageUnderlayerReferences`. The semantics are unchanged and still
strict — any pixel brighter than the expected in any channel, any differing pixel on the page
background (underlayer fully visible), or inside a full-coverage interior still fails. No
engine change: text painted over text cannot reproduce the reference's ink-over-background
edges (row 2's principle). Bite proof: without the entry the case fails (0/1, "No reference
path passed"); with it, it passes.

## 9. `numbers-units-011` ×2: one-device-row ink shift at a fractional line top

**What it is.** The designed-metrics fix (engine work, same commit): layout read Skia's
fitted strike metrics for alias-edged faces — `GridFitBoxFace` aliases Ahem for ink
grid-fitting and Skia then fits the strike's metrics too, drifting from Ahem's designed
hhea ratios (all its tables agree: 0.8em ascent / 0.2em descent; at 1000px the strike reads
797/203, at 48px 38.016/38.4). Browsers scale font units linearly, so layout now reads the
designed ratios for alias-edged faces (`TextMeasure.LayoutVerticalMetrics`, scoped to
alias-edged faces only — every other face's strike metrics already equal its hhea ratios).
That fix gains `font-size-116` (the 1000px em box had been three device rows short of its
line box → 27 red px; now 0).

**The regression, verified from the suite's own failure artifacts.** `numbers-units-011`'s
Ahem X (48px, line-height:1) sits at fractional line top 108.398 (the paragraph above is
18.398px tall). Pre-fix fitted ascent 38.016 → baseline 146.414 → pixel-snapped to 146 →
ink rows 108–155, exactly matching the reference's pixel-snapped background box — an
accidental match. Post-fix designed ascent 38.4 → baseline 146.798 → snapped to 147 → ink
rows 109–156. The diff is 96 px at exactly two edge rows (108 and 156); the 48×48 block is
otherwise pixel-identical, shifted one device row down. With correct linear metrics the ink
cannot land on the reference's snapped rows at this fractional line top — a browser with
linear metrics lands where the fixed engine does — so the pre-fix pass was strike-drift
luck and this reference's pixel-exact expectation is knife-edge w.r.t. fractional line tops.

**Ruling (2026-12-18).** Keep the fix and add a governed one-device-row shift allowance
scoped to `css/CSS2/values/numbers-units-011-ref.xht`
(`WptRefTestRunner.OneRowShiftReferences` + `PixelDiff.CompareOneRowShift`, the vertical
mirror of the ruled one-column-shift allowance for `c5502-imrgn-r-003-ref.xht`). The pair
additionally accepts a render whose ink is identical after a one-device-row shift — any
other change of shape, tone or size, and a shift of two or more rows, still fails. Covers
both routes (the official twin retargets to the same reference path). Full baseline vs
b10-baseline-row8: +3 gained (font-size-116, numbers-units-011 ×2), 0 lost.

## 10. `c542-letter-sp-001` ×2: the maintained reference encodes css-text-3 percentage letter-spacing

**What it is.** The case's six divs test letter-spacing patterns against a striped reference;
five match pixel-perfectly. The sixth, `.ten { letter-spacing: 200%; }` (content " xx xx "),
fails: the maintained reference (Talbot) encodes the percentage resolving to 60px — 200% of
the 30px font size (Ahem's space is also 1em, so a space-width basis gives the same 60px) —
while the engine renders the div with normal spacing (verified from the failure artifacts:
aqua runs at 30px advances). The test's own comment says "percentages are now valid per
CSS-Text"; the applicability rationale already flags the css-text-3 citation.

**Why the engine is right.** CSS 2.1 §16.4 defines letter-spacing as
`normal | <length> | inherit` — a percentage is not a valid value, so the declaration is
invalid and dropped (CSS 2.1 error handling), leaving the initial `normal`. The engine does
exactly that. The reference encodes a later-specification behavior, not a CSS 2.1 one.

**Coverage.** 124 sibling letter-spacing cases pass (62 WPT + 62 official:
letter-spacing-004..102, applies-to-001..015, c542-letter-sp-000 with all eight CSS 2.1
length units) — the CSS 2.1 surface (normal keyword, negative lengths, span overrides,
inherit) is covered without this case.

**Ruling (2026-12-21).** Reclassify both routes (`css/CSS2/css1/c542-letter-sp-001.xht`,
`css21-official/html4/c542-letter-sp-001.htm`) as later-feature with the reason recorded in
`css21-applicability.json`, mirroring the batch-7 row-14 multicol precedent (media and
requirementIds emptied). Implementing percentage letter-spacing was declined: it is a feature
beyond the pinned CSS 2.1 target, its percentage basis is ambiguous (font-size vs space-width
— the Ahem reference cannot disambiguate, both give 60px), and it risks the 124 passing
siblings.

## 11. `containing-block-018` (official): modern browsers fail the official wrap-split test too

**What it is.** The official 2011 case wraps a `position:relative` inline span (#test, 5px silver
border, 50px padding) inside a `direction:rtl` div around several lines of filler text plus two
abspos 30×30 green squares (.top-right / .bottom-left) that must exactly cover two red control
borders (#tr-control border-top 30px red, #bl-control border-bottom 30px red); it passes when no
red is visible. The engine fails it with 1800 red pixels: edge-carrying RTL lines keep logical
order (the pinned legacy path) and the §8.6 slice mirror only triggers on forced <br> items, so
wrap-splits keep LTR-style fragment padding and the controls land at the wrong line ends. The
§10.1 containing-block formula itself (ContainingBlockOf) is correct — verified against Edge's
implied CB.

**Why it is browser-divergent.** Headless Edge 159 fails the official test too — 900 red,
font-independent, screenshot-confirmed over CDP — while passing its WPT twin
(`css/CSS2/box-display/containing-block-018.xht`, which replaces the wrap with <br>) at 0 red and
both cb017s. Lite shows the same pattern (official 1800 red, twin 0 red). Passing the official
expectation requires RTL visual ordering of edge-carrying lines plus wrap-split slice mirroring
that no modern browser implements; a prior attempt (commit 28f57f98) regressed rtl-basic ×2,
floats-placement-007 and the WPT twin and was reverted. The WPT maintainers themselves replaced
the wrap with <br> in the twin.

**Coverage.** The WPT twin carries the same css21.10.1 obligation (authored equivalent, <br>
instead of wrap); the surrounding containing-block family (010/011/013/015/017/019,
abspos-containing-block-010) covers §10.1 on both routes.

**Ruling (2026-12-21).** Reclassify the official route
(`css21-official/html4/containing-block-018.htm`) as defective (contradicts-target) — the
inventory's browser-divergent recording, mirroring the batch-7 row-11 bidi-003 precedent (Edge
fails the case; the authored-equivalent twin carries the obligation) — with the reason recorded
in `css21-applicability.json` (media and requirementIds kept, defect + replacement recorded).
The WPT twin route is untouched (manual-pending on its dom-interact flags). Implementing the
divergent 2011-design behavior was declined: it diverges from every modern browser and conflicts
with pinned legacy behavior.
## 12. `font-family-015` (WPT): the 11 red pixels are a spec-correct mixed-font spread

**What it is.** span.a is red with `font-family: Terminal, Courier New`, span.b green with
`Courier New`; both hold Hebrew U+05E2 plus an inner silver X, under `p { font: 900 5em/0 serif }`
(line-height 0), so the two lines must overlap and the green glyph must exactly cover the red one.
The engine fails it with 11 exact red pixels.

**Why no engine fix exists.** With line-height 0 each inline box collapses to a point
(ascent−descent)/2 above the shared baseline (§10.8.1 half-leading); consecutive baselines sit
the spread of those points apart. At 80px the Times New Roman strut collapses at 26.9922px and
Consolas (Lite's Courier New substitute) at 26.7578px — a 0.234375px spread that straddles the
SnapToDevicePixelY .5 boundary, so the baselines snap to 133 vs 134 and the green glyph paints 1px
off the red one. Headless Edge 159 fails the same test worse: 215 exact red pixels with a 6px
baseline split (real Courier New metrics), and the Terminal raster font is unusable in DirectWrite
so every glyph falls back. Forcing mixed-font line-height:0 lines to zero height would contradict
§10.8.1 and Edge; removing the baseline snap regresses the Ahem reference tests.

**Ruling (2026-12-21).** Disable the red-scan oracle for this entry only (`"redScan": false` in
`css21-pass-condition-reviews.json`, merged into `css21-pass-conditions.json` by
`scripts/gen_css21_pass_conditions.py`) so the outcome records manual-pending like its siblings
font-family-012/016 — off the fail list but still visible, with the Edge evidence (215 red px, 6px
split, Terminal unusable headlessly) recorded in the entry note as the manual evidence.
Reclassifying the case out of the matrix was declined in favor of keeping it visible.
## 13. Default-font group: UA-default serif (§15.3) + VisualChecks retune — committed with 4 accepted losses

**What it is.** Ten failures (`escapes-001` ×2, `margin-collapse-020/021` ×4, `margin`/`padding-em-inherit-001` ×4)
trace to Lite's initial font-family being Arial while every major browser ships a serif UA default
(Times New Roman on Windows); the suite's references were authored against browser-default metrics.

**Ruling (2026-12-21, two parts).** (a) Approve the spec-correct fix — UA default = platform serif
(§15.3 leaves the initial value to the UA) — plus a measurement-based VisualChecks retune for TNR
metrics, with strict evidence requirements (before/after pixels per loss, minimum-change thresholds,
flake re-runs, full-baseline diff, mutation-proven pins). (b) After the delivered baseline measured
+10/−4 (independently re-verified by the parent against row-11), rule to COMMIT NOW with the 4
remaining losses documented as open engine items (net −6) instead of holding for strict 0-loss.

**Delivered (agent commit b3248704, cherry-picked as 224dffa0).** One-line engine change
(`s_defaultFontFamilies = PlatformFonts.Serif`) + four retunes: text-decoration band bounds end AT
`textTop` / start AT `textBottom` (18 tests); `PerimeterInked` any-ink edge closing (8 tests);
words-2-4 gap 5→6 (2 tests); AlignRight justify band-merge (2 tests). Pin
`DefaultFontFamily_IsThePlatformSerifFace` with mutation evidence proven in the integration tree
(revert→FAIL "got [Arial]", restore→PASS). Combined baseline b10-baseline-row13 vs row-12:
GAINED 10, LOST 4 (exactly the accepted losses), OTHER 0 — no interaction with the six newer commits.

**The 4 accepted losses (open engine items; investigation agents launched 2026-12-21):**
1. `bidi-border-collapse-003` ×2 — engine: RTL table cells render 21px vs LTR 20px with TNR
   (sub-pixel bidi text positioning; TableEngine.cs pass 1 / TextMeasure.WrapText line-box height).
   The judge fringe budget (228) cannot cover the true edge difference without unreasonable loosening.
2. `white-space-collapsing-breaks-001` ×2 — reftest pixel-exact off by 1 antialiasing pixel at (7,63):
   the green box's left edge lands on a fractional X in the test, an integer X in the reference.
   Engine sub-pixel fix, or a governed `OneColumnShiftReferences` allowance in WptRefTestRunner.cs
   (allowance lists are ruling-gated — pending user ruling if no engine fix exists).
   (Root cause corrected by ruling row 15: the fractional-X theory was disproven by layout dumps —
   the boxes are pixel-identical; the diff is a hinted-glyph rasterization fringe. Resolved there.)
## 14. `bidi-border-collapse-003` ×2: governed path-scoped look-same allowance

**Investigation (clean stop, then ruling).** The engine-investigation agent proved this is NOT a
direction/bidi bug: all four cells measure identically (contentH 18.398438); Times New Roman's
fractional normal line height at 16px (18.398438px) puts the two identical tables at different
fractional Y offsets (grid tops 52.898438 vs 94.296875), and browser-standard baseline snapping
(MathF.Round) lands the text baselines at y=71 vs y=112 — one row apart relative to each table's
ink-bbox top. Controls: two identical RTL tables FAIL identically (632 diffs), two identical LTR
tables FAIL identically, the original page with Arial forced is pixel-exact PASS (0 diffs) —
direction conclusively exonerated; all 632 differing pixels are text-glyph antialiasing, zero
background/border pixels differ, and the engine's bidi border rendering is pixel-identical.
Engine avenues (baseline-snap change, whole-pixel layout, line-height change, paint-rect snapping)
were measured and rejected as global behavior changes with certain massive baseline losses; the
global budget retune (632 vs 228, 2.8×) was judged unreasonable.

**Ruling (2026-12-21).** Approve a governed, path-scoped allowance in `VisualChecks.Allowances.cs`
for exactly these two paths — fails closed unless ALL hold: (a) exactly two ink bands with boxes
within EdgeTolerance; (b) every pixel outside the text line boxes bit-exact between the tables;
(c) all text-box pixels align under one global vertical shift dy∈{0,−1,1} within PixelTolerance;
(d) unshifted text-phase count within the text-line-area bound (measured 632 vs 4316px).

**Delivered (agent commit 1ec56615, cherry-picked as 8ed73727).** `TryBidiBorderCollapsePhaseAllowance`
routed from `TryRulingAllowance`; look-same dispatches with the layout tree; 6 fail-closed pins
(`BidiBorderCollapseAllowanceTests`: sibling path, border-color mutation, background mutation,
geometry +2 rows, text-content blob all still FAIL). Mutation proven in the integration tree
(path match disabled → both routes FAIL 229>228; restored → PASS). Gates css21 52/0, wpt 86/0+2.

## 15. `white-space-collapsing-breaks-001` ×2: new governed faint-fringe-edge allowance shape

**Investigation (clean stop, then ruling).** The hand-off's fractional-X theory was DISPROVEN:
layout dumps show the green box pixel-identical in test and reference (both (8, 50.3984)–(792,
82.3984), backgrounds snapping to (8,50)–(792,82)). The single differing pixel at (7,63) is a
glyph-rasterization artifact: Lite renders text with SkiaSharp's default hinting
(SKFontHinting.Normal, never overridden), and the hinted TNR "A" bottom-left serif foot rasterizes
~0.08px left of the integer origin (ink at column 7, coverage 21/255), while browsers use
natural/unhinted outlines with subpixel positioning; hinted Arial does not bleed — which is why
the test passed before the row-13 serif default. Layout, line breaking and background snapping
are all correct. A global Hinting=None experiment passed the target but measured GAINED 2 /
LOST 58 / OTHER 4 (net −56) on the full baseline — rejected per the 0-loss contract. The existing
`OneColumnShiftReferences` allowance does not fit (a whole-render column shift would move the
green box too), so a new allowance shape was required.

**Ruling (2026-12-21).** Approve a new governed allowance shape for exactly these two paths —
fails closed unless: painted element geometry identical (painted-decoration rect sets, exact
float equality) AND every differing pixel is faint (max channel deviation ≤ 38/255 ≈ 14.9%,
derived from the measured 12.2% fringe with headroom) AND 4-adjoins a pixel identical in both
renders whose expected color steps from the fringe pixel's expected color (the otherwise
identical edge) AND ≤ 4 diff pixels total. Keyed on the ROOT test path so no other test sharing
the reference can inherit it.

**Delivered (agent commit 2d8c0bd3, cherry-picked as 3a801803).** `PixelDiff.CompareFaintFringeAtEdge`
+ `WptRefTestRunner.FaintFringeEdgeTests` scoped to the two ruled root paths; 2 synthetic pins
(`ConformanceTests`). Mutation proven in the integration tree (scope emptied → both routes FAIL;
restored → PASS with the allowance note). Gates css21 52/0, wpt 86/0+2.

## 16. bidi-002 ×2 + bidi-004: per-line bidi reorder for wrapping runs (UAX#9 L1/L2 + §8.6)

**Root cause (prior diagnosis, Edge-159 ground truth).** LayoutInlineRun collected inline items in
logical order and called ReorderForBidi once before the line loop; the single-line gate
(totalWidth > firstW + 0.5 && CanWrap → StripExplicitFormatting) made any wrappable overflowing run
keep LOGICAL order, so no per-line L2 reorder ever happened at layout for multi-element runs. The
paint-time per-line reorder (Drawer.Text BidiReordersByLine) only covers a block leaf's own text —
it cannot reorder across inline element boundaries or re-anchor §8.6 edges. Edge ground truth
confirmed the required semantics: breaks on the logical stream → each line box reordered
independently → §8.6 visual-order edges with split sides masked.

**Fix (agent commit 970e8822, cherry-picked as 4c02e72d).** Wrapping bidi runs carrying explicit
formatting chars or embed/override scopes now resolve paragraph levels once over the logical stream
(TryBeginWrappingBidi), keep line-breaking logical, and reorder each committed line box
independently at emission (ReorderLineForBidi — L1 trim + L2 reversal, relX assigned in visual
order). FlushWrapperFragments tracks per-line visual segments so §8.6 join-side masking works
within a line. Risk-scoped per the plan: pure base-RTL wrapped text stays on the existing
paint-time path. Mid-course blocker found and fixed: Fold's segment-contiguity test used the
global emit seq, so out-of-flow/forced-break items falsely split legacy boxes' per-line fragments
(regressing containing-block-018.xht manualpending→fail); the gap test is now scoped to bidi visual
emission (splitOnGap) and cb018 renders pixel-identical to clean HEAD.

**Verification.** 4 pins in BidiPerLineTests with mutation evidence re-proven in the integration
tree (engagement disabled → bidi-002 FAILS "No reference path passed"; restored → PASS; controls
unchanged). Watch controls all PASS: direction-unicode-bidi-*, line-breaking-bidi-*,
text-align-bidi-*, unicode-bidi-*, rtl-basic, unicode-bidi-applies-to (26), cb018 twin still
manualpending, both row-14/15 allowances still PASS. Gates css21 52/0, wpt 86/0+2; units 1173/5
(1161 + 2 + 6 + 4 pins). Combined baseline b10-baseline-row15 vs row-14: GAINED 3 targets (plus
the row-14 load flake recovering), LOST 0, OTHER 0 — fail count 0.
## Not rulings — engine work still open (0 cases, verified against the row-15 screen matrix)

Verified against the b10-baseline-row15 screen matrix (2026-12-21): ZERO remaining failures —
17,176 pass / 0 fail / 575 manualpending / 42 unsupported of 17,793 cases. The last 3 (`bidi-002`
×2 + `bidi-004`) are resolved by ruling row 16's per-line reorder; the 4 row-13 accepted losses by
the governed allowances of rows 14 (`bidi-border-collapse-003` ×2) and 15
(`white-space-collapsing-breaks-001` ×2), each fails-closed and path-scoped with mutation-proven
pins and 0-loss combined baselines; the default-font group ×10 by row 13 (commit 224dffa0).
Manual-pending (575) and unsupported (42) cases remain visible in the matrix by design. Earlier
stale entries (`escaped-newline-001`, `c25-pseudo-elmnt-000`, `root-box-002` ×2 each) pass in all
baselines; `html-precedence-005` is not in the screen matrix. `inherit-static-offset-003`,
`floats-line-wrap-shifted-001`, `absolute-non-replaced-width-028`, `font-matching-rule-014` ×2 and
`font-family-015` are resolved (agent commits ff1dd3ed, 651ff4c8, e8977c25, 9538c5cd; ruling rows
11-12).
