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
