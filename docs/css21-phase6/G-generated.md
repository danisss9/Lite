# Lane G: generated content and lists (batch 3)

Merges 6.F ([6F-generated.md](6F-generated.md)). Branch `css21/b3-g`, worktree `C:\Repos\Lite\.claude\worktrees\b3-g`.
Case list `Lite.Conformance/artifacts/lanes/G.txt` (pass list `G-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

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

## Edits outside owned files

- `Lite/Parser.Cascade.cs`: the `list-style` shorthand decomposition/validation (§12.5.1) and the
  skip of AngleSharp's longhand expansion for a rule that declares it. Needed for
  `list-style-020`; lane S owns the file.
- `Lite/Layout/BoxEngine.Block.cs`: `IsReplacedImage` also accepts a `#pseudo-image` run box, and a
  `#text` node carrying a `::first-letter` split counts as inline content. Lane F owns the file.
- `Lite/Layout/BoxEngine.Normalize.cs`: an anonymous table wrapper inherits its parent's
  `SharedBorderSuppressed`, so a generated box's suppressed border does not reappear on the wrapper.
  Lane Tb owns the file.
- `Lite/Drawer.cs`: an empty childless `#pseudo-*` box with a non-empty used area paints its block
  decorations (the fixed `content:""` square).
- `Lite.Tests/GeneratedContentTests.cs`: this lane's tests (the batch-2 file).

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

