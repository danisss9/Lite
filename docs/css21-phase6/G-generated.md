# Lane G: generated content and lists (batch 3)

Merges 6.F ([6F-generated.md](6F-generated.md)). Branch `css21/b3-g`, worktree `C:\Repos\Lite\.claude\worktrees\b3-g`.
Case list `Lite.Conformance/artifacts/lanes/G.txt` (pass list `G-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-g`, worktree `C:\Repos\Lite\.claude\worktrees\b4-g` (reused). Queue: `G.txt` (33 failing). Route list: `G-route.txt` (run it, no new fail). Read "Handed in" first.

- **New:** `padding-left-applies-to-010` (official + WPT, from F): the outside marker, which your notes already follow.
- Then: `generated-content` (7 WPT), the `selectors` pseudo-element cases (6), `lists` (5).

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-g`, worktree `C:\Repos\Lite\.claude\worktrees\b4-g` (reused). Queue: `G.txt` (46 failing). Route list: `G-route.txt` (run it, no new fail). Read "Handed in" first.

- **Lane V's unfinished change:** commit `a035540d` on `css21/b4-v-wip` (not merged): a generated box keeps its own declared borders instead of having them suppressed (`before/after-inheritable-002`). It edits your `Parser.GeneratedContent.cs` and was never run against the pass lists. Take it with `git cherry-pick -n a035540d`, then finish it, verify it and commit it as your own, or drop it with a note.
- **New from lane J:** `border-left-width-applies-to-010` (official + WPT). The empty `display: list-item` div paints its square but no marker. §12.5.1 puts no line-box condition on the marker box.
- Then: `generated-content` (13), the `selectors` pseudo-element cases (7), `lists` (5).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-g`, worktree `C:\Repos\Lite\.claude\worktrees\b4-g`. Queue: `G.txt` (65 failing). Route list: `G-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- Then: `generated-content` (20), the `selectors` pseudo-element cases (11), `first-letter-selector` (5).

## Owned files

- Lite/Parser.GeneratedContent.cs
- Lite/Layout/CssCounterStyles.cs
- Lite/Drawer.Text.cs: the list-marker members only (`PaintListItem`, `GetMarkerText`,
  `DrawBulletMarker`, `IsInsideOrderedList`, `GetOrderedIndex`)

## Opens with (parked findings)

- Clusters: `generated-content` (31), `lists` (14), `first-letter-selector`, `counter-increment`,
  `content-counters`.
- An empty list item's U+FEFF marker line must survive font and bidi changes; both integrations hit
  this regression. Keep `list-style-position-applies-to-008` and the empty-item cases on your pass
  list.
- `first-letter-quote-002/004/005`: the first letter starts at punctuation in an earlier box. The split
  was written but not landed, because it turned `first-letter-dynamic-001`'s reference green
  (6F → 6K).
- Dynamic generated boxes and counters (`before-after-dynamic-restyle-001`, `counter-increment-000..002`,
  `counter-reset-000..002`) need lane S's cascade and the string form of `setTimeout`. Coordinate
  with S.
- `content-159` (a `quotes` declaration lost when the page is served as XHTML) and
  `first-letter-selector-000` (an empty CDATA box) are the XML stylesheet and DOM path. Check them
  with lane S.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- For lane TbG, the outside marker beside a float or on a centred/rtl item (not a case; the record you asked for): `7a044082` (lane T) records `LayoutNode.FirstLineEdges` on a block container whose own run holds its first line box. X is relative to the content-box left edge and Y to its top. `BandLeft`/`BandRight` are the line box's edges after the floats narrowed it (§9.5) and before 'text-indent'/'text-align'. `ContentLeft`/`ContentRight` are the inline content's extent after the indent and the alignment or rtl shift. `Top`, `Height` and `Baseline` place the line. Null when the first line is inside a block child (walk to the first in-flow block descendant) or there is no line. `FirstLineStart` in `Drawer.Text.cs` can take the start edge from `BandLeft` (ltr) or `BandRight` (rtl) instead of the marker slot, which gives up on centred and rtl lines. Units `LineEdgesTests`. From lane T (batch 7).
- `specificity-011` (WPT): `p:after { content:"FAILED"; border:none }` vs `div :after { content:"PASSED"; border-top: solid teal }` vs `body div :after { border-bottom: solid blue }` — the generated text/borders differ; the selector order/specificity side is fine, the `:after` cascade and painting are this lane's. From lane S (batch 4).
- `escaped-newline-001` (official + WPT): the `:before` content's escaped newline and `\00000a` leave a real newline and indentation that normal white-space should collapse to one space; the render keeps two lines. From lane S (batch 4).
- `setTimeout('run()', 0)` (the counters pages' string timer form): fixed on lane S — the timer handler is now compiled from the string at scheduling time (HTML §8.6), so the counter pages' mutation actually fires; whether the counter boxes regenerate after the mutation is this lane's refresh (`Parser.GeneratedContent.cs`). From lane S.
- `first-letter-selector-011..014`, `-028` (official + WPT): the mixed-list half is fixed on lane S — only the pseudo-element parts of a selector list are lifted, so the normal part (`span`) reaches the cascade. `first-letter-selector-011` (both copies) now passes and `-012..014` render their styled reference span; what still fails is the ::first-letter side: the pseudo box on `div p:first-letter` does not carry the rule's margin/letter-spacing/padding (012: 232x12 vs 217x12 = the 15px margin; 013: padding; 014: 4 ink lines vs 2), and `-028` needs the first-letter split to reach the in-flow block descendant that contains the text (`CreateFirstLetterChild` on the outer `div#test`, letter lives in the inner `div`). From lane S.

- `bidi-override-003`, `bidi-override-004` (official + WPT): list-marker placement on RTL list
  items (`ul.override` / `li.override`, §12.5.1) (from Bd).
- `bidi-first-letter-005` (official + WPT): `::first-letter` on Hebrew text under
  `unicode-bidi: bidi-override; direction: ltr` (`Parser.GeneratedContent.cs`) (from Bd).
- `bidi-generated-content-001`, `bidi-generated-content-002` (official + WPT): `:before { content:
  "\202E" / "\202D" }` generated explicit bidi controls (from Bd).

- Not a case — an operational notice. The repository's stash stack (`refs/stash`) is shared by every worktree. On 23 November lane P's `git stash push` / `pop` raced with a stash in the b3-g worktree: the entry `stash@{0}: On css21/b3-g: unrelated: P-lane containing-block work found in worktree` (dated 13:22:19) is lane P's edit to `Lite/Layout/BoxEngine.Positioned.cs` (`ContainingBlockOf`), already re-applied and committed in b3-p. It holds nothing of lane G's and is safe to drop. Your 12-line `Lite/Drawer.cs` hunk (`#pseudo` box paint, `before-after-positioned-002/003`) was popped into the P worktree by the same race. Lane P took it out again without changing it (a copy is in b3-p's `Lite.Conformance/artifacts/b3p/foreign-lane-g-drawer-hunk.patch`); b3-g's working tree held the identical hunk throughout, so nothing of lane G's is missing. (from lane P)
- `css/CSS2/generated-content/content-177.xht` (on G.txt; 6.D parked it as paint order — it is not): a generated box takes its originating element's `position`. `Parser.GeneratedContent.cs` 302/329 build `#pseudo-before` / `#pseudo-after` on `node.Style`, so `GetPosition()` reads the host's `position: absolute` and `LayoutPositioned` (BoxEngine.Positioned.cs) resolves the ::before as a positioned box of its own at the host's origin. In content-177 `.test` is 57.94 wide (its "ED" alone) while its ::before is a separate 100.08x127.69 box (two lines) overprinting it; with Ahem, `span:before{content:'AB'}` in a `position:absolute` host renders "AB" underneath "CD" instead of beside it. Fix at the source, like the `vertical-align` line just below it (§12.1: a pseudo-element takes the initial value of every non-inherited property it does not declare): `pseudoNode.StyleOverrides.TryAdd("position", "static")` for ::before and ::after — a declared `:before { position: ... }` still wins, since the copy loop runs first. That also cures lane P's `ScrollableExtent`: a generated box in a `position: relative; top: 100px` host is shifted twice in the scroll extent (a 30px `overflow: auto` box over a 20px line reports content height 220 instead of 120). Verified here that the paint order of content-177 is already right: the later green control paints over the red span. (from lane P)

## Handed out (batch 3)

Recorded here in addition to the target lane's own notes; each line says what the target needs to know.

- **S (cascade/selectors):** `before-after-011` (official + WPT) — a selector list that mixes
  `.cell` with `.row.test:before/:after` is lifted whole, so `.cell` never reaches the cascade and
  the row's cells stack; `content-counters-017` (official + WPT) — `div, :before, :after
  { white-space: pre }` loses its `div` part, so the test line keeps 7 spaces while the in-page
  reference line collapses to one (146 vs 119 px); `content-type-000/001` (official + WPT) — a
  stylesheet fetched with `Content-Type: text/plain` (sibling `.headers`) must be ignored, but the
  parser applies it; `first-letter-quote-002/005`, `first-letter-selector-011..014/028`,
  `first-letter-dynamic-002/003a/003b`, `before-after-dynamic-restyle-001`, `counter-increment-000..002`,
  `counter-reset-000..002` — as already parked in `S-cascade.md`.
- **T (text/fonts):** `content-counter-009` and `content-counters-009` (official + WPT) —
  `TextMeasure.CreateFont` tries system font fallback only when `text.Length <= 20`; the long
  Georgian reference line (>20 chars) stays in a face without Georgian glyphs (tofu) while the
  short generated counters render; `c542-letter-sp-001` (official + WPT) — the Ahem stripe pattern
  breaks at line boundaries; `content-height-005` — inline-level content height from the primary
  font; `content-174` — a `white-space: nowrap` generated box wider than its parent paints its
  background only for the first ~5em (6.A/6.H split).
- **Tb (tables):** `content-172` (WPT) — table max-content of a pseudo child; `content-173` (WPT) —
  the two cats are identical but the Test column measures 430px against the control's 215px;
  `before-after-display-types-001` (official + WPT) — every box now matches except the generated
  table pseudo's widest column (right edge 470 vs 472); `before-after-table-parts-001` (official +
  WPT) — the table-part pseudo boxes now reach the table engine; the remaining diff is
  row-group/column/header-footer placement.
- **V (borders):** `before-inheritable-002` and `after-inheritable-002` (official + WPT) — the
  generated inline box's own orange border (`border-style: solid`, initial width) is not painted;
  inline box borders are still skipped globally (§8.5.1).
- **F (flow):** `list-style-applies-to-017`, `list-style-image-applies-to-017`,
  `list-style-type-applies-to-017`, `list-style-position-applies-to-017` (WPT) — the list item
  beside a block-level float keeps its full-width content box, so the marker paints off the left
  edge.
- **Bd (bidi):** `list-style-position-024` (official + WPT) — the document is `dir="rtl"`; the
  generated inside markers AND the plain-text reference example lay out start-left instead of
  start-right, so the document's `dir` does not reach line placement.
- **P (positioning):** `content-177` (WPT) — two absolutely positioned spans overlap and the later
  red box paints over the green control, against the reference's order.
- **J (judges/evidence):** `content-counters-018` (official only) — the two shapes now render
  identically and its stated pass condition is met, but the self-describing check counts "1 ink
  lines below the instructions (the stated condition compares 2)"; `content-inherit-002` (WPT) —
  the reference needs `td { content:'PASSED' }` + `td:after { content: inherit }` to render
  PASSED, while §12.2 computes content to `normal` on elements (test defect / ruling needed);
  `content-159` (XHTML `<style>` quotes) and `first-letter-selector-000` (empty CDATA box) — the
  6.X XML path.
- `border-left-width-applies-to-010` (official + WPT): the render paints the 96x96 black `border-left` box but NO list marker at all (the ink starts at the box's own left edge, x=58; nothing at the expected marker position left of it). The check is right to fail; the missing marker is the list-item painting. From J.

## Handed out (batch 6, wave 2)

Recorded here in addition to the target lane's own notes; each line says what the target needs to know.

- **S (cascade/selectors):** `first-letter-dynamic-002` (WPT) — the script replaces the text of an
  existing `<style>` with `#q2 { quotes: … }` after the parse, and nothing recomputes an element's
  computed style then. That is the `cascade-import-dynamic-control` recascade, and it has to run
  before `RefreshPseudoElementRulesAfterSheetChange` (the `STYLE` branch of `ReProjectChildren`). G's
  half is in `67a2c2bf`: a probe on this tree shows the boxes follow once the element's `quotes` is
  current. `content-type-000/001` (official + WPT), `content-159` (official + WPT) and
  `first-letter-selector-000` (official + WPT) — as already handed out (a `text/plain` sheet must be
  ignored; `div:lang(en)` on an XHTML-served page; the empty CDATA box of the XML path).
- **F (flow):** closed, not handed. `padding-left-applies-to-010` (official + WPT) and the four
  `list-style-*-applies-to-017` (WPT) were F's hand-offs from batch 5 and are resolved here
  (`02d66909`, `51c21394`); neither was flow. One painter gap remains (the third section below):
  beside a float, an outside marker of an item with start-aligned inline children, and any marker
  of a centred or rtl item, are still measured from the item's box.
- **T (text):** `c542-letter-sp-001` (official + WPT) — as already handed out. If the remaining
  marker shapes above are wanted, the line box's own left edge would have to be recorded for a
  container with inline children (one or two lines in `LayoutInlineRun`).
- **Tb (tables):** `before-after-table-parts-001` (official + WPT), `content-173` (WPT) — as
  already handed out; re-checked on the renders, unchanged.
- **Bd (bidi):** `list-style-position-024` (official + WPT) — as already handed out.
- **J (judges/evidence):** `content-counter-004` (official + WPT) — a ruling on the `square` glyph:
  the WPT twin's reference draws twelve `li` square markers, the page twelve `counter(c, square)`,
  and the engine paints the first as a figure and the second as the font's U+25AA. No other case
  compares the two renderings. `content-counters-018` (official), `content-inherit-002` (WPT) and
  `content-177` (WPT, antialiasing residue) — as already handed out.

## Edits outside owned files

- `Lite/Parser.Cascade.cs`: the `list-style` shorthand decomposition/validation (§12.5.1) and the
  skip of AngleSharp's longhand expansion for a rule that declares it. Needed for
  `list-style-020`; lane S owns the file.
- `Lite/Layout/BoxEngine.Block.cs`: `IsReplacedImage` also accepts a `#pseudo-image` run box, and a
  `#text` node carrying a `::first-letter` split counts as inline content. Lane F owns the file.
- `Lite/Layout/BoxEngine.Normalize.cs`: an anonymous table wrapper inherits its parent's
  `SharedBorderSuppressed`, so a generated box's suppressed border does not reappear on the wrapper.
  Lane Tb owns the file.
- `Lite/Parser.cs` (batch 4): `ReProjectChildren` collects the script-created elements and calls
  `RefreshGeneratedContentAfterMutation` (2 lines). Unowned; counts as "the parser" for rule 4.
- `Lite/Scripting/Dom/JsElement.cs` (batch 4): `OnAttributeChanged` passes the attribute name to
  `RefreshGeneratedAttributeContent` (1 line). Unowned.
- `Lite/Layout/BoxEngine.Inline.cs` (batch 4, `ab2a8249`): `HasOwnInlineEdges` counts
  `#pseudo-first-letter` as a box with its own margin, padding and border (§5.12.2). Every other
  `#` box still gets zero edges. Lane T owns the file.
- `Lite/Drawer.cs` (batch 4, `ab2a8249`): both inline `paintsOwnBackground` gates include
  `#pseudo-first-letter`, so the letter paints its own background over its padding box.
- `Lite/Drawer.cs`: an empty childless `#pseudo-*` box with a non-empty used area paints its block
  decorations (the fixed `content:""` square).
- `Lite.Tests/GeneratedContentTests.cs`: this lane's tests (the batch-2 file).
- `Lite/Parser.Cascade.cs` (batch 5, `77972748`): `NeutralizePseudoElementRules` can run again on a
  document. A rule lifted before is re-read from its recorded original selector
  (`ParseState.LiftedPseudoElementRules`), and the list is rebuilt in document order. Lane S owns the file.
- `Lite/Parser.cs` (batch 5, `77972748`): the final parse and every mid-parse projection run that lift
  (the `LivePseudoNeutralized` gate now covers only `@font-face`). `ReProjectChildren` calls
  `RefreshPseudoElementRulesAfterSheetChange` for a `<style>` element. Unowned; counts as "the parser".
- `Lite/Layout/BoxEngine.Inline.cs` (batch 5, `ecaea5f7`): `HasOwnInlineEdges` also counts
  `#pseudo-before`/`#pseudo-after` (new `IsBeforeAfterBox`), and the wrapper fold no longer stops at
  them. Lane T owns the file.
- `Lite/Drawer.cs` (batch 5, `ecaea5f7`): `PaintInlineBoxOwnContent` paints a ::before/::after box's
  own borders, background image and outline; hit regions stay with elements. Shared paint.
- `Lite/Scripting/Dom/JsElement.cs` and `JsStyle.cs` (batch 5, `87552486`): in an XML document,
  `OnAttributeChanged` routes a script `style` change on a non-HTML DOM element through the inline
  channel (`JsStyle.ApplyStyleAttribute`). Unowned.
- `Lite/Parser.cs` (batch 5, `733756a3`): the `<style>` entity decode and CDATA strip run only for
  documents parsed as HTML. Unowned; counts as "the parser".
- `Lite/Layout/BoxEngine.Normalize.cs` is unchanged, but its `SharedBorderSuppressed` copy onto
  anonymous table wrappers is now inert for generated boxes, which no longer set the flag. The
  wrappers zero their own border widths, so nothing reappears (every lane's pass list held).
- Batch 6, wave 2: none outside the owned files. `Lite/Drawer.Text.cs` changed in the list-marker
  members only (`51c21394`; `FirstLineStart` is new and sits with them).

## Progress

### The 'list-style' shorthand follows §12.5.1's 'none' rule

- **Moved (2):** `list-style-020` (official + WPT). §12.5.1: "'none' sets whichever of
  'list-style-type' and 'list-style-image' are not otherwise specified to 'none'. However, if both
  are otherwise specified, the declaration is in error (and thus ignored)." The token pass wrote
  'none' only to the image (`url(x) none` lost the image) and applied half of an invalid
  declaration (the `.seven` series of nine three-token values, all in error, must leave the base
  `list-style: disc` alone). The shorthand is now parsed from the rule's own text with that
  grammar; AngleSharp's longhand expansion of a rule that declares the shorthand is skipped, and a
  css-wide keyword on the shorthand reaches all three longhands (`list-style-017/018`, the
  regression caught on the pass list before the commit).
- **Checks:** units 797; css21 51/1; wpt 86/2; G.txt official 0→1/34, WPT 0→1/49; G-pass 894 +
  914; canary 497 + 466; 0 losses.

### A content list's url() is a replaced inline box; the generated box takes initial non-inherited values (§12.2, §12.1)

- **Moved (4):** `before-after-floated-001` and `before-after-positioned-001` (official + WPT).
  §12.2's `content` is a list of strings/uris/counters/attr()/quotes; a url() between two strings was
  dropped. Runs are now kept in order (#text and #pseudo-image children), a lone url() still makes
  the pseudo itself replaced, the image is sized with no borrowed margin/border/padding, and the
  generated box takes initial values for its non-inherited box properties, so the host's border,
  margin and background no longer leak into it. Anonymous table wrappers inherit the suppressed
  border.
- **Pass-list catch before the commit:** the first version put text-only content in the override
  channel instead of the box's own `Text`, which broke the `before-/after-content-display-*` table
  boxes (12 cases); fixed by `OwnTextOf` (a mixed list keeps its text in its children only).
- **Still fails:** `before-after-display-types-001` (official + WPT) and
  `before-after-table-parts-001` (official + WPT) — the generated table-part boxes now reach the
  table engine; the remaining diff is table column/row-group placement (handed to Tb).
- **Checks:** units 799; css21 51/1; wpt 86/2; G.txt 3/34 + 3/49; G-pass 894 + 914; canary 497 +
  466; S-pass 617 + 570; F-pass 1645 + 1917; Tb-pass 841 + 947; 0 losses.

### An empty positioned generated box paints its own box (§12.2, §14.2)

- **Moved (2):** `before-after-positioned-002` and `-003` (WPT). `content:""` with
  `position:fixed/absolute` is a real box; the positioned layout gave it its used box but the
  inline paint path is keyed on text, so it painted nothing. An empty childless `#pseudo-*` box with
  a non-empty used area now takes the block-decoration path.
- **Checks:** units 800; css21 51/1; wpt 86/2; G.txt 3/34 + 5/49; G-pass 894 + 914; canary 497 +
  466; V-pass 1475; 0 losses.

### counter()/counters() argument validation and 'inherit' (§12.4)

- **Moved (2):** `counter-increment-054` (official + WPT). §12.4.2's style is a
  <'list-style-type'> keyword, so an unknown one makes the whole `content` declaration invalid
  (`content-counters-018`'s `unknowntype` no longer renders "1000.1000"); §12.2 also forbids
  none/inherit/initial as counter names. `counter-increment/-reset: inherit` take the parent's
  computed declaration, read from the parent *element* because the counter pass runs before the
  node is attached to its parent.
- **Still fails:** `content-counters-018` (official only) — the two shapes now render identically
  and the stated condition holds, but the self-describing check counts 1 ink line where it expects
  2 (handed to J).
- **Checks:** units 802; css21 51/1; wpt 86/2; G.txt 4/34 + 6/49; G-pass 894 + 914; canary 497 +
  466; 0 losses.

### A ::first-letter split inside a #text child is laid out (§5.12.2)

- **Moved (1):** `first-letter-abspos` (WPT). When the block's first text is a mixed-content
  `#text` child, the split is nested inside it and the child's own text becomes empty; the block's
  inline-run test treated that run as no content and skipped it, so the letter and tail both laid
  out at x=0 and painted over each other. A `#text` node carrying the split's children counts as
  inline content.
- **Checks:** units 803; css21 51/1; wpt 86/2; G.txt 4/34 + 7/49; G-pass 894 + 914; canary 497 +
  466; F-pass 1645 + 1917; 0 losses.

### Batch 3 reading

Lane list 0/83 → **11 of 83** (official 4/34, WPT 7/49), 0 losses; five fix commits.
Still failing (72) and where each goes: the full grouping is under "Handed out" above. The
generated-content core now renders content lists, positioned/floated/block pseudo boxes, counter
styles/validation and first-letter splits consistently; what is left is another lane's layout
(inline borders, table column/row-group sizing, font fallback, rtl line placement, float-sibling
list items), lane S's selector-list/dynamic-rule work, or a judge ruling (content-counters-018's
line count, content-inherit-002's content-on-elements expectation, the two XHTML cases).

`content-counter-004` (official + WPT) is left: `counter(c, square)` paints U+25AA (4x4) while a
`list-style-type: square` marker is a drawn 6.4px square; CSS 2.1 §12.6.2 leaves both glyphs
UA-defined, but the reftest compares them against each other. Making the two consistent means
drawing bullet-style counters as figures (or markers as text), which would move the size checks on
the many passing `list-style-*` cases; parked rather than risked.


### Batch 4: script mutations regenerate ::before/::after and counters (§12.1, §12.4)

- **Moved (12):** `counter-increment-000/001/002` and `counter-reset-000/001/002` (official + WPT).
  After a script mutation, an inserted element (or one whose class/id/style or selector-read attribute
  changed) re-matches its ::before/::after rules and rebuilds its boxes. When the document's generated
  content reads counters, the parse's counter walk is replayed in document order, and every counter
  text is refreshed. Commits `862c08ab` (owned file) and `4847f574` (the hooks in `Parser.cs` and
  `JsElement.cs`, plus 2 unit tests).
- **Checks on `4847f574`:** units 862 pass; css21 51 + 1; wpt 86 + 2; G.txt 12/65; G-pass 1826/1826;
  canary 963/963; G-route 107 manual-pending + 2 unsupported, 0 fail.
- **Cross-lane on `4847f574`:** S-pass 1196, T-pass 1999, Bd-pass 270, F-pass 3586, P-pass 1258,
  Tb-pass 1823, V-pass 3788, J-pass 322. Every list passed in full, so 0 losses.
- **Still failing, not reached:** `before-after-dynamic-restyle-001` (the boxes now regenerate,
  but the reference still differs, probably the inline border, which is V's), `first-letter-dynamic-*`,
  `first-letter-quote-002/005`, `first-letter-selector-000`, `content-177`. The remaining cases
  are other lanes' items, as listed under "Handed out".

### Batch 4: the ::first-letter box's own margin, padding and background (§5.12.1, §5.12.2)

- **Landed:** `c10695e0` (owned file). The letter box borrows the block's style object, so it now
  goes through `ResetGeneratedBoxGeometry` before its rule's declarations apply. The block's margin,
  padding, border and background no longer leak into it. `FindFirstTextHost` also descends into a
  first in-flow block child unless that child has its own ::first-letter (§5.12.1).
- **Landed:** `ab2a8249` (outside owned files, listed above). Inline layout gives
  `#pseudo-first-letter` its own edges, and both inline paint paths paint its background. Renders:
  `first-letter-selector-012`'s letter now has its 15px margin, and `-013`'s letter paints its aqua
  24px padding box.
- **Moved: none yet.** `first-letter-selector-011..014` and `-028` (official + WPT) still fail, because
  the `span` half of `div p:first-letter, span` gets no style, so the reference line never matches.
  This is lane S's reverted mixed-list fix (`714fac75`). The request is recorded in `S-cascade.md`
  under "Handed in". `before-after-011` and `content-counters-017` have the same cause.
- **Checks on the working tree that became `ab2a8249`:** units 863 pass, 0 fail (every `[Test]`
  method ran, including both new ones); css21 51 + 1; wpt 86 + 2; G.txt 12/65, no change; G-route
  107 manual-pending + 2 unsupported, 0 fail; canary 963/963; G-pass 1826/1826. `Drawer.cs`
  changed, so every lane's pass list ran: S 1196, T 1999, Bd 270, F 3586, P 1258, Tb 1823,
  V 3788, J 322. Every list passed in full, so 0 losses.

### Batch 5: a sheet that arrives after the parse lifts its pseudo-element rules (§6.4, §12.1)

- **Landed:** `77972748`. The pseudo-element lift ran only once per document. A script that read
  layout mid-parse set `LivePseudoNeutralized`, so the final parse skipped the lift. A later
  `<style>` then kept its `:before/:after` rules in the CSSOM, where they matched nothing. A `<style>`
  filled by script after the parse was never lifted at all (an XHTML document runs its scripts after
  the tree is built). The lift now re-runs, and a `<style>` content change re-matches every element's
  ::before/::after and replays the counter and quote walk.
- **Why now:** without it the border commit below lost WPT `first-letter-dynamic-001`. That case
  passed only because neither its script-filled `*:after { border: 3px solid green }` sheet nor its
  reference's static copy painted a border.
- **Moved: none.** 2 new units; both fail without the fix.
- **Checks:** units 909, 0 fail; css21 51 + 1; wpt 86 + 2; every lane's pass list and the canary,
  16,208/16,208; G.txt 0/46; G-route 107 manual-pending + 2 unsupported, 0 fail. 0 losses.

### Batch 5: a ::before/::after box has and paints its own borders (§8.5, §12.1)

- **Landed:** `ecaea5f7`. This finishes lane V's unverified `a035540d` (cherry-picked with `-n`). The
  generated box's borders reset to their initial values instead of being suppressed outright, so its
  own declarations apply. Line layout gives it its own margin, padding and border, and the inline
  painter draws its borders, background image and outline.
- **Moved (7):** `before-inheritable-002` and `after-inheritable-002` (official + WPT),
  `before-after-011` (official + WPT), official `before-after-dynamic-restyle-001`.
- **Checks:** units 910, 0 fail; css21 51 + 1; wpt 86 + 2; every lane's pass list and the canary,
  16,208/16,208; G.txt 7/46; G-route 107 + 2, 0 fail. 0 losses.

### Batch 5: an outside list marker sits left of the item's border box (§12.5.1)

- **Landed:** `71383010` (`PaintListItem`). The outside marker (and an outside `list-style-image`) was
  measured from the content edge. An empty item with a 1in left border painted its disc onto its
  own black border.
- **Moved (2):** `border-left-width-applies-to-010` (official + WPT).
- **Checks:** units 911, 0 fail; css21 51 + 1; wpt 86 + 2; every lane's pass list and the canary,
  16,208/16,208; G.txt 9/46; G-route 107 + 2, 0 fail. 0 losses.
- F's `padding-left-applies-to-010` (official + WPT) now has its marker left of the blue line, but
  still fails on the vertical layout (handed to F, below).

### Batch 5: a script-set style attribute reaches an XHTML element and its inheriting pseudo (§6.4.3, §6.2.1)

- **Landed:** `87552486`. A generic element of a document parsed as XML has no live inline style, so
  `setAttribute('style', …)` never reached the box. In an XML document a script `style` change on a
  non-HTML DOM element now goes through the inline channel (`JsStyle.ApplyStyleAttribute`, the way
  `element.style` writes). A `style` change also rebuilds a ::before/::after whose declarations use
  `inherit`.
- **Moved (1):** WPT `before-after-dynamic-restyle-001`; its HTML copy already passed.
- **Checks:** units 912, 0 fail; css21 51 + 1; wpt 86 + 2; every lane's pass list and the canary,
  16,208/16,208; G.txt 10/46; G-route 107 + 2, 0 fail. 0 losses.

### Batch 5: an XML document's style sheets are not entity-decoded a second time (XML 1.0 §2.7)

- **Landed:** `733756a3` (`Parser.cs`). The `<style>` clean-up decoded HTML entities for every document,
  meant for XHTML-authored tests parsed as HTML. A document parsed as XML has already had its entities
  and CDATA resolved, and CDATA content is literal, so `content: 'TEST &#x46;…'` inside
  `<![CDATA[ ]]>` rendered "TEST FAIL". The decode now runs only for HTML documents.
- **Moved: none.** WPT `content-177` now draws exactly the characters of the green control over it.
  It still fails because the red test text's antialiased glyph edges show through the green ones
  (3,438 px of edge-only difference). Lane P's batch-4 diagnosis (the host's `position`) was stale:
  generated boxes already reset `position` to `static`.
- **Checks:** units 913, 0 fail; css21 51 + 1; wpt 86 + 2; every lane's pass list and the canary,
  16,208/16,208; G.txt 10/46; G-route 107 + 2, 0 fail. 0 losses. A session restart cut the list
  run off at 9,830 cases; the remaining 6,535 ran on the same build.

### Batch 5 reading

Lane list 0/46 → **10 of 46** (official 5/16, WPT 5/30), 0 losses, five fix commits. Each was checked
on its own tree against every lane's pass list (`Drawer.cs`, the parser, the cascade file and the
scripting style channel changed).

Still failing (36), and why:
- **Another lane's layout, as already handed out:** `before-after-display-types-001`,
  `before-after-table-parts-001`, `content-172`, `content-173` (Tb); `c542-letter-sp-001`,
  `content-174`, `content-height-005` (T); `list-style-*-applies-to-017` (F); `list-style-position-024`
  (Bd).
- **Lane S or J (selector, XML or ruling):** `content-type-000/001`, `first-letter-selector-000`,
  `content-counters-018`, `content-inherit-002`. `content-159` (WPT) hinges on `div:lang(en)`
  matching a plain `lang` attribute in an XHTML document, which is selector matching (S).
- **Handed to J this batch:** `first-letter-selector-014` (official + WPT). The render is right; the
  judge's line count is not (see `J-judges.md`).
- **Antialiasing only:** `content-177` (WPT), as above. Red text under identical green text cannot
  match a page with the green text alone at the edge pixels; a fuzz allowance is J's call.
- **This lane, not reached:** `first-letter-dynamic-002/003a/003b`, `first-letter-quote-002/005`,
  and `content-counter-004` (parked in batch 3: bullet glyph vs drawn marker).

### Batch 6: an outside list marker adds no line above an in-flow block child (§12.5.1)

- **Landed:** `02d66909` (`HasInFlowContent`). The outside marker is painted by the list-item
  painter; its zero-width line was only meant for an item with nothing else in flow. An item whose
  one in-flow child was an empty block counted as empty, grew a marker line and pushed the block
  down. An in-flow block-level box is now content of the item even without text.
- **Moved (2):** `padding-left-applies-to-010` (official + WPT; it came to G from F's list).
- **Checks:** units 1005, 0 fail (1 new); css21 52 + 0; wpt 86 + 2; G.txt 0/31 → 2/31; G-pass
  1864/1864; canary 963/963; G-route 107 + 2, 0 fail.

### Batch 6: a ::first-letter split follows its rule's match (§5.12.2, §6.4)

- **Landed:** `368682af`. Three gaps, one cause: the split did not follow the block's ::first-letter
  declarations.
  - An element styled at the parse kept its parse-time declarations for good (`RematchPseudoStyles`
    restored them). After `div.id = "y"` stopped matching `div#x:first-letter`, the element re-split
    its new text into the old blue letter.
  - A sheet filled in after the parse gave elements their declarations but no split.
  - A rebuilt ::before took a split inside it with the old box.
  The re-match now takes the ::first-letter/::first-line declarations as they match now; after
  every element is re-matched, the splits of the outermost changed blocks are rebuilt, innermost
  blocks first, then an ancestor whose letter lived below. A rebuilt box puts its splits back first.
- **Moved (2):** `first-letter-dynamic-003a` and `-003b` (WPT).
- **A unit test that proved nothing:** my first version of the `div.id` test ran on an HTML parse and
  passed without the fix. An in-body script there runs before the final projection, which is rebuilt
  from the DOM. The XHTML-served cases run their script on the finished tree. The test now uses
  `WithXhtmlPage`, and fails without the fix ("a letter box 'T' survived its rule"). Every new unit
  test of this batch was read failing on the fix's parent and passing with it.
- **Checks:** units 1008, 0 fail (3 new); css21 52 + 0; wpt 86 + 2; G.txt 2/31 → 4/31; G-pass
  1864/1864; canary 963/963; G-route 107 + 2, 0 fail.

### Batch 6: a list marker follows its item's first line past a float (§12.5.1, §9.5)

- **Landed:** `51c21394` (`Drawer.Text.cs`: `PaintListItem` and the new `FirstLineStart`; the
  list-marker members, which this lane owns). Not a flow bug, although batch 3 handed it to F as
  one: layout already put the item's first line and its marker slot at the float's edge (probed:
  slot at x=104 beside a 96px float). The painter measured the marker from the item's own box, so
  an outside marker landed off the left edge under the float and an inside figure at the item's
  left edge.
  The painter now reads what layout left: the item's own text records each line's band
  (`LineBands`); the `#pseudo-marker` slot is the first inline box of the first line, and an inside
  marker's figure or image is painted over that slot. An outside marker takes only the float's
  shift: the slot begins the line box itself only where the line's content is start-aligned (§16.2),
  rtl lines are placed from the right edge, and `text-indent` (§16.1) does not move it. In the
  other shapes probed (no float, `text-indent`, an inside marker before text or a block child) the
  slot sits where the painter drew before.
- **Known gap:** an outside marker of an item with start-aligned *inline children* (not own text,
  no marker slot), and any marker of a centred or rtl item beside a float, is still measured from
  the item's box: the line box's own left edge is not recorded for a container with inline
  children. One or two lines in lane T's `LayoutInlineRun` would record it.
- **Moved (4):** `list-style-applies-to-017`, `list-style-image-applies-to-017`,
  `list-style-position-applies-to-017`, `list-style-type-applies-to-017` (WPT).
- **Checks:** units 1009, 0 fail (1 new); css21 52 + 0; wpt 86 + 2; G.txt 4/31 → 8/31; G-pass
  1864/1864; canary 963/963; G-route 107 + 2, 0 fail; T-pass 2050/2050 (`Drawer.Text.cs` is lane
  T's file).

### Batch 6: the first letter takes its leading punctuation from an earlier box (§5.12.2)

- **Landed:** `df549581`. The punctuation had to share the letter's box. A ::before open-quote and
  an enclosing inline's own text are boxes of their own. The walk for the first line's text now
  yields its hosts in order; a punctuation-only host carries on to the next, and each piece
  becomes a ::first-letter box.
- **Where it came from:** an earlier G sitting (4 December, about 21:45) left this walk, the
  `HasInFlowContent` change and two unit tests uncommitted in the worktree, with no notes. Both
  were taken in. The walk was **not** lossless as found: read on its own it lost WPT
  `first-letter-dynamic-001` (G-pass 1863/1864). Its reference has `:first-letter { color: green }`
  as a static sheet and turned green; the test page gets the same sheet by script, and nothing
  rebuilt the split. So it lands after `368682af`, and a new unit test pins that mechanism
  (`FirstLetter_OfABeforesQuote_IsMadeAgainInARebuiltBefore`).
- **Moved (2):** `first-letter-quote-002` and `-005` (WPT).
- **Checks:** units 1011, 0 fail (2 new); css21 52 + 0; wpt 86 + 2; G.txt 8/31 → 10/31; G-pass
  1864/1864 (`first-letter-dynamic-001` among them); canary 963/963; G-route 107 + 2, 0 fail.

### Batch 6: a generated box that copies from its element follows a restyle (§6.2.1, §12.3.2)

- **Landed:** `67a2c2bf`. A ::before/::after box with `inherit` or with a quote keyword is a
  function of its element's computed values. It was rebuilt only when its own declarations
  changed, or for a `style` attribute change: a class that gives the element another `quotes` or
  border reached the element and not the box. Every restyled element now has such boxes rebuilt,
  and the counter and quote walk runs for them, so a rebuilt `close-quote` keeps its depth (at
  depth 0 it emits nothing). A rebuilt ::before also lands after the list marker again (§12.5.1);
  inserted at index 0 it came out in front of it.
- **Moved: none.** `first-letter-dynamic-002` was the trigger: the page now differs from its
  reference only in `<q id="q2">` (curly quotes against `<1>0</1>`). Its `#q2 { quotes }` sits in
  a sheet whose text the script replaces after the parse, and nothing recomputes an element's
  computed style then. That is lane S's `cascade-import-dynamic-control`; handed in. This commit
  is G's half. A scratch probe on this tree (not committed) ran what S names as its fix by hand —
  `Parser.OnStyleSheetToggled` on the `<style>`, then `StyleResolver.Apply` on `#q2` — and the
  existing `RefreshPseudoElementRulesAfterSheetChange` rebuilt both boxes to `<1>` and `</1>`
  while the other `<q>` kept its quotes. So only the order is binding: S's recompute has to run
  before that refresh (the `STYLE` branch of `ReProjectChildren`), or call it after itself.
- **Checks:** units 1013, 0 fail (2 new); css21 52 + 0; wpt 86 + 2; G.txt 10/31, unchanged; G-pass
  1864/1864; canary 963/963; G-route 107 + 2, 0 fail.

### Batch 6 reading

Wave 2 opened at `a717a79d` with `G.txt` at 31 failing (10 official, 21 WPT). Wave 1's sitting
(3–4 December) left no notes; its uncommitted work is described in the fourth section above.

Lane list 0/31 → **10 of 31** (official 1/10, WPT 9/21), 0 losses; five fix commits. The branch
changed `Parser.GeneratedContent.cs` and `Drawer.Text.cs` (list-marker members), so on the last
code commit `67a2c2bf` every other lane's pass list was read: S 1216/1216, T 2050/2050, Bd
307/307, F 3643/3643, P 1301/1301, Tb 1860/1860, V 3782/3782, J 400/400 — 14,559/14,559, every
report `completed` on source `6f37097d`; with G-pass and the canary from the same tree, every lane's
pass list and the canary read 17,386/17,386. The notes commit after it changes docs only.

The readings were taken with the runner's own guard in view: a report is `completed: false` when
any tracked or untracked source file changes during its run, which happened once (a painter edit
made while a chain was running; that chain was re-run untouched). Units were read on the build's
own binaries, run from a copy of `Lite.Tests/bin/Release/net8.0` so that `bin` stayed free.

Still failing (21), and where each goes:
- **Another lane's layout or matching, re-checked on the renders this batch:**
  `before-after-table-parts-001` (official + WPT) and `content-173` (WPT) — the two cats are
  identical, the Test column is too wide (Tb); `c542-letter-sp-001` (official + WPT) — the Ahem
  stripes break at line ends (T); `list-style-position-024` (official + WPT) — the `dir="rtl"`
  document lays its markers and lines out from the left (Bd).
- **Lane S / the XML path:** `content-159` (official + WPT) — served as XHTML, the page keeps the
  curly quotes where the reference has `div:lang(en) { quotes: '"' "'" }`'s straight ones;
  `content-type-000/001` (official + WPT) — a sheet fetched as `text/plain` must be ignored;
  `first-letter-selector-000` (official + WPT) — the empty CDATA box (6.X);
  `first-letter-dynamic-002` (WPT) — the sheet-change recompute, as above.
- **Lane J:** `content-counters-018` (official), `content-inherit-002` (WPT), `content-177` (WPT,
  antialiasing residue), and a ruling on `content-counter-004` (official + WPT). Both copies hinge
  on the WPT twin's reftest (the official copy's own self-describing check passes). Its reference
  draws twelve `li` squares, its page twelve `counter(c, square)`; the engine paints a list marker
  as a figure (6×7 px at 16px) and the counter symbol as the font's U+25AA (3×4 px), and nothing
  else differs. No other case in the corpus compares the two renderings. Which one governs is J's
  call; the alignment is a list-marker paint calibration for a later sitting.

### Batch 7 (lane TbG, folded with Tb): generated content

The notes are in [Tb-tables.md](Tb-tables.md), "Batch 7 (lane TbG …)"; the ruling outcomes are under its "Handed in".
- Ruling 18 (§12.4/§12.6.2): `counter(…, square)` paints the list marker's square figure (`d17cf345`, `4d13c3ff`). **Moved:** `content-counter-004` ×2. 'disc'/'circle' stay glyphs (their references are the literal glyphs).
- §16.6: preserved newlines in a ::before/::after end the line inside it for a cell's intrinsic width (`853ebdf0`). **Moved:** `content-173`.
- `content-counters-018` (official): handed to S (a cascade defect: only the last `content` declaration survives). See S-cascade.md, "Handed in".
- `before-after-table-parts-001` ×2: moved (`98f9e154`, `c1eb0187`, `cf7cf329`). The causes were float noise at the line fit, separated-model row borders, and generated text leaves measured apart.

### Batch 8 (lane TbG, folded with Tb): generated content

The notes are in [Tb-tables.md](Tb-tables.md), "Batch 8 (lane TbG …)". Owned files this batch:
`Parser.GeneratedContent.cs`, `CssCounterStyles.cs` (untouched), and the list-marker members of
`Drawer.Text.cs`.
- §12.5/§12.5.1: a `::before`/`::after` box with `display: list-item` gets its own marker box; the
  marker box is transparent (§14.2) and inherits through the item's override channel (§6.2.1)
  (`01f15cf6`). **Moved:** `list-style-position-011/012/014/015/016` ×2.
- §15.3: the outside marker's run is painted and logged per resolved face, so the 'georgian' marker's
  U+10D0 no longer draws Arial's missing-glyph box (`6a94a907`). **Moved:** `list-style-type-012` ×2.
- §12.5.1/§9.5: an outside marker sits beside the item's first line box when that line is in a block
  child, through `LayoutNode.FirstLineEdges` / `LineBands` (`75c4fd59`). No queue case moves; it is
  `c565-list-pos-001`'s shape (lane J's list). Handed to T/FSV: the own-text fast path in
  `BoxEngine.Block.cs` records no `FirstLineEdges` at all.
- `content-counters-018` (official) is on lane S's list and stays there (the cascade keeps an invalid
  `content` declaration); this lane has no other generated-content case.
