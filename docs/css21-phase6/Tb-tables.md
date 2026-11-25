# Lane Tb: tables (batch 3)

Merges 6.E ([6E-tables.md](6E-tables.md)). Branch `css21/b3-tb`, worktree `C:\Repos\Lite\.claude\worktrees\b3-tb`.
Case list `Lite.Conformance/artifacts/lanes/Tb.txt` (pass list `Tb-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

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

## Edits outside owned files

## Progress
