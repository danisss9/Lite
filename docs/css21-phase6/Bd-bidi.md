# Lane Bd: bidi (batch 3)

Merges 6.G ([6G-bidi.md](6G-bidi.md)). Branch `css21/b3-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b3-bd`.
Case list `Lite.Conformance/artifacts/lanes/Bd.txt` (pass list `Bd-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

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

## Progress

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
