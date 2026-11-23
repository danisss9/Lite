# Lane T: text: inline, line box and fonts (batch 3)

Merges 6.A ([6A-inline.md](6A-inline.md)) and 6.J ([6J-fonts.md](6J-fonts.md)). Branch `css21/b3-t`, worktree `C:\Repos\Lite\.claude\worktrees\b3-t`.
Case list `Lite.Conformance/artifacts/lanes/T.txt` (pass list `T-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Layout/BoxEngine.Inline.cs (except `ReorderForBidi` and its helpers: lane Bd)
- Lite/Layout/IntrinsicSizer.cs
- Lite/Layout/TextMeasure.cs (both the measuring helpers and the font/metrics API)
- Lite/Layout/FontRegistry.cs
- Lite/Layout/PlatformFonts.cs
- Lite/Drawer.Text.cs (text painting; the list-marker members belong to lane G)

## Opens with (parked findings)

- Clusters: `css/CSS2/text` (20), `css/CSS2/css1` (15), `linebox` (8), `text-align-white-space`.
- `c527-font-008` (both suites): `font: oblique normal 700 18px/200% sans-serif` paints 12px. The
  shorthand's size and line-height are not applied (6J).
- `font-family-rule-011` (both suites): unquoted `default` matches an installed family. It must be the
  reserved keyword and fall back (6J).
- `fonts-012`, `font-family-015`, `font-size-116` (metric residues).
- `font-matching-rule-009` needs the user's serif-default ruling. Do not change the default before it.
- `ex` must be the font's measured x-height, not 0.5em (`background-position-001/002/091/092`, from
  6H), and `ch` must be the '0' advance.
  - The `ch` fix was reverted in 6D because it exposed the nowrap-float bug (`float-nowrap-3/4/8/9`).
  - Agree with lane F before landing it.
- `table-height-algorithm-013/014`: the judge's ink-top read depends on the default font's ascent
  (6E → 6J).
- `content-174` (WPT): an overflowing nowrap `:before` background stops at 5em (6A).
- `border-001/003` (both suites): the WPT references' Ahem text with `word-spacing` mis-wraps (6A).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

- `c42-ibx-ht-000`, `c42-ibx-pad-000`, `c5505-imrgn-000`, `c5506-padn-t-000` (official + WPT
  css1 twins, from F): inline half-leading and inline margin/padding geometry. The block layout
  matches; the ink differs within the line (leading with a bordered/padded inline, inline margins
  in a run).
- `blocks-018`, `blocks-019` (official html4 + WPT, from F): top/bottom padding on an inline must
  not affect line layout; ours grows the red block band around the green span.
- `block-in-inline-align-last-001` (WPT, from F): the last line of a block-in-inline piece is
  aligned as a LAST line (its alignment differs from the first).
- `margin-right-114` (WPT, from F): a negative `margin-right` on an inline split by a block
  descendant must not hide the border-right (needs the inline fragment's trailing edge).
- `margin-collapse-020`, `margin-collapse-021` (official html4 + WPT, from F): the green geometry
  and margin collapse are correct; only the 12pt-serif `<p>` ink differs (~1292 px at y=78..92) —
  font metrics, no layout difference.
- `floats-line-wrap-shifted-001` (WPT, from F): §9.5.1 rule 6 — a float after a line that wraps
  must move to the next line's top. The float placement is in `BoxEngine.Floats.cs`; the break
  re-entry that would carry it is in `BoxEngine.Inline.cs`.

## Edits outside owned files

## Progress
