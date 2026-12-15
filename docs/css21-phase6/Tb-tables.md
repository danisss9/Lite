# Lane Tb: tables (batch 3)

Merges 6.E ([6E-tables.md](6E-tables.md)). Branch `css21/b3-tb`, worktree `C:\Repos\Lite\.claude\worktrees\b3-tb`.
Case list `Lite.Conformance/artifacts/lanes/Tb.txt` (pass list `Tb-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-tb`, worktree `C:\Repos\Lite\.claude\worktrees\b4-tb` (reused). Queue: `Tb.txt` (42 failing). Route list: `Tb-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). New on `Tb.txt`, already diagnosed under your "Handed in" (from F/6C/6B): `clear-applies-to-015`, `float-applies-to-005/006/015`, `floats-wrap-bfc-006`, `margin-collapse-134`, `blocks-025`, `margin-right-applies-to-015`, `max-width-applies-to-007/014/015`, `min-width-applies-to-007/015` (§8.3/§8.4 applicability to table-internal boxes, anonymous wrappers around floats).
- Moved to J (your batch-5 hand-ins): `basic-css-table-001`, `table-sizing-with-adjacent-floats`, `table-anonymous-objects-211`.
- Then: `css/CSS2/tables` (9 WPT).

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-tb`, worktree `C:\Repos\Lite\.claude\worktrees\b4-tb` (reused). Queue: `Tb.txt` (33 failing). Route list: `Tb-route.txt` (run it, no new fail). Read "Handed in" first.

- **New from lane J** (renders checked by eye, the judges read them right):
  - `border-spacing-083/084`: the table's `7.5ex` resolves at 75px (ex = 0.5em), while the marker div's `7.5ex` in the same `font: 20px Ahem` is 120px (Ahem's ex is 0.8em);
  - `border-spacing-095` (WPT): the `colspan="3"` cell with `width: 100px` paints 140px of content;
  - `border-spacing-applies-to-015`: the second `display: table-caption` paints nothing.
- **New from lane V:**
  - `background-position-applies-to-001a/002a` (WPT): §17.5.1 makes a row group's background area the union of its cells, but the tbody box still includes the outer border-spacing;
  - `outline-applies-to-016/017`: they need the replaced `table-column(-group)` box.
- Then: `css/CSS2/tables` (17).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-tb`, worktree `C:\Repos\Lite\.claude\worktrees\b4-tb`. Queue: `Tb.txt` (57 failing). Route list: `Tb-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- **First, still open from batch 3:** a bordered `display: table` with `width: 100%` is sized as a content box, so it overflows its container by its border. `text-align-applies-to-006/008/009/010/011/014` (both suites) paint their right-aligned line at x=798 inside a 792 content edge. `c0b8e804`/`d32b5ac2` fixed the containing-block resolution, not this. Lane J's judge fix for `text-align-applies-to-007/012/013/015` waits on it: add a line under "Handed in" in `J-judges.md` when it lands.
- Then: `css/CSS2/tables` (34) and the parked items below.

## Owned files

- Lite/Layout/TableEngine.cs
- Lite/Layout/BoxEngine.Normalize.cs (anonymous table boxes and the block-in-inline split)

## Opens with (parked findings)

- Clusters: `css/CSS2/tables` (64 WPT), `table-height-algorithm`, `table-visual-layout`,
  `row-visibility`.
- **First: the table percentage width.** `width: 100%` on a bordered `display: table` box is sized as a
  content box, so the table overflows its container by the border.
  - It blocks lane J's judge fix for `text-align-applies-to-007/012/013/015`.
  - The 12 passing siblings `…-006/008/009/010/011/014` must keep passing.
  - Tell lane J when it lands.
- `margin-*-applies-to-007/012..015`: §8.3, margin does not apply to table-internal boxes (6C). The
  `min/max-width-applies-to` and `padding-*-applies-to` table variants likely share the cause.
- `border-*-applies-to-004` (16): in the collapsing model, a row's left/right border lands on interior
  cell boundaries (6I).
- `outline-applies-to-016/017`: an `<img>` with `display: table-column(-group)` produces no box (6I).
- `content-172`: a cell's max-content when a pseudo child holds newlines (6F).
- `c5520-brdr-b-001`: the nested table lays out above the cell's leading anonymous block (6I).
- `border-conflict-element-029`: rtl column order. Coordinate with lane Bd before editing
  `BuildGrid`/`CellX`.
- `s-11-1-1b-002/003/004` are proposed defective; lane J holds the proposal.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `replaced-intrinsic-003` (official + WPT, on F.txt): two blockers, the second yours. (1) The test page needs SVG in an `<object>`; that is parked with J's `replaced-intrinsic-002` ruling. With it (`e1911cb3`..`bbf9886a` on F's branch) the page lays out right: object content 100x200, div 200x200. (2) The reference is a 2x2 table (`border-spacing: 0`, `td { padding: 0 }`) of four 100x100 `<img>` (`vertical-align: top`), and every TD lays out 0px wide, so the four quadrants overlap: `TableEngine.MeasureInlineIntrinsic` has no replaced-element branch, so an `<img>` without width attributes measures 0 (the image itself is 100x100). From lane F (batch 6; first written by lane F's earlier session, checked against the branch tip).
- `table-visual-layout-012` (official + WPT): fixed on lane S — the raw-`background` expansion
  in `Parser.Cascade.cs` is deferred into the cascade post-pass, so the td rule's shorthand
  no longer stomps the higher-specificity `#cell { background-color: blue }`. Both copies pass
  on lane S's tree (from lane S).

- `vertical-align-applies-to-007` (official + WPT, 2): a table cell with 'vertical-align: bottom'
  keeps its text at the top — §17.5.3 cell-content alignment is not applied in TableEngine. From
  lane T (6.A parked it in batch 1).
- `inline-block-valign-001` (official + WPT, 2): the TEST side is fixed (inline-blocks now base on
  their last line box, lane T commits c84fcfb8/002a67c7); the reftest's REFERENCE is a
  `valign=bottom` cell whose content must bottom-align — the same §17.5.3 gap. Both pages render
  top-aligned in Lite, and the taller test paragraph lands its visible text one line off. From
  lane T.
- `vertical-align-baseline-003` (official + WPT, 2): the TEST side is fixed (same commits). The
  reftest's REFERENCE narrows its middle column to `col#middle { width: 80px }` and wraps the
  cell text into six lines; Lite's table layout gives the column its full content width and
  renders one unwrapped line (§17.5.2.1 auto-layout column hints). From lane T.
- `table-height-algorithm-013/014` (from the 6E→6.J hand-in): the engine geometry is right; the
  selftest judge measures TEXT INK tops, whose offset below a box top scales with the default
  font's ascent. A metrics-aware judge (lane J) or an applicability ruling is the fix; the
  default font itself cannot change before `font-matching-rule-009` is ruled on. From lane T.

- `direction-applies-to-013`, `direction-applies-to-014`, `bidi-table-001`,
  `bidi-border-collapse-001..004` (official + WPT): RTL table column order in `TableEngine`
  (`BuildGrid`/`CellX` and border-collapse conflict winner, §17.2/§17.6.2.1), alongside
  `border-conflict-element-029` (from Bd).
- `unicode-bidi-applies-to-015` (official + WPT): `display: table-caption` with `direction: rtl;
  unicode-bidi: bidi-override` in an empty-cell table (`TableEngine` caption sizing/alignment) (from Bd).

- `blocks-025` (official html4 + WPT, from F): `height: 20%` on the child of an auto-height table
  cell resolves to 16px instead of `auto`→0. `TableEngine` lays the cell out twice and passes the
  content-derived `finalH` as the percentage basis on the second pass; §10.5 computes a percentage
  height against an auto height to `auto`. Pass `finalH` only when the cell has a specified height.
- `margin-collapse-134` (official html4 + WPT, from F): only the SECOND table row's control cell
  differs (~2340 px) although its content is identical to row 1's matching cell — row/cell
  placement, not the margin-collapse model.
- `margin-bottom-applies-to-012/-013/-014/-015`, `margin-right-applies-to-015`,
  `max-width-applies-to-007/-014/-015`, `min-width-applies-to-007/-015`,
  `padding-top-applies-to-015`, `padding-right-applies-to-015`, `padding-left-applies-to-010`,
  `clear-applies-to-015`, `float-applies-to-005/-006/-015`, `floats-wrap-bfc-006` (official + WPT,
  from F/6C/6B): §8.3/§8.4 applicability (margin/padding do not apply to table-internal boxes),
  table-caption padding, and anonymous table-wrapper sizing around floats. The 6C and 6B hand-offs
  carry the full diagnoses; routed here by the splitter's table stems.

- `css/CSS2/abspos/abspos-containing-block-initial-004c.xht`, `-004d`, `-005b`, `-005d` and their official twins (8): the root is `position: absolute|fixed; width: 100px; height: 100px; border: 10px solid black; display: table`. The anonymous boxes the table wrapper generates around its non-table child carry the root's border — `HTML` (abs, table) content [110,110..210,190] 100x80 → `#anon-row` b(10,10,10,10) → `#anon-cell` b(10,10,10,10) → `BODY` — and paint it: 8200 black pixels against the reference's 4400, and the root's content height is 80 instead of 100. §9.2.1 / §17.2.1: an anonymous box takes the initial value of every non-inherited property (no border, no padding). The positioning itself is right (004a/b and 005a/c pass without `display: table`). (from lane P)
- `css/CSS2/box-display/root-box-002.xht` and its official twin (on P.txt): the root is `display: table; border-top: 1em solid red; margin: 0 auto` with `head, body { display: table-row }`, `div, style[title] { display: table-cell }`, and an `html:before { display: table-caption; margin: 0 auto -1.2em; padding: .1em; min-height: 1em; background: white }`. The caption is meant to sit over the table's red top border (its negative bottom margin pulls the table up under it) and hide it; the engine paints the red border above the caption box — 2990 red pixels where the reference shows the caption's text on white. The four image cells (the yin-yang) already match. The four image cells come from `[title]` background images on `style` elements, so lane G's generated caption is involved too. (from lane P)
- `content-172` (WPT): table max-content of a pseudo child (lane G).
- `content-173` (WPT): the two cats are identical but the Test column measures 430px against the
  control's 215px -- the table's max-content measure of the generated box (lane G).
- `before-after-display-types-001` (official + WPT): every box now matches except the generated
  table pseudo's widest column (right edge 470 vs 472) (lane G).
- `before-after-table-parts-001` (official + WPT): the table-part pseudo boxes now reach the table
  engine; the remainder is row-group/column/header-footer placement (lane G).

- From lane V (batch 3), `border-*-applies-to-004` (16, official + WPT): verified actual render — the
  row's `border-left/right` is added at the INTERIOR cell boundary too. `ResolveCollapsedBorders`
  runs `rowBorders["left"]`/`["right"]` in the branches where a west/east cell exists; §17.6.2.1
  gives a row's edge only at the row's outer left/right. With the 3px row border on a zero-width
  cell pair the doubled contribution paints 6px where the reference has 3px
  (`border-left-applies-to-004` actual x=8..13 vs expected x=8..10).
- From lane V (batch 3), `outline-applies-to-016/017` (WPT): verified actual is blank; the replaced
  `<img>` with `display: table-column(-group)` produces no laid-out box, so nothing paints. The
  reference is a blue box.
- From lane V (batch 3), `background-position-applies-to-001a/002a` (WPT): the row group's box is
  110px wide (x=8..118) where the cells' area is x=10..116, i.e. it includes the outer
  border-spacing. The background image is positioned against the wider padding box and clipped to
  the cell area, so the 15px swatch paints 13px at x=103..115 against the reference's
  x=101..115. The row-group box should exclude the outer spacing.
- `border-spacing-083/084` (official + WPT): NOT a judge misread (the 6.M note is superseded — corrected with the fonts provisioned). `border-spacing: 7.5ex` resolves with CssUnits' unscoped 0.5em fallback (75px) while the marker div's `width: 7.5ex` resolves from Ahem's own x-height (0.8em → 120px), so the render is a 120px bar beside a 76px gap. `TableEngine` must resolve `border-spacing` under `CssUnits.ForFont(table)` (§4.3.2: ex is the font's x-height; the suite's Ahem reports 0.8). From J.
- `border-spacing-095.html` (WPT): a `colspan=3` cell with 20px gutters paints 140px wide instead of the expected 100px, so the green block is not the reference's 100px square. From J.
- `border-spacing-applies-to-015` (official + WPT): the second `display: table-caption` box (orange) paints nothing; only the blue caption renders. From J.
- `white-space-normal-004` (official + WPT): the cell's last row `X&nbsp; &nbsp; X<span></span>&nbsp;<span> X </span>&Eacute;XX&Eacute; <span> </span> &Eacute;XX&Eacute;` is 19em (380px) on one line, and `IntrinsicSizer.ContentMinMax` measures the cell at max 380, but `TableEngine.MeasureIntrinsic` sizes it at 320: its leaf-text branch splits and re-joins each text on white space, dropping a leaf's leading/trailing collapsible space (`' X '` -> `'X'`, `'&Eacute;XX&Eacute; '` -> `'&Eacute;XX&Eacute;'`, 3em lost) that is a real space inside the inline run. The column is 60px short and the last `&Eacute;XX&Eacute;` wraps onto a red line. The run loop needs each text's edge spaces as boundary spaces (like `pendingBoundarySpace`), or the cell can take `IntrinsicSizer.ContentMinMax`. From lane T (batch 5).
- `abspos-containing-block-initial-004c/d, 005b/d` (official + WPT): fixed on lane P in ed1e16f9 (batch 5) — the anonymous row/cell borders were already gone at the batch-5 base; the last cause was the §17.5.3 row stretch taking a generic `display: table` box's 'height' as border-box. `TableEngine.cs` now subtracts border and padding only for the HTML `TABLE` element (or `box-sizing: border-box`). No action needed; noted so the merge is expected. (from lane P)

- `table-anonymous-text-indent` (WPT): fixed on lane S batch 5 (`3e77ef9c`) - a script-set inherited property reaches the element children that do not declare it (§6.2.1), so the real `table-cell` child takes the 20px text-indent. From lane S (batch 5), for your list.
- `c42-ibx-pad-000` (official + WPT, bounced from F): the inline layout inside the left cell already renders pixel-identically to `css1test42a.png`, but `TableEngine.MeasureInlineIntrinsic` (`TableEngine.cs:1945`) computes `cMax = Math.Max(cMax, w)` instead of clamping `cMax` to a block child's explicit `width: 200px` (`div { width: 200px; margin: 0 0 0 10px }`), so the cell measures the unwrapped single-line text (~580px) instead of 210px and pushes the control column off-screen. Render: `--render css/CSS2/css1/c42-ibx-pad-000.xht x`. (from T, batch 6)
- `line-height-123` (WPT): `--geom` shows the `<td>` already gets the correct inline line height (`offsetH = 17.44` = 15px orange `<img>` + 2.44px lime strut descent), but `offsetW = 0`: `TableEngine.MeasureInlineIntrinsic` measures `<td><img/></td>` as 0px wide (ignoring the replaced image's 15px intrinsic width), so the `<td>`'s `background: lime` paints a 0px-wide strip and no green line appears below the image. Render: `--render css/CSS2/linebox/line-height-123.xht x`. (from T, batch 6)

- `margin-collapse-clear-001/002/003/007/008/009` (official + WPT, on P.txt): the TEST renders are right; the table REFERENCES (`margin-collapse-clear-002-ref`, `-003-ref`) render 1px off. Each reference puts the marker bars in an unbordered first cell beside a second cell with a `thin` (1px) border, so the row is 152px and the first cell's 150px content has 2px of slack. The HTML UA sheet has `thead, tbody, tfoot, tr { vertical-align: middle }` and `td, th { vertical-align: inherit }` (CSS 2.1 Appendix D has the same for the row groups), so browsers centre that content 1px down, level with the bordered cell's boxes. Lite's UA sheet (`Parser.cs`) sets no 'vertical-align' on the table parts, so the cell aligns at 'baseline' and its content sits at the row top. Checked: a copy of each reference with `td { vertical-align: middle }` matches all six tests pixel for pixel. The fix is the UA rows (the UA sheet is `Parser.cs`, a parser change, so every lane's pass list), with a check of what middle-by-default does to the table cases. Lane F's batch-4/5 reading (abs-pos bars painted 1px low) was wrong: the bars and boxes paint at the same y in the test. (from P, batch 6)

- **Ruling 22 outcome (batch 7, lane TbG, for the integrator): backed out in `bfa7ff97`.** Official `border-collapse-offset-001` passed with the rule (table 44 = reference 44). But the rule cost 42 pass-list cases, all in both suites: `border-applies-to-001..007`, `border-color-applies-to-001..007`, `border-width-applies-to-001..006` and `blocks-025`. It also cost WPT offset-001. Narrowing the rule to the cell's own borders kept 001..006, but not the two 007s (a collapsed 1in x 1in cell with its own medium border; the reference is a square) or `blocks-025` (its reference rows carry 8px own cell borders). Adding the half-borders to the width as well breaks offset-001's 100px width. The pair's arithmetic: the test table is 40px without the rule (30 content + 2 padding + 4 + 4 of half-borders). Official 001's reference needs +4 (td height 34 with the default 1px padding: 44). Official 002's needs +2 (cellpadding 0, height 34: 42). Both WPT references need 0: 001 has height 30 (40), and 002 has height 32 with cellpadding 0 (40). So the official pair contradicts itself, and the WPT pair agrees with the border-*-applies-to squares. **Proposal:** record official 001 and 002 as defective, superseded by their WPT twins. Both WPT twins pass now; official 001/002 fail.
- **Ruling 18 outcome (batch 7, lane TbG, for the integrator): applied to `counter(…, square)` only** (`d17cf345` + `4d13c3ff`). `content-counter-004` ×2 pass. 'disc' and 'circle' stay font glyphs, because their references are the literal U+2022/U+25E6 (`content-006/007`, `content-counter-002/003`); applying the figure to them lost those cases.

## Edits outside owned files

- `Lite/Layout/BoxEngine.Inline.cs` (commit `d32b5ac2`): the inline-table sizing call passes the
  containing block width to `MeasureTableWidth` — §10.2/§17.4, one line at the inline-table branch.
- `Lite.Tests/TableSizingTests.cs` (commits `d32b5ac2`, `dafe8c70`, `8a226224`, `c73d7f4f`): the
  focused unit tests for each fix, per README rule 3.
- `Lite/Extensions/DrawCommandExtensions.cs` (commit `c73d7f4f`): `GetBorderSideWidth` honours
  UNMARKED StyleOverrides keys (inline style mutations; the cascade/hint stamps stay excluded) —
  §6.4.3/§8.5.1, ~20 lines at the top of the method. Lane V's pass list ran green with it.
- (batch 4) `Lite/Layout/BoxEngine.Block.cs` (lane F, commit `2b520827`): one `else if` floors an
  explicit-width `display: table` at `TableEngine.MinimumContentWidth` (§17.5.2.1/§17.5.2.2).
- (batch 4) `Lite/Extensions/DrawCommandExtensions.cs` (lane V, commit `f08af002`): `GetBorderSideWidth`
  accepts a zero override (`>= 0` instead of `> 0`), so anonymous table boxes' stamped 0 wins (§17.2.1).
- (batch 4) `Lite/Layout/IntrinsicSizer.cs` (lane T, commit `784ed889`): a `BoxPadding` helper drops a
  collapsing-model table's padding from the intrinsic widths (§17.6.2).
- (batch 6) `Lite/Layout/IntrinsicSizer.cs` (lane T, commit `7572c624`): `TableMinMax` floors a table's
  intrinsic widths at its widest caption's minimum (`TableEngine.CaptionContentFloor`) (§17.4).
- (batch 6) `Lite/Scripting/Dom/JsStyle.cs` (unowned, commit `3fa87d6a`): `Get` falls back to the `style`
  attribute's declaration when the override channel has no value (CSSOM §6.6.1); unit in `CssomViewTests.cs`.
- (batch 6) `docs/css21-phase6/S-cascade.md`: one "Handed in" line (UA `vertical-align: middle` rows).

- (batch 7) `Lite/Layout/TextMeasure.cs` (lane T, commit `af5a81d1`): `WrapCollapsed` allows 0.001px of float noise at the line width (a `WrapSlack` constant, two comparisons).
- (batch 7) `Lite/Drawer.Borders.cs` (lane V, commit `120917fd`): in the collapsed-cell branch, a vertical side stops inside a wider top/bottom band (§17.6.2.1 junctions).
- (batch 7) `Lite/Layout/BoxEngine.Block.cs` (lanes F/FP, commit `9f25cd1f`): `TableEngine.LayoutTable` gets the percentage height basis (§10.5), one argument.
- (batch 7) `Lite/Drawer.cs` (shared painting, commit `d17cf345`): `TryPaintCounterBullet` is tried before `DrawWrappedText`, at two call sites (ruling 18).
- (batch 7) `docs/css21-phase6/S-cascade.md`, `G-generated.md`: one "Handed in" line and a cross-link section.
- (batch 7) `Lite/Layout/BoxEngine.Inline.cs` + `TextMeasure.cs` (lane T, commit `98f9e154`): the three inline fit checks allow `TextMeasure.WrapSlack`, which is now internal.
- (batch 7) `Lite/Drawer.cs` (shared painting, commit `c1eb0187`): §17.6.1, rows, row groups and columns paint no border in the separated model (an `ignoreTableLayerBorders` flag beside the collapsed-model one).

## Progress

### Batch 3 (2 commits so far)

- **`c0b8e804` — table width percentages can resolve against the containing block
  (§10.2/§17.4)**: `MeasureTableWidth` gains a `containingBlockW` parameter (default NaN = the old
  base) and border-box handling for explicit widths on the HTML TABLE element / `box-sizing:
  border-box` (matching BoxEngine.Block's "the tag, not the display, decides"). Behavior-neutral
  for the existing callers. Units 792/792.
- **`d32b5ac2` — inline-table percentage widths resolve against the containing block
  (§10.2/§17.4)**: the inline path sized `width: 100%` against the space left after the table's
  own border/padding, so a bordered inline-table's border box was exactly 100% where its
  display:table twin overflows by the border. **Moved: `text-align-applies-to-007` (official +
  WPT)** — the judge case that blocked lane J; handed in to J-judges.md. The 12 passing siblings
  (`…-006/008/009/010/011/014`) are display:table and untouched (T-pass green). -012/013/015 still
  fail with the 6.M-diagnosed ink-at-body-edge render: the engine ink sits at the body content
  edges (8/792) and the judge compares viewport edges (0/800) — judge-side, lane J's container
  read now unblocked. Unit `InlineTablePercentWidth_ResolvesAgainstTheContainingBlock` added.

Environment note: this worktree shipped without the gitignored `Lite.Conformance/vendor`
checkouts (wpt/test262/acid/html5lib), which made the curated gates 404 and 24 unit tests fail on
missing data; copied them from the main checkout's vendor (not committed; gitignored). After the
copy: units 792/792, css21 gate 51 + 1 expected-fail, wpt gate 86 + 2, Tb lane list 92/92 still
failing (no queue case is in scope of these two commits), Tb-pass 1788/1788, canary 963/963,
T-pass 1982/1982 (lane T's list, its BoxEngine.Inline.cs touched).

Queue triage is next: the §8.3 margin-on-table-internal parked finding lists cases that no lane
currently holds as failing (all `margin-applies-to-*` table variants pass); the live queue's
clusters are border-collapse-dynamic (9), border-conflict-element (9), collapsing/separated border
models (10), fixed-table-layout-025..031 (5), caption vs table box (4), row-visibility (6),
anonymous-table-box/anonymous-objects/text-indent (6), and singles.

- **`dafe8c70` — a table cell's painted box clamps to its column area (§17.5.2.1)**: a fixed-layout
  table can hand an auto column 0 width while the cell keeps 25px/50px of padding; the cell's
  content box then fell wholly outside the column and the derived border box painted the padding
  across the neighbouring columns. CommitPlacements now shrinks the stored horizontal
  padding/border edges to the column area (content layout, vertical alignment and collapsed-border
  resolution keep the real edges). **Moved: fixed-table-layout-025/028/029/030/031** (css/CSS2).
  Unit `FixedLayoutCell_ClampsToItsColumnArea`.
- **`8a226224` — a collapsed row's left/right borders stay on the row's outer edges
  (§17.6.2.1)**: the resolution let a row's left/right borders join every interior vertical edge
  between its own cells; a row box spans the full table width, so those borders adjoin only the
  first/last cell's edges. Interior verticals now conflict only the two cells plus column edges.
  **Moved: border-collapse-dynamic-row-001/003** (official + WPT each). The row-001 render matches
  its reference 0-diff at 600x500 — note the reference paints crossings in plain DOM order (the
  green cell verticals cross over the yellow 11px row bands), so any width-ordered deferred
  repaint of collapsed segments would be wrong; the immediate per-cell painter is the oracle.
  Unit `CollapsedRowBorder_StaysOnTheRowsOuterEdges`.

Checks after each commit: units 793/793 then 794/794; css21 gate 51 + 1 expected-fail; wpt gate
86 + 2; Tb lane list 87 then 83 failing; Tb-pass 1788/1788 both times; canary 963/963 both times.

Still failing in the border-collapse-dynamic family: cell-003, colgroup-002, column-002, row-002,
rowgroup-002, table-002 (both corpora) and border-collapse-offset-001/002 (official) — the same
family's remaining dynamic-change paths, not yet diagnosed.

- **`c73d7f4f` — an inline border-width mutation reaches the border-width reads (§6.4.3/§8.5.1)**:
  `GetBorderSideWidth` ignored all StyleOverrides (Acid2's shared-style boxes), so scripted
  `borderWidth` mutations never reached the collapsed-border resolution or the cell geometry.
  Honours only UNMARKED keys (the cascade/hint stamps stay excluded; JsStyle.Set clears the
  marking). **Moved: border-collapse-dynamic-row-002, -rowgroup-002, -colgroup-002, -column-002,
  -table-002, -cell-003** (official + WPT each) — the whole dynamic-width family. row-002 matches
  its reference 0-diff. Unit `InlineBorderWidthMutation_ReachesTheCollapsedGeometry`.

Checks: units 795/795; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2; Tb lane list **71 failing
/ 21 passing**; Tb-pass 1788/1788; canary 963/963; V-pass 3769/3769.

Still failing in the family: `border-collapse-offset-001/002` (official) and
`border-collapse-006`, `border-collapse-visibility-collapse-001/002` (WPT) — not yet diagnosed.
Debugging note for the next session: the reference renders crossings in plain DOM order (the
per-cell immediate painter is the oracle); a width-ordered deferred repaint of collapsed segments
was tried and REVERTED — it contradicts border-collapse-dynamic-row-001's reference.

- **`13b85e7f` — a table caption spans the table's border box (§17.4)**: the caption box is the
  table box's sibling in the wrapper; LayoutTable placed it at the table's CONTENT origin and
  width, inside the collapsed frame's half-borders (border-collapse-offset-002's caption sat 2px
  low and 4px narrow). Top and bottom captions move; the rows' start is unchanged. No queue case
  moved (caption-vs-table-box-001/002 fail for other causes) — offset-002's caption pixels now
  match. Unit `CaptionBox_SpansTheTablesBorderBox`. Units 796/796; gates 51/1 + 86/2; Tb-pass
  1788/1788; canary 963/963; lane list unchanged (71 failing / 21 passing).

**Parked with a full diagnosis — the collapsed explicit-height rule (§17.5.3 leaves it
undefined; the two corpora disagree).** With the rule "a collapsed cell's specified height also
covers its half-borders" (content = specified + vertical halfs), `border-collapse-offset-001`
official renders 0-diff against its maintained reference (which uses height:34px for the 30px
collapsed cell — the CSS WG corrected the ref). But the WPT checkout's
`border-collapse-offset-001-ref.xht` is the stale mozilla original (height:30px), whose pair only
matches under the OLD rule, so the WPT twin `css/CSS2/tables/border-collapse-offset-001.xht`
(presently passing) would flip to fail — a pass-list loss blocks the commit, so the rule is NOT
in the tree. offset-002 adds a second wrinkle: its expected render's row is 2px shorter than
offset-001's identical cell (42 vs 44 with a caption), which no single rule produces. Handed to J
as a stale-ref/exclusion candidate.

- **`e7887fca` — a row-group border tie at a shared edge favours the topmost group
  (§17.6.2.1)**: the resolution passed the own group's top border to Dominant before the north
  group's bottom border, so an exact tie between two adjacent tbodies let the LOWER group win —
  border-conflict-element-021's red border-tops painted over the first group's black
  border-bottom. Candidate order swapped. **Moved: border-conflict-element-021 (official + WPT)**.
  Unit `CollapsedRowGroupTie_TopmostGroupWins`. Units 797/797; gates 51/1 + 86/2; Tb lane list
  **69 failing / 23 passing**; Tb-pass 1788/1788; canary 963/963.

- **`a9dae614` — a caption clears the table's padding as well as its border (§17.4)**: 13b85e7f
  subtracted only the border because the block path hands LayoutTable the table's CONTENT origin;
  a separated table's 1em padding still sat between the caption and its true border-box origin
  (caption-vs-table-box-001's caption 16px low/offset). Bottom captions too. **Moved:
  caption-vs-table-box-001/002 (official + WPT each)**. Unit extended with the padded case.
  Units 797/797; gates 51/1 + 86/2; Tb lane list **65 failing / 27 passing**; Tb-pass 1788/1788;
  canary 963/963.

- **`b0bbb953` — a cell spanning a collapsed row clips the collapsed slice (§17.5.1)**: the
  dynamic-effects rule covers rows as well as columns; only the column clip existed. The collapsed
  row's slice painted in full — row-visibility-003's spanning cell wrapped its two Ahem glyphs and
  the red 'F' painted as a solid 128px block below the green square. LayoutTable records the
  VISIBLE rows' y-intervals on spanning cells; the painter intersects with them (new
  `CollapsedRowClip` on LayoutNode; Drawer.cs + LayoutNode.cs edits under "Edits outside owned
  files"). **Moved: row-visibility-003 (official + WPT)**. Unit
  `CollapsedRowSpanningCell_ClipsTheCollapsedSlice`. Units 798/798; gates 51/1 + 86/2; Tb lane list
  **63 failing / 29 passing**; Tb-pass 1788/1788; canary 963/963.

Hand-offs and verdicts from the remaining self-describing fails (verified, not engine bugs):
- `column-horizontal-alignment-003/005` → J: the engine centers dead-exact (paint at
  13+(120−70.2)/2=37.9; judge reads a ~720px container walk — the 6.M AlignCenter family).
- `table-height-algorithm-013/014`, `table-anonymous-block-015`, `table-columns-example-003`,
  `table-visual-layout-012` — the runner's own detail already says "Stated pass condition holds":
  engine geometry matches the assert, the judge misreads (ink tops / shape counts). These are
  J-side verdict routes (the 6.E archive already handed 013/014 to 6.J for the ink-top metric).
- `table-valign-001` → F: float placement (four floated tables stack vertically; the container's
  shrink-to-fit under-measures the float run — table widths themselves measure correctly).
- `row-visibility-001/002` official twins fail "No reference path passed" while the WPT twins
  carry the same render through the judge — reference-resolution, not engine (the WPT twins'
  16384-red judge detail also cleared with b0bbb953's clip).

Remaining in the border-conflict cluster: 029/038 (rtl column-group order — the notes file
requires coordinating with lane Bd before touching BuildGrid/CellX, so they wait), 002 (630 red),
001d (reftest resolution) and example-001 (798 red).

Border-conflict cluster triage (after `e7887fca`, 6 cases in the queue):
- **029/038 → handed to Bd** (rtl column order in BuildGrid/CellX; 029 was already Bd's parked
  item). Once the grid mirrors, the resolution's column-edge tie order already reads
  `direction`, so no further engine change should be needed on the Tb side.
- **002 → handed to Bd** (same rtl mirroring: the red right borders must lose every tie under
  "furthest to the top right"; the cell-tie order itself is already ltr-correct and the rtl
  column-edge branches exist).
- **example-001 → handed to J** (the judge's red-scan fails a page whose reference figure itself
  contains red: 1px red borders tie against each other on plain interior edges and legitimately
  survive; the engine's winners match the spec figure on every inspected edge).
- **001d parked here**: the test's expected grid draws every edge band at FULL 20px width (60px
  cells), while CSS 2.1's collapse geometry halves shared borders (§17.6.2) — the engine's
  half-model is confirmed by the Gecko-authored border-collapse-dynamic-row-001 reference
  (0-diff, commit `8a226224`). The 001d page is a Mozilla-era pattern test (Ahem + swatch imgs +
  two grids that must be identical: the collapsed grid and a separated grid — under half-border
  geometry the two grids CANNOT be pixel-identical in the first place, so the page predates the
  half-border clarification). Proposal candidate for J: exclusion or reviewed defect.

### Batch 4 (wave 2, base `e470f447`)

Queue `Tb.txt`: 51 failing (17 official, 34 WPT).

- **The bordered-table width: no engine change, by evidence.** The batch-4 opener asked for a
  bordered `display: table; width: 100%` to stop overflowing its container. It must overflow:
  CSS 2.1 §10.2 makes 'width' the content width, §17.4 puts it on the table box, and only the HTML
  `<table>` element is border-box (UA sheet). Same page, 784px container, `border: solid` (3px):
  Chromium 156 offsetWidth `display: table` 790, `inline-table` 790, `<table>` 784; Lite `--geom`
  790 / 790 / 784. The `text-align-applies-to-006/008/009/010/011/014` render (text to x=795,
  border box to 798) is the conforming one, so a border-box change would make Lite wrong and
  diverge from browsers. Handed to J (`J-judges.md`, "Handed in"): read the edge of the box the
  page names (the table's, the caption's or the cell's own content edge), not the body's.
- **`421434d3` — only the first header/footer group moves to the table's edge (§17.2)**: "If a table
  contains multiple elements with 'display: table-header-group', only the first is rendered as a
  header; the others are treated as if they had 'display: table-row-group'" (the same for footer
  groups). `CollectRows` moved every header group to the top and every footer group to the bottom.
  **Moved: table-header-group-005, table-footer-group-005 (official + WPT each, 4).** Unit
  `OnlyTheFirstHeaderAndFooterGroup_MoveToTheEdges`. Checks: units 887/887; css21 gate 51 + 1
  expected-fail; wpt gate 86 + 2; Tb lane list 4/51 pass (47 failing); Tb-pass 1826/1826; canary
  963/963; Tb-route 222 (218 manual-pending + 4 unsupported, no fail).
- **`85b1eb79` — a table is never narrower than its columns or its caption (§17.5.2.1/§17.5.2.2,
  CSS Tables 3 CAPMIN)**: `MeasureTableWidth` returned a specified width as-is and ignored
  captions. New `TableEngine.MinimumContentWidth` (fixed layout: the fixed column widths + spacing;
  auto layout: the columns' minimum + spacing; either way at least the widest caption's minimum,
  less the table's own border/padding) floors the explicit-width path (inline-tables), and the
  caption floor joins the shrink-to-fit path. **Moved: anonymous-table-box-width-001 (WPT);
  unicode-bidi-applies-to-015 (official + WPT, lane Bd's list).** Unit
  `TableWidth_NeverBelowItsCaptionOrColumns`.
- **`2b520827` — a block-level table's specified width yields to its columns (§17.5.2.1/§17.5.2.2)**:
  one `else if` in `BoxEngine.Block.cs` (lane F's file, listed under "Edits outside owned files")
  floors an explicit-width `display: table` box at `TableEngine.MinimumContentWidth`.
  **Moved: separated-border-model-004c/004d (WPT), table-columns-example-003 (official + WPT).**
  Unit `FixedTableWidth_GrowsToItsColumnsPlusSpacing`.
- **`8de86d99` — under rtl a collapsed cell tie goes to the right-hand cell (§17.6.2.1 rule 4)**:
  the cell-vs-cell tie always kept the west cell's border; under `direction: rtl` "the one further
  to the right" wins (the column-edge ties were already rtl-aware; lane Bd's rtl column order
  `acbfcf9a` supplies the mirrored grid). **Moved: border-conflict-element-002 (WPT).** Unit
  `CollapsedCellTie_UnderRtl_TheRightCellWins`.
- **`d91d8e9c` — a `visibility: collapse` row gives up its space (§17.5.5)**: the row kept its full
  height. After sizing (spanning cells and a specified table height still see it, as in Chromium),
  a collapsed row drops to zero height together with the border-spacing before it; a spanning
  cell's height is now read from the row positions, and `hidden` rows keep their space (the
  b0bbb953 slice clip now applies to `collapse` rows only, as §17.5.1 says). Chromium geometry
  checked in the browser pane: rows 50 / collapsed / 50 with 10px spacing sit at 10, 60 (0 tall),
  70. **Moved: row-visibility-001/002 (official + WPT, 4).** Unit
  `CollapsedRow_GivesUpItsHeightAndSpacing`.
- **`721ae992` — anonymous table boxes inherit the parent's override channel (§17.2.1)**: the
  anonymous table/row/cell shared the parent's style object but not its `StyleOverrides`, so a
  script's `table.style.textIndent = '20px'` never reached the anonymous cell. No queue case moves
  alone: `table-anonymous-text-indent`'s anonymous cell now indents, but its real `First cell`
  element still misses the scripted inherited value (handed to lane S). Unit
  `AnonymousCell_InheritsTheTablesScriptedStyle`.
- **`f16802b2` — a misparented caption joins the anonymous table (§17.2.1 3.2)**: only rows, groups
  and cells joined the run wrapped in an anonymous table, so a `table-caption` beside a
  misparented `table-cell` laid out as a block after it. A caption now joins a run that holds (or
  is followed by) an internal table box; a lone caption is left as it was. Moves
  `caption-position-001` (WPT) together with the next commit.
  Unit `MisparentedCaption_JoinsTheAnonymousTable`.
- **`f08af002` — a zero border-width override is honoured (§17.2.1, §8.5.1)**: my batch-3
  `c73d7f4f` honoured unmarked `border-*-width` overrides only when > 0, so the anonymous table
  boxes' stamped `0` fell through to the bordered parent's shared style and painted its border
  around the anonymous row (and a scripted `borderWidth = '0'` was ignored the same way). One
  comparison in `DrawCommandExtensions.cs` (lane V's file). **Moved: inline-table-zorder-005
  (official + WPT), table-anonymous-objects-213 (WPT), caption-position-001 (WPT, with the
  previous commit).** Unit `AnonymousTableBoxes_DoNotPaintTheParentsBorder`.
- **`784ed889` — shrink-to-fit ignores a collapsed table's padding (§17.6.2)**: "in this model, a
  table does not have padding" — layout already ignored it, but `IntrinsicSizer` added it back, so
  a float around a 100px collapsed table with 100px padding measured 300px (200px with
  `box-sizing: border-box`). A `BoxPadding` helper in `IntrinsicSizer.cs` (lane T's file).
  **Moved: collapsing-border-model-013/014 (WPT).** Unit `CollapsedTablePadding_IsIgnoredByShrinkToFit`.
- **`be47bedb` — a baseline-shifted cell grows the last row only when its content overflows
  (§17.5.3)**: the fit test used the committed content box, which is already stretched to the row,
  so every baseline shift in the last row grew the table by the shift. It now uses the cell's
  natural (pass-1) content height. **Moved: collapsing-border-model-010b (WPT).** Unit
  `BaselineShiftedCell_DoesNotGrowTheLastRow`.

**Batch 4 wave 2 checks on the final commit (`be47bedb`)**: units 896/896; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2; Tb lane list **21/51 pass** (6/17 official, 15/34 WPT; 30 failing); every lane's pass list plus the canary, run as one union list (Bd, F, G, J, P, S, T, Tb, V, canary: 16,140 cases) **16,140/16,140**; every lane's route list (1,146 cases) **no fail** (1,100 manual-pending, 44 unsupported, and `html-attribute-015` official + WPT now pass). Off-list: `unicode-bidi-applies-to-015` (official + WPT, Bd.txt) passes.

The series was verified as a stack: the nine commits after `421434d3` were developed together,
each intermediate commit builds (`Lite.Tests`, net8.0), and the readings above are on the final
commit. Bisect by commit if the integrator's baseline names a loss.

Still failing on `Tb.txt` (30 of 51), with causes:
- **Judge side (J):** `collapsing-table-borders-008/010` ×4 (the `cell-border` check ignores its
  `Edge: top`; handed in to J), `column-horizontal-alignment-003/005` ×4 (centred exactly; the judge
  walks the wrong container), `table-anonymous-block-015` ×2 ("stated pass condition holds"),
  `border-conflict-example-001` ×2 (red legitimately survives in the spec's own figure) — as in
  batch 3.
- **Parked, needs a ruling:** `border-collapse-offset-001/002` (official) and `-002` (WPT) — the
  collapsed explicit-height rule (the two corpora's refs disagree); `border-conflict-element-001d`
  (pattern test that predates half-border geometry).
- **Collapsed columns (§17.5.5), not done:** `column-visibility-004`,
  `border-collapse-visibility-collapse-001/002`. A collapsed column must give up its width (and the
  spanning cell's content shifts left past the removed slice); the table width is fixed before
  `LayoutTable`, so this needs the measure path to know about collapsed columns. Next batch.
- **`border-collapse-006`:** §17.6.2 column widths must hold the widest half-border of every row
  at each grid line (150/2 in row 1, 100/2 in row 2); the engine sizes per cell. Not started.
- **`table-anonymous-objects-211`:** replaced `<img>` boxes with `display: table-cell` must act as
  inline content (CSS Display 3: a layout-internal display on a replaced element behaves as
  `inline`); the same gap makes `outline-applies-to-016/017` (lane V's list) paint nothing. A
  `GetDisplay` change (shared, lane V's file); not attempted.
- **`table-anonymous-text-indent`:** the anonymous cell now inherits the script's indent
  (`721ae992`); the real `First cell` element does not — handed to S.
- **`table-anonymous-objects-008`** ×2: a `<tr style="display: inline">` toggled by script nine
  times renders differently from its static twin (416 red px). Not diagnosed.
- **`basic-css-table-001`** ×2: the judge sees 2 shapes; render not inspected this batch.
- **`table-vertical-align-baseline-009`:** an inline-table of two `table-row` spans beside an
  abs-pos X; not diagnosed.
- **Not tables:** `c5525-fltwidth-003` ×2 (float width, lane F) and
  `table-sizing-with-adjacent-floats` (a table beside two stacked right floats must avoid both —
  §9.5 BFC placement, lane F).

### Batch 5 (wave 2, base `aee34c3c`)

Queue `Tb.txt`: 33 failing (10 official, 23 WPT), plus `white-space-normal-004` (handed in by T).

- `b188d966` (§4.3.2): `border-spacing` resolves `ex` under the table's own font. **Moved: border-spacing-083/084 (official + WPT).**
- `349def08` (§17.5.2.2): a spanning cell's width covers the gutters between its columns. **Moved: border-spacing-095.**
- `186a7f11` (§17.4): every caption is laid out, stacked in document order. **Moved: border-spacing-applies-to-015 (official + WPT).**
- `6713beed` (§17.5.1/§17.6.1): separated rows and row groups span the cell grid, not the outer spacing. **Moved: background-position-applies-to-001a/002a.**
- `2f60879b` (outside, `DrawCommandExtensions.cs`) + `61dce262`: a replaced `table-column(-group)` is used as `inline` (CSS Display 3 §2.4). **Moved: outline-applies-to-016/017.** The wider mapping (every table-internal keyword) passed `table-anonymous-objects-211` but lost `table-cell-002` (official + WPT), so it was narrowed; the 211/002 conflict is handed to J.
- `8cca7042` (§16.6.1): a cell's max-content keeps the spaces at inline edges. `ef54e03b` (outside, `BoxEngine.Inline.cs`, lane T): a leading space after a collapsible space cannot force a wrap. **Moved together: white-space-normal-004 (official + WPT).**
- `cdb5a4fa` (outside, `IntrinsicSizer.cs`, lane T; §16.6.1): a boundary space in a shrink-to-fit max-content keeps the font of its own box, not the next atom's. **Moved: table-vertical-align-baseline-009.** Checks on it: units 937/937; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2; lane list **12/33**; every lane's pass list + canary **16,258/16,258**; every route list (1,149) no fail.

Checks on `ef54e03b`: units 936/936; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2; lane list **11/33 pass** + white-space-normal-004 ×2; each commit builds alone (net8.0, prebuilt QuickJs bridge). Every lane's pass list + canary (16,258) on the pre-narrowing tree: 16,256 pass, lost only `table-cell-002` ×2, which the narrowing restores (re-checked on the lane list run). On the final tree (`ef54e03b`): every lane's pass list + canary **16,258/16,258** (8,296 official + 7,962 WPT); every route list (1,149) **no fail** (1,105 manual-pending, 44 unsupported). Losses: 0.

Still failing (21): judge side `border-conflict-example-001` ×2, `table-anonymous-block-015` ×2, `basic-css-table-001` ×2 (render right: the bar-grid judge reads the touching cells as one shape, handed to J); parked rulings `border-collapse-offset-001/002`, `border-conflict-element-001d`; collapsed columns `column-visibility-004`, `border-collapse-visibility-collapse-001/002`; `border-collapse-006`; `table-anonymous-objects-211` (J, conflicts with table-cell-002); `table-anonymous-text-indent` (S); `table-anonymous-objects-008` ×2 (not diagnosed); `table-sizing-with-adjacent-floats` (reference shrinks the table below its §17.5.2.2 minimum, handed to J); `c5525-fltwidth-003` ×2 (the `float: right` paragraph is placed left, handed to F).

### Batch 6 (wave 2, base `a717a79d`)

Queue `Tb.txt`: 42 failing (19 official, 23 WPT), plus the hand-ins `line-height-123`, `c42-ibx-pad-000`, `margin-collapse-clear-001/002/003/007/008/009`, `replaced-intrinsic-003`.

- `091aaf10` (§10.3.2, §17.5.2.2): a cell's intrinsic width counts its replaced children (an `<img>` and a generated `content: url()` image) at their used width, and a fixed-`width` non-replaced child at exactly that width, through `IntrinsicSizer.ContentMinMax`; a nested table's width stays a floor. **Moved: line-height-123 (hand-in from T).** c42-ibx-pad-000's cells are now 210px each (were 580px + off-screen); what remains is the UA `vertical-align: middle` below. The first version skipped `#pseudo-image` and lost `before-after-display-types-001` (canary) until the generated image counted too.
- `4e4f77b8` (§10.4; CSS Tables 3 §3.10 for cells): min/max-width bound a caption's width, a cell's specified width (max, then min) and its intrinsic widths, and an inline-table's specified width (content-box tables only). **Moved: max-width-applies-to-007/014/015, min-width-applies-to-007/015 (official + WPT, 10).**
- `8f166add` (§9.7, §17.2.1): a floated box is not a proper table child (its display computes to block), so a floated `table-column-group`/`table-caption` in a table gets an anonymous row and cell; a lone `table-caption` gets its anonymous table even with no row beside it (the table is the BFC beside a float; the caption's `clear` acts inside it). **Moved: float-applies-to-005/006/015, clear-applies-to-015 (official + WPT, 8).**
- `7572c624` (§17.4, outside: `IntrinsicSizer.cs`, lane T): shrink-to-fit floors a table at its widest caption's minimum (`TableEngine.CaptionContentFloor`, now internal). **Moved: margin-right-applies-to-015 (official + WPT).**
- `62a3dc24` (§10.5): an auto-height cell is no percentage basis for its content on the second layout pass; the cell height is one only when the cell, its row or the table specifies a height. **Moved: blocks-025 (official + WPT).**
- `d1cae20a` (§17.5.3): a cell with no line box has its baseline at its content bottom, so an inline-table of empty cells no longer falls back to its bottom margin edge (the strut descent grew the line 3.4px in `margin-collapse-134-ref`; the test side was right). **Moved: margin-collapse-134 (official + WPT).**
- `3fa87d6a` (CSSOM §6.6.1, outside: `Lite/Scripting/Dom/JsStyle.cs`, unowned): `element.style.X` falls back to the `style` attribute's declaration when the override channel has no value. `display` never enters that channel, so `style="display:none"` read back as "" and the test's `== 'none'` toggle inverted every step (nine toggles ended hidden). Diagnosed by reproducing the toggle at 1, 2 and 3 steps: the layout always showed the n−1 state. **Moved: table-anonymous-objects-008 (official + WPT).**

Checks: each commit builds alone (net8.0) and was checked before it was made (units, css21 gate, wpt gate, lane list, Tb-pass/canary/Tb-route, plus the pass list of each lane whose file it touched). On the final tree (`3fa87d6a`): units **1013/1013**; css21 gate 52 passed, 0 expected-fail; wpt gate 86 + 2; lane list **26/42** (was 0/42) + hand-in `line-height-123` ×2; every lane's pass list + canary as one union list **16,423/16,423** (Bd 307, F 3643, G 1864, J 400, P 1301, S 1216, T 2050, Tb 1860, V 3782, canary 963); every route list (1,152) **no fail** (1,108 manual-pending, 44 unsupported). Losses: 0.

Not done, handed on:
- **UA `vertical-align: middle` for table parts → lane S** (`S-cascade.md`, "Handed in"): `c42-ibx-pad-000` and the six `margin-collapse-clear` references need the HTML UA rows. Tried in `Parser.cs` and reverted: `vertical-align` is in `s_extraProps`, so the UA value lands in the override channel, blocks the `valign` hint and outranks an inline `style` declaration; and the first layout still aligned at baseline while a relayout centred. Both are cascade defects.
- `replaced-intrinsic-003`: the reference is now right (four 100x100 cells after `091aaf10`, checked with `--geom`); the test still fails on its first blocker, the SVG in an `<object>` (J's ruling).

Still failing on `Tb.txt` (16 of 42), with causes:
- **Judge side (J), unchanged:** `border-conflict-example-001` ×2 (red legitimately survives in the spec's figure), `table-anonymous-block-015` ×2 ("stated pass condition holds").
- **Parked, need a ruling:** `border-collapse-offset-001/002` (official) and `-002` (WPT): the collapsed explicit-height rule; `border-conflict-element-001d` (pre-half-border pattern test).
- **Collapsed columns (§17.5.5), not done:** `column-visibility-004`, `border-collapse-visibility-collapse-001/002`: the table width is fixed before `LayoutTable`, so the measure path must learn about collapsed columns.
- **`border-collapse-006`:** column widths must hold the widest half-border at each grid line; not started.
- **`floats-wrap-bfc-006`** ×2: a nested table (caption + 230px cell) beside 30 stacked shrinking floats inside a 300px table cell; BFC placement against the float staircase. Not diagnosed this batch.
- **`c5525-fltwidth-003`** ×2: float placement (the `float: right` paragraph sits left), lane F's area, as in batch 5.

### Batch 7 (lane TbG, wave 2, base `ff765717`)

Lanes Tb and G folded. Queue `TbG.txt`: 35 failing (13 official, 22 WPT). Branch `css21/b7-tbg`, worktree `C:\Repos\Lite\.claude\worktrees\b4-tb` (reused). The generated-content items are cross-linked from [G-generated.md](G-generated.md). The ruling outcomes (22, 18) are under "Handed in" above.

Commits (each names its spec section; units in `TableSizingTests` / `GeneratedContentTests`):
- `aa930b97` (`TableEngine.cs`):
  - §17.5.3: 'middle'/'bottom' align the cell's natural content height, so a specified cell height floors the cell, not the content. A rowspan cell aligns over its whole span. The shift re-lays the content at the commit pass's own width and height basis. All baseline shifts are found before one re-commit, so a growth found at a later row no longer undoes the rows above it. **Moved:** `data-alignment-001/003`, `table-height-algorithm-016/017/018` ×2 (R1's hand-ins), `vertical-align-applies-to-007` ×2.
  - §17.2.1/§17.5: a rowspan ends with its row group. **Moved:** `table-visual-layout-016` ×2.
  - §10.5: a percentage table height resolves against a basis the caller passes (wired in `9f25cd1f`).
  - Also the ruling-22 half-border height, backed out in `bfa7ff97` (below).
- `af5a81d1` (outside: `TextMeasure.cs`, lane T): `WrapCollapsed` tolerates 0.001px of float noise. A column sized to the exact max-content width read back one ulp narrower through `SKRect`, and the painter wrapped the line that layout kept whole (`table-height-algorithm-017`).
- `120917fd` (outside: `Drawer.Borders.cs`, lane V): §17.6.2.1, a wider horizontal collapsed border wins the junction, so a thinner vertical edge stops at its band. **Moved:** `collapsing-table-borders-011..014` (R1's hand-ins).
- `9f25cd1f` (outside: `BoxEngine.Block.cs`, lanes F/FP): §10.5, the block path passes a table its percentage height basis. **Moved:** `table-anonymous-block-015` ×2.
- `d17cf345` + `4d13c3ff` (`Parser.GeneratedContent.cs`, the list-marker members of `Drawer.Text.cs`; outside: a two-line hook in `Drawer.cs`): ruling 18, a generated box whose whole content is one `counter(…, square)` paints the list marker's square figure instead of the font's U+25AA glyph, and logs the box's text in the paint log. **Moved:** `content-counter-004` ×2. The first version also took 'disc' and 'circle', and lost `content-006/007` and `content-counter-002/003` (both suites; their references are the literal U+2022/U+25E6 glyphs) and `content-008` ×2 (the paint-log judge saw no text). `4d13c3ff` restores all of them.
- `bfa7ff97` (`TableEngine.cs`): backs out ruling 22 (see "Handed in"). The rule cost 42 cases, all in both suites: `border-applies-to-001..007`, `border-color-applies-to-001..007`, `border-width-applies-to-001..006` and `blocks-025`. It also cost WPT `border-collapse-offset-001`. Counting only the cell's own borders kept 001..006, but not the two 007s or `blocks-025`.
- `f43dffd4` (§17.5.2.2): a column element's 'width' is the column's preferred width as well as its minimum (CSS Tables 3 §3.9.3), in automatic layout and in shrink-to-fit. **Moved:** `vertical-align-baseline-003` ×2.
- `853ebdf0` (§16.6): in a cell's intrinsic width, an inline box with preserved newlines reports its first and last line widths. Only those lines join their neighbours' line boxes, so its widest line is no longer added to theirs. **Moved:** `content-173`.
- Resumed session, three commits for `before-after-table-parts-001`, which moved both copies:
  - `98f9e154` (outside: `BoxEngine.Inline.cs` and `TextMeasure.cs`, lane T): the inline line breaker's three fit checks allow `TextMeasure.WrapSlack` (0.001px), as `WrapCollapsed` does. At a fractional page x, a run sized to its line's exact max-content width read back a few millionths wider, and the generated rows wrapped their last word.
  - `c1eb0187` (§17.6.1; outside: `Drawer.cs`, shared painting): rows, row groups, columns and column groups paint no border in the separated model either; their outline still paints. The reference painted a green border around every `display: table-row` div, and the test's generated rows had none.
  - `cf7cf329` (§16.6): a cell's min-content joins the last word of one text leaf to the first word of the next when nothing that allows a break separates them. The generated `open-quote "Before "` had measured as two words, one quote narrower than the reference's literal `"Before`.

Checks before the resumed session (tree `853ebdf0`): units **1073/1073**; css21 gate 52 passed, 0 expected-fail; wpt gate 86 + 2 expected-fail; every lane's pass list + `TbG.txt` + canary as one union list (16,777 run, css21-full screen): **16,766 pass**. The 11 fails are all on `TbG.txt`, and every pass list holds: T 2533, V 3783, FP 4951, R1 1921, R3 3900, TbG 3800, Tb 1860, G 1864, canary 960, and the rest whole. Six pass-list entries are not screen candidates of css21-full and do not run: `bidi-003` ×2 and four `floats-clear-multicol`. `TbG-route.txt` (276): no fail (274 manual-pending, 2 unsupported). Lane list **24/35** (was 0/35). Losses: 0. The first verification of `d17cf345` found 53 losses; `bfa7ff97` and `4d13c3ff` answer them, and the targeted re-run and this union confirm it.

Checks on the final tree (`cf7cf329`): units **1076/1076**; css21 gate 52/0; wpt gate 86 + 2 expected-fail; the same union list **16,768/16,777**, and the 9 fails are all on `TbG.txt`. Every lane's pass list holds; the same six entries do not run. `TbG-route.txt`: no fail. Lane list **26/35**. Losses: 0.

Still failing on `TbG.txt` (9 of 35), with causes:
- **Ruling conflict (integrator):** official `border-collapse-offset-001/002`. See "Handed in".
- **Cascade (S):** `content-counters-018` (official). See S-cascade.md, "Handed in".
- **Collapsed columns (§17.5.5), not done:** `column-visibility-004`, `border-collapse-visibility-collapse-001/002` (tentative). The column keeps its size as if present, the cells right of it move left, spanning cells are clipped and the table box narrows. The caller fixes the table width before `LayoutTable`, so the measure path must learn about collapsed columns. That is more than one sitting.
- **`border-collapse-006`:** column widths must hold the widest half-border at each grid line. Not started.
- **`floats-wrap-bfc-006`** ×2: a nested table beside a staircase of 30 floats, placed in a BFC (F's float logic). Not diagnosed.

Not done:
- The outside marker beside a float or on a centred/rtl item, through `LayoutNode.FirstLineEdges` (the brief's last item). A patch is written but not applied. Its cases (`c565-list-pos-001`, `list-style-position-011/012/014/015/016`) are R5's `manualpending` judges, so the runner cannot verify it. The patch is in `b7-tbg-handover.md` in the shared notes folder.

### Batch 8 (lane TbG, wave 1, base `5aad01d4`)

Lanes Tb and G stay folded. Queue `TbG.txt`: 18 failing (7 official, 11 WPT) from the `fdedd669` baseline;
the batch-7 wave-2 merge took the rest. Branch `css21/b8-tbg`, worktree `C:\Repos\Lite\.claude\worktrees\b4-tb`.
The generated-content items are cross-linked from [G-generated.md](G-generated.md).

**Lane list `TbG.txt`: 0/18 -> 18/18** (7/7 official, 11/11 WPT). Six commits, each naming its spec
section; units in `TableSizingTests` / `GeneratedContentTests`.

- `01f15cf6` (§12.5, §12.5.1, §14.2, §6.2.1): a `::before`/`::after` box with
  `display: list-item` establishes its own marker box. Without one the painter drew the generated
  item's inside marker at an indent layout never reserved, so a floated generated item shrank to its
  text and its marker overlapped what followed. The marker is a box of its own, so its background is
  transparent ('background' does not inherit), and it inherits through the item's override channel —
  where a generated box's own declarations live — so `::before { color: yellow }` paints yellow.
  **Moved:** `list-style-position-011/012/014/015/016` ×2.
- `6a94a907` (§15.3): an outside marker's run is split into the faces its characters resolve to, placed
  by its fallback-aware width and logged one entry per face. The marker is painted by the list-item
  painter, not the line painter, so the 'georgian' marker's U+10D0 drew Arial's missing-glyph box and
  the paint log named Arial for the whole run. **Moved:** `list-style-type-012` ×2.
- `75c4fd59` (§12.5.1, §9.5): an item whose first line lies in a block child reads that line box's
  band (`LayoutNode.FirstLineEdges`, lane T's `7a044082`, or the line bands a block's own text
  records) and puts its outside marker at the band's start edge (`BandRight` under rtl), with the
  line box's top. The item's own line keeps the principal-box placement: the `-014` assert states
  that a float the item itself holds leaves the marker's position alone (reading the item's own
  record there moved `-014`'s blue bullet 85px in). No queue case moves on this commit; it is
  `c565-list-pos-001`'s shape, and its unit test is the item-with-a-block-child page.
- `29203d57` (§17.5.3): a specified cell `height` floors the CELL, not its content, so the space above
  the content is what 'vertical-align' uses. The aligner measured the shift against the commit pass's
  content height, which the specified height had already floored, so a `height: 100px` cell whose 20px
  line moved down to a 40px neighbour's baseline grew its row by the shift (118px).
  **Moved:** `table-valign-001` ×2.
- `231d147f` (§17.5.5): a `visibility: collapse` column gives up its width and border-spacing, so the
  columns after it move left and the table narrows by them; a cell spanning a collapsed column is not
  reflowed but clipped, sliding left by the removed COLUMN's width only ('border-spacing' is grid
  space — counting it put `column-visibility-004`'s 'P' one spacing left of its column, painting 98 of
  its 100px). **Moved:** `border-collapse-visibility-collapse-001/002`, `column-visibility-004` (WPT).
- `636185ec` (§17.6.2.1): the table's left and right outer edges hold half of the border resolved at
  that edge — the widest among every cell that meets it, not the first row's. A 150px left border on
  row 1 and a 100px right border on row 2 make the column max(75, 50) = 75 wide between an outer 75
  and an outer 50 (`border-collapse-006`'s four tables), and the table 200; it was 150.
  **Moved:** `border-collapse-006` (WPT).

Ruling outcomes: nothing changes. Ruling 22 stays as recorded in "Handed in" (`bfa7ff97`); this batch
did not re-open the half-border height rule, and official `border-collapse-offset-001/002` keep failing.
Ruling 18 was landed in batch 7 (`content-counter-004` ×2 pass).

Handed in (engine gaps found on the way, for lane T / FSV):
- **`BoxEngine.Block.cs`'s own-text fast path records no `FirstLineEdges`.** A block with no children
  and its own text (`<p>X</p>`, `<li>text</li>`) wraps through `WrapTextWithFirstLine` there, not
  through `LayoutInlineRun`, so `LayoutNode.FirstLineEdges` is null for it however the line is
  narrowed; `LineBands` carries the float band but nothing records the line's top, height or content
  extent after 'text-align'. TbG's `-014` finding is the other half of the same coin: a float the item
  itself holds must NOT move its outside marker, so `FirstLineStart` reads only descendants. Record the
  own-text line in `BoxEngine.Block.cs` when a consumer needs it.

Checks on the final tree (`636185ec`): units **1139/1139**; css21 gate **52 passed, 0 expected-fail**;
wpt gate **86 passed, 2 expected-fail**. The union of this lane's lists and every pass list whose files
the six commits touch — `TbG.txt` (18), `TbG-pass.txt` (3,883), `R1-pass.txt` (1,940, tables),
`R5-pass.txt` (3,408, generated content and markers), `T-pass.txt` (2,533, the text members of
`Drawer.Text.cs`), `Tb-pass.txt` (1,860) and `canary.txt` (960), 8,452 cases after dedupe — ran as one
`css21-full` screen shard: **8,248 of 8,248 pass, 0 fail**. `TbG-route.txt` (204): 202 `manualpending`,
2 `unsupported`, no fail (the same split as before). Losses: 0. Lane list **18/18**.
