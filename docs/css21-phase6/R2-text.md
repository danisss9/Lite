# CSS 2.1 Phase 6 — Batch 7 Route Lane R2 (text, fonts, line box and bidi)

Branch: `css21/b7-r2` (worktree `C:\Repos\Lite\.claude\worktrees\b4-p`).  
Queue: `Lite.Conformance/artifacts/lanes/R2.txt` (268 cases: 117 official, 151 WPT).  
No engine changes.

## Owned files

- `Lite.Conformance/Css21/VisualChecks.Text.cs`
- `scripts/css21_pass_conditions/text.py`
- Unit tests added to `Lite.Tests/Css21CoverageTests.cs`

## Edits outside owned files

- `scripts/gen_css21_pass_conditions.py` (commit `994941d2`, already on branch base): a check-less `manualPending` review yields to a machine check when a family template produces one.
- `Lite.Conformance/Css21/VisualChecks.Core.cs`: **not modified**.

## Progress

### Summary (268 cases in `R2.txt`)

| Outcome | Official | WPT | Total |
| --- | ---: | ---: | ---: |
| Machine check → **PASS** | 75 | 91 | **166** |
| Machine check → **honest FAIL** (handed in to lane T) | 10 | 14 | **24** |
| Residue (exclusion proposals / follow-up) | 32 | 46 | **78** |
| **Total** | **117** | **151** | **268** |

### Commit 1 (`5eceadcf`) — Existing-judge sentence templates in `text.py`
- **Moved on `R2.txt`:** +47 `manualpending` → `PASS` (19 official, 28 WPT), +2 `manualpending` → honest `FAIL` (`font-weight-016.xht`, `text-decoration-position-001.xht`).
- **Cross-family:** +3 `manualpending` → `PASS` (`background-applies-to-008.xht` in R3; `default-attribute-selector-005.htm/.xht` in R5).
- **Cases moved to PASS:** `bidi-display-block-001` (×2), `c527-font-009` (×2), `font-045` (×2), `font-145`, `font-applies-to-003`, `font-family-applies-to-003`, `font-family-rule-010` (×2), `font-matching-rule-013` (×2), `font-size-113` (×2), `font-style-001` (×2), `font-weight-001` (×2), `fonts-009` (×2), `inline-formatting-context-014`, `line-box-height-001`, `line-height-003`, `line-height-014`, `vertical-align-baseline-004` (×2), `vertical-align-boxes-001` (×2), `inlines-009`, `inlines-010`, `text-align-003` (×2), `text-align-004` (×2), `text-align-bidi-012` (×2), `text-align-bidi-013` (×2), `text-decoration-001` (×2), `text-decoration-002` (×2), `text-decoration-067` (×2), `text-decoration-margin-001` (×2).
- **Verified:** units `1029/1029`, `css21` `52/0`, `wpt` `86/2`, `R2-pass` `2382/2382`, `canary` `960/960`.

### Commit 2 (`14e646c6`) — Extended `text-decoration` checks (CSS 2.1 §16.3.1)
- **Judge additions (`VisualChecks.Text.cs`):** `ColorBlendMatches` (fail-closed antialiased color-blend matching), strict forbidden-line checks (`Over`/`Under`/`Through == false`), whole-block `scope: "all"`, `CheckContiguousUnderline` (`contiguous` uniform-thickness + `unbroken`), `marker`, `parent-child`, `between-squares`, `text-not-image`, `skip-box`, and `anchor: "page"` no-underline image scan.
- **Unit tests:** `ColorBlendMatches_AdmitsAntialiasedBlendsAndRejectsWrongHues`, `CheckContiguousUnderline_RejectsGapsAndThicknessSteps`.
- **Moved on `R2.txt`:** +24 `PASS`, +10 honest `FAIL` (cumulative 71 pass, 12 fail).
- **Cases moved to PASS:** `text-decoration-066` (×2), `081` (×2), `082` (×2), `083` (×2), `084` (×2), `applies-to-003` (×2), `color-001` (×2), `parent-child-001` (×2), `propagation-001` (×2), `propagation-002` (×2), `bidi-text-decoration-underline-001` (×2), `text-decoration-va-sub-super-002`, `text-decoration-va-sub-super-004`.
- **Verified:** units `1031/1031`, `css21` `52/0`, `wpt` `86/2`, `R2-pass` `2382/2382`, `canary` `960/960`.

### Commit 3 (`8f3e9b10`) — Alignment, line-box, vertical-align and font checks
- **Judge additions (`VisualChecks.Text.cs`):** border-interior re-read and `line-count`/`weight-monotonic` in `FirstLineWider`; `overflow`, `corner-marker`, `inner-same-height`, `tight-wrap`, `step-boxes`, `space-above-box`, `bottoms-aligned`, `right-half-le`, `monotonic-grow` in `TextInBox`; `same-height-tops`, `slant-tops`, `same-height-marker`, `same-size-bottom-marker`, `left-ge-right`, `wider-or-equal` in `SlantPair`; `above`, `gap-below`, `gap-above`, `has-box` in `LineBelow`; `box-right`, `marker`, and raw pixel edge scan (`RawInkHorizontalExtent`) in `AlignRight`/`AlignCenter`; 1px-gap column splitting in `LinesSame`.
- **Unit tests:** `R2_LineBoxAndFontVariants_FailClosedOnMisalignedOrInvertedShapes` (and registered existing `first-line-wider` in `PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute`).
- **Moved on `R2.txt`:** +53 `PASS`, +8 honest `FAIL` (cumulative 124 pass, 20 fail).
- **Cases moved to PASS:** `text-align-bidi-005/006/007` (×2), `text-align-applies-to-003` (×2), `text-align-inherit-001` (×2), `inline-formatting-context-010` (×2), `010c`, `010d`, `020` (×2), `021` (×2), `line-height-applies-to-010` (×2), `line-height-bleed-003` (×2), `line-height-normal-recommendation-001` (×2), `vertical-align-115/116` (×2), `vertical-align-applies-to-010` (×2), `vertical-align-baseline-005` (×2), `006a`, `direction-applies-to-010` (×2), `font-017/018` (×2), `font-size-applies-to-003` (×2), `font-size-rule-003` (×2), `font-style-applies-to-015` (×2), `font-matching-rule-008` (×2), `font-weight-rule-002` (×2), `white-space-control-characters-001` (×2), `white-space-pre-007` (×2).
- **Verified:** units `1032/1032`, `css21` `52/0`, `wpt` `86/2`, `R2-pass` `2382/2382`, `canary` `960/960`.

### Commit 4 (`9d978cc4`) — Bidi, first-line and hover-interaction checks
- **Judge additions (`VisualChecks.Text.cs`):** `lines-text-equal`, `bidi-direction-002`, `above-right-excl` in `PaintedFont`; `instruction-border`, `instruction-bg`, `instruction-text-color`, `box-no-fail`, `rtl-borders`, `three-band` in `TextInBox`; `bidi-list` in `AlignRight`; `scope: "all"` (with antialiased color blend) in `FirstLineColor`; `words-2-4`, `left-longer-than-right`, `optional-rightmost` + `GroupWordClusters` in `EdgeLetter`.
- **Unit tests:** `R2_GroupWordClusters_SplitsSeparatedWordsAndMergesGlyphs`.
- **Moved on `R2.txt`:** +42 `PASS`, +4 honest `FAIL` (cumulative 166 pass, 24 fail).
- **Cases moved to PASS:** `first-line-pseudo-001/002/004/005/010/011` (×2), `first-line-pseudo-017`, `font-144`, `markers-rtl-001` (×2), `bidi-override-001/002/005` (×2), `bidi-direction-002` (×2), `bidi-position-fixed-001` (×2), `bidi-list-004/005/006/007` (×2), `bidi-table-002` (×2), `bidi-unicode-bidi-003` (×2), `bidi-color-001` (×2), `bidi-first-letter-006` (×2).
- **Cross-family (already passing in R5):** `case-sensitive-000/001`, `escapes-001/003..008`, `keywords-000` (10 official cases).
- **Verified:** units `1033/1033`, `css21` `52/0`, `wpt` `86/2`, `R2-pass` `2382/2382`, `canary` `960/960`.

### Calibration & cross-family verification
- `css21-llm-calibration` (35 R2-kind known-fail cases from `calibration-manifest.json`): **0 false passes** (every still-failing engine case remained FAIL; cases that passed were already fixed in engine batches 4–6).
- `T.txt` (batch-7 text/bidi/font known-fail list): **0/56 passed** (0/26 official, 0/30 WPT) — **0 false passes**.
- `R3-pass.txt`: **3,899/3,899 passed** (2,366/2,366 official, 1,533/1,533 WPT) — **0 losses**.
- `R5-pass.txt`: **3,304/3,304 passed** (1,695/1,695 official, 1,609/1,609 WPT) — **0 losses**.

## Handed in (to Lane T — 24 honest engine failures)

1. **CSS 2.1 §16.3.1 `text-decoration` ancestor color/thickness/vertical-position propagation (11 cases):**
   - `css/CSS2/text/text-decoration-position-001.xht`: `div { color: black; text-decoration: overline; }` with child `span#wrapper { color: white; }` paints blank — decoration uses descendant's white color instead of ancestor's black.
   - `css21-official/html4/text-decoration-070.htm`, `css/CSS2/text/text-decoration-070.xht`: `#test { color: lime; text-decoration: line-through; }` with child `span { color: blue; }` paints a blue line-through instead of lime/green.
   - `css21-official/html4/text-decoration-color-002.htm`, `css/CSS2/text/text-decoration-color-002.xht`: `div { color: orange; text-decoration: underline; }` with child `span { color: blue; }` paints a blue underline instead of orange.
   - `css21-official/html4/text-decoration-089.htm`, `css/CSS2/text/text-decoration-089.xht`: `div { color: orange; text-decoration: underline; }` with child `span { color: gray; }` paints gray underlines under `LINE A` and `LINE B` instead of orange.
   - `css21-official/html4/text-decoration-thickness-001.htm`, `css/CSS2/text/text-decoration-thickness-001.xht`: `div { text-decoration: underline; }` across `50pt`/`30pt`/`20pt` spans draws three disjoint underlines of different thicknesses instead of one contiguous constant-thickness line.
   - `css/CSS2/text/text-decoration-va-sub-super-001.xht`, `css/CSS2/text/text-decoration-va-sub-super-003.xht`: ancestor `4em` `line-through` over `0.4em` `vertical-align: sub`/`super` child paints an orange line crossing through `"abcde"` instead of a black line at the ancestor's vertical position above/below `"abcde"`.
2. **CSS 2.1 §15.4 / §15.6 synthetic bold & italic fallback (3 cases):**
   - `css/CSS2/fonts/font-weight-016.xht`: `font: 600 2.5em/1em Ahem` synthetic bold expands on three sides (122×42 U-shaped outline around `.overlap`) instead of a single narrow vertical green line.
   - `css21-official/html4/font-matching-rule-014.htm`, `css/CSS2/fonts/font-matching-rule-014.xht`: `font-family: MissingItalicOblique, serif; font-style: italic;` falls back to upright `Arial` (`Italic == false`) instead of resolving or synthesizing an italic face.
3. **CSS 2.1 §9.4.2 / §16.2 justification before wrapped inline-table / inline-block (4 cases):**
   - `css21-official/html4/inline-formatting-context-018.htm`, `css/CSS2/linebox/inline-formatting-context-018.xht`, `css21-official/html4/inline-formatting-context-019.htm`, `css/CSS2/linebox/inline-formatting-context-019.xht`: `text-align: justify` does not justify the first line when the following `inline-table`/`inline-block` wraps to line 2 (both lines render equal width).
4. **CSS 2.1 §10.8.1 `vertical-align` step alignment (2 cases):**
   - `css21-official/html4/c544-valgn-000.htm`, `css/CSS2/css1/c544-valgn-000.xht`: the 4 white boxes do not descend monotonically (box 2 at `top=114` sits higher than box 1 at `top=117`).
5. **CSS 2.1 §8.6 RTL split inline borders (2 cases):**
   - `css21-official/html4/rtl-borders-001.htm`, `css/CSS2/borders/rtl-borders-001.xht`: `direction: rtl` split inline paints `border-left: blue` on line 1 and `border-right: orange` on the last line (LTR order) instead of orange on the right of line 1 and blue on the left of the last line.
6. **CSS 2.1 §5.12.1 `:first-line` background with vertically offset inline-block (2 cases):**
   - `css21-official/html4/first-line-selector-016.htm`, `css/CSS2/selectors/first-line-selector-016.xht`: `div:first-line { background: green; }` paints no green box below the instructions (blank render).

## Exclusion proposals (78 remaining residue cases)

1. **Unstated pass condition — no `<p>` pass sentence (23 cases):**
   - Cases: `bidi-list-001/002/003` (×2), `bidi-unicode-bidi-004` (×2), `list-bidi-000` (×2), `text-align-bidi-001` (×2), `text-decoration-085/086/088` (×2), `text-decoration-087.htm`, `text-decoration-relative-001` (×2), `font-family-015.xht`, `font-weight-015.xht`.
   - Why no check can read them: `pass_sentence()` returns `None` because instructions are embedded in `<li>`/`<div>`/`<span>` items or lack "passes if / should / must" in a `<p>` paragraph.
   - Checks tried: `pass_sentence` extraction; `VisualChecks.Evaluate` requires `InstructionBottom(root, sentence)`.
2. **Small-caps and generic cursive face properties not recorded in `PaintLog` (25 cases):**
   - Cases: `c527-font-000/003/004/005/006/007/10` (×2 = 14), `font-variant-002/003` (×2 = 4), `font-variant-004.xht` (1), `font-005/019/021` (×2 = 6).
   - Stated sentences: `"This text should be … in small-caps …"`, `"This text should be small and cursive, with double line spacing"`, `"the words below are rendered in small sized, uppercase characters"`, `"It must say PASSED below, in a small-caps font or a simulated small caps"`, `"the first black 'x' is taller and wider than the first orange 'x' and shorter than the second orange 'X'..."`.
   - Why no check can read them: `PaintLog.Entry` records typeface/size/bold/italic only, not small-caps glyph scaling or generic `cursive` family mapping; bitmap glyph OCR cannot reliably distinguish small-caps from uppercase/lowercase or separate overlapped serif `'x'`/`'X'` glyphs without false passes.
   - Checks tried: `PaintedFont` (explicitly fails closed on `small-caps` and empty checks).
3. **Interactive / semantic picture / checkbox UI (4 cases):**
   - Cases: `white-space-mixed-004` (×2: `"The picture below should change from a smiley-face to a landscape when you hover over it."`), `inline-formatting-context-010b.xht` (`"Check or uncheck as many checkboxes as you want..."`), `first-line-selector-017.xht` (`"becomes white on blue background when the mouse cursor hovers over it or hovers over its right-hand side"`).
   - Why no check can read them: `white-space-mixed-004` requires semantic picture recognition (smiley-face vs landscape); `010b` requires arbitrary checkbox toggling; `first-line-selector-017` requires hovering both text and trailing empty right-hand line area (`InteractionSpec` hovers element center only).
   - Checks tried: `InteractionSpec("hover")`.
4. **Prose-described markers, symbol fonts, and combined PaintLog+bitmap checks (11 cases):**
   - Cases: `font-052.xht`, `font-family-rule-004a.xht` (CSSTest Verify font harness where `<p>` text is `Test fonts must be installed for this test: FAIL`), `c564-list-img-000` (×2: `"Each bullet should look as described."`), `c563-list-type-001` (×2: `"The two columns should look the same, except for alignment."`), `font-family-016.xht` (Wingdings/Symbol smiley face), `font-style-rule-001` (×2: 3-way disjunction including upright box fallback), `font-style-applies-to-003` (×2: requires both `PaintLog` italic and bitmap marker bullet — `VisualChecks.Core.cs` does not pass `bitmap` to `PaintedFont`), `unicode-bidi-applies-to-010` (×2: requires both `PaintLog` bidi visual order `PASS PASS` and bitmap right-hand bullet — `VisualChecks.Core.cs` does not pass `Paint` to `TextInk`).
5. **Complex glyph/shaping/layout comparisons & core `NO_RED_ONLY` gap (15 cases):**
   - Cases: `bidi-first-letter-001` (×2: `"The rightmost half of the rightmost compound on the first line below should be blue"` — Arabic ligature half-glyph coloring), `bidi-004a.htm` (identical blocks including overflow), `combining-characters-002.xht` (uppercase `'O'` with combining acute accent), `control-characters-002.xht` (C0/C1 control char rendering — 0 or 1 glyph per box), `font-size-114.xht` (sub-pixel early `xx-small` steps), `font-size-115.xht` (two tight `<pre>` columns of `XXX`), `font-size-117.xht` (`<img>` taller than flanking `X`s inside inline prose), `font-weight-017.xht` & `font-weight-018.xht` (font-weight chain with variable line lengths / 2-weight assumption), `font-family-012.xht` (two touching 1px box-drawing lines `────╮` / `────╯`), `inlines-007.htm` (`"Below this line there should be no red."` — `core.py` `NO_RED_ONLY` does not match leading `Below this line`), `text-decoration-087.xht` (single solid orange underline across mixed `vertical-align` gray text).
   - Checks tried: `FirstLineWider` (`same-width`, `weight-monotonic`), `LinesSame` (column splitting), `TextInBox` (`monotonic-grow`).
