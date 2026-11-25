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
- `content-counters-018` (official only): the two shapes now render identically and the stated pass
  condition holds, but the self-describing check counts "1 ink lines below the instructions (the
  stated condition compares 2)" (lane G).
- `content-inherit-002` (WPT): the reference needs `td { content:'PASSED' }` + `td:after
  { content: inherit }` to render PASSED, while 12.2 computes content to `normal` on elements; a
  reviewed defect or ruling is needed (lane G).
- `content-159` (XHTML `<style>` quotes) and `first-letter-selector-000` (empty CDATA box): the
  6.X XML path (lane G).

- `font-family-015.xht` (WPT) sits in the lane lists as **manual-pending**, not failing — no queue
  action. For the record: its 11-red-px residue is a metric-environment artifact, not an engine
  bug; with 'line-height: 0' the serif strut pokes 0.7226px above the ע's fallback box and the
  pixel snap exposes 11 exact-red fringe pixels. The engine reading is §10.8.1-exact; Lite's
  fallback chain (Courier New → Consolas → Lucida Sans Unicode) narrowly misses the face whose
  box would dominate the strut's (6.J batch-2 diagnosis, carried into batch 3). From lane T.
- `direction-unicode-bidi-007`, `direction-unicode-bidi-008` (official + WPT): `css21-pass-conditions.json`
  holds pre-X10 `painted-order` needles generated by `scripts/gen_css21_bidi_expectations.py` that
  disagree with the tests' own reference PNGs (`support/direction-unicode-bidi-016.png` shows
  `!"i18n activity "نشاط التدويل، W3C`, and `-017.png` shows `اختبار ,i18n activity" نشاط التدويل"!`).
  These stale needles currently block UAX #9 X10 level-run boundaries (`unicode-bidi-002`, +2) under
  the 0-loss rule (from Bd).
- `margin-collapse-clear-000/004/006/010` (official html4 + WPT, from F): the render matches the
  stated condition ("each coloured bar matches a same-coloured box"), but `BarsMatch` only accepts
  a matching component wider than 14px. The silver box is the 10px `padding-right` strip of
  `.parentof2and3` (the orange child covers the rest), so the 5x50 silver bar finds no "box" by
  that threshold. Accept a same-height component at least as wide as the bar.
- `margin-collapse-132/133/145/146/147/148` (official html4 + WPT, from F): `LookSame`'s band
  splitter groups top-level shapes by vertical gaps, but the test and control columns sit side by
  side with contiguous bands, so every shape lands in one band ("1 ink lines ... compares 2");
  the renders and band colours match. Same family as the 145–148 hand-off from 6C; extends to
  132/133.
- `padding-top-applies-to-008`, `padding-bottom-applies-to-008`, `padding-top-applies-to-010`
  (official + WPT, from F): the `lines-spaced` check requires `Height > 3 * Width` (vertical
  lines), but these tests paint HORIZONTAL `border-top` lines. The render has the required space
  between them; the judge sees 0 lines.
- `height-014`, `max-height-014`, `min-height-014` (official + WPT): already handed by 6C — the
  stated 1pt band is below the shape detector's minimum height.
- `hit-test-floats-003/005` (WPT): already handed by 6B — `elementFromPoint` over floats returns
  "error"; hit testing, not layout.
- `block-in-inline-client-rects-001`, `block-in-inline-hittest-002`,
  `block-in-inline-hittest-float-002`, `block-in-inline-hittest-margin`,
  `block-in-inline-hittest-relpos-zindex` (WPT, from F): `getBoundingClientRect` reads 0 for the
  block-in-inline pieces and `elementsFromPoint` misses their margins — DOM geometry/hit testing,
  not the layout boxes (which the renders show in place).
- `css/CSS2/generated-content/content-177.xht` (on G.txt): the local evidence diverges from upstream. Upstream serves `.xht` as `application/xhtml+xml`, where a CDATA section is literal; the regression server serves it as `text/html` (ConformanceServer.cs 89) and the style-text cleanup then HTML-decodes it (Parser.cs ~489, `HtmlDecode` before the CDATA markers are stripped). So `.test:before { content: 'TEST &#x46;&#x41;&#x49;&#x4c;' }`, written inside `<style><![CDATA[...]]></style>`, reaches the engine as 'TEST FAIL' where the test ("Generated Content: Entities") and its reference need the literal. Either the emulation should decode only outside CDATA sections, or the case needs a ruling; other `.xht` cases with character references inside a CDATA style block are affected the same way. The case has a second, engine cause with lane G (G-generated.md). (from lane P)
- `css/CSS2/zindex/z-index-abspos-009.xht` and its official twin (on P.txt, 216 red pixels in both): the red is exactly a one-pixel ring of the root element's own red border, which the page's geometry leaves exposed. html is 55x55 (35 + two 10px borders) at (372.5, 80) in the 800px render; the abs-pos div is 53x53 (15 + two 9px paddings + two 10px borders) at its static position (10,10) less its 19px negative margins, i.e. (373.5, 80.5) — one pixel inside html on every side, 4 x 55 - 4 = 216 pixels. Appendix E paints the root's border in step 1, under the z-index:-1 div of step 2, so no conforming paint order hides that ring. Everything else is as the page's comment asks ("under the <body> box but above the canvas and <html> backdrop"): the div's green swatch covers the canvas swatch and body's green border covers the div's red. For review: the stated condition ("completely-filled green square and no red") cannot be met by these boxes — whether a one-pixel ring of the root's border is tolerated, or the case needs a ruling. No engine change proposed. (from lane P)
- `css/CSS2/positioning/abspos-001.xht` (on P.txt): local evidence diverges from upstream again, same serving cause as content-177 above. The file is XML (`<div class="abs"/>`, `<div class="flow"/>`): under `application/xhtml+xml` each is an empty element; served as `text/html` the solidus is ignored and the two divs open, wrap the rest of the page and take the text with them — three text lines and no green stripe instead of one line and a green stripe. The official twin `css21-official/html4/abspos-001.htm` (explicit end tags) reads "no failure red" and is judged through this WPT twin, so both are on P.txt for one serving reason. Same class in P.txt: `absolute-non-replaced-width-028.xht` and `abspos-replaced-width-margin-000.xht` (self-closing non-void elements; those two have engine causes as well). No engine change proposed. (from lane P)
- `css/CSS2/positioning/position-relative-035.xht` and its official twin (on P.txt): the test and its reference disagree, not the engine. `#div2` is `position: relative; top: 16px` and 60px tall (three 20px lines in its 5em column); `#div3` (orange, one line, `padding-top: .25em`) stays at its flow position 109.9 and Appendix E paints the positioned `#div2` at step 8 over the step-3 `#div3`, so the black box covers the orange line's top 16px — exactly what the test asserts ("relative positioning has no effect on the boxes which follow"; the space is preserved, and the box paints on top of it). The reference instead gives its black box `margin-top: 2em`, a real 32px margin that pushes the orange line BELOW the black box (66..126 then 130..150), i.e. it consumes the space the test says is preserved. Engine geometry matches the test's own arithmetic; nothing to fix. For review: the reference cannot match the test in any conforming renderer. (from lane P)
- `css/CSS2/box-display/viewport-002.xht`, `viewport-003.xht` and their official twins (on P.txt): the judge matches the wrong text run. The page's instruction paragraph reads `Test passes if this page can be scrolled to the words "Bottom of page".`, so `FindTextBelow(root, "Bottom of page")` (VisualChecks.cs 760) returns that paragraph's `#text` node first, and `PageScrollCheck` checks THAT box: the diagnostic reads `box 16..33,875` — top 16, bottom 33.875, the paragraph's line. The named text the page must scroll to is the `div` at y 2033..2051 (verified by probe: html content 2051.75, div content 2033.88..2051.75), so the layout and the page extent are right and the case's stated condition holds. A prefer-exact-match (or last-match) rule in `FindTextBelow` would fix all four. (from lane P)
- `css/CSS2/positioning/absolute-replaced-width-030/031/032.xht` (on P.txt): the replaced element is inline SVG (`<svg:svg height="50"><svg:rect .../></svg:svg>`); the engine renders no SVG content, so only the black containing-block border and a 250-pixel sliver of the expected blue/orange are drawn (the triage reads expected-only blue 10000 + orange 10000). The README's batch-3 note already parks the four inline-svg cases with 6.X for a scope decision; these three are the same feature gap, not positioning. No engine change proposed. (from lane P)
- `css/CSS2/box-display/root-canvas-001.xht` and its official twin (on P.txt): the page embeds a second document in `<object type="text/html" data="support/root-canvas-001a.html">`; the engine creates the object box but renders no embedded document, so the parent div's red background shows (25600 red pixels) where the reference has the inner document's green square and white text. §9.1.1 (one viewport per canvas) is why the test exists; supporting embedded documents is an engine feature, not a positioning defect. No engine change proposed. (from lane P)
- `css/CSS2/positioning/absolute-non-replaced-height-013.html` (on P.txt): `top: 50%; bottom: 50%; height: 100px; margin: auto` in a 100px containing block. The engine takes the §10.6.4 negative-slack branch (margin-top 0, margin-bottom -100) and puts the green box at y 50..150; the reference (`ref-filled-green-100px-square`) needs it at 0..100, i.e. equal negative margins (-50 each), which is what browsers do. The spec's "unless this would make them negative" clause reads the other way, so whether to follow the reference or the text needs your ruling before an engine change. (from lane P)
- `text-align-applies-to-007/012/013/015` — lane Tb's table-width fix has landed
  (`c0b8e804` + `d32b5ac2`): an inline-table's `width: 100%` now resolves against the containing
  block like its display:table twin, so -007 passes both corpora; -012/013/015 still show the
  6.M-diagnosed ink-at-body-edge render (judge compares viewport edges). Your container-read fix
  is unblocked. — from Tb
- `css/CSS2/tables/border-collapse-offset-001.xht` (pass list) — stale ref proposal: the WPT
  checkout's `border-collapse-offset-001-ref.xht` is the pre-correction mozilla original
  (height:30px), while the maintained official suite corrected the same ref to height:34px
  (border-collapse-offset-001.htm). The corrected pair demands "a collapsed cell's specified
  height also covers its half-borders"; under it the official twin renders 0-diff (engine fix
  ready) but this WPT twin flips to fail against its stale ref. Exclusion of the WPT twin (or a
  ref restore override) unblocks the height rule; the full diagnosis is in Tb-tables.md under
  "Parked". — from Tb
- `border-conflict-example-001` (official + WPT) — judge red-scan vs legitimate red: the page is
  the §17.6.2.1 worked example, where 1px red cell borders tie against each other on the plain
  interior edges and legitimately survive (the spec figure embedded in the page shows the same
  red lines). The judge's "798 red pixels" diagnostic treats any red as failure; it needs to
  compare against the embedded `border_conflict_example_001.png` (or scope the red-scan to the
  region's expected winners). The engine render matches the figure's winners on every inspected
  edge. — from Tb
- `column-horizontal-alignment-003/005` (official + WPT) — the engine centers exactly: the cell's
  content box is 13..133 and the paint log puts 'Filler Text' (70.2px wide) at x=37.9 =
  13 + (120−70.2)/2, dead centre. The judge reads "gaps 2px and 656px" — its container walk
  measures against a ~720px box (the 6.M AlignCenter parent-walk family), not the 120px cell.
  Same container-walk fix as text-align-bidi-002..004. — from Tb

- From lane V (batch 3), `background-013/023` (official + WPT): render verified — the cat tiles at
  period 98 in the 196px box; `ImageTiled`'s `BestPeriod` caps the search at `region.Width / 2`
  (96 after the 3px inflate), so it can never see the 98px period. Scan one repeat
  (`region.Width - 8`) instead of half the box.
- From lane V (batch 3), `background-028` (official + WPT): render verified correct (top-right cat
  complete). The `grid-topright` variant measures its row window with the COLUMN period (98) while
  the row period is 99, producing the huge profile diff; use the measured row period as
  `grid-bottom` already does.
- From lane V (batch 3), `background-046/049/067/072/079/084` (official + WPT): render verified at
  `#div1.scrollTop = 200` — the bottom-left cat is complete. The pass condition scrolls
  `{"to":"bottom-right"}`; scrolling right removes that left column, so no complete cat can sit at
  the crop's left edge. The route should be `{"to":"bottom"}` with `variant: left`.
- From lane V (batch 3), `background-root-101/102/103` (official only): the self-test route snapshots
  before `body onload="setTimeout(test, 5)"` runs. `PumpUntil(!Waiting())` returns immediately for a
  document without `reftest-wait`, so the 5 ms timer never fires; the WPT twins pass because they
  wait on `reftest-wait`. The official route needs to pump load + the timer (or a few frames) before
  its snapshot. `background-root-103` also needed the `lang` re-cascade, which lane V fixed in
  `ca8797f7`; only the timer remains for that copy.
- From lane V (batch 3), `border-width-011/012` and `outline-width-096` (official copies): these
  encode the 2011 REC's computed-value rule (`border-width`/`outline-width` compute to 0 when the
  style is `none`/`hidden`), while the maintained WPT twins cite the errata and their references draw
  the 20–32px border/outline. The WPT twins are currently passing on `V-pass.txt`; the two
  expectations are mutually exclusive, so this needs a ruling/exclusion proposal for the official
  copies. Official `border-width-010` is different: its invalid `border: red solid -1px` shorthand
  must be dropped (§4.2) and that is a real engine bug, handed to S.

## Edits outside owned files

## Progress
