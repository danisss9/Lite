# Lane Bd: bidi (batch 3)

Merges 6.G ([6G-bidi.md](6G-bidi.md)). Branch `css21/b3-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b3-bd`.
Case list `Lite.Conformance/artifacts/lanes/Bd.txt` (pass list `Bd-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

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

## Edits outside owned files

- `Lite/Extensions/DrawCommandExtensions.cs` — one line in `BidiVisualBlockText`: engage
  `Bidi.Reorder` when `node.GetDirection() == "rtl"` even if the text has no strong RTL characters
  (`!a b c` → `a b c!`, `bidi-direction-001`).
- `Lite/Layout/IntrinsicSizer.cs` (lane T) — one line in `TextMinMax`: strip X9 explicit formatting
  controls (`Bidi.WithoutExplicitFormatting`) so they reserve zero intrinsic width in shrink-to-fit
  containers (`bidi-007`, `bidi-007a/b`, `bidi-010b`). `T-pass.txt` verified 1982/1982 (0 losses).

## Progress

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
