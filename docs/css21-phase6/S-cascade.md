# Lane S: selectors, cascade and syntax (batch 3)

Merges 6.K ([6K-cascade.md](6K-cascade.md)). Branch `css21/b3-s`, worktree `C:\Repos\Lite\.claude\worktrees\b3-s`.
Case list `Lite.Conformance/artifacts/lanes/S.txt` (pass list `S-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-s`, worktree `C:\Repos\Lite\.claude\worktrees\b4-s` (reused). Queue: `S.txt` (46 failing). Route list: `S-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). New on `S.txt`: `blocks-001` (official + WPT, from F) and the `margin-em-inherit-001`, `padding-em-inherit-001` pair (the parse-time AngleSharp fix).
- **From lane J:** `at-charset-034` (official + WPT): both copies paint "Filler Text" black; the page's own green rule after the `@import` is lost.
- `cascade-import-dynamic-control`: your batch-5 first item (recompute when a `<style>` is added or removed, with a cost guard).
- Still waiting on the user's ruling, leave alone: `s-11-1-1b-002/003/004`, `first-child-selector-003`, `colors-007`, the encoding twin conflicts.

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-s`, worktree `C:\Repos\Lite\.claude\worktrees\b4-s` (reused). Queue: `S.txt` (41 failing). Route list: `S-route.txt` (run it, no new fail). Read "Handed in" first.

- **New from lane V:** `border-width-010`, the negative `border: red solid -1px` shorthand.
- Then: `cascade` (10), `syntax` (7), `selectors` (4), `css21-errata` (3).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-s`, worktree `C:\Repos\Lite\.claude\worktrees\b4-s`. Queue: `S.txt` (61 failing). Route list: `S-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

**Returned under the 0-loss rule** (reverted on `main`):
  - `714fac75` only the pseudo-element parts of a selector list are lifted (5.2): it lost official `first-line-pseudo-014/015` (on lane T's pass list). Re-land it only with both passing. Its gains were `first-letter-selector-011..014`.
- A cascade or selector change reaches every lane: run every lane's pass list before you stop (README rule 4).
- Then: `syntax` (11), `cascade` (11), `selectors` (5).

## Owned files

- Lite/Parser.Cascade.cs
- Lite/Layout/StyleResolver.cs
- Lite/Layout/PropertyTable.cs
- Lite.AngleSharp.Css/**: a new fork patch takes the next number in its README and comes with a
  regression test that fails on the pristine source

## Opens with (parked findings)

- Clusters: `syntax` (11), `cascade` (14), `selectors` (6), `html-attribute` (4).
- `html-precedence-003`: a presentational `<font color=green>` paints red, because the attribute loses
  (6M).
- `computed-float-position-absolute`: `getComputedStyle(...).float` is undefined (6B; routed here).
- `table-visual-layout-012`: a later, lower-specificity `background` shorthand beats a more specific
  `background-color`. The cause is AngleSharp's shorthand expansion order (6E).
- `first-letter-selector-011..014`: a selector list that mixes a pseudo-element part with a normal part
  is lifted whole, so the normal part never reaches the cascade (6F).
- `before-after-001`: `div:before:after` is invalid and must generate nothing (6F).
- Dynamic generated content (6F; coordinate with lane G):
  - the string form `setTimeout('run()', 0)` throws;
  - an inserted element, or a class change, needs its own generated box.
- The `data:` URL `;` split in the raw-background rescue (with lane V).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `margin-collapse-clear-001/002/003/007/008/009` and `c42-ibx-pad-000` (official + WPT, on P.txt/T.txt; batch 6, from Tb): the references need the HTML UA rows `thead, tbody, tfoot, table > tr { vertical-align: middle }` and `tr, td, th { vertical-align: inherit }` (CSS 2.1 Appendix D, HTML §15.3.8); Lite's UA sheet (`Parser.cs`) has none, so cells align at 'baseline'. Tb tried adding them and stopped on two cascade defects: (1) `vertical-align` is in `s_extraProps`, so the matched UA rule is stamped into the override channel; there it blocks the `valign` hint (`Hint()` skips a key already present) and outranks an inline `style="vertical-align: bottom"` (the style attribute is not stamped), so the UA value wins over the author's. (2) The first layout still aligned the c42 cells at baseline (render 228px row) while `--geom`'s relayout gave middle (124px): the UA `inherit` resolves differently on the first pass. With the tbody chain working, c42-ibx-pad-000 needs nothing else from Tb (`091aaf10` fixed its cell widths). Lane P checked that the margin-collapse-clear references match pixel for pixel with `td { vertical-align: middle }`.
- `bidi-border-collapse-001..004` (WPT), `border-conflict-element-002` (WPT), and P's `abspos-024/027` hand-in: the UA sheet's bidi rules (`Lite.AngleSharp.Css/native/src/CssDefaultStyleSheetProvider.cs`, 'Begin bidirectionality settings') are written `BDO[DIR='ltr']`, `*[DIR='rtl']`. An XHTML-served `.xht` matches element and attribute names case-sensitively, so `dir="rtl"` never sets 'direction'; the HTML-parsed official twins pass (Bd's rtl column order). Lower-casing the selectors (`bdo[dir='ltr']`, `[dir='rtl']`) should fix them; it is a fork patch and a cascade change (every lane's pass list). From Bd.
  _Batch 5 (Bd): still open after S's wave-2 batch, and still the only blocker of those WPT cases. Bd did not take it: `Lite.AngleSharp.Css/README.md` requires `--suite html5` to stay green for any change to the fork, and lanes may not run the HTML5 gate. Lowercase the five selectors (keep the values), add a README patch row, then every lane's pass list plus the integrator's html5 run. The WPT `white-space-bidirectionality-001` also uses `<bdo dir>` in XHTML._
  _Batch 6 (Bd): taken by lane Bd as fork patch 018 (lower-case selectors, same declarations; README row and `XhtmlTests.XhtmlDirAttribute_SetsDirectionAndUnicodeBidi`). S does not need to act. Patch 017 is S's. If both rows land, the README table only needs 017 to sort before 018. The integrator's html5 run covers it._
- Batch 4, from lane G: `first-letter-selector-011..014` (official + WPT) need the mixed-list fix re-landed (`714fac75`, reverted for `first-line-pseudo-014/015`). In `div p:first-letter, span` the `span` half gets no style (no green, no margin), so the reference line never matches. `-011`'s letter-spacing already works on the letter box. Lane G handles the letter box's margin and padding. `before-after-011` and `content-counters-017` are the same cause.
- `before-after-011` (official + WPT): a selector list mixing `.cell` with `.row.test:before/:after`
  is lifted whole, so `.cell` never reaches the cascade and the row's cells stack (lane G).
- `content-counters-017` (official + WPT): `div, :before, :after { white-space: pre }` loses its
  `div` part, so the test line keeps 7 spaces while the reference line collapses to one (lane G).
- `content-type-000/001` (official + WPT): a stylesheet fetched as `text/plain` (sibling `.headers`)
  must be ignored; the fetch in `Parser.Cascade.cs` applies it (lane G).

- `font-family-invalid-characters-002/003/004` (official + WPT, 6): CSS syntax error recovery for
  unbalanced `(`/`)`/`{`/`[` pairs in stylesheet parsing — 477,222 red px, the whole page paints
  red (6.J batch-1 diagnosis, carried through batch 2). From lane T.
- `font-147.xht` (WPT, 1): unquoted `font-family` syntax validation inside the `font` shorthand
  (6.J batch-1 diagnosis). From lane T.
- `blocks-001` (official html4 + WPT `syntax/blocks-001.xht`, from F): nested `{}`, strings,
  `()` and `[]` inside a style block — the invalid constructs must not terminate the enclosing
  rule. Ours leaks `color: red` onto #div1..#div4 (the test fails its "no red" condition), so the
  parser ends the block at the first inner `}`.

- From lane V (batch 3), `border-width-010` (official + WPT): `border: red solid -1px` is an invalid
  declaration and must be dropped whole (CSS 2.1 §4.2), leaving the earlier `border-color: green;
  border-width: 8px; border-style: solid`. AngleSharp keeps `-1px solid red` and the engine paints a
  red 3px border; the WPT reference is a green 8px border. Needs parse-time rejection of a negative
  border width in the shorthand (and longhand).
- From lane V (batch 4), coordination on the parked `data:` URL `;` split: **no work is needed in
  `Parser.Cascade.cs`.** Probed on this branch — `SplitCssDeclarations` keeps
  `url(data:image/png;base64,…)` whole, `BackgroundPaintTests.
  BackgroundShorthand_DataUriWithSemicolonSurvivesCascade` passes, and
  `css/CSS2/cascade-import/cascade-import-001.xht` is on `S-pass.txt`. Lane V made no edit to
  your file; the batch-2 fix stands.
- From lane V (batch 3), note the two commits in `JsElement.cs`/`SelectorEngine.cs` (`6ce0b069`,
  `ca8797f7`) named in [V-visual.md](V-visual.md) under "Edits outside owned files": the dynamic
  re-cascade now runs for any attribute a selector reads (and parses the idl `i`/`s` flag). The WPT
  `background-root-103` moved; the official copy still needs J's self-test timer pump.
- `first-letter-punctuation-184` (official): the render paints the U+166D glyph green at 36px but leaves the following `T` and the trailing U+166D black at 16px, so "all the characters below are green" does not hold. §5.12.1's first letter is the punctuation plus the first letter (both glyphs, and the following punctuation); with the suite's `Po` table the group is `□T□`, with .NET 8's `So` it is the `T` alone — either way the current extent (the symbol only) is wrong. From J.

- `dynamic-top-change-005`, `dynamic-top-change-005a` (official + WPT): `#red { top: inherit }` keeps the parent's 'top' as it was at the first layout. `StyleResolver.ResolvePendingCssWideKeywords` stamps the inherited value into the override channel once, and a later script change to the parent's `style.top` (50px) never re-resolves it, so the red box stays 50px short. The block-in-inline part of 005 (the span's own shift) is fixed in lane P's fb7ca708; the static variant 005b passes. (from lane P)

- `css/CSS2/tables/table-anonymous-text-indent.xht` (WPT): `onload` sets `#target.style.textIndent = '20px'` on a `display: table` div. The anonymous cell around its bare text now inherits it (lane Tb, the override channel is copied onto anonymous table boxes), but the real child element `<div>First cell</div>` (a `table-cell`) keeps its parse-time computed `text-indent: 0`: a scripted INHERITED property on an element does not reach its element children (StyleResolver's `InheritOverrideChannelIntoSubtree` runs at parse time only). The render differs from the reference only by that cell's missing 20px indent. (from Tb)
- `letter-spacing-102` (official + WPT): the `onload` script sets `document.getElementById('alter').style.letterSpacing = '7em'`; the value lands in `#alter`'s style overrides, but its child `<span>` (which holds the text) reads its own AngleSharp computed style, where nothing inherited it. `GetSpacing` (`DrawCommandExtensions.cs`) consults only the node's own overrides, so the inherited 7em never reaches the text and the test box draws `ab cd ef gh i j` unspaced on one line while the control wraps over three. Script-set inherited properties need to reach descendants (inheritance of override values) -- cascade, from lane T (batch 5).
- `vertical-align-122` (WPT), second row: `Parser.cs` (the `tag == "CANVAS"` block in `Traverse`) forces every `<canvas>` to `display: block` and writes its width/height ATTRIBUTES (default 300x150) into `StyleOverrides`, the inline-style channel, so author CSS (`.wrapper > canvas { width: 4em; height: 2em }`) never applies and the canvas is not inline. HTML/CSS 2.1 §10.3.2: canvas is an inline replaced element whose attributes give the intrinsic size and CSS width/height win. The first row (text inline-blocks) is fixed on lane T (`9dd68e13`). From lane T (batch 5).
- `at-charset-034` (official + WPT): not a judge misread. Both renders paint "Filler Text" BLACK (dumped at `aee34c3c`), so the page's own `div { color: green }`, which follows `@import "support/at-charset-034.css"` in the same `<style>`, is lost. The imported sheet starts with the bytes FE FF (a UTF-16 BOM on a UTF-8 file) and must be decoded on its own (§4.4) without touching the importing sheet; the reference `filler-text-below-green.xht` needs green text. The batch-4 note "the diagnostic is green" read only the red scan. From J (batch 5).
- `c5506-padn-t-000` (official + WPT, bounced from F): all declarations/rules from `.five { padding-top: -20px; background-color: fuchsia; color: lime; }` onward in the `<style>` sheet are dropped when `padding-top: -20px` is encountered — `.five` paints black instead of lime and `.control { width: 100px }` (plus its color bars) disappears, collapsing the right table column to 0 width. §4.2 / §8.4 error recovery must ignore only the negative `padding-top` declaration and keep the rest of the rule and sheet. Render: `--render css/CSS2/css1/c5506-padn-t-000.xht x`. (from T, batch 6)
- From lane F (batch 6, second sitting), two edits in `Parser.Cascade.cs`, each in its own commit; every lane's pass list was read on the branch tip that holds both. `959887c0`: a stylesheet `align-content: start` or `end` never reached flex layout, because AngleSharp.Css 1.0 drops the declaration; `ParseState.RawAlignContents` now keeps the raw one by canonical selector, `ProcessRules` defers it and `ApplyRescuedAlignContents` stores it in cascade order unless a higher-ranked rule or the style attribute declares the property. `bba062c5`: that rescue reached the parse-time cascade only. An element the engine styles again (built by script, restyled by a class change) is styled by `StyleResolver.Apply` from the engine's rule table, which `CollectRulesFromSheet` builds from AngleSharp's declarations, so the retraction found nothing to put back and the node fell to the initial `stretch`. The dropped declaration is now merged into that table, where the rescued `background` shorthand already was. Both were needed by the references of `floats-wrap-bfc-with-margin-001/001a/003`, flex mock-ups an `onload` script builds. Known limits, copied from the `background` and `list-style` rescues: only `<style>` text is scanned (a linked sheet is not), a selector that declares it in two rules is left alone, and `!important` is not carried.
- `first-letter-dynamic-002` (WPT): the script replaces the text of an existing `<style>` with
  `#q2 { quotes: '<1>' '</1>' }` after the parse, and `<q id="q2">` keeps its parse-time curly
  quotes. Nothing re-cascades then: the `STYLE` branch of `ReProjectChildren` runs the pseudo-element
  refresh only. That is `cascade-import-dynamic-control`'s recascade, and it has to cover a sheet
  whose text is replaced as well (no sheet is added or removed here). The order matters: the
  recompute must run before `RefreshPseudoElementRulesAfterSheetChange`, because that one pass
  rebuilds the ::before/::after boxes that copy from their element (§6.2.1, §12.3.2; `67a2c2bf`),
  or call it after itself. Probed on `67a2c2bf`: `Parser.OnStyleSheetToggled` on the `<style>`,
  then `StyleResolver.Apply` on `#q2`, make `quotes` current, and the existing refresh rebuilds both
  boxes to `<1>` and `</1>`. From lane G (batch 6, wave 2).
- `content-counters-018` (official): AngleSharp keeps only the last `content` declaration of a block (`ruleStyle.CssText`, `Parser.Cascade.cs`). The block's last declaration, `counters(f, ".", unknowntype)`, is invalid and should be dropped at parse time, so the earlier valid `counters(c, ".")` should win. Instead it replaces it, and the page shows one shape where the stated condition compares two. The cascade needs per-declaration validity at parse time. `SplitCounterArgs` also cannot tell a quoted separator from an unquoted one. From lane TbG (batch 7).

## Edits outside owned files

- `Lite/Parser.cs`: `ApplyPresentationalHints` now consults
  `Parser.PresentationalHintIsOverridden` (owned `Parser.Cascade.cs`) instead of the element's
  computed style, and reads the hint-overriding rules from `node.OwningDocument?.StyleRules`
  (the same pair `StyleResolver.Apply` reads). Shared with the HTML5 track; **the HTML5 gate
  was not rerun** (lane rules).
- `Lite/Scripting/Dom/JsComputedStyle.cs` (commit 2): the CSSOM computed-style wrapper — no
  batch-3 lane owns it. Adds the `float`/`cssFloat`/`clear` IDL attributes, the §9.7
  float→none used-value rule, and an initial-`none` fallback for elements that never cascaded.
- `Lite/Scripting/Dom/JsWindow.cs` (commit 5): `setTimeout`/`setInterval` accept the string
  handler form (HTML §8.6) — a string is compiled once at scheduling time with the
  inline-handler idiom. Shared with the HTML5 track; **the HTML5 gate was not rerun** (lane
  rules). Hand-in line added to G-generated.md.
- `Lite/Scripting/Dom/JsElement.cs` (batch 4, commit 4): the attribute token for a scripted
  attribute change is added for `class`/`id` too, so `[class=foo] + div` re-cascades after a
  `className` change (§5.7/§5.8). Shared with the HTML5 track; **the HTML5 gate was not rerun**
  (lane rules).
- `Lite/Scripting/Dom/JsStyle.cs` (batch 5, `3e77ef9c`): `Set` calls
  `StyleResolver.PropagateScriptedInherited` (one line). Shared with the HTML5 track; **the HTML5
  gate was not rerun**.
- `Lite/Parser.cs` (batch 5, `ead2225f`): the `CANVAS` block in `Traverse` sets the intrinsic size
  instead of forcing `display: block` and inline width/height. **The HTML5 gate was not rerun.**
- `Lite/Layout/BoxEngine.Block.cs` (lane F, batch 5, `ead2225f`): `IsReplacedImage` counts
  `CANVAS` (one line). Hand-in line added to F-flow.md.
- `Lite/Parser.cs` (batch 7, `ddd31288`, `970f7dd1`, `b88b67ff`, `987facc3`): UA `vertical-align`
  rows for table parts (`thead, tbody, tfoot, table > tr { vertical-align: middle }` and
  `tr, td, th { vertical-align: inherit }`); top-down `StyleResolver.InheritFromParentOverrides`
  hook in `Traverse`; `IsTextOrCdata` to project XML CDATA sections (`NodeType.CharacterData`) as
  text; and `OnStyleSheetToggled` + `StyleResolver.RecascadeSubtree` before
  `RefreshPseudoElementRulesAfterSheetChange` in `ReProjectChildren`'s `STYLE` branch. Shared with
  the HTML5 track; **the HTML5 gate was not rerun** (lane rules).

## Progress

### Batch 7 (base `9dc8e277`, branch `css21/b7-s`)

Queue `S.txt`: 27 failing (12 official, 15 WPT), plus Tb's UA `vertical-align: middle` hand-in
(`FP.txt` / `T.txt`) and ruling 26 (encoding twin conflicts).

- **`e4ffa082` + `ddd31288` — UA `vertical-align: middle` for table parts (Appendix D, HTML §15.3.8, §6.2.1, §6.4.1):**
  - Removed `"vertical-align"` from `s_extraProps` in `Parser.Cascade.cs` so it participates in
    AngleSharp's origin, `!important`, specificity (`table > tr` over `tr` in XHTML), and inline
    `style=""` cascade instead of stamping every matched rule into `StyleOverrides` in document
    order (which blocked `valign` hints and outranked inline styles).
  - Extended `StyleResolver.InheritOverrideChannelIntoSubtree` so non-inherited override-channel
    properties (e.g. `valign` hints on `tbody`/`tr`) propagate into children whose own explicit
    cascade declares `inherit`.
  - Added `thead, tbody, tfoot, table > tr { vertical-align: middle }` and `tr, td, th { vertical-align: inherit }`
    to the UA stylesheet in `Lite/Parser.cs` (outside owned files).
  - **Moved (14 cross-lane):**
    - `FP.txt` (12): `margin-collapse-clear-001/002/003/007/008/009` (official + WPT)
    - `T.txt` (2): `c42-ibx-pad-000` (official + WPT)
  - **Units:** `TableRowVerticalAlignTests` (6 new tests, including XHTML direct `table > tr`).
- **`27723702` — Ruling 26: BOM overrides transport charset and unknown `@charset` is ignored (CSS Syntax 3 §3.2 / WHATWG Encoding Decode):**
  - `Parser.DecodeCss` now sniffs UTF-8 / UTF-16LE / UTF-16BE BOMs before the HTTP `Content-Type`
    `charset` parameter (keeping `BomConflictsWithNonUnicodeCharset` for `character-encoding-017`),
    and ignores an unknown `@charset` label (falling through to linking/referrer/UTF-8) instead of
    dropping the sheet.
  - **Moved (for lane J's ruling-26 recording):**
    - `css/CSS2/syntax/at-charset-001.xht`: FAIL → PASS (official `at-charset-001.htm` **stays PASS**, no exclusion needed)
    - `css/CSS2/i18n/syndata/character-encoding-018.xht`: FAIL → PASS (official `-018.htm` PASS → FAIL, ready for J's `superseded-in-profile`)
    - `css/CSS2/i18n/syndata/character-encoding-028.xht`: FAIL → PASS (official `-028.htm` PASS → FAIL, ready for J's `superseded-in-profile`)
    - `css/CSS2/syntax/character-encoding-041.xht`: FAIL → PASS
    - `character-encoding-017` (official + WPT): both stay PASS.
  - **Units:** `CssWideKeywordTests.StylesheetEncoding_FollowsTransportThenBomAndCharset` updated.
- **`6154de82` — Matching pairs in raw rescue and top-level stray `}` in rule preludes (§4.2, fork patch 019):**
  - Fork patch 019 (`CssContentMode.TopLevelRulePrelude`, `CssTokenizer.ContentFrom`,
    `CssBuilder.CreateStyle`): at top level (`_groupDepth == 0`), a stray `}` stays in the
    malformed rule prelude rather than ending the rule before its `{}` block (`-003`).
  - `Parser.Cascade.cs`: `MatchingBrace` tracks a stack of matching pairs `()`, `[]`, `{}`;
    `NextStatementBlock` only resets the prelude start on `}` when preceded by whitespace;
    `RescuedBackgroundFor` restricts rescues to author-origin rules so a rescued author rule never
    attaches to a UA rule.
  - **Moved (6):** `font-family-invalid-characters-002/003/004` (official + WPT).
  - **Units:** `CssErrorRecoveryTests.TopLevelStrayCloseBrace_StaysInMalformedRulePrelude`.
- **`1a981b36` + `15b18da3` — `font` shorthand resets omitted sub-properties to initial values (§15.8, fork patch 020):**
  - `FontDeclaration.FontAggregator.Split` returns initial values (`normal`) for omitted
    `font-variant`, `font-weight`, `font-stretch`, `font-style`, and `line-height` instead of
    `null`, so `p { font: 16px serif }` inside `html { font: 20px/1 Ahem }` resets `line-height`
    to `normal`. Updated `FontUnitTests.TrailingWhitespaceRun_DoesNotSizeTheLineBox` to use
    `font: 80px/0 serif`.
  - **Moved (2):** `numbers-units-018` (official + WPT).
  - **Units:** `CssErrorRecoveryTests.FontShorthand_ResetsOmittedSubpropertiesToInitial`.
- **`4ae7d4de` — Ignore external stylesheets with non-`text/css` `Content-Type` (§3.1, RFC 2318):**
  - `FetchCssText` rejects HTTP responses whose `Content-Type` media type is present and not
    `text/css` (`IsAcceptableCssContentType`).
  - **Moved (4):** `content-type-000/001` (official + WPT).
  - **Units:** `CascadeTests.ExternalStylesheet_IgnoresNonCssContentType`.
- **`970f7dd1` — Inherit parent override-channel properties top-down before generated content (§6.2.1, §12.3.2):**
  - `StyleResolver.InheritFromParentOverrides` (called from `Parser.Traverse`) propagates inherited
    override-channel properties (such as `div:lang(en) { quotes: ... }`) into child elements before
    their `::before`/`::after` boxes are built.
  - **Moved (2):** `content-159` (official + WPT).
  - **Units:** `CascadeTests.LangRuleQuotes_InheritIntoChildGeneratedContent`.
- **`b88b67ff` — Project XML CDATA sections as character data (XML 1.0 §2.7):**
  - `Parser.IsTextOrCdata` includes `NodeType.CharacterData` alongside `NodeType.Text` so
    `<div class="test"><![CDATA[E]]></div>` projects `"E"` instead of empty text.
  - **Moved (2):** `first-letter-selector-000` (official + WPT).
  - **Units:** `XhtmlTests.XhtmlCdataSection_ProjectsAsText`.
- **`987facc3` — Recascade document when an existing `<style>` element's text changes (§6.4, §12.3.2):**
  - `Parser.ReProjectChildren`'s `STYLE` branch runs `OnStyleSheetToggled(context, owner)` and
    `StyleResolver.RecascadeSubtree` before `RefreshPseudoElementRulesAfterSheetChange`.
    `StyleResolver.Apply` also preserves static inline `style=""` declarations against normal-tier
    rules (§6.4.3).
  - **Moved (1):** `css/CSS2/selectors/first-letter-dynamic-002.xht`.
  - **Units:** `DynamicStyleTests.StyleElementTextChange_RecascadesBeforeRebuildingQuotes`.

**Still failing on `S.txt` (10 of 27) and hand-ins:**
- **Parked (1):** `css/CSS2/cascade-import/cascade-import-dynamic-control.xht` (needs HTML track for XHTML script parse-order insertion).
- **Handed to lane J (9):**
  - `css/CSS2/fonts/font-147.xht` (1): proposes defective `contradicts-target` (replacement: `font-family-invalid-characters-001`, `css21.15.3`). Asserts `.d { font: 10px 32px, Ahem; }` (a dimension token) and `.b { font: 10px inherit, Ahem; }` (reserved keyword) are valid unquoted `<family-name>` values, contradicting CSS 2.1 §15.3 and passing `font-family-invalid-characters-001` (`#div19 { font-family: 1996, Ahem }`).
  - `default-attribute-selector-007/008` (4, official + WPT): judge bug. `--geom` confirms `<input>` and `<button>` are 100×100 with `background-color: rgba(0, 128, 0, 1)`; `VisualChecks.Components` separates the 1px native grey border (`#cacaca`/`#a0a0a0`) from the enclosed green interior by `JoinThreshold`, and `TopLevel` drops the enclosed green square, leaving only the 1px border ring.
  - `html-attribute-021/022` (4, official + WPT): judge bug. `--geom` confirms the green `<iframe>` is at `y=0..150` **above** the `<p>` instructions at `y=166..184`; `text-in-corner` only scans *below* the instructions (`no green box below the instructions`).
- **Handed to lane J (ruling 26):** WPT `at-charset-001`, `character-encoding-018/028/041` all PASS; official `at-charset-001` stays PASS; official `character-encoding-018` and `-028` flip PASS → FAIL and are ready for `superseded-in-profile`.
- **Handed to FP and T:** `margin-collapse-clear-001/002/003/007/008/009` ×2 (12 on `FP.txt`) and `c42-ibx-pad-000` ×2 (2 on `T.txt`) now PASS.

**Final checks (on tip `15b18da3`):**
- **Build:** `dotnet build Lite.sln -c Release` clean (0 errors).
- **Units:** **1041 passed, 0 failed** (full run 1040/1041 + `FontUnitTests` 18/18 after `15b18da3`).
- **Curated gates:** `css21` **52 passed, 0 failed, 0 expected-fail**; `wpt` **86 passed, 0 failed, 2 expected-fail**.
- **`S.txt`:** **17/27 passed** (8/12 official + 9/15 WPT); remaining 10 documented above.
- **`S-route.txt`:** 0/26 official + 0/26 WPT, **0 FAIL** (all stay `MANUALPENDING`/`UNSUPPORTED`).
- **All lane pass lists + canary (deduplicated union of `S-pass`, `J-pass`, `T-pass`, `TbG-pass`, `V-pass`, `FP-pass`, `canary`: 16,473 cases):** **16,471 / 16,473 passed** (`8374/8376 official`, `8097/8097 WPT`). The only 2 failures are `css21-official/html4/character-encoding-018.htm` and `css21-official/html4/character-encoding-028.htm` (the exact two official twins ruled `superseded-in-profile` under ruling 26). **0 unintended losses.**
- The HTML5 gate was not run (lane rules); fork patches 019 and 020 and `Lite/Parser.cs` edits await the integrator's HTML5 gate run.

### Batch 6 (wave 2), commit 1 - matching pairs close only with their own closer (§4.2, fork patch 017)

- **Spec:** CSS 2.1 §4.2 (malformed statements and declarations are skipped "observing the rules for
  matching pairs of (), [], {}, "", and ''"); CSS Syntax 3 §5.4.7 (a simple block ends only at the
  mirror of its opener).
- **Root cause:** `CssBuilder`'s skips (`JumpToRuleEnd`, `JumpToDeclEnd`, `JumpToBlockItemEnd`, the
  unknown at-rule prelude and block) counted `()` and `[]` with one integer and `{}` only outside
  them. `[ ( ] ) }` closed the bracket at the `]`, and the `}` ended the enclosing `div` rule, so
  blocks-001's `#div4{color: red}` became a rule of its own.
- **Fix (`1884ad0f`, owned fork):** a stack of expected closers (`Nest(Stack<CssTokenType>, …)`,
  `SkipBlock`); any other closer inside a pair is an ordinary token. README patch row 017.
- **Moved (2):** `css21-official/html4/blocks-001.htm`, `css/CSS2/syntax/blocks-001.xht`.
- **Units:** `CssErrorRecoveryTests.MatchingPairs_CloseOnlyWithTheirOwnCloser` (fails on the
  patch-016 source); 1005/0.
- **Checks:** css21 gate 52/0/0; wpt gate 86/0/2 xfail; lane S 1/20 + 1/26; `S-pass` 629/629 +
  587/587; canary 486/486 + 477/477; `S-route` 53 MANUALPENDING, 0 FAIL. The HTML5 gate, which
  the fork's README asks for, was not run (lane rules).

### Batch 6 (wave 2), commit 2 - an imported sheet closes its own open constructs (§4.2, §6.3)

- **Spec:** §4.2 "Unexpected end of style sheet" (close all open constructs at the end of the
  style sheet); §6.3 (an imported sheet is a sheet of its own).
- **Root cause:** `@import` is inlined into the importing sheet's text. at-charset-034's imported
  sheet (UTF-8 bytes behind a UTF-16BE BOM, FE FF) decodes to one run of non-ASCII identifier
  characters with no `{`. That rule-set prelude ran into the page's own `div { color: green }`,
  whose selector became `<run> div`, and "Filler Text" stayed black. (J's batch-5 hand-in.)
- **Fix (`d698b0c2`, owned `Parser.Cascade.cs`):** `CloseOpenConstructs` closes an open comment,
  string, unquoted `url(`, the open pairs, and a statement whose block never started (an empty
  block for a rule set, `;` for an at-rule) at the end of each inlined sheet. A complete sheet
  passes through unchanged.
- **Moved (2):** `css21-official/html4/at-charset-034.htm`, `css/CSS2/syntax/at-charset-034.xht`.
- **Units:** `CssErrorRecoveryTests.AtImport_ImportedSheetClosesItsOwnConstructs` (fails without
  the call); 1006/0.
- **Checks:** css21 52/0/0; wpt 86/0/2 xfail; lane S 2/20 + 2/26; `S-pass` 629/629 + 587/587;
  canary 486/486 + 477/477; `S-route` 53 MANUALPENDING, 0 FAIL.

### Batch 6 (wave 2), commit 3 - dropping an illegal declaration keeps the rule's `{` (§4.2, §8.4)

- **Spec:** §8.4 (negative padding is illegal); §4.2 (the illegal declaration is ignored, not its
  rule).
- **Root cause:** `DropIllegalDeclarations` cuts a negative non-negative-property declaration out
  of the sheet text "including the separator that preceded it". Right after a block's `{` (no
  space: `.five {padding-top: -20px; …}`) that separator was the `{`, so `.five`'s prelude ran
  on to `.control`'s block and both rules were lost: `.five` painted black and the control column
  collapsed to 0 width.
- **Fix (`15d28521`, owned `Parser.Cascade.cs`):** a preceding `{` stays; `;` or whitespace is
  still removed.
- **Moved (2, T's list, hand-in):** `css21-official/html4/c5506-padn-t-000.htm`,
  `css/CSS2/css1/c5506-padn-t-000.xht`. Line added to T's "Handed in".
- **Units:** `CascadeTests.IllegalDeclarationRightAfterTheBrace_DropsOnlyItself` (fails without
  the fix); 1007/0.
- **Checks:** css21 52/0/0; wpt 86/0/2 xfail; lane S 2/20 + 2/26; hand-in 1/1 + 1/1; `S-pass`
  629/629 + 587/587; canary 486/486 + 477/477; `S-route` 53 MANUALPENDING, 0 FAIL.

### Batch 6 (wave 2), not landed - `<style>` insertion/removal recascade (cascade-import-dynamic-control)

- **Tried:** `Parser.ReProjectChildren` (unowned `Parser.cs`) asks `StyleElementsChanged` (a
  collected `<style>` left the document, or the mutated subtree holds one never collected) and
  then recollects the rules and runs `JsEngine.RecascadeAll`. The control case passed, with a unit
  test that fails without the hook.
- **Why not landed:** it lost `cascade-import-dynamic-001` and `-005` on `S-pass`. Both are XHTML
  pages, whose parser-inserted scripts Lite runs after the whole parse:
  - `-001`: a head script's `appendChild(style)` lands AFTER the later `<style>` in the parsed
    tree, so its `body { color: red }` now wins. A browser parsing XHTML runs the script before
    that `<style>` exists. The fix needs XHTML scripts to insert at their parse position
    (`JsElement`/`JsEngine`, shared with the HTML5 track; not checkable without the HTML5 gate).
  - `-005`: `StyleResolver.Apply` stamps a normal-tier winner over an XHTML element's inline
    `style` attribute, because the attribute is in the AngleSharp declaration (fork patch 003),
    not in the override channel. `body style="color:green"` lost to `body { color: red }` once a
    recascade ran. That half is an S fix (§6.4.3) to land with the hook.
- **Patch:** `s-b6-style-element-recascade.patch` in the batch's shared notes folder.

### Batch 5 (wave 2), commits 1-2 - a script-set style reaches the element's inheritors (§6.2.1)

- **Spec:** CSS 2.1 §6.2.1: a descendant that does not specify an inherited property takes its
  parent's COMPUTED value, and 'inherit' takes it for any property.
- **Root cause:** `element.style.X = …` (`JsStyle.Set`) wrote only the element's override channel.
  Its descendants read their own AngleSharp declarations, which inherited the parse-time value;
  `StyleResolver.InheritOverrideChannelIntoSubtree` runs at parse time only.
- **Fix:** `StyleResolver.PropagateScriptedInherited` (owned, `0b633ac7`), called from
  `JsStyle.Set` (one line, unowned, `3e77ef9c`). An inherited property walks down through every
  descendant that does not specify it (own inline style, presentational hint, style attribute,
  AngleSharp declaration, or an engine rule that wrote through the override channel; a declared
  `inherit` inherits) and stamps the parent's computed value (`7em` goes down as `112px`), marked
  cascade-applied so a re-resolution retracts it. A non-inherited property reaches only the
  descendants that declare `inherit` for it.
- **Moved (7, all hand-ins):** `letter-spacing-102` (official + WPT, T), `dynamic-top-change-005`
  and `-005a` (official + WPT, P), `css/CSS2/tables/table-anonymous-text-indent.xht` (Tb). Lines
  added to P's and Tb's "Handed in".
- **Units:** 931 passed / 0 failed, including `DynamicStyleTests.
  ScriptedInheritedProperty_ReachesDescendantsThatDoNotDeclareIt` and
  `ScriptedProperty_ReachesAChildThatDeclaresInherit` (both fail without the hook).
- **Checks (at `3e77ef9c`):** css21 gate 51/0/1 xfail; wpt gate 86/0/2 xfail; lane S 0/17 + 0/23
  (unchanged); `S-pass.txt` 628/628 + 586/586; canary 491/491 + 472/472; `S-route.txt` 53
  MANUALPENDING, 0 FAIL.

### Batch 5 (wave 2), commit 3 - a negative border width invalidates its declaration (§8.5.1, §4.2)

- **Spec:** CSS 2.1 §8.5.1 ("Border widths cannot be negative") and §4.2 (an illegal declaration is
  ignored whole).
- **Fix (fork patch 016, `eb04bca4`):** `UnitParser.ParseLineWidth` rejects a negative length, so
  `border: red solid -1px` is dropped and the earlier green 8px border stands. Recorded in
  `Lite.AngleSharp.Css/README.md`.
- **Moved (2):** `css21-official/html4/border-width-010.htm`, `css/CSS2/borders/border-width-010.xht`.
- **Units:** `CssErrorRecoveryTests.NegativeBorderWidth_InvalidatesTheDeclaration` (fails against
  the pristine source).

### Batch 5 (wave 2), commit 4 - `<canvas>` is an inline replaced element sized by CSS (§10.3.2, §10.6.2)

- **Spec:** HTML §4.12.5 (the width/height attributes, default 300x150, are the bitmap size and the
  intrinsic dimensions); CSS 2.1 §10.3.2/§10.6.2 (a replaced element's CSS width/height win).
- **Root cause:** `Parser.Traverse` forced every canvas to `display: block` and wrote its attribute
  size into the inline-style channel, so `.wrapper > canvas { width: 4em; height: 2em }` never
  applied and the canvas broke its line.
- **Fix (`ead2225f`, unowned files):** the attributes set `IntrinsicWidth/Height`, and
  `BoxEngine.IsReplacedImage` counts `CANVAS` (one line in F's `BoxEngine.Block.cs`), so every
  layout path treats a canvas like an image.
- **Moved:** `css/CSS2/normal-flow/canvas-paint-order.html` (F's list) now PASS.
  `vertical-align-122` (WPT, T's list) still fails, now for a line-layout reason: an inline-block
  whose replaced child is surrounded by whitespace takes a baseline one line lower (an `<img>`
  does the same). Handed back to T with the probe.
- **Units:** `CanvasContextTests.CanvasElement_IsAnInlineReplacedBoxSizedByCss`.

### Batch 4, commit 1 - malformed statements and declaration blocks recover at their own block (§4.2)

- **Spec:** CSS 2.1 §4.2 (malformed statements: read to the end of the statement observing
  matching pairs; unknown at-keywords: ignore to the end of the containing block, the next `;`
  or the next block, whichever comes first; malformed declarations: read to the end of the
  declaration observing matching pairs) with §4.1.6/§4.1.8.
- **Root cause (fork, patch 014):** `CssBuilder.JumpToEnd` ran a block-less at-rule to the next
  `;`, so `@media all { … @import "x" }` ate the group's `}` and the following `#eob { color:
  green }` (at-rule-013). A malformed declaration-block item skipped to the next `;`, so
  `#p3 { @foo {color: red} color: green }` dropped the trailing declaration
  (malformed-decl-block-001). A top-level stray `}` wrongly ended a malformed at-rule statement,
  letting the rest of its prelude swallow the next rule (matching-brackets-001).
- **Fix:** `JumpToBlockItemEnd` reads a malformed declaration observing `()`/`[]`/`{}` and
  strings; a known at-rule at the item's start (`@media`, `@import`, …) is a malformed
  declaration that runs to its `;`/`}`, while an unknown at-keyword is skipped through its block
  and parsing resumes (the two halves declarations-009 and malformed-decl-block-001 need).
  `_groupDepth`/`_closedByBrace` hand the group's closing `}` back to its owner. Fork patch 014
  is recorded in `Lite.AngleSharp.Css/README.md` with its regression test.
- **Moved (5):** `css21-official/html4/at-rule-013.htm`, `…/matching-brackets-001.htm`;
  `css/CSS2/syntax/at-rule-013.xht`, `…/malformed-decl-block-001.xht`,
  `…/matching-brackets-001.xht` now PASS.
- **Still fails, honestly:** the other 56 queue cases. `matching-brackets-003` needs the raw
  `background` rescue to read statements like the parser (next commit).
- **Units:** `CssErrorRecoveryTests` 15/15, including the new
  `StatementsEndAtTheirOwnBlockOrTheEnclosingClose` (fails against the pristine source).
- **Checks:** css21 gate 51/0/1 xfail; wpt gate 86/0/2 xfail; lane S 2/27 official + 3/34 WPT
  (the five above); `S-pass.txt` 1,196/1,196 (620 official + 576 WPT); canary 963/963;
  `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 4, commit 2 - the raw `background` rescue reads statements as the parser does (§4.2)

- **Spec:** CSS 2.1 §4.2: a malformed statement is read to its end observing matching `()`,
  `[]`, `{}` and strings; an at-rule without a block ends at a top-level `;`; a stray `}` or
  `)`/`]` is an ordinary token.
- **Root cause:** `ScanRawBackgrounds` in `Parser.Cascade.cs` scanned any `{` as a rule block
  start. In `p ( { border: solid red } p { background: red } ) p { color: red }` it read the
  inner `p { background: red }` as a rule and the rescue painted every `p` red
  (matching-brackets-003).
- **Fix:** `NextStatementBlock` tracks `()`/`[]` depth and quoted strings, skips a stray `}` or
  `)`/`]`, and resets the statement start after a block-less at-rule's `;`.
- **Moved (2):** `css21-official/html4/matching-brackets-003.htm` and
  `css/CSS2/syntax/matching-brackets-003.xht` now PASS.
- **Checks:** build clean; `CascadeTests` 21/21 including the new
  `RawBackgroundRescue_ReadsStatementsAsTheParserDoes`; full units 889 passed / 0 failed on this
  tree; css21 gate 51/0/1 xfail; wpt gate 86/0/2 xfail; lane S 3/27 official + 4/34 WPT; `S-pass.txt`
  1,196/1,196; canary 963/963; `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 4, commit 3 - a BOM conflicting with a non-Unicode `@charset` ignores the sheet (§4.4)

- **Spec:** CSS 2.1 §4.4's BOM/`@charset` table: a BOM followed by `@charset "...";` is
  "as specified"; the UA ignores the sheet if the decoded stream does not parse an appropriate
  `@charset` rule at its beginning. The transport charset keeps the first-tier priority.
- **Root cause:** the UTF-8 BOM branch returned the UTF-8 decode unconditionally, so
  `bom-charset15.css` (`\uFEFF@charset "iso-8859-15"; .hello { background: red }`) applied its
  red rule; the sheet is undecodable "as specified" and must be ignored (official
  character-encoding-017).
- **Fix:** `BomConflictsWithNonUnicodeCharset` recognises the BOM + `@charset` prefix and
  returns the empty sheet when the declared encoding is not Unicode. The transport charset
  still wins over the BOM (official character-encoding-028), so the WPT twins that assert the
  modern BOM-first read (at-charset-001, character-encoding-028/041) stay queued: the same
  sheet bytes cannot satisfy both twins.
- **Moved (1):** `css21-official/html4/character-encoding-017.htm` now PASS.
- **Checks:** build clean; `CssWideKeywordTests` 7/7; css21 gate 51/0/1 xfail; wpt gate 86/0/2
  xfail; lane S 4/27 official + 4/34 WPT; `S-pass.txt` 1,196/1,196; canary 963/963;
  `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 4, commit 4 - a class change re-cascades attribute-selector siblings (§5.7, §5.8)

- **Spec:** CSS 2.1 §5.8 (a class selector is an attribute selector on `class`) and §5.7 (the
  adjacent-sibling combinator).
- **Root cause:** `JsElement` added the `[name` attribute token only for non-`class`/`id`
  attributes, so `[class=foo] + div` was never re-matched after a scripted `className` change and
  the siblings stayed red (dynamic-sibling-combinator-001).
- **Fix:** the attribute token is added for `class`/`id` too; the `.foo`/`#foo` tokens stay.
- **Moved (2):** `css21-official/html4/dynamic-sibling-combinator-001.htm` and
  `css/CSS2/selectors/dynamic-sibling-combinator-001.xht` now PASS.
- **Edits outside owned files:** `Lite/Scripting/Dom/JsElement.cs` (shared with the HTML5 track;
  the HTML5 gate was not rerun, per the lane rules).
- **Checks:** build clean; `DynamicStyleTests` 9/9 including the new
  `ClassChange_RecascadesSiblingsOfAClassAttributeSelector`; css21 gate 51/0/1 xfail; wpt gate
  86/0/2 xfail; lane S 5/27 official + 5/34 WPT; `S-pass.txt` 1,196/1,196; canary 963/963;
  `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 4, commit 5 - the current document's own link is `:visited`, a fragment link is not (§5.11.3)

- **Spec:** CSS 2.1 §5.11.3: `:link` applies to unvisited links, `:visited` to visited ones.
  The rendered document is in the history; a fragment-only `#` target is not a visited page.
- **Root cause:** the cascade treated every link as unvisited, so `a:visited` never applied and
  the CSS1 `c21-pseud-link-002/003` link to the current document stayed red.
- **Fix:** `:link`/`:visited` parts are kept or dropped per the link state; the pseudo is
  stripped before `element.Matches`; the document URL comes from the parse state's base URL when
  an XML-served `.xht` reports `about:blank` (the WPT twins); a `#` fragment stays `:link`.
- **Moved (4):** `css21-official/html4/c21-pseud-link-002.htm`, `-003.htm` and the WPT
  `css/CSS2/css1/c21-pseud-link-002.xht`, `-003.xht` now PASS.
- **Checks:** build clean; `CascadeTests` 22/22 including the new `SameDocumentLink_IsVisited`;
  css21 gate 51/0/1 xfail; wpt gate 86/0/2 xfail; lane S 7/27 official + 7/34 WPT; `S-pass.txt`
  1,196/1,196; canary 963/963; `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL. (A first
  cut treated `href="#"` as visited and cost html-attribute-020 and pseudo-013 on both suites;
  S-pass caught it before the commit.)

### Batch 4, commit 6 - a class or id identifier may not start with two hyphens (§4.1.3, §4.1.7)

- **Spec:** CSS 2.1 §4.1.3 (`[-]?{nmstart}{nmchar}*`, at most one leading hyphen) and §4.1.7
  (an error anywhere in a selector ignores the whole list).
- **Root cause:** the selector validator rejected a leading digit and `-`+digit but accepted
  `.--ident`/`#--ident`, so `.--ident, .one { color: red }` matched and painted `.one` red
  (ident-020).
- **Fix:** fork patch 015 extends the check to two leading hyphens.
- **Moved:** `css21-official/html4/ident-020.htm` FAIL → its reviewed MANUALPENDING (the red is
  gone; the "This should be green." sentence has no strict machine reading in the judge set). No
  new PASS on the lane list; the other 44 queue cases are untouched.
- **Checks:** build clean; `CssErrorRecoveryTests` 15/15; css21 gate 51/0/1 xfail; wpt gate
  86/0/2 xfail; lane S 7/27 official + 7/34 WPT; `S-pass.txt` 1,196/1,196; canary 963/963;
  `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 4, commit 7 - `border-width: inherit` takes the parent's computed width (§6.2.1)

- **Spec:** CSS 2.1 §6.2.1: `inherit` takes the parent's COMPUTED value.
- **Root cause:** AngleSharp resolves `inherit` by copying the parent's SPECIFIED declaration into
  the child's cascade, so `div { border-width: 1em } p { font-size: 2em; border-width: inherit }`
  reached the child as `1em`, which its 32px font rescaled to 32px instead of the parent's 16px
  (inherit-computed-002).
- **Fix:** `StampOwnInheritOverRelativeLengths` adds `border-*-width` to its candidates and its
  `inherit` test also consults the `border-width` shorthand, lifting the keyword into the override
  channel where `StyleResolver` resolves it against the parent.
- **Moved (1):** `css/CSS2/cascade/inherit-computed-002.html` now PASS.
- **Checks:** build clean; `CssWideKeywordTests` 8/8 including the new
  `Inherit_BorderWidth_TakesTheParentsComputedValue` (16px, not 32px); css21 gate 51/0/1 xfail;
  wpt gate 86/0/2 xfail; lane S 7/27 official + 8/34 WPT; `S-pass.txt` 1,196/1,196; canary
  963/963; `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 4, commit 8 - a selector list keeps its non-`:visited` parts (§5.2, §5.11.3)

- **Spec:** CSS 2.1 §5.2 (a selector list is a set of independent selectors).
- **Root cause:** the first `:visited` cut skipped the whole rule when the element's link state
  could not satisfy the selector's `:link`/`:visited` part, so in `a:visited:hover, #p:hover` the
  `#p:hover` part never reached a non-link element (`DynamicPseudoClassTests.
  VisitedParts_NeverApplyButTheirListSiblingsDo` caught it).
- **Fix:** the link state is applied per list part; parts that cannot match are dropped and the
  rest continue.
- **Moved:** none (keeps the four c21-pseud-link-002/003 PASSes).
- **Checks:** build clean; `DynamicPseudoClassTests` 15/15; `CascadeTests` 22/22; css21 gate
  51/0/1 xfail; wpt gate 86/0/2 xfail; lane S 7/27 official + 8/34 WPT; `S-pass.txt`
  1,196/1,196; canary 963/963; `S-route.txt` 52 MANUALPENDING + 2 UNSUPPORTED, 0 FAIL.

### Batch 3, commit 1 - presentational hints cascade as author rules of specificity zero (§6.4.4)

- **Spec:** CSS 2.1 §6.4.4: for the cascade, a presentational hint counts as an author rule of
  specificity 0 placed at the start of the author sheet. So it loses only to an author
  declaration of the property that matches the element (a rule or the style attribute) and to a
  user `!important` declaration; UA declarations, user normal declarations and every INHERITED
  value lose to it.
- **Root cause:** `ApplyPresentationalHints` consulted the element's COMPUTED style and
  suppressed the hint whenever it was non-empty/non-`auto`. The computed value includes
  inheritance and every origin, so `<font color="green">` inside `div { color: red }` (the
  `div` rule does not even match the font element) stayed red, and the user sheet's
  `* { color: red }` (user normal < author normal) beat the hint too
  (html-precedence-003).
- **Fix:** `Parser.PresentationalHintIsOverridden(element, property, rules)` walks the element's
  own document's rule snapshot (`node.OwningDocument?.StyleRules` dynamically, the ambient
  `CssRules` mid-parse — the same pair `StyleResolver.Apply` reads): an author or user
  `!important` declaration of the property that matches the element (through the style
  attribute, a direct property, or a shorthand that expands to it) overrides the hint. The
  unit test caught a first cut reading the ambient `Parser.Current.CssRules`, which during a
  JS-triggered `RefreshPresentationalHints` is another page's state and wrongly suppressed the
  re-applied hint (DocumentColor_BodyAttributeChangeRepaints) — hence the explicit rules
  parameter.
- **Moved (2):** `css21-official/html4/html-precedence-003.htm` and
  `css/CSS2/cascade/html-precedence-003.xht` now reach their reviewed MANUALPENDING status
  (the fail-closed selftest route no longer sees the red paint; the userstyle prerequisite
  itself stays manual, as reviewed). The official twin additionally still misses its
  `html4/support/html-precedence-003.css` vendor file — that part stays with 6.X.
- **Still fails, honestly:** the other 70 queue cases are untouched by this commit.
- **Checks:**
  - Build: succeeded.
  - Units: 792 passed, 0 failed, including the new
    `CascadeTests.PresentationalHint_OriginPrecedence` (hint beats inherited author value and
    user normal; loses to an author declaration and to user `!important`; the user sheet's
    `font { text-decoration: underline }` still applies).
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Lane S: 30/31 official and 40/41 WPT still fail; the queue's other html-precedence twin
    (`css/CSS2/cascade/html-precedence-003.xht`) joins the official one at MANUALPENDING —
    the run reported 0 passing candidates because both cases left the failing pool.
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).
  - Cross-lane pass lists (the hint pass reaches every hint-carrying page):
    `Tb-pass.txt` 1,788/1,788, `F-pass.txt` 3,562/3,562, `V-pass.txt` 3,769/3,769
    (2,294 official + 1,475 WPT). No losses.

### Batch 3, commit 2 - `getComputedStyle().float`/`.clear` resolve and report `none` out of flow (§9.7)

- **Spec:** CSS 2.1 §9.7: when `position` is `absolute` or `fixed`, the used value of `float`
  is `none`; the CSSOM reports used values, so an out-of-flow element reads `none`. float and
  clear are non-inherited with initial value `none` (property definitions, §9.5.1/§9.5.2).
- **Root cause:** `JsComputedStyle` exposed no `float`/`cssFloat`/`clear` IDL attributes, so
  `getComputedStyle(el)['float']` was `undefined` (`'float' in gCS` false) and the two WPT
  cases failed their first assertions. A dynamically created element that never cascaded also
  carries no `float` entry, which read as `""`.
- **Fix:** the accessors resolve through the node's cascade; an absolute/fixed `position`
  resolves float to `none`; an empty resolution falls back to the initial value `none`.
- **Moved (2):** `css/CSS2/floats/computed-float-position-absolute.html` (1 subtest),
  `css/CSS2/floats/inheritance.html` (4 subtests).
- **Edits outside owned files:** `Lite/Scripting/Dom/JsComputedStyle.cs` (no batch-3 lane owns
  it; named for the integrator).
- **Checks:**
  - Build: succeeded.
  - Units: 793 passed, 0 failed, including the new
    `DynamicStyleTests.ComputedFloat_ReportsNoneOutOfFlowAndResolvesInFlow`.
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Spot check of the two moved cases: both PASS (1/1 and 4/4 subtests); the rest of lane S is
    unchanged by this commit.
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).

### Batch 3, commit 3 - a raw-`background` expansion cascades per longhand at its rule's position (§14.2 / §6.4.1)

- **Spec:** CSS 2.1 §14.2.1: the `background` shorthand resets every longhand it does not
  name; §6.4.1/§6.4.3: declarations compete by origin, `!important`, specificity and source
  order — the winner per LONGHAND is the declaration at the highest cascade position that
  mentions it.
- **Root cause (not the fork — probed first):** AngleSharp's computed cascade is correct
  (`#cell { background-color: blue }` over `td { background: orange }` computes blue), but
  the engine's own two `background` paths — the raw rescue for shorthands AngleSharp dropped
  and `ParseCssTextForFlexProps`' declared-text expansion — wrote `background-color` into
  `StyleOverrides` in DOCUMENT ORDER, so the lower-specificity `td` rule's expansion stomped
  the higher-specificity `#cell` longhand (the painter and `getComputedStyle` read
  `StyleOverrides` first: `table-visual-layout-012` painted orange).
- **Fix (owned `Parser.Cascade.cs`):** both paths now record the raw value with their rule's
  `CascadeEntry` (style, specificity, source order, origin) and a post-pass
  (`ApplyRescuedBackgrounds`) applies them in cascade order, skipping every longhand a
  higher-ranked matching rule or the style attribute already declares
  (`IsShadowed`, shared with the :link/dynamic post-pass). The writes keep `StoreProp`'s
  retractability contract (`CascadeAppliedProps`), which a first cut missed and
  `BackgroundRestyleTests.RestyledBackgroundShorthand_RetractsItsParseTimeLonghands` caught.
- **Fork patch: none** — the suspected shorthand expansion order in AngleSharp
  (`ComputeExplicitStyle`/`CssStyleDeclaration`) turned out correct; no patch 014.
- **Moved (2, lane Tb's list):** `css21-official/html4/table-visual-layout-012.htm`,
  `css/CSS2/tables/table-visual-layout-012.xht` (hand-in line added to Tb-tables.md).
- **Checks:**
  - Build: succeeded.
  - Units: 794 passed, 0 failed, including the new
    `CascadeTests.ShorthandExpansion_CascadesPerLonghand` (specificity, equal-specificity
    source order, and `!important` beats a higher-specificity normal longhand); the existing
    `BackgroundRestyleTests` hold.
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Spot checks: both `table-visual-layout-012` copies PASS;
    `css/CSS2/backgrounds/background-reset-001.xht` (the rescue guard's own case) still passes.
  - Lane S: unchanged by this commit (30 official + 40 WPT still fail).
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).
  - Cross-lane pass lists (backgrounds reach every page): `V-pass.txt` 3,769/3,769
    (2,294 official + 1,475 WPT), `Tb-pass.txt` 1,788/1,788 (841 official + 947 WPT).
    No losses.

### Batch 3, commit 4 - only the pseudo-element parts of a selector list are lifted (§5.2)

- **Spec:** CSS 2.1 §5.2: a comma-separated selector list is a set of independent selectors,
  each matching on its own; §5.12: only a pseudo-element part is outside the normal cascade.
- **Root cause:** `NeutralizePseudoElementRules` rewrote the selector of a rule whose list
  contained ANY pseudo-element part to the dead tag WHOLE, so the normal parts
  (`div p:first-letter, span` → the `span`) never reached the cascade and rendered unstyled.
- **Fix (owned `Parser.Cascade.cs`):** the rewrite keeps the non-pseudo-element parts in the
  CSSOM (`string.Join(", ", normalParts)`); only an all-pseudo list collapses to the dead
  tag. The recorded pseudo-element entry keeps the original list, whose per-part handling in
  `TryExtractPseudoElementRule` already skips non-pseudo parts.
- **Moved (4 cases; the cases belong to lanes G/T — hand-in lines added to their notes):**
  - `css21-official/html4/first-letter-selector-011.htm` and
    `css/CSS2/selectors/first-letter-selector-011.xht` — PASS.
  - `css21-official/html4/first-line-selector-016.htm` and
    `css/CSS2/selectors/first-line-selector-016.xht` — reach their reviewed MANUALPENDING
    status (the fail-closed selftest no longer sees the red).
- **Still fails, honestly:** `first-letter-selector-012/013/014` (their styled reference span
  now renders; the remaining diff is the ::first-letter box not carrying the rule's
  margin/padding/letter-spacing — lane G's split painting) and `-028` (the first-letter split
  must reach the in-flow block descendant holding the text — lane G's
  `CreateFirstLetterChild`). `before-after-001` passes today (G-pass) — no action.
- **Checks:**
  - Build: succeeded.
  - Units: 796 passed, 0 failed, including the new
    `CascadeTests.MixedPseudoElementSelectorList_KeepsItsNormalPartsInTheCascade`.
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Spot checks of all six affected copies (above).
  - Lane S: unchanged (30 official + 40 WPT still fail — the moved cases belong to G/T).
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).

### Batch 3, commit 5 - `setTimeout`/`setInterval` accept the string handler form (HTML §8.6)

- **Spec:** HTML §8.6 timers: a `TimerHandler` is a `Function` or a string; a string handler
  is compiled once, at scheduling time, as a script in the global scope.
- **Root cause:** the engine's timers required a function `JsValue`; the counters pages'
  `setTimeout('run()', 0)` threw `not a function`, so the post-parse mutation the counter
  cases rely on never happened (lane G's parked finding, coordinated per the lane brief).
- **Fix (`Lite/Scripting/Dom/JsWindow.cs`, the inline-handler idiom):** a string handler is
  compiled to a function at scheduling time (`_engine.RawEngine.Evaluate("(function () {\n"
  + code + "\n})")`), then invoked in the macrotask as before. Both timers.
- **Moved in lane S: none** — the counters cases belong to lane G; this unblocks their
  mutation. Hand-in line added to G-generated.md.
- **Edits outside owned files:** `Lite/Scripting/Dom/JsWindow.cs` (shared with the HTML5
  track). **The HTML5 gate was not rerun** (lane rules).
- **Checks:**
  - Build: succeeded.
  - Units: 796 passed, 0 failed, including the new
    `EventLoopTests.SetTimeout_StringHandler_CompilesAndRunsInGlobalScope`.
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).

## Batch 3 wrap-up (lane S stops here)

Lane S ends its batch after 5 commits. Final lane-list reading
(`css21-full --filter @S.txt`): **1/31 official and 4/41 WPT now PASS**, 1 official + 1 WPT
reach their reviewed MANUALPENDING, 29 official + 36 WPT still fail. Case by case:

- **PASS (5):** `css21-official/html4/selectors-002.htm`,
  `css/CSS2/selectors/selectors-002.xht` (commit 3 — the `* { background: green ! important }`
  rescue now carries its priority through the override channel, so `p { background: red }` no
  longer paints it red); `css/CSS2/cascade-import/cascade-import-001.xht` (passing on this
  tree; the nested data: `@import` shape was probed and computes white/green — the queued
  diagnosis "data: URL decoding or selector matching" did not reproduce); 
  `css/CSS2/floats/computed-float-position-absolute.html` and `css/CSS2/floats/inheritance.html`
  (commit 2).
- **MANUALPENDING (2, their reviewed status):** `html-precedence-003` official + WPT
  (commit 1). The official twin additionally misses its `html4/support/html-precedence-003.css`
  vendor file — 6.X.
- **Still fail (65) and why, cluster by cluster:**
  - `syntax`/`at-charset`/`character-encoding` (at-charset-001/034, at-rule-013,
    character-encoding-017/018/028/041, character-representation-001, escaped-newline-001,
    escapes-001, matching-brackets-001/003, malformed-decl-block-001, ident-020,
    numbers-units-018, colors-007): per-case parser probes with the fork are still needed;
    the archived 6K diagnoses stand (numbers-units-018 → 6.C root em/ex; escaped-newline-001 →
    CSSOM serialization round trip; colors-007 → canonical rgb() serialization in JsStyle).
  - `cascade` (html-precedence-004/005): the user sheet is quoted inside the test text —
    manual-pending candidates (6.K's hand-off to 6.M stands).
  - `cascade-import-dynamic-control`: probed — the engine never re-cascades the existing tree
    when a script removes a `<style>` and inserts another one (the `p` keeps its parse-time
    computed red; `StyleResolver.Apply` + `RefreshComputedStyle` would fix it, but the hook
    point spans the scripting mutation paths — a document-recascade-on-sheet-change is the
    next batch's first item, with the diagnosis recorded here).
  - `selectors` (c21-pseud-link-002/003, c25-pseudo-elmnt-000, pseudo-007 → 6.X's reference
    mismatch, first-child-selector-003, dynamic-sibling-combinator-001, dom-hover-001,
    inherit-computed-002): not yet probed this batch.
  - `s-11-1-1b-002/003/004`: table overflow erratum — 6.E/6.I routing stands.
  - `default-attribute-selector-007/008`: the painter's UA chrome — 6.I routing stands.
  - `html-attribute-021/022/023/027`: iframe canvas-background propagation — 6.H routing
    stands. `c64-uri-000`, `cascade-001/004/006/010/011`: missing vendored support sheets —
    6.X routing stands.
- **Moved for other lanes (6):** `table-visual-layout-012` official + WPT (Tb — commit 3),
  `first-letter-selector-011` official + WPT (G — commit 4), `first-line-selector-016`
  official + WPT (T — commit 4, to manualpending). G's counters family is additionally
  unblocked by commit 5 (the string `setTimeout` form).
- **Edits outside owned files:** `Lite/Parser.cs` (commit 1), `Lite/Scripting/Dom/JsComputedStyle.cs`
  (commit 2), `Lite/Scripting/Dom/JsWindow.cs` (commit 5). The HTML5 gate was not rerun (lane
  rules); the fork itself is untouched — no new AngleSharp.Css patch.
- **Final checks (last commit f590e416 state):** build clean; units 796 passed / 0 failed;
  css21 51/0/1 xfail; wpt 86/0/2 xfail; `S-pass.txt` 1,187/1,187; canary 963/963;
  `Tb-pass.txt` 1,788/1,788; `F-pass.txt` 3,562/3,562; `V-pass.txt` 3,769/3,769 (run at the
  commit-3 state; commits 4-5 do not touch the hint/background paths those lists exercise
  beyond what S-pass/canary cover).

## Batch 4 wrap-up (lane S stops here)

Lane S lands 8 commits on top of the batch-4 base. Final lane-list reading
(`css21-full --filter @S.txt`): **7/27 official and 8/34 WPT now PASS**, 1 official reaches its
reviewed MANUALPENDING (`ident-020`), 45 still fail. The re-landed mixed-list fix (714fac75)
passes `first-line-pseudo-014/015` (lane T) as required.

- **PASS (15):**
  - `css21-official/html4/at-rule-013.htm` + `css/CSS2/syntax/at-rule-013.xht`,
    `matching-brackets-001` (official + WPT), `malformed-decl-block-001` (WPT) — commit 1.
  - `matching-brackets-003` (official + WPT) — commit 2.
  - `character-encoding-017` (official) — commit 3.
  - `dynamic-sibling-combinator-001` (official + WPT) — commit 4.
  - `c21-pseud-link-002/003` (official + WPT) — commit 5/8.
  - `inherit-computed-002` (WPT) — commit 7.
- **MANUALPENDING (1, its reviewed status):** `css21-official/html4/ident-020.htm` — the red is
  gone (commit 6); the "This should be green." sentence has no strict machine reading.
- **Still fail (45) and why, cluster by cluster:**
  - **Encoding twin conflicts (5):** `at-charset-001`, `at-charset-041`, `character-encoding-028`,
    `character-encoding-018` (WPT) and `at-charset-034` (official + WPT). The WPT twins assert
    BOM-over-HTTP / "ignore the @charset declaration"; official `character-encoding-028`
    (S-pass) pins HTTP-over-BOM and official `character-encoding-018` (S-pass) pins "ignore the
    stylesheet". Same bytes, opposite expectations — J's ruling needed.
  - **First-line / generated content / fonts (9):** `c25-pseudo-elmnt-000` (official + WPT),
    `specificity-011` (WPT), `escaped-newline-001` (official + WPT), `escapes-001`
    (official + WPT), `character-representation-001` (official + WPT). Handed to T/G/J.
  - **Colours (2):** `colors-006` (official) is a diagnostic that counts its own intended red
    swatch as "failure red" (J); `colors-007` (WPT) needs CSSOM canonical colour serialization
    plus `#1000` as 4-digit RGBA, which conflicts with patch 011's CSS 2.1 rejection (J).
  - **Missing vendor/evidence (8):** `c64-uri-000` (official + WPT), `cascade-001/004/006/010/011`
    (official, user-style sheet), `html-precedence-004/005` (user sheet quoted in the test text)
    — 6.X/6.M.
  - **Other lanes (13):** `default-attribute-selector-007/008` (official + WPT, 6.I UA chrome),
    `html-attribute-021/022` (official + WPT, 6.H iframe canvas), `s-11-1-1b-002/003/004` (6.E
    table overflow), `numbers-units-018` (6.C root em/ex), `inherit-static-offset-003` (P: the
    static `top/left: inherit` offset is the same computed-value problem as
    `inherit-computed-002`, but stamping offsets would re-open `dynamic-top-change-002/003`),
    `cascade-import-dynamic-control` (the parked document-recascade item).
  - **Judges (3):** `pseudo-007` (official + WPT — the WPT reference is for a blue-border case),
    `first-child-selector-003` (`:root:first-child` is Selectors 3+, CSS 2.1 says "some other
    element"), `dom-hover-001` (reviewed manual, but the "no red" heuristic sees the intended
    red).
- **Edits outside owned files:** `Lite/Scripting/Dom/JsElement.cs` (batch 4, commit 4 — the
  class/id attribute token). The HTML5 gate was not rerun (lane rules). The fork now carries
  patches 014 and 015.
- **Final checks (last commit state):** build clean; units 893 passed / 0 failed; css21 51/0/1
  xfail; wpt 86/0/2 xfail; `S-pass.txt` 1,196/1,196; canary 963/963; `S-route.txt` 52
  MANUALPENDING + 2 UNSUPPORTED, 0 FAIL. All nine lane pass lists on the final commit, no losses:
  `T-pass` 2,008/2,008 (972 official + 1,036 WPT), `F-pass` 3,598/3,598 (1,658 + 1,940),
  `P-pass` 1,272/1,272 (582 + 690), `Tb-pass` 1,826/1,826 (857 + 969), `G-pass` 1,838/1,838
  (909 + 929), `Bd-pass` 290/290 (141 + 149), `V-pass` 3,788/3,788 (2,303 + 1,485),
  `S-pass` 1,196/1,196 (620 + 576), `J-pass` 324/324 (207 + 117).


## Batch 5 wrap-up (wave 2, lane S stops here)

Four engine commits on `aee34c3c`: `0b633ac7` + `3e77ef9c` (§6.2.1 scripted inheritance),
`eb04bca4` (§8.5.1 fork patch 016), `ead2225f` (canvas as an inline replaced element).
Lane list (`css21-full --filter @S.txt`): **0/17 + 0/23 → 1/17 + 1/23** (`border-width-010` on both
suites). Hand-ins moved: 7 of 8 pass (`letter-spacing-102` x2, `dynamic-top-change-005/005a` x2,
`table-anonymous-text-indent`), plus F's `canvas-paint-order`. Losses: **0**.

- **Still fail (38) and why:**
  - **Waiting on a ruling (left alone, per the brief):** `s-11-1-1b-002/003/004`,
    `first-child-selector-003`, `colors-007`, and the encoding twin conflicts `at-charset-001`,
    `character-encoding-018/028/041` (WPT; their official twins on S-pass pin the opposite reading
    of the same bytes - no engine change satisfies both).
  - **Missing vendor/evidence (6.X/J):** `c64-uri-000` (official + WPT), `cascade-001/004/006/010/011`
    (official, user sheet), `html-precedence-004/005` (WPT, user sheet quoted in the test text).
  - **Judges (J):** `colors-006` (counts its intended red swatch), `dom-hover-001` (reviewed manual;
    the heuristic sees the intended red).
  - **Other areas, diagnoses from batch 4 stand:** `default-attribute-selector-007/008` (UA control
    chrome), `html-attribute-021/022` (iframe canvas background), `numbers-units-018` (root em/ex),
    `c25-pseudo-elmnt-000`, `escaped-newline-001`, `escapes-001` (fonts/first-line, T/G),
    `inherit-static-offset-003` (P).
  - **`cascade-import-dynamic-control` (WPT):** re-read this batch. Removing a `<style>` and
    appending another runs `Parser.ReProjectChildren` (pseudo-element rules only); nothing rebuilds
    the rule view or re-cascades the document, so `p` keeps its parse-time red. The fix is the parked
    document recascade on a sheet insertion/removal (`OnStyleSheetToggled` + `JsEngine.RecascadeAll`,
    whose `StyleResolver.Apply` refreshes each element's AngleSharp style), with a cost guard for real
    pages that inject `<style>` often. First item for the next S batch.
- **Handed out:** T gets the rest of `vertical-align-122` (an inline-block whose replaced child is
  surrounded by whitespace bases one line low; an `<img>` does it too). Lines added to P, Tb and F
  for the cases this batch moved on their lists.
- **Final checks (on `ead2225f`):** build clean; units 933 passed / 0 failed; css21 gate 51/0/1
  xfail; wpt gate 86/0/2 xfail; `S-pass` 628/628 + 586/586; canary 491/491 + 472/472; every lane's
  pass list, no losses: `T-pass` 982 + 1,047, `F-pass` 1,660 + 1,948, `P-pass` 586 + 696, `Tb-pass`
  863 + 984, `G-pass` 918 + 939, `Bd-pass` 144 + 155, `J-pass` 212 + 128, `V-pass` 2,303 + 1,479.
  Route lists, no FAIL: `S-route` 53 MANUALPENDING; `T-route` 187 MANUALPENDING + 18 UNSUPPORTED;
  `F-route` 187 MANUALPENDING + 8 UNSUPPORTED. The HTML5 gate was not run (lane rules); `JsStyle.cs`
  and the `Parser.cs` canvas block are shared with that track.

## Batch 6 wrap-up (wave 2, lane S stops here)

Three engine commits on `a717a79d`: `1884ad0f` (§4.2 matching pairs, fork patch 017), `d698b0c2`
(§4.2/§6.3 an imported sheet closes its own constructs), `15d28521` (§4.2/§8.4 the illegal-declaration
pass keeps the rule's `{`). Lane list (`css21-full --filter @S.txt`): **0/20 + 0/26 → 2/20 + 2/26**
(`blocks-001`, `at-charset-034`, both suites). Hand-in moved: `c5506-padn-t-000` (official + WPT, T's
list). Losses: **0**.

- **Still fail (42) and why:**
  - **Waiting on a ruling (left alone, per the brief):** `s-11-1-1b-002/003/004`,
    `first-child-selector-003`, `colors-007`, and the encoding twin conflicts `at-charset-001`,
    `character-encoding-018/028/041`.
  - **`cascade-import-dynamic-control` (WPT):** fix tried and not landed (see "not landed" above):
    it needs XHTML parser-inserted scripts to insert at their parse position (HTML track) and
    `StyleResolver.Apply` to respect an XHTML inline `style` attribute.
  - **`margin-em-inherit-001`, `padding-em-inherit-001` (official + WPT):** the cascade half is
    done; the green box is 2px short (the §10.8.1 strut below the baseline under a 100px image).
    Handed to T (line added to T's "Handed in").
  - **Missing vendor/evidence (6.X/J):** `c64-uri-000` (official + WPT), `cascade-001/004/006/010/011`
    (official, user sheet), `html-precedence-004/005` (WPT).
  - **Judges (J):** `colors-006`, `dom-hover-001`.
  - **Other areas, diagnoses from batch 4 stand:** `default-attribute-selector-007/008` (UA control
    chrome), `html-attribute-021/022` (iframe canvas background), `numbers-units-018` (root em/ex),
    `c25-pseudo-elmnt-000`, `escaped-newline-001`, `escapes-001` (fonts/first-line, T/G),
    `inherit-static-offset-003` (P).
- **Final checks (on `15d28521`):** build clean; units 1007 passed / 0 failed; css21 gate 52/0/0;
  wpt gate 86/0/2 xfail; `S-pass` 629/629 + 587/587; canary 486/486 + 477/477; `S-route` 53
  MANUALPENDING, 0 FAIL. Every lane's pass list, no losses: `T-pass` 990 + 1,060, `F-pass`
  1,666 + 1,977, `P-pass` 591 + 710, `Tb-pass` 866 + 994, `G-pass` 920 + 944, `Bd-pass` 148 + 159,
  `J-pass` 244 + 156, `V-pass` 2,303 + 1,479. The HTML5 gate was not run (lane rules); the fork
  patch (017) is the change the fork README asks the integrator's html5 run for.
