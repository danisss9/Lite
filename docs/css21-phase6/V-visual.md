# Lane V: visual: borders, outline and backgrounds (batch 3)

Merges 6.H ([6H-backgrounds.md](6H-backgrounds.md)) and 6.I ([6I-borders.md](6I-borders.md)). Branch `css21/b3-v`, worktree `C:\Repos\Lite\.claude\worktrees\b3-v`.
Case list `Lite.Conformance/artifacts/lanes/V.txt` (pass list `V-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 5 opens with (27 November)

- **Folded for batch 5.** None of the 34 failing cases on V's batch-4 list had an engine fix this lane could make. The splitter now routes them to J (22), Tb (4), T (4) and S (1). V's unfinished generated-box border change is on `css21/b4-v-wip` (`a035540d`), handed to lane G. `V-pass.txt` and `V-route.txt` stay as cross-lane lists.

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-v`, worktree `C:\Repos\Lite\.claude\worktrees\b4-v`. Queue: `V.txt` (34 failing). Route list: `V-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- Then: `backgrounds` (11 WPT), `background` (9 official), and the parked items below.

## Owned files

- Lite/Drawer.Backgrounds.cs
- Lite/Drawer.Borders.cs
- Lite/Extensions/DrawCommandExtensions.cs
- Lite/Network/ResourceLoader.cs
- Lite/Media/*

## Opens with (parked findings)

- Clusters: the engine half of `css/CSS2/borders`, `border-style-inset/outset`, `background-alpha`,
  `background-table`, `background-iframes`, `background-html-body`.
- Most failing border cases are judge misreads and sit on lane J's list. Fix only what the render gets
  wrong.
- `background-intrinsic-001..009`: **resolved in batch 2** (`Lite/Media/SvgImage.cs` +
  `ResourceLoader.FetchSvgImage`).
- A `data:` URL in `background` cut at its `;`: **resolved in batch 2** (`SplitCssDeclarations`, S's
  `Parser.Cascade.cs`).
- `background-attachment-006/007`: the exact-red scan counts `.outer`'s deliberate red border showing
  between the dots. This needs a border/judge decision with lane J (6H).
- `c5511..c5515`, `c5518`, `c5520`: border widths on cells and inline fragments (6C → 6I). The
  table-cell half may need lane Tb.
- The batch-3 queue (V.txt) contains none of the `inset/outset`, `background-alpha`,
  `background-table`, `background-iframes` or `background-html-body` cases: they are manual-pending
  or unsupported and sit in `judges.txt`, out of batch-3 scope.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `bidi-010a` (official + WPT), and `bidi-007a` passing by accident: inline boxes inside a FLOAT or an ABS-POS box never paint their borders. Those subtrees paint in a full-paint context (`PaintChildrenSorted` with `_stepFloats == null` → `PaintNode` → `PaintNodeContentBody`'s generic-inline branch, which has the old 'BORDERS are still not drawn' note), not through `PaintInlineContent`/`PaintInlineBoxOwnContent`. Layout records the border (`node.Box.Border` = 3px). Repro: `<div style=float:left>a<span style='border:solid red'>b</span>c</div>`. Shared painting: every lane's pass list. From Bd.
- `data:` URL `;` split: lane S probed the rescue side on this tree — `SplitCssDeclarations`/`LastBackgroundDeclaration` keep `url(data:image/gif;base64,PAYLOAD)` whole (parens/quotes tracked), `GetBackgroundImage` returns the full payload, and `css/CSS2/cascade-import/cascade-import-001.xht` (the only vendored `url(data:)` case) now PASSES. If a `data:` image still decodes as `data:image/png` on your side, the cut is in the image fetch path (ResourceLoader/DataUri both look correct here) — worth a render probe on the page you saw it on. From lane S.
- `before-inheritable-002` / `after-inheritable-002` (official + WPT): the generated inline box's
  own orange border (`border-style: solid`, initial width) is not painted -- inline box borders are
  still skipped globally (lane G).
- `outline-style-applies-to-008` (official + WPT): `outline: dotted 10px` on an inline box paints the top/bottom rows and the left corner dots dotted, but the RIGHT side is one solid 10px bar (x 77..86 continuous over the whole 36px height) where the dotted pattern should show 10px dots and 10px gaps. The judge now ignores the inner "Filler Text" glyphs; the remaining failure is the solid right side. From J.

## Edits outside owned files

- `Lite/Drawer.cs` (commit `0f549103`, batch 4): `PaintChildrenSorted` is lane P's file.
  A float or inline-block now paints its own in-flow content in Appendix E steps 3/4/5, so
  inline boxes inside it reach `PaintInlineContent` and draw their borders (the Bd hand-in).
  Unit: `BorderStyleTests.InlineBoxBorders_PaintInsideFloatsAndInlineBlocks`.
- `Lite/Scripting/Dom/SelectorEngine.cs` (commit `6ce0b069`): attribute selectors honour the
  serialized `i`/`s` case-sensitivity flag (Selectors 4 §6.3). `MatchAttribute` kept the flag in the
  value, so no dynamic re-cascade could match AngleSharp's `[lang="…" i]` selectors.
- `Lite/Scripting/Dom/JsElement.cs` (commit `ca8797f7`): HTMLElement `lang` reflection (HTML 5.1
  §2.6.4) and the generalized attribute change recascade (CSS 2.1 §5.8.1/§5.11.4) — a changed
  attribute a selector reads now re-runs the same lost-rule/fallback pass as a class change.
  Files are owned by no lane; both commits are noted in `S-cascade.md`.
- Tests: `Lite.Tests/CascadeTests.cs` (`AttributeSelector_CaseSensitivityFlag_IsHonoured`) and
  `Lite.Tests/DynamicStyleTests.cs` (`LangAttributeChange_RecascadesTheRulesThatReadIt`).

## Progress

### Batch 4 — 2026-11-26

**Queue audit (34 cases).** Every case was run on this branch and the background renders were
inspected. No case on `V.txt` has an engine cause this lane can fix: 18 are judge/route
misreads already handed to J in batch 3, 4 belong to Tb/T, and 2 to S. Details below.

**Moved: none on `V.txt`.** Two commits land engine fixes for behaviour the queue does not
contain:

- `0f549103` — **floats and inline-blocks paint their content in Appendix E step order (E.2
  steps 4, 7.2.1.4; 8.5).** A float and an inline-block are painted "as if" they created a
  stacking context without owning one; `PaintChildrenSorted` painted their subtrees in plain
  document order, sending an inline box through the generic node path, which never draws an
  inline box's borders. They now split their in-flow content into steps 3/4/5 like a
  `z-index: auto` positioned box. Moved `bidi-010a` (official + WPT) — the hand-in from Bd;
  `bidi-007a` still passes. Edit outside owned files: `PaintChildrenSorted` is lane P's
  (`Lite/Drawer.cs`). Unit: `BorderStyleTests.InlineBoxBorders_PaintInsideFloatsAndInlineBlocks`.
  Checks: units 887/0; css21 51 + 1 expected-fail; wpt 86 + 2; V.txt 0/34 (unchanged);
  every lane's pass list 16140/16140 (Bd 290, F 3598, G 1838, J 324, P 1272, S 1196, T 2008,
  Tb 1826, V 3788); canary 963/963; V-route 167, no new fail.
- `d8c5ebe3` — **inset and outset borders shade by side, and collapse to ridge and groove
  (CSS 2.1 §8.5.3, §17.6.3).** The painter inferred the side from the line's own coordinates,
  but `y1 < (y1 + y2) / 2 + 1` is true for every side, so all four sides took the top/left
  shade and a 10px `inset` box painted as a flat solid ring. `DrawBorders` now passes the side
  explicitly (`leading`), and a collapsed cell edge or a collapsed table's own border draws
  `inset` as `ridge` and `outset` as `groove` per §17.6.3. No queue case moves: the four
  `border-style-inset/outset-001/002` copies (official + WPT) are manual-pending, but their
  renders now satisfy the stated condition (four sides shade oppositely; a collapsed `outset`
  border is pixel-identical to `groove`; `artifacts/b4v-inset001.png`). Unit:
  `BorderStyleTests.InsetAndOutset_ShadeTheTopLeftAndBottomRightSidesOppositely`.
  Checks: units 888/0; css21 51 + 1 expected-fail; wpt 86 + 2; V.txt 0/34 (unchanged);
  V-pass 3788/3788 (2303 official + 1485 WPT); canary 963/963; V-route 155 manual-pending +
  12 unsupported, 0 fail.

**Backgrounds (18 cases, WPT + official).** No engine bug. Render evidence on this branch:

- `background-013/023` (official + WPT): `artifacts/b4v-bg013.png` shows the 98×99 cat tiled at
  period 98 in the 196×150 box, bottom row complete and top row cut — exactly what the sentence
  allows. `VisualChecks.ImageTiled`'s `BestPeriod` caps the search at `region.Width / 2` (96 after
  the 3px inflate), so it cannot see a 98px period. Judge (J).
- `background-028` (official + WPT): `artifacts/b4v-bg028.png` shows the top-right cat complete.
  The `grid-topright` variant measures the ROW window with the COLUMN period (98 while the row
  period is 99), hence the 1.8e308 profile diff. Judge (J).
- `background-046/049/067/072/079/084` (official + WPT): the render at `#div1.scrollTop = 200`
  (batch 3) has the bottom-left cat complete; the pass condition scrolls to `bottom-right`, which
  removes that left column. Route (J): `{"to":"bottom"}` with `variant: left`.
- `background-root-101/102/103` (official): the self-test route snapshots before
  `body onload="setTimeout(test, 5)"`; the WPT twins pass because they carry `reftest-wait`.
  Route (J) needs a timer/frame pump. `-103`'s `lang` re-cascade already landed in batch 3.
- `background-position-applies-to-001a/002a` (WPT): §17.5.1 makes a row group's background area
  the union of its cells' corners (the reference's 93px/18px arithmetic is exactly that); the
  engine's tbody box still includes the outer border-spacing. Layout, lane Tb.
- `border-001/003` (official + WPT) are the Ahem `word-spacing` reference wrap (lane T);
  `border-width-010` is the negative `border: red solid -1px` shorthand (lane S);
  `border-width-011/012` + `outline-width-096` (official) encode the 2011 REC computed-value
  rule that conflicts with their passing WPT twins (J ruling); `outline-applies-to-016/017` need
  the replaced `table-column(-group)` box (lane Tb).

**Parked items.**

- **SVG background-image decode.** Already resolved in batch 2 and still good on this branch:
  `FetchImage` routes SVG bytes through `RememberVector` before raster decoding (so `SKCodec`
  never sees them) and `FetchSvgImage`/`SvgImage` supplies the vector;
  `background-intrinsic-001/002/003/006/007/008/009/010` (official + WPT) are on
  `V-pass.txt`, and
  `BackgroundPaintTests.SvgBackgroundImage_SizesAgainstPositioningAreaAndRasterizes` passes.
  No change made.
- **`data:` URL `;` split.** Already resolved in batch 2 (`Parser.Cascade.cs`'s
  `SplitCssDeclarations`, lane S's file) and still good:
  `BackgroundPaintTests.BackgroundShorthand_DataUriWithSemicolonSurvivesCascade` passes on this
  tree and
  `cascade-import-001.xht` is in `S-pass.txt`. No edit to S's file was made or requested; a
  coordination line was added to [S-cascade.md](S-cascade.md).
- **Inset/outset borders.** Fixed in `d8c5ebe3`.

**Still failing (34) and why:** the audit above accounts for every case — 22 background
(judge/route, J), 2 table geometry (Tb), 4 text/font reference wrap (T), 1 negative shorthand
(S), 3 computed-value ruling (J), 2 replaced table columns (Tb).

**Final checks on `e61c9b3f`.** Build clean. Units 888 passed / 0 failed. Curated gates: `css21`
51 + 1 expected-fail, `wpt` 86 + 2. `V.txt` 0/18 official + 0/16 WPT (unchanged).
`V-pass.txt` 3788/3788 (2303 + 1485). `canary.txt` 963/963 (493 + 470). `V-route.txt` 167
cases: 155 manual-pending + 12 unsupported, 0 fail. Cross-lane pass lists on the final commit
(the branch edits `Lite/Drawer.cs` and `Lite/Drawer.Borders.cs`, so all of them):
Bd + F + G + J + P + S + T + Tb + V, one combined run, **16140/16140 (8249 official + 7891
WPT), 0 losses**.

### Batch 3 — 2026-11-22

**Queue audit.** All 53 cases were rendered and compared case by case. The only wrong render caused
by this lane's own files was the dynamic `background` restyle in `background-root-103`; the rest are
engine bugs owned by other lanes or judge/route issues. Details and evidence below.

**Moved (1 fail → pass):**
- `css/CSS2/backgrounds/background-root-103.xht` — commit `ca8797f7` (with `6ce0b069`).

**Commits**
- `6ce0b069` — **attribute selectors honour the serialized `i`/`s` case flag (Selectors 4 §6.3).**
  AngleSharp serializes HTML attribute selectors as `html[lang="en-after" i]`; `MatchAttribute`
  compared the value with the flag still attached, so the dynamic re-cascade never re-matched the
  rule. `SelectorEngine.Matches` now strips a trailing ` i`/` s` and compares accordingly.
  No case moves alone. Added `CascadeTests.AttributeSelector_CaseSensitivityFlag_IsHonoured`.
- `ca8797f7` — **a changed attribute re-cascades the selectors that read it (CSS 2.1 §5.8.1,
  §5.11.4; HTML 5.1 §2.6.4).** `OnAttributeChanged` only re-cascaded class/id/data-*; it now also
  re-runs the lost-rule/fallback pass when a rule reads the attribute (attribute selector or
  `:lang()`). `JsElement.lang` writes the `lang` attribute and calls that path; without it
  `root.lang = "en-after"` became a JS expando. Added
  `DynamicStyleTests.LangAttributeChange_RecascadesTheRulesThatReadIt`.

**Still failing (52) and why** — all handed off, see the lane notes:
- **J (24):** tiling judge period cap (`background-013/023`, 4), row period used for the top row
  (`background-028`, 2), scroll route `bottom-right` vs `bottom` (`background-046/049/067/072/079/084`,
  12), official self-test route does not pump the 5 ms timer (`background-root-101/102/103` official,
  3), and the legacy computed-value official copies that conflict with their passing WPT twins
  (`border-width-011/012`, `outline-width-096` official, 3).
- **Tb (20):** the row-border conflict at interior cell boundaries (`border-*-applies-to-004`, 16),
  replaced `table-column(-group)` produces no box (`outline-applies-to-016/017`, 2), and the
  row-group box includes the outer border-spacing (`background-position-applies-to-001a/002a`, 2).
- **T (4):** `border-001/003` reference Ahem `word-spacing` mis-wrap; the test render is correct.
- **P (2):** `outline-layout-002` Appendix E step 10 outline paint order.
- **S (2):** `border-width-010` official+WPT invalid `border: red solid -1px` shorthand is not
  dropped (§4.2).

**Checks**
- `6ce0b069`: units 792 passed / 0 failed; `css21` 51 passed / 0 failed / 1 expected-fail;
  `wpt` 86 / 0 / 2; `V.txt` 0/27 official + 0/26 WPT (unchanged); `V-pass.txt` 3769/3769;
  `canary.txt` 963/963.
- `ca8797f7`: units 793 / 0; `css21` 51/1; `wpt` 86/2; `V.txt` 1/26 WPT + 0/27 official
  (`background-root-103` moved); `V-pass.txt` 3769/3769; `S-pass.txt` 1187/1187 (extra, because the
  change is selector-wide); `canary.txt` 963/963.
- The worktree had no `vendor/test262` or `vendor/html5lib-tests`; they were junctioned from the
  main checkout so the 5 environment-bound ES2020 units could run. Not a repo change.
