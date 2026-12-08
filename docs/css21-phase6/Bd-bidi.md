# Lane Bd: bidi (batch 3)

Merges 6.G ([6G-bidi.md](6G-bidi.md)). Branch `css21/b3-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b3-bd`.
Case list `Lite.Conformance/artifacts/lanes/Bd.txt` (pass list `Bd-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b4-bd` (reused). Queue: `Bd.txt` (21 failing). Route list: `Bd-route.txt` (run it, no new fail). Read "Handed in" first.

- `text-align-bidi-008..010` moved to J (the judge; the engine justifies them right).
- Start from your batch-5 "Still failing" diagnoses: the rtl `bidi-border-collapse-001..004` (coordinate with Tb), `bidi-text` (4 WPT), `css/CSS2/text` (3), `bidi-override-003/004`.
- At 21 cases the lane is near the fold line; if it drains below about 10, say so in the report.

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b4-bd` (reused). Queue: `Bd.txt` (36 failing). Route list: `Bd-route.txt` (run it, no new fail). Read "Handed in" first.

- **First: X10 level runs, landed together with lane J's needle fix.** J found that the `direction-unicode-bidi-007/008` needles were derived without UAX #9 X10. Without it, the quote neutrals take the paragraph direction across the embedding boundary. The engine paints that stale order, so all four copies pass on renders that differ from their reference images. J's patch was lost with its session. Redo it from J-judges.md ("Not committed: stale needles"): give each level run its own sos/eos for W7 and N1/N2 in the derivation (`scripts/gen_css21_pass_conditions.py`). Land it in ONE commit with the engine's X10 change (`unicode-bidi-002`, +2). That way the four 007/008 entries change and still pass. The script is J's file, so run J's pass list as well and add a line to J-judges.md.
- Then: the bidi cases of `css/CSS2/text` (8), `bidi-text` (6), the rtl `tables` cases (4), `text-align-bidi` (3).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b4-bd`. Queue: `Bd.txt` (62 failing). Route list: `Bd-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- Then: `bidi-text` (12), the bidi cases of `css/CSS2/text` (9), `text-align-bidi` (4).

## Owned files

- Lite/Layout/Bidi.cs
- Lite/Layout/BidiClassTable.cs
- Lite/Layout/BoxEngine.Inline.cs: `ReorderForBidi` and its helpers. Agree any line-assembly change
  with lane T, which merges before you.

## Opens with (parked findings)

- Clusters: `bidi-text` (19), the bidi cases of `css/CSS2/text` (12), `bidi`, `text-align-bidi`,
  `bidi-list`, `bidi-override`, `bidi-border-collapse`.
- `text-align-bidi-008..010`: justified RTL lines end 10px apart. This is the known RTL start-edge
  asymmetry (6M → 6G).
- `border-conflict-element-029`: rtl column order and the conflict winner. Coordinate with lane Tb on
  `BuildGrid`/`CellX`.
- Keep the UAX #9 §5.2 rule: strip only RLE/LRE/RLO/LRO/PDF from rendered text, never BN. Breaking it
  caused a batch-2 regression.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `list-style-position-024` (official + WPT): the document is `dir="rtl"`; the generated inside
  markers AND the plain-text reference example lay out start-left instead of start-right, so the
  document's `dir` does not reach line placement (lane G).

- `css21-official/html4/containing-block-018.htm` (official only; the WPT twin has no filler text): under `direction: rtl` the inline boxes of a line stay in left-to-right order. `#test`'s first line lays `#first-box` at [192.09..486.33], a space, then `#last-box`'s first "Filler Text" at [490.77..561.15]; in an rtl paragraph the first logical inline box starts at the right content edge (506.15) and the next follows to its left, the leftover space at the line's left. The text runs themselves are ltr and read correctly inside their boxes. Depends also on lane T's fragment fixes for the same case (T-text.md). (from lane P)
- `css/CSS2/positioning/abspos-024.xht`, `abspos-027.xht` and their official twins (on P.txt): the engine has no presentational hint for the HTML `dir` attribute — `GetDirection` reads the computed `direction` style only, and nothing in the parser maps `dir="rtl"` to `direction: rtl` (HTML 4 §B.3.1: `[dir=rtl] { direction: rtl; unicode-bidi: embed }`, and the mirror for ltr). Both tests set rtl on `<body dir="rtl">`: abspos-024's abs-pos green box must take its static position at the body's right content edge (over the control's 4em red right border) and abspos-027's auto-margin table centres under rtl; ours lays both out as ltr. `Select-String` over `Lite/` finds no `dir`-attribute handling. (from lane P)
- `border-conflict-element-002` (official + WPT) — rtl cell ties: with real rtl column mirroring
  in `BuildGrid`/`CellX` the red right borders lose every tie ("furthest to the top right"); the
  engine's collapsed-border resolution already reads the table's `direction` for the column-edge
  tie order, so once the grid mirrors, both twins should pass without further resolution changes.
  — from Tb
- `border-conflict-element-038` (official + WPT) — same rtl column order: the winning colgroup's
  black frame must beat the collapsing groups' red right borders under 'direction: rtl'. — from Tb

(The reverse hand-off: Tb fixed the row-group tie direction for border-conflict-element-021 in
`e7887fca` — a resolution-order change only, no `BuildGrid`/`CellX` touch.)
- `direction-unicode-bidi-028` (official + WPT): the paint log reads line 1 as `W3C نشاط التدويل i18n activity!` — logical order — while the reviewed reference renders the whole line reversed (`!i18n activity ... C3W`); the outer `bidi-override` does not reach the block-in-inline content. 026/027 pass through the same two-line judge. From J.
- `table-visual-layout-008` (official + WPT): the RTL table lays its columns left-to-right (aqua/col1 leftmost, navy/col3 rightmost), so "from left-to-right each square is a lighter blue" reads darker→lighter. The rtl column order is the cause (Tb's `border-conflict-element-029` note says to coordinate `BuildGrid`/`CellX` with this lane). From J.

## Edits outside owned files

- `Lite/Extensions/DrawCommandExtensions.cs` — one line in `BidiVisualBlockText`: engage
  `Bidi.Reorder` when `node.GetDirection() == "rtl"` even if the text has no strong RTL characters
  (`!a b c` → `a b c!`, `bidi-direction-001`).
- `Lite/Layout/IntrinsicSizer.cs` (lane T) — one line in `TextMinMax`: strip X9 explicit formatting
  controls (`Bidi.WithoutExplicitFormatting`) so they reserve zero intrinsic width in shrink-to-fit
  containers (`bidi-007`, `bidi-007a/b`, `bidi-010b`). `T-pass.txt` verified 1982/1982 (0 losses).
- `Lite/Layout/TableEngine.cs` (lane Tb) — one line in cell intrinsic measurement (`raw`): strip X9
  explicit formatting controls (`Bidi.WithoutExplicitFormatting`) so they reserve zero intrinsic
  width in `display: table` boxes (`bidi-008a/b`). `Tb-pass.txt` verified 1788/1788 (0 losses).

- (batch 4) `Lite/Extensions/DrawCommandExtensions.cs` (lane V), `05bd4a73`: `IsNormalLineHeight` defers to the
  parent for `#anon-*` table boxes (§17.2.1). `V-pass.txt` 2303/2303 + 1485/1485.
- (batch 4) `Lite/Layout/TextMeasure.cs`, `Lite/Drawer.Text.cs`, `Lite/Layout/IntrinsicSizer.cs` (lane T) and
  `Lite/Rendering/PaintLog.cs`, `0f6e352a`: `TextMeasure.WithoutInvisibleMarks` drops default-ignorable marks
  (not the soft hyphen) from advance and ink in `MeasureRun`, `MeasureWithSpacing`, `DrawTextWithSpacing`,
  `DrawTextSmallCaps` and `TextMinMax`; the paint log keeps the laid-out text (`PaintLog.Suspend`).
  `T-pass.txt` 967/967 + 1032/1032.
- (batch 4) `Lite/Layout/TableEngine.cs` (lane Tb), `acbfcf9a`: `BuildGrid` mirrors an rtl table's placements into
  physical columns; the column-element walks (column boxes, collapsed columns, `<col>` widths, fixed layout,
  collapsed-border column/group maps) map logical indices the same way. `Tb-pass.txt` 856/856 + 967/967.

- (batch 5) `Lite/Layout/BoxEngine.Block.cs` (lane F) and `Lite/Drawer.Text.cs` (lane T, comment only), `0f330ad2`:
  an rtl block's own text takes 'text-indent' off the right of its first line band (§16.1). `F-pass.txt` 3608/3608,
  `T-pass.txt` 2029/2029.
- (batch 5) `Lite/Drawer.Text.cs` (lane T) and `Lite/Extensions/DrawCommandExtensions.cs` (lane V), `71255bd7`: one
  call in `DrawWrappedText` to `Bidi.ReorderLines` for a wrapped bidi paragraph, gated by the new
  `BidiReordersByLine` (`BidiVisualBlockText`'s own gate). Every lane's pass list, 0 losses.
- (batch 5) `scripts/gen_css21_bidi_expectations.py` and the two pass-condition JSON files (lane J), `68adfb1c`: J's
  X10 needle patch, regenerated by the scripts. Line added to J-judges.md.

- (batch 6) `Lite.AngleSharp.Css` (the fork; README row 018), `dfb06947`: the default sheet's bidirectionality rules
  are lower case (`bdo[dir='ltr']`, `*[dir='rtl']`, ...), so `dir` applies in XHTML. A cascade change: every lane's
  pass list ran, 0 losses. **The html5 gate was not run** (lane rule); the integrator's html5 run must cover it.
  Lane S holds patch 017 on its branch; the README rows only need to sort.
- (batch 6) `Lite/Drawer.Text.cs`, `PaintListItem` only (lane G's function in lane T's file), `a6d94fc3`: an
  'outside' marker mirrors to the right border edge under 'direction: rtl' (§12.5.1). Every lane's pass list,
  0 losses; G-route no fail.

## Progress

### 2026-12-08 - Batch 6, wave 2: three engine commits (Bd list 0/6 + 0/13 -> 0/6 + 4/13, 0 losses)
- **`1da6c254`: nested embedding scopes nest their levels (§16.2, UAX #9 X1-X8).** `ReorderForBidi` gave
  `Bidi.Reorder` only each item's innermost scope, so `<bdo dir=ltr>A <bdo dir=rtl> B </bdo> C</bdo>` resolved
  A/C at 2 beside B at 1 and the whole line reversed ('C B A'). Each scope element now opens its own span over its
  full range. `Bidi.Reorder` also closes same-start spans in reverse opening order. No case moves on its own
  (see `white-space-bidirectionality-001` below).
- **`dfb06947`: fork patch 018, the UA sheet's `dir` rules match in XHTML.** Moved `bidi-border-collapse-001..004`
  (WPT). This is the lane-S blocker Bd restated in batches 4 and 5; Bd took it this batch, and S-cascade.md says so.
- **`a6d94fc3`: an rtl item's outside marker sits right of its box (§12.5.1).** `bidi-override-003/004` now paint
  PASS with the bullet on the right, but the judge misreads both (below). No case moves.
- **Tried and parked: the §16.6.1 phase-I collapse on the logical order.** Collapsing across inline boundaries
  (and across RLO/PDF) before the reordering, with no second collapse against the visual neighbour, passes
  `white-space-bidirectionality-001` (official; WPT too with patch 018), `white-space-collapsing-bidi-001` and
  `-002`. It loses `bidi-003` x2 (Bd-pass and canary): that reference holds only with the engine's visual-order
  collapse. wpt.fyi stable, Edge 158 (8 December 2026): `bidi-003` FAIL, `white-space-collapsing-bidi-001`
  FAIL, `-002` PASS, `white-space-bidirectionality-001` PASS. The 0-loss rule blocks it, so it went to J for a
  ruling. The patch is `bd-b6-logical-space-collapse.patch` in the batch-6 shared notes folder (it applies on
  `a717a79d`; re-base the nesting hunks, which `1da6c254` already landed).
- **Still failing (15) and why:**
  - `white-space-bidirectionality-001` (2), `white-space-collapsing-bidi-001/002` (WPT, 2): the logical collapse
    above, waiting on J's ruling against `bidi-003`.
  - `bidi-override-003/004` (4): judge misreads, handed to J. `TextInk` measures from the enclosing `ul` (003) and
    searches the logical text 'SSAP' for 'pass' (004).
  - `bidi-first-letter-005` (2): judge misread, handed to J. The blue א paints leftmost (correct under the ltr
    override), but the check's empty `Side` reads the rightmost letter.
  - `bidi-alt-001` (2): broken-image alt text is HTML rendering; no alt text paints. An applicability proposal to J
    (it has survived batches 3-6).
  - `bidi-002` (2), `bidi-004` (WPT): wrapped inline bidi with split boxes. `ReorderForBidi` still runs only on
    single-line runs; a per-line pass belongs in lane T's `CommitLine`, with the §8.6 split-box edges.
    `Bidi.ReorderLines` is the level half. It has survived batches 3-6, but it is a real CSS 2.1 gap, not an
    exclusion candidate: it should move to T with the fold.
- **Handed to other lanes:** J (the collapse ruling, `bidi-override-003/004`, `bidi-first-letter-005`,
  `bidi-alt-001`); S (note: `dir` selectors taken by Bd).
- **Fold:** 15 cases left, 12 of them waiting on J. Bd should fold into T for batch 7; `bidi-002/004` and the
  logical collapse (if J rules for it) are line-loop work.
- **Checks (final commit `a6d94fc3`):** units 1008/1008; curated css21 52 passed, 0 expected-fail; wpt 86 + 2; Bd list
  0/6 + 4/13 (+4: `bidi-border-collapse-001..004` WPT); every lane's pass list 0 losses (Bd 148 + 159, T 990 + 1060,
  F 1666 + 1977, G 920 + 944, J 244 + 156, P 591 + 710, S 629 + 587, Tb 866 + 994, V 2303 + 1479); canary
  486 + 477; Bd-route 63 and G-route 109 manual-pending/unsupported, no fail. The other lanes' failing lists (275)
  gained nothing on this tree. `1da6c254` ran units, gates, Bd, Bd-pass, canary, Bd-route and T-pass;
  `dfb06947` ran the full set.

### 2026-12-02 - Batch 5, wave 2: three commits (Bd list 0/33 -> 6/33, 0 losses)
- **`68adfb1c`: UAX #9 X10 level runs, landed with the `direction-unicode-bidi-007/008` needles.** `Bidi.Reorder` now runs
  W7 and N1/N2 per level run, with sos/eos from the higher adjacent level (and N1 reads EN/AN as R). Lane J's lost patch
  was in the shared notes folder (`j-b4-bidi-x10-needles.patch`). Its derivation hunk was applied as written, then
  `gen_css21_bidi_expectations.py` and `gen_css21_pass_conditions.py` were re-run: exactly the four 007/008 entries
  changed in each JSON file, and all four still pass. Moved `unicode-bidi-002` (official + WPT).
- **`0f330ad2`: §16.1 text-indent under rtl indents from the right edge.** Moved `text-indent-rtl-001/002` (official + WPT).
- **`71255bd7`: UAX #9 §3.4, a wrapped paragraph reorders line by line.** New `Bidi.ReorderLines` resolves the levels
  over the whole paragraph and applies L1/L4/L2 to each wrapped line. Until now every line of a wrapped rtl or
  mixed block painted in logical order. No case moves yet: `text-align-bidi-009/010` now paint right, but the judge
  misreads them (below).
- **Still failing (27) and why:**
  - `text-align-bidi-008..010` (6): judge misread. The engine output is right (see the paint log and renders);
    `VisualChecks.Justify` splits Hebrew lines into two bands, counts Arabic dots as bands and drops 008's first
    'T'. Handed to J.
  - `bidi-border-collapse-001..004` (WPT, 4) and WPT `white-space-bidirectionality-001`: the UA sheet's upper-case
    `BDO[DIR=..]` / `*[DIR=..]` rules never match in XHTML. Lane S did not take it in wave 2. It is a fork change that
    needs the html5 gate (`Lite.AngleSharp.Css/README.md`), which lanes may not run. Restated in S-cascade.md.
  - `white-space-bidirectionality-001` (official): `<bdo dir="ltr">A <bdo dir="rtl"> B </bdo> C</bdo>` paints the
    whole line reversed (`C`, ` B `, `A` left to right). The outer ltr override should keep `A` first. A
    nested-override scope bug in `ReorderForBidi` or the legacy reversal (`BidiReversesContent`). Not debugged yet:
    next batch.
  - `white-space-collapsing-bidi-001/002` (WPT): space collapsing across RLO/PDF and the embedding edges. Not triaged
    this batch.
  - `bidi-002`, `bidi-004` (3): wrapped INLINE-run bidi with split boxes. `ReorderForBidi` still runs only on single-line
    runs; a per-line pass in lane T's `CommitLine` is needed, together with the §8.6 split-box edges. `Bidi.ReorderLines`
    is the level half of that work.
  - `bidi-override-003/004` (4): the rtl override `ul > li` marker side / 'PASS' text (list markers, lane G area).
  - `bidi-first-letter-005` (2), `bidi-alt-001` (2), `bidi-breaking-002` (2): unchanged from batch 4 (G / HTML alt
    rendering / T).
- **Handed to other lanes:** J (`text-align-bidi-008..010` judge), S (UA-sheet `dir` selectors, restated).
- **Checks (final commit `71255bd7`):** units 933/933; curated css21 51 + 1 expected-fail, wpt 86 + 2; Bd list 6/33
  (+6: `unicode-bidi-002` x2, `text-indent-rtl-001/002` x2); every lane's pass list 0 losses (Bd 299, J 340, T 2029,
  F 3608, G 1857, P 1282, S 1214, Tb 1847, V 3782); canary 963/963; `Bd-route.txt` 63 manual-pending, no fail. The
  X10 commit ran the same full set; `0f330ad2` ran Bd, Bd-pass, canary, Bd-route, T-pass and F-pass.


### 2026-11-26 - Batch 4: three commits (Bd list 0/28 + 0/34 -> 12/28 + 8/34)
- **`05bd4a73` - §17.2.1 anonymous table boxes inherit 'line-height: normal' from their parent.** Moved
  `bidi-009a` (official + WPT). The anonymous cell shares its parent's style object, which holds only the
  parent's own declarations, so a row that inherited `line-height: 1` from a `font` shorthand made its cell
  read 'normal' and the strut grew to the font's 1.107em box.
- **`0f6e352a` - Unicode §5.21 / §9.10 default-ignorable marks neither advance nor paint.** Moved
  `bidi-breaking-001`, `bidi-generated-content-001/002`, `text-align-bidi-011` (official + WPT). Consolas maps
  RLM to a visible show-invisibles bracket and advances ZWSP 11px. The marks stay in the laid-out text (the
  §5.2 rule holds: only RLE/LRE/RLO/LRO/PDF leave the text).
- **`acbfcf9a` - §17.5 / §17.6.2.1 rtl tables lay their columns right to left.** Moved `direction-applies-to-013/014`
  and `bidi-table-001` (official + WPT), `bidi-border-collapse-001..004` (official); on Tb's list
  `border-conflict-element-029` (official + WPT) and `-038` (WPT); `table-visual-layout-008` (official + WPT).
- **Tried and dropped:** measuring fallback glyphs in `IntrinsicSizer.TextMinMax` (for `bidi-breaking-002`) turned
  `bidi-breaking-001` red again; handed to T.
- **Still failing and why:**
  - `bidi-border-collapse-001..004` (WPT), `border-conflict-element-002` (WPT): the UA sheet's `BDO[DIR=..]` /
    `*[DIR=..]` rules do not match `dir` in XHTML-served documents (case-sensitive names) - handed to S.
  - `bidi-010a` (2): its reference floats lose their inline borders (floats/abs-pos never paint inline
    borders) - handed to V. `bidi-009b` (2): letter-spacing at an element boundary - handed to T.
  - `bidi-breaking-002` (2): fallback-glyph width mismatch between shrink-to-fit and the override paint path - T.
  - `bidi-002`, `bidi-004` (4) and `bidi-008/009/010.xht` (3): wrapped-line bidi (per-line reordering in the
    line loop, lane T's `CommitLine`); `ReorderForBidi` still engages only on single-line runs.
  - `unicode-bidi-applies-to-015` (2): the rtl caption overflows left because the table width ignores the
    caption's min-content width (Tb).
  - `bidi-alt-001` (2): a broken `<img>` with alt text should render as inline text (HTML rendering), not a
    placeholder box.
  - `unicode-bidi-002` (2): still blocked on J's stale `direction-unicode-bidi-007/008` needles.
  - Not triaged this batch: `text-align-bidi-008..010`, `text-indent-rtl-001/002`,
    `white-space-bidirectionality-001`, `white-space-collapsing-bidi-001/002`, `bidi-override-003/004`,
    `bidi-first-letter-005`, `unicode-bidi-002` (see the batch-3 diagnoses below).
- **Handed to other lanes:** T (`bidi-breaking-002`, `bidi-009b`), S (UA sheet `dir` selectors under XHTML),
  V (inline borders in floats/abs-pos).
- **Checks (final commit `acbfcf9a`):** units 862/862; curated css21 51 + 1 expected-fail, wpt 86 + 2;
  `Bd-pass.txt` 129/129 + 141/141; `canary.txt` 490/490 + 473/473; `Bd-route.txt` 63 manual-pending, no fail;
  `Tb-pass.txt` 856/856 + 967/967; every other lane's pass list: see the next entry.

### 2026-11-23 — Commit 4: CSS 2.1 §9.10 / UAX #9 X9 strip in TableEngine cell measurement
- **Moved (Bd list, +4: 2 official, 2 WPT; official 6/36 → 8/36, WPT 9/45 → 11/45; total +19/81):**
  - `bidi-008a`, `bidi-008b` (official + WPT)
- **What changed:**
  - `TableEngine.cs` (1-line edit in cell intrinsic width measurement) now strips X9 explicit
    formatting controls (`Bidi.WithoutExplicitFormatting`, keeping BN intact per UAX #9 §5.2),
    matching `IntrinsicSizer.TextMinMax` so `display: table` shrink-to-fit boxes do not charge width
    for RLE/LRE/RLO/LRO/PDF.
- **Still failing (62/81: 28 official, 34 WPT) and why:**
  - `unicode-bidi-002` (2): fixed by UAX #9 X10 level-run boundaries, but blocked by two stale
    pre-X10 needles (`direction-unicode-bidi-007/008`) in `css21-pass-conditions.json` that disagree
    with the suite's own reference PNGs — handed to lane J (`J-judges.md`).
  - `bidi-002`, `bidi-004`, `bidi-008.xht`, `bidi-009.xht`, `bidi-009a/b`, `bidi-010.xht`, `bidi-010a`
    (11): §8.6 multi-fragment wrapper boxes / wrapped-line bidi / `display: table-row` shrink-to-fit
    (lane T's line-assembly & wrapper area).
  - `text-align-bidi-008..011` (8): wrapped/justified RTL lines and last-line RTL alignment in
    `DrawWrappedText` (lane T's `Drawer.Text.cs`).
  - `text-indent-rtl-001/002` (4): `Drawer.Text.cs:398` skips `textIndent` under `direction: rtl`
    instead of subtracting it from `drawX` (lane T).
  - `white-space-bidirectionality-001` (2), `white-space-collapsing-bidi-001/002` (2): §16.6.1 Phase 1
    space collapsing runs after `ReorderForBidi` in the line loop (lane T).
  - `bidi-breaking-001/002` (4): `&rlm;` (U+200F) monospace width + preserved-newline paragraph break.
  - `bidi-generated-content-001/002` (4), `bidi-first-letter-005` (2), `bidi-override-003/004` (4):
    generated content / `::first-letter` / list-marker placement (lane G).
  - `bidi-border-collapse-001..004` (8), `bidi-table-001` (2), `direction-applies-to-013/014` (4),
    `unicode-bidi-applies-to-015` (2): RTL table column order, border-collapse winner, and table-caption
    layout (lane Tb).
  - `bidi-alt-001` (2): broken `<img>` alt-text fallback rendering.
- **Handed to other lanes:** `J-judges.md` (`direction-unicode-bidi-007/008` stale pre-X10 needles),
  `T-text.md` (`text-indent-rtl-001/002`, `white-space-bidirectionality-001`,
  `white-space-collapsing-bidi-001/002`, `text-align-bidi-008..011`, multi-fragment §8.6 wrappers),
  `Tb-tables.md` (`direction-applies-to-013/014`, `bidi-table-001`, `bidi-border-collapse-001..004`,
  `unicode-bidi-applies-to-015`), `G-generated.md` (`bidi-override-003/004`, `bidi-first-letter-005`,
  `bidi-generated-content-001/002`).
- **Checks:** units 795/795 (new `BidiUbaTests.TableCell_ExplicitBidiControlsReserveZeroIntrinsicWidth`);
  curated css21 51/1, wpt 86/2; Bd list 8/36 + 11/45; `Bd-pass.txt` 121/121 + 130/130 (0 losses);
  `canary.txt` 497/497 + 466/466 (0 losses); `Tb-pass.txt` 841/841 + 947/947 (0 losses).

### 2026-11-23 — Commit 3: CSS 2.1 §9.10 / UAX #9 X9 unwrappable single-line gate & shrink-to-fit X9 strip
- **Moved (Bd list, +9: 3 official, 6 WPT; official 3/36 → 6/36, WPT 3/45 → 9/45):**
  - `bidi-005.xht`, `bidi-006.xht`, `bidi-007.xht` (WPT)
  - `bidi-007a`, `bidi-007b`, `bidi-010b` (official + WPT)
- **What changed:**
  - `ReorderForBidi` (`Lite/Layout/BoxEngine.Inline.cs`) no longer bails out on `totalWidth > firstW`
    when the inline run has no wrap opportunities (`CanWrap` is false — no spaces in wrappable text,
    no `<br>`, no atomic inlines), since an unwrappable run always stays on one line box even when
    it overflows a shrink-to-fit container.
  - `IntrinsicSizer.TextMinMax` (`Lite/Layout/IntrinsicSizer.cs`, 1-line edit) now strips X9
    explicit formatting controls (`Bidi.WithoutExplicitFormatting`, keeping BN intact per UAX #9 §5.2)
    so shrink-to-fit containers do not charge width for RLE/LRE/RLO/LRO/PDF.
- **Checks:** units 794/794 (new `BidiUbaTests.InlineRun_UnwrappableOverflowingShrinkToFitRunStillReorders`);
  curated css21 51/1, wpt 86/2; Bd list 6/36 + 9/45; `Bd-pass.txt` 121/121 + 130/130 (0 losses);
  `canary.txt` 497/497 + 466/466 (0 losses); `T-pass.txt` 960/960 + 1022/1022 (0 losses).

### 2026-11-23 — Commit 2: CSS 2.1 §9.10 / UAX #9 N2 base-RTL gate for block text
- **Moved (Bd list, +2: 1 official, 1 WPT; official 2/36 → 3/36, WPT 2/45 → 3/45):**
  - `bidi-direction-001` (official + WPT)
- **What changed:**
  - `BidiVisualBlockText` (`Lite/Extensions/DrawCommandExtensions.cs`) now enters `Bidi.Reorder`
    when `node.GetDirection() == "rtl"` even without strong RTL characters, so leading/trailing
    neutral punctuation reorders to the RTL base direction (`!a b c` → `a b c!`).
  - Note on UAX #9 X10 level-run boundaries: implementing X10 moves `unicode-bidi-002` (+2),
    but regresses `direction-unicode-bidi-007/008` because `css21-pass-conditions.json` holds
    pre-X10 needles that disagree with the suite's own reference PNGs (`support/direction-unicode-bidi-016.png`
    and `-017.png`). Reverted X10 and handed the two stale needles to lane J (`J-judges.md`).
- **Checks:** units 793/793 (new `BidiUbaTests.BlockLeaf_BaseRtlReordersLeadingPunctuationWithoutRtlChars`);
  curated css21 51/1, wpt 86/2; Bd list 3/36 + 3/45; `Bd-pass.txt` 121/121 + 130/130 (0 losses);
  `canary.txt` 497/497 + 466/466 (0 losses).

### 2026-11-23 — Commit 1: CSS 2.1 §9.10 / UAX #9 L4 glyph mirroring
- **Moved (Bd list, +4: 2 official, 2 WPT; official 0/36 → 2/36, WPT 0/45 → 2/45):**
  - `bidi-glyph-mirroring-001`, `bidi-glyph-mirroring-002` (official + WPT)
- **What changed:**
  - `Bidi.Reorder` now applies UAX #9 L4 glyph mirroring (`MirrorChar` / `MirrorGlyphs`) to every
    character with the Unicode `Bidi_Mirrored` property whose resolved embedding level is odd (R),
    and `ReorderForBidi` applies `Bidi.MirrorGlyphs` when reversing odd-level fragments.
- **Still failing and why:** base-RTL pure-Latin neutral reordering (`bidi-direction-001`),
  UAX #9 X10 level-run boundaries (`unicode-bidi-002`, bidi white-space collapsing),
  bidi paragraph breaks (`bidi-breaking-001/002`), generated-content bidi controls
  (`bidi-generated-content-001/002`), shrink-to-fit X9 width (`bidi-007b..010b`), RTL text-indent
  (`text-indent-rtl-001/002`), wrapped/justified RTL lines (`text-align-bidi-008..011`),
  multi-fragment §8.6 wrappers (`bidi-002/004/005..010/007a..010a`), and table/list/first-letter
  cross-lane items.
- **Handed to other lanes:** none yet.
- **Checks:** units 792/792 (new `BidiUbaTests.Reorder_GlyphMirroring_MirrorsBracketsAtOddLevels`);
  curated css21 51/1, wpt 86/2; Bd list 2/36 + 2/45; `Bd-pass.txt` 121/121 + 130/130 (0 losses);
  `canary.txt` 497/497 + 466/466 (0 losses).
