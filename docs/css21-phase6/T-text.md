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

- `css/CSS2/box-display/containing-block-017.xht`, `containing-block-018.xht` and their official twins (4): an inline fragment with a NEGATIVE margin gets a box 35px too wide. `FlushWrapperFragments` (BoxEngine.Inline.cs ~1206) takes the content edge as `rect.Left + margin.Left + padding.Left + border.Left` (mirrored on the right), but `rect` — the union the line layout folded — does not contain a negative leading/trailing margin (the edge item's span is empty there). `#tl-control` (`margin-left: -50px; padding: 20px 15px; border-top: 30px solid red`) gets the 65px-wide box [81.15..146.15] where its border box is [116.15..146.15]; `margin-right: -50px` (`#br-control`) mirrors it: [350.57..415.57] instead of [350.57..380.57]. The red controls are then 35px wider than the 30px green squares that must cover them: 2100 red pixels stay in 017/018 after lane P's §10.1 containing-block fix (was 3775/3900). The strip should span the fragment's padding box only. (from lane P)
- `css/CSS2/box-display/containing-block-018.xht` (WPT): under `direction: rtl` an inline's START-side border and padding are reserved on the wrong side. `#test` (`border: 5px solid; padding: 50px`) has the padding box [511.15..556.15] on BOTH lines; the first fragment's must be [506.15..556.15] (line 1 starts at the right content edge 506.15; padding then border to 561.15) and the last fragment's [456.15..506.15] (line 2 ends at 506.15, less the 50px end padding). The leading edge's box parts belong on the right under rtl (`FlushWrapperFragments` / the edge item's span). Lane P's containing block reads the first and last fragments' padding edges, so it follows these boxes once they are right. (from lane P)
- Not a case — a one-line request in your file. Appendix E step 10 now queues an outline while its stacking context paints and draws the queue once the context's content is done (lane P, `Drawer.cs`: `PaintOutline`, owned by the context root in `PaintNodeInner`; outline-layout-002 passes). All seven call sites in `Drawer.cs` go through `PaintOutline`; the eighth is yours: `Drawer.Text.cs` 52, the P/H/LABEL text-block path, still calls `DrawOutline` directly, so an outline on a `p` or a heading paints with the box's own decorations while one on a `div` paints last. Please change that call to `PaintOutline` (same signature). No failing case is known for it yet. (from lane P)

## Edits outside owned files

## Progress
