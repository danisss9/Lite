# Lane T: text: inline, line box and fonts (batch 3)

Merges 6.A ([6A-inline.md](6A-inline.md)) and 6.J ([6J-fonts.md](6J-fonts.md)). Branch `css21/b3-t`, worktree `C:\Repos\Lite\.claude\worktrees\b3-t`.
Case list `Lite.Conformance/artifacts/lanes/T.txt` (pass list `T-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 8 opens with (11 December)

Base `main` after the batch-7 wave-2 merge (`5aad01d4`, the batch-8 setup commit), branch `css21/b8-t`,
worktree `C:\Repos\Lite\.claude\worktrees\b4-t` (reused). Queue: `T.txt` (79 failing: 36 official, 43 WPT).
Read "2026-12-15 — Batch 8" under Progress first: it carries the three parked patches and what each measured.

- **First:** paint-time pixel snapping (line-box tops, inline content areas and atomic boxes snapped with the
  glyph baseline). Measured in batch 8 and PARKED — it loses 12 pass-list cases; see the Progress entry and
  [patches/t-b8-paint-snapping.diff](patches/t-b8-paint-snapping.diff).
- Then the parked `normal` line-gap patch (+16 on T.txt, but it flips two route-check units and two of this
  lane's own cases): [patches/t-b8-normal-line-gap.diff](patches/t-b8-normal-line-gap.diff).
- Then the "HI" `c55xx` twins, `bidi-002/004` per line, `c542-letter-sp-001`, `escapes-001`,
  `escaped-newline-001`, `c25-pseudo-elmnt-000` (its `::first-line` background is parked too:
  [patches/t-b8-first-line-background.diff](patches/t-b8-first-line-background.diff)).

## Batch 7 opens with (9 December)

Base `9dc8e277` (`main`), branch `css21/b7-t`, worktree `C:\Repos\Lite\.claude\worktrees\b4-t`. Lane Bd folds in: T
now owns Bd's files too (`Bidi.cs`, `BidiClassTable.cs`, `ReorderForBidi` and its helpers). Queue: `T.txt` (56
failing: 26 official, 30 WPT). Route list `T-route.txt`. Progress is under "2026-12-09 — Batch 7" below.

- Metric snap (29, stuck since batch 1): re-diagnose from the archived notes first.
- The §10.8.1 strut below the baseline (`margin-*-inherit-001`), ruling 11 (Bd's logical space collapse),
  `bidi-002/004` per line, the small cases, and a line-edge record for TbG's outside marker.
- `c42-ibx-pad-000` waits on lane S's UA table-row fix.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-t`, worktree `C:\Repos\Lite\.claude\worktrees\b4-t` (reused). Queue: `T.txt` (80 failing). Route list: `T-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). New on `T.txt`, already diagnosed under your "Handed in" (from F): `blocks-018/019`, `c42-ibx-ht-000`, `c42-ibx-pad-000`, `c5505-imrgn-000`, `c5506-padn-t-000`, `margin-collapse-020/021`, `margin-right-114`, `block-in-inline-align-last-001`.
- **From lane J:** `character-representation-001` (official + WPT): both U+611B runs paint with `face=Arial`, which has no CJK glyph, so the page shows two empty boxes. Font fallback for the run.
- **From lane S:** the rest of `vertical-align-122` (WPT): the canvas is now an inline replaced box (`ead2225f`), but an inline-block whose replaced child has whitespace around it sits one line (20px) too low; `<img>` does the same.
- `font-matching-rule-009` still waits on the user's serif-default ruling: leave it.
- Then: `css1` (17 WPT), `linebox` (6), `fonts` (6).

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-t`, worktree `C:\Repos\Lite\.claude\worktrees\b4-t` (reused). Queue: `T.txt` (87 failing). Route list: `T-route.txt` (run it, no new fail). Read "Handed in" first.

- **New from lane V's audit:** `border-001/003` (official + WPT): the Ahem `word-spacing` reference wrap.
- Then: `css1` (13), `css/CSS2/text` (9), `linebox` (7), `fonts` (6).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-t`, worktree `C:\Repos\Lite\.claude\worktrees\b4-t`. Queue: `T.txt` (96 failing). Route list: `T-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- **Closed outside the lane:** `0f8146cc` (on `main`) measures `ch` from the primary face's "0" advance. Drop the `ch` item.
- Then: `css/CSS2/text` (13), `css1` (13), `linebox` (7), and the parked items below.

## Owned files

- Lite/Layout/BoxEngine.Inline.cs (except `ReorderForBidi` and its helpers: lane Bd)
- Lite/Layout/IntrinsicSizer.cs
- Lite/Layout/TextMeasure.cs (both the measuring helpers and the font/metrics API)
- Lite/Layout/FontRegistry.cs
- Lite/Layout/PlatformFonts.cs
- Lite/Drawer.Text.cs (text painting; the list-marker members belong to lane G, TbG from batch 7)
- From batch 7 (Bd folded in): Lite/Layout/Bidi.cs, Lite/Layout/BidiClassTable.cs, and `ReorderForBidi` with its
  helpers in BoxEngine.Inline.cs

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
- `floats-line-wrap-shifted-001` (WPT, on F.txt since batch 4): CSS 2.1 §9.5.1 rule 6 places the float after the line a wrapped `<nobr>` run was broken into; the break re-entry is in `BoxEngine.Inline.cs`, and the case also sizes its boxes in `ch`. F did not take it. From lane F (batch 6).
- `escapes-001` (official + WPT): the failure diagnostic (green background) holds; the twin against `ref-green-background.xht` differs because the test's `font-family: "\"", '\'', serif` picks a different fallback face than the reference's default serif, so the white-on-green box metrics differ — font fallback, from lane S (batch 4).
- `c25-pseudo-elmnt-000` (official + WPT): the invalid `p:first-line.two` is rejected by the selector validator; the remaining diff is the `:first-line` split painting (green background/white text on the first line) — from lane S (batch 4).
- `escaped-newline-001` (official + WPT): the `:before` content's escaped newline and `\00000a` leave a real newline and indentation that normal white-space should collapse to one space (`Filler Text Filler Text` on one line); the render keeps two lines — generated-content whitespace, from lane S (batch 4). Also listed in G-generated.md.
- `bidi-009b` (official + WPT): with the anonymous-cell line-height fixed (Bd `05bd4a73`, which moved `bidi-009a`), the remaining diff is 'letter-spacing' at an inline element boundary: the reference (`bidi-005b-ref`, `white-space: pre`) paints 'k' (end of a span) and 'l' with no letter-space between them, and the test drops the overflowing 'm'. From Bd.
- `bidi-breaking-002` (official + WPT): with the RLM ink gone (Bd `0f6e352a`) only the `<bdo>` control boxes differ. Their Hebrew letter is not in Consolas: `IntrinsicSizer.TextMinMax` measures it with `font.MeasureText` (the primary face's .notdef advance) while line layout measures the fallback face (`TextMeasure.MeasureRun`), so the shrink-to-fit float is narrower than its own line and the trailing `&nbsp;` wraps to a line of its own. Switching `TextMinMax` to `MeasureRun` widens the float, but the bidi-override paint path then re-wraps the second line at paint time (its `ת` drops below the box), breaking `bidi-breaking-001`'s first box that matched before — so it was not landed. Needs layout and the override paint path to agree on fallback widths. From Bd.
- `first-line-selector-016` (official + WPT): fixed on lane S — the `span, div:first-line` list no longer neutralizes whole, the `span` part reaches the cascade; both copies reach their reviewed MANUALPENDING status (the fail-closed selftest no longer sees the red). From lane S.

- `text-indent-rtl-001`, `text-indent-rtl-002` (official + WPT): `Drawer.Text.cs:398` skips
  `textIndent` when `node.GetDirection() == "rtl"` instead of subtracting `textIndent` from `drawX`
  (§16.1) (from Bd).
- `white-space-bidirectionality-001` (official + WPT), `white-space-collapsing-bidi-001`, `-002`
  (WPT): §16.6.1 Phase 1 consecutive-space collapsing runs in `BoxEngine.Inline.cs:860` *after*
  `ReorderForBidi` instead of before it (from Bd).
- `text-align-bidi-008..011` (official + WPT): wrapped/justified RTL lines need per-line bidi
  reordering in `DrawWrappedText` (`Drawer.Text.cs`), and last-line RTL justify falls into
  left-align (from Bd).
- `bidi-002`, `bidi-004`, `bidi-008.xht`, `bidi-009.xht`, `bidi-009a/b`, `bidi-010.xht`, `bidi-010a`:
  §8.6 multi-fragment wrapper boxes for split inlines and wrapped-line bidi assembly (from Bd).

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

- `css/CSS2/box-display/containing-block-017.xht`, `containing-block-018.xht` and their official twins (4): an inline fragment with a NEGATIVE margin gets a box 35px too wide. `FlushWrapperFragments` (BoxEngine.Inline.cs ~1206) takes the content edge as `rect.Left + margin.Left + padding.Left + border.Left` (mirrored on the right), but `rect` — the union the line layout folded — does not contain a negative leading/trailing margin (the edge item's span is empty there). `#tl-control` (`margin-left: -50px; padding: 20px 15px; border-top: 30px solid red`) gets the 65px-wide box [81.15..146.15] where its border box is [116.15..146.15]; `margin-right: -50px` (`#br-control`) mirrors it: [350.57..415.57] instead of [350.57..380.57]. The red controls are then 35px wider than the 30px green squares that must cover them: 2100 red pixels stay in 017/018 after lane P's §10.1 containing-block fix (was 3775/3900). The strip should span the fragment's padding box only. (from lane P)
- `css/CSS2/box-display/containing-block-018.xht` (WPT): under `direction: rtl` an inline's START-side border and padding are reserved on the wrong side. `#test` (`border: 5px solid; padding: 50px`) has the padding box [511.15..556.15] on BOTH lines; the first fragment's must be [506.15..556.15] (line 1 starts at the right content edge 506.15; padding then border to 561.15) and the last fragment's [456.15..506.15] (line 2 ends at 506.15, less the 50px end padding). The leading edge's box parts belong on the right under rtl (`FlushWrapperFragments` / the edge item's span). Lane P's containing block reads the first and last fragments' padding edges, so it follows these boxes once they are right. (from lane P)
- Not a case — a one-line request in your file. Appendix E step 10 now queues an outline while its stacking context paints and draws the queue once the context's content is done (lane P, `Drawer.cs`: `PaintOutline`, owned by the context root in `PaintNodeInner`; outline-layout-002 passes). All seven call sites in `Drawer.cs` go through `PaintOutline`; the eighth is yours: `Drawer.Text.cs` 52, the P/H/LABEL text-block path, still calls `DrawOutline` directly, so an outline on a `p` or a heading paints with the box's own decorations while one on a `div` paints last. Please change that call to `PaintOutline` (same signature). No failing case is known for it yet. (from lane P)
- `content-counter-009` / `content-counters-009` (official + WPT): `TextMeasure.CreateFont` only
  tries system font fallback for `text.Length <= 20`; the long Georgian reference line stays in a
  face without Georgian glyphs (tofu) while the short generated counters render (lane G).
- `c542-letter-sp-001` (official + WPT): the Ahem stripes break at line boundaries (lane G).
- `content-height-005` (WPT): inline-level content height from the primary font (lane G).
- `content-174` (WPT): a `white-space: nowrap` generated box wider than its parent paints its
  background only for the first ~5em (lane G).

- From lane V (batch 3), `border-001/003` (official + WPT): the test render is a correct hollow
  square (black 25px / blue 5px border). The maintained reference draws the left and right stripes
  with Ahem text plus `word-spacing`; our reference render mis-wraps and leaves one extra glyph
  stripe at x≈260 (visible in `wpt-reference-border-001-*-expected.png`), so the pair never matches.
  This is the reference's Ahem text layout, not the border painter.
- `intrinsic-size-float-and-line` (WPT) and `table-valign-001` (official, handed to F by Tb): `IntrinsicSizer.ContentMinMax` takes the MAX of float widths, so floats that sit beside each other and beside the line's inline content in max-content are under-measured. A shrink-to-fit float holding a 100px right float plus a 100px inline-block measures 100 (min-width 150 wins), so the inline-block wraps below and the red shows. Max-content should sum the floats on each side since the last block-level box or clear, plus the line's own max. Your file; F can take it if you prefer (tell F's notes). (from F)
- `css/CSS2/positioning/abspos-float-with-inline-container.html` (WPT): `span { position: relative; padding-left: 100px }` holds only white space and a float (which holds the abs box, `left: 0; right: 0`). §10.1 makes the span's padding box the abs box's containing block, 100px wide, but the line layout records no `InlineFragmentBoxes` for a wrapper whose in-flow content is only its edges: the empty-span strut path (`IsEmptyNonReplacedInline` + `Children.All(RendersNothingInline)`) does not take a span with a float or abs child, and the general path folds fragments only from text. The abs box gets a 0-wide containing block and paints nothing. Lane P's `ContainingBlockOf` reads the fragments; it needs the span's padding box on its line (x 8..108 at the line top). (from lane P)
- `css/CSS2/positioning/abspos-inline-007.xht` (WPT): rendered through the conformance server (Ahem loaded), the test loses the 1px black borders of its three `position: relative` spans and wraps the first line (a 120px bar on a second line), where the reference keeps one line with three bordered boxes. The abs squares follow the spans' fragments, so the line layout of an inline holding inline-blocks comes first. (from lane P)
- `css/CSS2/positioning/absolute-non-replaced-width-028.xht` (WPT, on P.txt), with its passing siblings `float-non-replaced-width-013` and `inline-block-non-replaced-width-005`: `IntrinsicSizer.ContentMinMax` gives an image its natural width (50px) and ignores its `height: 100%` against the scroll box's definite 100px height. §10.3.2 / §11.1.1: the image is (100px - the 8px horizontal bar) x 5 = 460px wide, and the shrink-to-fit box takes that width plus the vertical bar's gutter. All three boxes come out 50px wide around a 500x100 image. The float and inline-block siblings pass only because those paths keep no scroll state, so the judge sees no active thumb; the abs box keeps one (thumbs at 91%/33%) and fails. The fix needs the container's height in the intrinsic measure (your file); lane P will then lay the abs box's children against its scrollport height. (from lane P, batch 5)
- `vertical-align-122` (WPT), second row, after lane S batch 5 (`ead2225f`): the canvas is now an inline replaced box sized 80x40 by `.wrapper > canvas`, so the canvas part of the hand-in is done. What is left is line layout: an inline-block whose only content is a replaced element SURROUNDED BY WHITESPACE (a newline and indent before and after the `<canvas/>`) gets a baseline one line (20px) lower, so the `middle`/`bottom` wrappers sit at y=124 instead of 104. An `<img>` does the same; without the whitespace both are right. Probe: 3 inline-blocks with `border:1em solid` holding `<img style="width:4em;height:2em">`, vertical-align baseline/middle/bottom - with whitespace the middle one drops 20px. From lane S (batch 5).
- `white-space-normal-004` (official + WPT): fixed on lane Tb in batch 5, no action needed. `8cca7042` keeps the edge spaces in `TableEngine.MeasureIntrinsic`, so the cell is 380px (19em). `ef54e03b` edits `BoxEngine.Inline.cs`: the fit test trims a text item's leading space when the line's last content item already ends with a collapsible space (`FollowsCollapsibleSpace`), the same look-back the cross-boundary collapse uses. Without it, `ÉXXÉ <span> </span> ÉXXÉ` wrapped its last word out of an exact 19em line. Noted so the merge is expected. — from Tb
- `table-vertical-align-baseline-009` (WPT): fixed on lane Tb in batch 5, no action needed. `cdb5a4fa` edits `IntrinsicSizer.cs`: the pending boundary space in `FlattenInline`/`AppendTextToken` is now a width taken from the box it came from (`ArmBoundarySpace`), not `SpaceWidth` of the atom that follows. A `font-size: 0` float holding two 50px spans measured 150px against its 100px line. Every lane's pass list + canary 16,258/16,258 and every route list no fail on it. Noted so the merge is expected. — from Tb
- `character-representation-001` (official + WPT): the paint log draws both U+611B 愛 runs (the `div:before { content: "\611B" }` one and the literal one) with `face=Arial`, which has no CJK glyph, so the page shows two identical .notdef boxes; SimSun, MS Gothic and Malgun Gothic are installed. The font-fallback gap is T's (§15.5: a character the first family lacks falls through the list to a font that has it). J's judge reads the pair once real glyphs paint: the `lines-same` read still sees 0 bands for the 1px-outline boxes. From J (batch 5).

- `margin-percentage-inherit-001` (official html4 + WPT, on P.txt): the margins, `inherit` and the abs-pos overlay are right; the green paints 163 rows where the reference has 164. `#child`'s one line box (a 100px image on the baseline, `font: 1em/1.25 serif`) is 103.39px: the image plus the font's 3.39px descent only. §10.8.1: the strut is an inline box of 'line-height' (20px), so below the baseline it reaches descent + half-leading (about 4.4-4.6px; browsers give 104). The strut's half-leading below the baseline is missing when a taller atomic inline sets the line's ascent. (from P, batch 6)
- `margin-em-inherit-001`, `padding-em-inherit-001` (official html4 + WPT, on S.txt): the cascade half is done since batch 2 (`#child` takes the parent's computed 56/84/28/112px), and the only diff left is the bottom rows of the green box: `#child`'s one line box (a 100px image on the baseline, `font-size: 40px`, `line-height: normal`) is short of the reference's `height: 194px` by 2px. Our line box is the image plus the serif descent (8.48px at 40px); the reference needs about 10px below the baseline. Same family as the `margin-percentage-inherit-001` line above (§10.8.1 strut below the baseline when a taller atomic inline sets the ascent). Re-probed on `15d28521`: the green box ends at y=309 against the reference's 311. From S (batch 6).
- `c5506-padn-t-000` (official + WPT, your "Handed in" line 84 and S's list): fixed on lane S in batch 6 (`15d28521`, `Parser.Cascade.cs`): dropping the illegal `padding-top: -20px` also removed the rule's `{`, so `.five` and `.control` were lost. Both copies pass; no action needed. From S (batch 6).

## Edits outside owned files

- `Lite/Extensions/DrawCommandExtensions.cs` (batch 3, commits ef8345e9 / d7702af1): the
  font-family list matcher treats an unquoted CSS-wide keyword as reserved (CSS Fonts 4 §2.1.1,
  font-family-rule-011); `CapitalizeText`/`ContinuesAWord` run UAX #29 word boundaries and a
  `<br>` sibling starts the next word (§16.5, text-transform-cap-003, c545-txttrans-000).
- `Lite/Layout/BoxEngine.Block.cs`, `BoxEngine.Floats.cs`, `BoxEngine.Positioned.cs`,
  `FlexEngine.cs`, `TableEngine.cs`, `Drawer.cs` (commit 7f882a8a): each engine's
  `WrapText`/`WrapTextWithFirstLine` call passes its node, so every wrap measures per-character
  fallback faces exactly as the painter draws them (§15.3).

- `Lite/Layout/TableEngine.cs` (batch 5, commit 1358130f, lane Tb): `MeasureIntrinsic`'s cell
  text widths go through `IntrinsicSizer.Advance`, so §16.4 letter-/word-spacing counts in the
  column widths. Without it the wrap-fit commit lost word-spacing-applies-to-006..011/-014
  (official + WPT). Tb-pass 1847/1847.

- `Lite/Layout/BoxEngine.Positioned.cs` (batch 4, commit d1296faf, lane P): an abs-pos box
  with a specified `width: 0` no longer shrinks to fit (§10.3.7: only `auto` does). Without it
  the float max-content commit lost inlines-013 (official + WPT). P-pass 1258/1258.

- `Lite/Layout/BoxEngine.Normalize.cs` (batch 6, commit 04c84331, lane Tb): `SplitInlineByBlocks`
  uses `HasNonZeroInlineEdge` (any non-zero horizontal margin, padding or border, not their net
  sum) so an empty trailing piece whose 200px border-right cancels against a -200px margin-right
  keeps its line box (§9.2.1.1 / §9.4.2, margin-right-114). Tb-pass 1860/1860.

- `Lite/Parser.cs` (batch 6, commit 76de047b, lane S): 1-line edit in `CollectFontFacesFromRules`
  passing `ffRule.Range` (`unicode-range`, CSS Fonts 3 §4.5) to `FontRegistry.Register`. Every
  lane's pass list verified on tip `c4208570` (0 losses). **HTML5 gate not rerun (lane rules).**

- (batch 7) `Lite/Layout/BoxEngine.Block.cs` (lane FP's), `7a044082`: one argument. The `LayoutInlineRun` call
  passes the run's offset below the content-box top when the run opens the container's first line
  (`opensFirstLine`), so line layout can record `FirstLineEdges`. No behaviour change.
- (batch 7) `Lite/Models/LayoutNode.cs` (shared), `7a044082`: the `LineEdges` record and the
  `LayoutNode.FirstLineEdges` property.

## Progress

### 2026-12-15 — Batch 8 (wave 1): every decorating box draws its own line (§16.3.1); the gap, the snap and the ::first-line background re-measured and parked

One engine commit on `css21/b8-t`. `T.txt` 0/79 -> 10/79, and every regression list holds: T-pass 2533/2533,
canary 960/960, T-route 79 (65 manual-pending, 14 unsupported, 0 fail).

- **§16.3.1 — a decoration belongs to the box that declares it** (`Drawer.Text.cs` `DrawTextDecorations` and
  `BaselineDrop`, `DrawCommandExtensions.cs` `DecoratingBoxes`/`HasOwnDecoration`). The old painter drew the
  decorations of the *run*: its own font, its own colour, its own baseline. §16.3.1 says the lines "must be
  derived from the 'color' property value of the element on which 'text-decoration' is set", so a `div`'s green
  strike runs across a blue `span` in the div's green, at the div's font position about the div's baseline.
  - `DecoratingBoxes` walks from the text up to the first float, absolutely positioned box or atomic inline
    (which keeps its own decoration but carries it no further), across `SplitFrom` for a box split over lines,
    and stands a `#first-line` proxy in for its block.
  - `BaselineDrop` re-bases a `vertical-align: sub/super/<length>` descendant onto the decorating box's
    baseline (§10.8.1), so the line stays where the decorating box put it.
  - **Painting order (§E.2):** the decorations paint *before* the line's glyphs, so a descender overlaps the
    underline it runs through — `painting-order-underline-001` puts the div's red underline under the green `p`
    descenders and passes only in this order.
  - **A decoration is a rectangle, not a stroke:** solid, on the device pixel grid, at the font's underline
    thickness. An antialiased 4.7px `overline` at a fractional y blended into #bfbfbf rows and read as grey
    (`text-decoration-position-001` states "one short straight horizontal black line").
  - **Moved:** `text-decoration-070`, `-089`, `-color-002`, `-thickness-001` (official + WPT each),
    `text-decoration-position-001` (WPT), `text-decoration-va-sub-super-001` (WPT).
  - **Still failing in the cluster, honestly:** `text-decoration-va-sub-super-003` (WPT). The strike belongs to
    the 4em `#striken` span, so it sits ~19px above the line's baseline; the case states the line must appear
    *under* the 0.4em `vertical-align: super` text. In browsers that happens because their `super` offset is
    ~0.34em of the **parent's** font-size (22px here), which puts the raised baseline above the strike. Lite
    raises `super`/`sub` by 0.15em of the **element's own** font-size (3.8px here), so the raised text stays
    below the strike and the line reads as "above". §10.8.1 leaves the offset to the UA, so this is a UA-value
    change with a corpus-wide blast radius (`c544-valgn-*`, `vertical-align-sub/super-001` on J's list): it
    needs a pass-list run of its own before it lands.

- **Parked 1: paint-time pixel snapping of inline content areas.** Rebuilt (the batch-7 "next step": the content
  area, its background and borders move with the glyph baseline's device-pixel snap), unit-tested
  (`InlineSnapTests`: 100 fractions of a pixel, and a scaled canvas snapping to device pixels), and measured:
  T.txt gains nothing from it but `text-decoration-position-001`'s grey overline (the rectangle painting fixes
  that on its own), it clears `font-144`'s red row on the route list, and it **loses 12**:
  `inline-formatting-context-002..007` (css/CSS2/linebox + css21-official/html4), with 005/006 on the canary
  too. Cause: the test draws an inline background and the reference a float block; snapping one and not the
  other moves the reftest halves a row apart. It has to land together with device-pixel snapping of painted
  **block** boxes. Patch: [patches/t-b8-paint-snapping.diff](patches/t-b8-paint-snapping.diff) (units included).

- **Parked 2: the `normal` line-gap patch.** Rebuilt from the batch-7 description (`TextMeasure.LineGap` off the
  `hhea` table — `SKFontMetrics.Leading` reports a fitted 0.016px for Ahem, which has no gap;
  `TextMeasure.NormalLineHeight` = ascent + descent + gap; the two struts stop overriding 'normal'; the content
  area takes half the gap each side). Units `NormalLineHeightTests` (4) passed. Measured on `T.txt`: **+16**
  (`c5502-imrgn-r-005`, `c5504-imrgn-l-005/006`, `c5505-imrgn-000`, `c5507-ipadn-r-004`, `c5509-ipadn-l-004`,
  `c5510-ipadn-000`, `margin-percentage-inherit-001`, each official + WPT) — and **−2 of this lane's own**
  (`c25-pseudo-elmnt-000` ×2, which needs the parked `::first-line` background) plus **two route-check units
  flip to false passes**: a half-pixel shift of the instruction paragraph re-rasterizes the deliberately broken
  renders, so
  `Css21GeneratedRouteChecksTests.GeneratedRoute_FigureLayoutReadsBulletsLettersAndTheBox` reads an 85px
  `list-style-type: square` marker as a bullet, and
  `Css21VisualRouteChecksTests.VisualRoute_LineReadingsKeepTheStatedOrderThicknessAndCount` reads two dotted
  borders as one dashed line. Handed to J (a judge must not depend on subpixel rasterization) and to the
  integrator (the patch needs block-box snapping and a full cross-lane pass-list read).
  Patch: [patches/t-b8-normal-line-gap.diff](patches/t-b8-normal-line-gap.diff).

- **Parked 3: the `::first-line` background (§5.12.1).** The fictional first-line inline is the outermost box on
  the line, so its `background-color` paints over the line's content area, under the text. It moves
  `c25-pseudo-elmnt-000` (official + WPT) and **loses four**: `first-line-selector-006` (official + WPT) paints
  red for `span:first-line, div:first-line` — §5.12.1 attaches `:first-line` to **block-level** elements only,
  so `FirstLineStylesOf` must ignore a rule that matched an inline box — and `first-line-pseudo-014/015`
  (official) show the fictional box's background has to be assembled per line **fragment** like any inline
  box's (their inner span is `vertical-align: top` at 1.25em, so one rect over the line's font area leaves red
  rows the Ahem squares do not cover). The style lookup also feeds `first-line-selector-006`'s red *text* path,
  which keeps passing only because no background paints. Patch:
  [patches/t-b8-first-line-background.diff](patches/t-b8-first-line-background.diff).

- **Checks (final head):** units 1130/1130 (the parked snap's two units went with it); css21 gate 52/0; wpt gate
  86 + 2; `T.txt` 10/79 (4 official, 6 WPT); T-pass 2533/2533 (1216/1216 + 1317/1317); canary 960/960
  (506/506 + 454/454); T-route 79: 65 manual-pending, 14 unsupported, 0 fail. The branch changes only
  `Drawer.Text.cs` (T's own) and adds two members to the shared style-getter layer
  `DrawCommandExtensions.cs`; the lists of the lanes that own a changed file hold on this head:
  FSV-pass 10143/10143 (5282/5282 + 4861/4861), R2-pass 2568/2568 (1233/1233 + 1335/1335),
  J-pass 484/484 (275/275 + 209/209).

### 2026-11-22 — Batch 3: per-character font fallback, inline-block baselines, UAX #29 capitalize
Six commits on `css21/b3-t` (`ef8345e9`, per-char fallback, the engines' wrap wiring, the
inline-block last-line baseline, the explicit-height fixup, `d7702af1` UAX #29 capitalize).

- **`ef8345e9` §15.3 / CSS Fonts 4 §2.1.1, an unquoted CSS-wide keyword is not a family name**
  (`DrawCommandExtensions.cs`): unquoted `default`/`inherit`/`initial`/`unset` never match a
  family; quoted they do. **Moved:** font-family-rule-011 (official + WPT).
- **Per-character fallback (§15.3, CSS Fonts 3 §5.2 step 8)** (`TextMeasure.cs`,
  `Drawer.Text.cs`, `BoxEngine.Inline.cs` measure wiring): `MixedRuns` splits a run so the
  primary face keeps every character it covers and each missing character takes the first face
  that renders it (the node's remaining families, then the system symbol fonts, cached per
  face/weight/style/list/character). `MeasureWithSpacing`, the wrap helpers and the painter's
  `DrawTextWithSpacing` all take the node and advance per segment, so layout and paint agree.
  The old whole-run switch moved EVERY glyph of 'XXXX İ FAIL' out of Ahem because the fallback
  covered the rest of the run (fonts-012's stripes died); an all-missing run (Ţęşţ) resolves to
  the same face per character, so font-family-013/fonts-013 keep passing. **Moved:**
  fonts-012 (WPT). **Also moved by the follow-up wiring commit:** text-transform-bicameral-015,
  text-transform-bicameral-016 (official + WPT — their 5em centered pairs matched only when the
  painter's wrap measured the same advances as layout).
- **c84fcfb8 + 002a67c7 §10.8.1, an inline-block bases on its LAST in-flow line box**
  (`BoxEngine.Inline.cs`): the leaf branch derives the last line from the wrap itself (an
  explicit-height box's ContentBox.Bottom is the box's height, not its content's), the
  inline-children branch reads `FindLastBaselineY` instead of the first line, and the
  block-children branch lays explicit-height subtrees out before reading. **Test side fixed:**
  vertical-align-baseline-003 (arrows share the box's last line) and inline-block-valign-001 —
  both still fail on their REFERENCE side, handed to lane Tb (td vertical-align §17.5.3; the
  col-width hint §17.5.2.1). inline-block-baseline-016 stays passing.
- **`d7702af1` §16.5, 'capitalize' words run UAX #29** (`DrawCommandExtensions.cs`): opening
  punctuation starts a word, Mid separators (don't, x.x) keep one, combining marks extend, and a
  `<br>` sibling starts the next word. **Moved:** text-transform-capitalize-003 (official + WPT)
  and c545-txttrans-000 (official + WPT).
- **Handed to other lanes:** S (invalid-characters-002..004 ×6, font-147), Tb
  (vertical-align-applies-to-007 ×2; the reference-side table gaps of
  vertical-align-baseline-003 ×2 and inline-block-valign-001 ×2; the table-height-algorithm-013/
  014 ink-top judge note), J (font-family-015), F (float-nowrap-7 — its float-in-nowrap fix
  gates the `ch` fix).
- **Still failing (102 of the queue's 114; 11 pass, 1 manual-pending), honestly:**
  - css1 "HI" 003 twins ×8 (c5502-imrgn-r-003, c5504-imrgn-l-003, c5507-ipadn-r-003,
    c5509-ipadn-l-003, official + WPT): the reference's default-font space is 4.448px where the
    snapped advance gives 4px — the I bar lands 1px short. Font-snap dependent; the default font
    cannot change before the font-matching-rule-009 ruling.
  - css1 image-row 1px shifts ×16 (c5502-imrgn-r-005/006, c5504-imrgn-l-005/006, c5507-ipadn-r-004,
    c5509-ipadn-l-004, c5510-ipadn-000, c5508-ipadn-b-003, official + WPT): the reference's strut
    descent below a 15px image is 3px where Lite's is 4px — Blink rounds ascent/descent to whole
    pixels and gives the floored half-leading to the ascent. Lite centres unrounded metrics
    (`ComputeAscent`); changing it re-snaps every line in the corpus (batch 2's reverted attempt
    lost 29 passes on the same seam) — needs the paint-side snap re-aligned first (the 6.J
    batch-2 hand-off).
  - css1 text/line-height twins ×4: c547-indent-001 (the 1px-indent read), c548-ln-ht-002 — same
    metric-snap family as the image rows; not attacked this batch.
  - `first-line-*` ×14: first-line-000 ×2, first-line-floats-002 ×2, first-line-pseudo-012/013
    (official only, undiagnosed beyond batch 1); first-line-selector-001 ×2 (an antialiased green
    read `#ff219021` — judge call); first-line-selector-007/008 ×4 (font shorthand / font-size /
    letter-spacing / text-decoration in ::first-line); first-line-selector-016 ×2 (`span,
    div:first-line` selector-list neutralization — lane S's 6.K item, handed there in batch 1).
  - white-space ×10: mixed-001/002 (mixed normal/pre boundary handling), normal-004 (U+FEFF +
    nbsp), normal-007 (the parser trims a whitespace-only `<span> </span>` to empty Text without
    setting TrimmedLeadingSpace), processing-054 (en quad) — official + WPT twins.
  - text-indent ×7: 012 ×2, 014 ×2, applies-to-003 ×2, percent-001 — undiagnosed beyond batch 1.
  - text-align-white-space ×6: 005/006/007/008 official, 006/008 WPT — nowrap/pre-line with
    text-align — undiagnosed.
  - letter-spacing-080/102 ×4, word-spacing-justify-001 ×2: justify across wrapped lines (the
    single-wrapped-item painter path, 6.A batch-1 note) — undiagnosed beyond that.
  - linebox ×8 (WPT): inline-negative-margin-001 (2/13 subtests: a negative margin-left span's
    line height 20 vs 10), line-height-123 (no green line below), line-height-oof-descendants-001
    (an empty abs/float span gives a line-height:0 line real height; the reference renders wrong
    too), line-height-203/206 (web-font woff ascent/descent — @font-face metrics),
    vertical-align-122 (undiagnosed).
  - inlines-011/012 ×4 (cats-on-bar): no green bar below the instructions — undiagnosed.
  - vertical-align-sub/super-001 ×4: the 6.A batch-1 antialiasing-fringe classification
    candidates — for lane J's exclusion/defect proposals, not engine work.
  - font-family-invalid-characters-002..004 ×6 + font-147: handed to lane S. font-matching-rule-009
    ×2: awaiting the user's serif-default ruling. font-size-116 (WPT): the alias-metrics vs
    rasterized-ink split, fully diagnosed in 6.J batch 2 (fix reverted on 29 pass losses).
  - Handed to other lanes: vertical-align-applies-to-007 ×2, inline-block-valign-001 ×2,
    vertical-align-baseline-003 ×2 (test sides fixed; reference-side table gaps — lane Tb);
    float-nowrap-7 (lane F).
- **Checks (final tree, commit d7702af1):** units 792 passed / 5 pre-existing vendor-checkout
  failures; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2; lane list 11 pass (5 official,
  6 WPT), 1 manual-pending (font-family-015), 102 fail of 114; T-pass 1982/1982; canary 963/963;
  F-pass 3562/3562; P-pass 1240/1240; Tb-pass 1788/1788; V-pass 3769/3769; J-pass 206/206.
  0 losses anywhere; 6 commits on the branch (`ef8345e9`, the per-char fallback commit, the
  wrap-wiring commit, c84fcfb8, 002a67c7, d7702af1).

### 2026-11-26 — Batch 4: rtl justify/overflow alignment, indent fitting, floats in max-content
Five commits on `css21/b4-t` over `794aaf56`. Setup for the worktree: junctions for
`Lite.Conformance/vendor/{wpt,acid,manifest-venv-3.15,html5lib-tests,test262}` to the main
checkout, and the build needs `-p:LiteQuickJsPrebuilt=true
-p:LiteQuickJsPrebuiltSource=C:/Repos/Lite/Lite.QuickJs/runtimes/win-x64/native/litequickjs.dll`
(no MinGW gcc here).

- **`5feaeb1c` §16.2 / CSS Text 3 §7.1** (`Drawer.Text.cs`): an unstretched `justify` line
  (last line, nowrap, pre/pre-wrap) is start-aligned, i.e. right under rtl. **Moved:**
  text-align-white-space-006 (official + WPT), -008 (official + WPT).
- **`21d7a6e0` CSS Text 3 §7.1** (`BoxEngine.Inline.cs`): a line too long for its box is
  start-aligned and overflows the end edge, so it overflows LEFT under rtl. **Moved:**
  text-align-white-space-005 (official; the WPT copy is not in the queue).
- **`8c7ba68c` §16.6.1 / §16.1** (`BoxEngine.Inline.cs`): a text item at the line start is fitted
  without its leading collapsible space; ' BlockA ' after a 6em indent no longer wraps to an
  empty first line. **Moved:** text-indent-014 (official + WPT).
- **`d1296faf` §10.3.7** (`BoxEngine.Positioned.cs`, lane P's file): `width: 0` on an abs-pos box
  is a used width of 0, not shrink-to-fit. Keeps inlines-013 (official + WPT), which the next
  commit would otherwise have lost.
- **`570ad81e` §10.3.5 / §9.5 / §16.1** (`IntrinsicSizer.cs`): a float among inline content adds
  its outer width to the run's max-content (floats side by side sum), and the first-line indent
  goes to the first unit of line content. **Moved:** text-indent-012 (official + WPT).
- **Diagnosed, not fixed:**
  - text-align-white-space-007 (official only, dropped from WPT): expects the pre-wrap trailing
    space on the visual RIGHT of an rtl line, against UAX #9 L1. A judge/exclusion candidate for J.
  - text-indent-percent-001 (official only): takes 10% of the containing block (500px, CSS 2.1);
    Lite resolves it against the box's own width (300px, CSS Text 3). Needs a ruling on which
    basis to follow.
  - text-indent-applies-to-003 (both): the list-item's marker sits 2em too far left of the
    indented first line (the reference uses padding-left: 2em).
  - A single overflowing word's re-measured item gets `ContentW = availW`
    (`BoxEngine.Inline.cs` ~1000), so its span box is clipped to the band; no failing case
    known yet.
  - Not started this batch: white-space-mixed/normal/processing, letter-spacing,
    word-spacing-justify, css1, linebox, first-line, and the parked snap and rasterized-ink items.
    Their batch-3 diagnoses above still stand.
- **Handed to other lanes:** none new.
- **Checks (tip `570ad81e`):** units 864/864; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2;
  lane list 9 pass / 87 fail of 96 (baseline 0/96; the 9 are listed above); T-pass 1999/1999;
  canary 963/963; T-route 203 (185 manual-pending, 18 unsupported, 0 fail); cross-lane P-pass
  1258/1258, F-pass 3586/3586, Bd-pass 270/270. 0 losses. Before d1296faf, T-pass read 1997/1999
  (inlines-013 ×2), which is why that commit sits before the sizer change.

### 2026-11-29 — Batch 5: spaced line breaking, ::first-line fonts, whitespace-only spans
Six commits on `css21/b5-t` over `09f649f8`. Lane list 0/87 -> 14/87; 0 losses on every list.

- **`baf3fc3f` §16.4 / §10.3.9** (`IntrinsicSizer.cs`): the intrinsic text widths count
  letter- and word-spacing (`IntrinsicSizer.Advance`: `MeasureWithSpacing` for spaced text, the
  plain advance otherwise). Keeps word-spacing-applies-to-005 (official + WPT) once the wrap
  fit below counts spacing.
- **`1358130f` §17.5.2 / §16.4** (`TableEngine.cs`, lane Tb's file): the cell text widths use
  the same measure. Keeps word-spacing-applies-to-006..011 and -014 (official + WPT).
- **`cd5d0e18` §16.4** (`TextMeasure.cs`): `WrapCollapsed` fits lines on the spaced width
  (`TextMeasure.MeasureLaidOut`). **Moved:** border-001, border-003 (official + WPT; the
  reference's Ahem `word-spacing: 3em` lines held three glyphs), word-spacing-justify-001
  (official + WPT). Before the two commits above it lost the 16 word-spacing-applies-to cases
  on T-pass (inline-block and table-cell shrink-to-fit measured unspaced), so they land first.
- **`f3108956` §5.12.1** (`BoxEngine.Inline.cs` `FirstLineTextNode`, `TextMeasure.cs`
  `WrapTextWithFirstLine`, `Drawer.Text.cs`): a block's own ::first-line font, line-height,
  spacing and decorations break, size and paint its first line. A synthetic `#first-line` node
  carries the declarations over the block's own (parented to the block so font-size, weight and
  line-height inherit). Inline and float content keep the old path. **Moved:**
  first-line-selector-007, first-line-selector-008 (official + WPT).
- **`4c8d001c` §15.3** (`TextMeasure.cs`): `SegmentFont` applies the same Ahem grid-fit
  (aliased edging) as `CreateFont`; a run that falls back for one character drew its Ahem
  segments antialiased on the fractional top row. **Moved:** white-space-processing-054
  (official + WPT).
- **`db408de4` §16.6.1** (`BoxEngine.Inline.cs`): an empty inline element whose source text is
  only collapsible white space (`<span> </span>`, which the parser trims to nothing) emits one
  collapsible space item after its strut, folded onto its own box; the line loop collapses it
  with its neighbours, so the first one survives in its own background. **Moved:**
  white-space-normal-007 (official + WPT).
- **Handed to other lanes:**
  - Tb: white-space-normal-004 (official + WPT): `TableEngine.MeasureIntrinsic` drops each
    leaf text's boundary spaces; the cell is 320px against `IntrinsicSizer`'s 380.
  - J: inlines-011/012 (official + WPT): `cats-on-bar` needs an 8px green bar; the only green
    is the 3-4px strut descent under an opaque image.
  - S: letter-spacing-102 (official + WPT): a script-set `letter-spacing` on an ancestor is not
    inherited by the descendant's own computed style (`GetSpacing` reads only the node's own
    overrides).
- **Still failing (73), honestly:**
  - Not reached this batch: white-space-mixed-001/002 (official + WPT), letter-spacing-080
    (official + WPT; its reference places the second box at 1em + 96px against the test's
    7em, needs a look), the linebox WPT set (line-height-123, line-height-oof-descendants-001,
    vertical-align-122, line-height-203/206), first-line-floats-002, first-line-pseudo-012/013,
    first-line-selector-001 (judge colour read), text-indent-applies-to-003, text-indent-percent-001.
  - The css1 metric-snap families (c548, c5502..c5510; 26 cases) and font-size-116: unchanged,
    batch-3 diagnosis stands (needs the paint-side snap re-aligned first).
  - Already routed by earlier batches but still on the list: font-family-invalid-characters-002..004
    and font-147 (S), vertical-align-applies-to-007 and vertical-align-baseline-003 (Tb),
    vertical-align-sub/super-001 (J), text-align-white-space-007 (J). font-matching-rule-009
    waits on the serif-default ruling.
- **Checks (tip `db408de4`):** units 912/912; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2;
  lane list 14 pass / 73 fail of 87 (base 0/87); T-pass 2010/2010; canary 963/963; T-route 205
  (187 manual-pending, 18 unsupported, 0 fail); Bd-pass 296/296; Tb-pass 1847/1847; G-pass 1847/1847; F-pass 3601/3601; P-pass 1272/1272; S-pass 1213/1213; V-pass 3782/3782; J-pass 340/340 (every lane's list, since db408de4 changes inline white-space collapsing everywhere).
  Per commit: `cd5d0e18` (with the two before it) ran the full chain plus Tb-pass 1847/1847;
  `f3108956` ran it plus Bd-pass 296/296; `4c8d001c` and `db408de4` ran units, the targeted
  white-space/font list (976 cases, no loss) and then the full chain above on the tip.

### 2026-12-02 — Batch 5, continued: first-line floats, inline-block pre-measure
Two more commits on `css21/b5-t`. Lane list 14/87 -> 16/87; 0 losses on every list.

- **`e0d5cd62` §5.12.1** (`Drawer.Text.cs` `DescendsFromFloat`): only a float whose parent is not an
  inline element escapes ::first-line; one nested in an inline on the first line inherits through it.
  **Moved:** first-line-floats-002 (official + WPT); first-line-floats-001/003/004 keep passing.
- **`9dd68e13` §10.3.9 / §10.6.6** (`BoxEngine.Inline.cs`): the inline-block height pre-measure
  passes `MeasureBlockHeight` the margin-box width; it passed the content width, and LayoutBlock took
  the box's borders/padding off again, so a 1em-bordered box wrapped its 80px line at 40px. No case
  moves alone (vertical-align-122's canvas row remains, handed to S).
- **Handed to other lanes:** F: line-height-oof-descendants-001 (a 0-tall line box with text must
  stop margin collapse-through, §9.4.2/§8.3.1; both renders collapse). S: vertical-align-122's
  canvas row (`Parser.cs` forces `<canvas>` to block and pins its attribute size over author CSS).
- **Diagnosed, not fixed:** white-space-mixed-001/002 (official + WPT) lose and misplace lines at the
  `pre`/`normal` span boundaries (one extra line and the 'x x x' row shifted); not started.
  text-indent-applies-to-003 and letter-spacing-080 as noted above.
- **Checks (tip `9dd68e13`, both commits built together):** units 914/914; css21 gate 51 + 1
  expected-fail; wpt gate 86 + 2; lane list 16 pass / 71 fail of 87; T-pass 2010/2010; canary 963/963;
  T-route 205 (187 manual-pending, 18 unsupported, 0 fail); Bd-pass 296/296; Tb-pass 1847/1847;
  G-pass 1847/1847; F-pass 3601/3601; P-pass 1272/1272; S-pass 1213/1213; V-pass 3782/3782;
  J-pass 340/340.

### 2026-12-03 — Batch 6 (wave 1): inline-block baselines, text-align-last, cancelling edges, CJK fallback, WOFF + unicode-range, nowrap overflow, mixed white-space
Nine engine commits on `css21/b6-t` over `67ef22a8`. Lane list 0/80 -> 13/80 (plus cross-lane hand-in passes: `bidi-breaking-002` ×2, `content-174`, `content-height-005`); 0 losses on every pass list and the canary.

- **`a80c39c7` §10.8.1 / §16.6.1 / §9.4.2** (`BoxEngine.Inline.cs`): collapsed white space around a
  replaced child in an inline-block keeps an unplaced box top (0) and no longer sets the provisional
  content top, stopping the 1em border from being added twice to the baseline. **Moved:**
  vertical-align-122 (WPT).
- **`538a5dbd` CSS Text 3 §7.2 / CSS 2.1 §9.2.1.1** (`BoxEngine.Inline.cs`, `Drawer.Text.cs`):
  implement `text-align-last` (`LastLineAlign`) for the last line of each inline run, lines ended
  by a forced break, and block-in-inline pieces. **Moved:** block-in-inline-align-last-001 (WPT).
- **`04c84331` §9.2.1.1 / §9.4.2** (`BoxEngine.Inline.cs`, `BoxEngine.Normalize.cs` — lane Tb):
  check each horizontal margin/padding/border component individually (`HasNonZeroInlineEdge` /
  `NonZeroInlineEdgeSides`) so an empty trailing split-inline piece whose 200px `border-right`
  cancels against `-200px` `margin-right` keeps its line box and edge item. **Moved:**
  margin-right-114 (WPT).
- **`a2246fec` §15.3 / CSS Fonts 3 §5.2 step 8** (`TextMeasure.cs`, `IntrinsicSizer.cs`,
  `BoxEngine.Inline.cs`, `J-judges.md`): fall back to installed system fonts per character via
  `SKFontManager.Default.MatchCharacter` (so CJK U+611B paints real glyphs in
  character-representation-001 instead of Arial's `.notdef`), measure unspaced text through
  `TextMeasure.MeasureRun` in `IntrinsicSizer.Advance` (keeps `word-spacing-characters-002` ×2 on
  `T-pass`), and pass `node` in `BoxEngine.MeasureSlice` (keeps `bidi-breaking-001` ×2 on `Bd-pass`
  and fixes lane Bd hand-in `bidi-breaking-002` official + WPT).
- **`76de047b` WOFF 1.0 §3–§5 / CSS Fonts 3 §4.3, §4.5 / CSS 2.1 §10.8.1, §15.3** (`Woff.cs`,
  `FontRegistry.cs`, `TextMeasure.cs`, `Parser.cs` — lane S): unwrap WOFF 1.0 `@font-face` sources
  to sfnt, enforce `@font-face` `unicode-range` descriptors (clearing `s_charFaces` on document
  reset), and union used fallback faces' ascent/descent under `line-height: normal`
  (`NormalLineMetrics`). **Moved:** line-height-203 (WPT), line-height-206 (WPT); keeps
  line-height-205 (and 201..206) passing.
- **`019631fd` §10.6.1 / §11.1 / §16.6** (`BoxEngine.Inline.cs`): do not re-wrap or clamp
  `ContentW` to `availW` for overflowing `white-space: nowrap`/`pre` or single-line unbreakable
  inline runs. **Moved:** blocks-018 (official + WPT), blocks-019 (official + WPT), and lane G
  hand-in content-174 (WPT).
- **`b9c19f12` §16.6.1** (`IntrinsicSizer.cs`, `BoxEngine.Inline.cs`): arm boundary space for
  whitespace-only inline spans (`HoldsOnlyCollapsibleSpace`) and flush armed boundary spaces when
  preserved (`pre`/`pre-wrap`) text arrives in `AppendTextToken`. **Moved:**
  white-space-mixed-002 (official + WPT).
- **`8ad9b4dc` §9.4.2 / §16.6 / CSS Text 3 §5.1 / UAX #14 LB7** (`BoxEngine.Inline.cs`): do not
  insert a soft wrap opportunity before a whitespace-only normal item or preserved (`pre`/`pre-wrap`)
  spaces, skip `Strut` markers in `BreakAllowedBefore`/`LastOpportunity`, and ignore empty text
  segments in `LineHasContent` so a trailing `\n` in `white-space: pre` adds no blank line.
  **Moved:** white-space-mixed-001 (official + WPT).
- **`c4208570` §10.6.1 / §10.8.1** (`BoxEngine.Inline.cs`): keep `InlineContentArea` at the
  primary font's ascent/descent around the line's baseline when `NormalLineMetrics` widens a
  `line-height: normal` line with fallback faces, and read `NormalLineMetrics` in
  `FindFirstBaselineY`/`FindLastBaselineY`. Fixes canary regression `content-height-004` (WPT);
  `content-height-001..005` all pass (including lane G hand-in `content-height-005`).
- **Handed to other lanes:**
  - J: `character-representation-001` (official + WPT) — both U+611B runs now paint identical real
    CJK glyphs; judge fails because it counts 5 ink bands on one 16px glyph.
  - J: `letter-spacing-080` (official + WPT) — test renders two crisp aligned boxes 120px apart
    (`6em` at `20px`); linked WPT ref `letter-spacing-007-ref.xht` uses `margin-left: 96px`
    (defective reftest link).
  - S: `c5506-padn-t-000` (official + WPT, bounced from F) — parser drops `.five` and all
    subsequent rules (including `.control { width: 100px }`) on `padding-top: -20px` (§4.2).
- **Still failing on `T.txt` (67 of 80), honestly:**
  - `c42-ibx-ht-000` ×2: inline background/border fragments paint all lines of `span` before
    descending into child `<em>` instead of line-by-line (Appendix E in `Drawer.cs`); deferred to
    next batch.
  - `c42-ibx-pad-000` ×2: the inline diagram already matches `css1test42a.png`; the left `<td>`
    is over-measured by `TableEngine.MeasureInlineIntrinsic` (explicit `width: 200px` child) —
    handed to Tb.
  - `c5505-imrgn-000` ×2 + the 26 css1 metric-snap twins (`c548-ln-ht-002`, `c5502..c5510`) +
    `font-size-116`: unchanged, parked behind paint-side metric-snap alignment. (`c5505-imrgn-000`'s
    two bars already match; diff is the 1px strut-descent shift against the image-swatch reference.)
  - `margin-collapse-020/021` ×4: geometry matches; 12pt serif ink-metric residue.
  - `first-line-pseudo-012/013` (official): optional `may` tests for `vertical-align` on
    `:first-line`. `first-line-selector-001` ×2: antialiased green `#ff219021` judge read.
  - `line-height-123` (WPT): the `<td>` line box is right (15px image + 2.44px strut descent);
    `TableEngine` measures `<td><img/></td>` 0px wide so the lime background paints nothing —
    handed to Tb.
  - `text-indent-percent-001` (official): CSS 2.1 vs CSS Text 3 basis ruling needed.
  - `font-matching-rule-009` ×2: still awaiting user's serif-default ruling (untouched).
  - Already handed to other lanes: `c5506-padn-t-000` ×2 (S), `font-family-invalid-characters-002..004`
    ×6 and `font-147` (S), `vertical-align-applies-to-007` ×2 and `vertical-align-baseline-003` ×2
    (Tb), `character-representation-001` ×2 (J), `letter-spacing-080` ×2 (J),
    `vertical-align-sub/super-001` ×4 (J), `text-align-white-space-007` (J).
- **Checks (tip `c4208570`):** units 963/963; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2;
  lane list 13 pass / 67 fail of 80 (base 0/80); T-pass 2037/2037; canary 963/963; T-route 205
  (187 manual-pending, 18 unsupported, 0 fail); Bd-pass 305/305; Tb-pass 1860/1860; F-pass
  3610/3610; P-pass 1288/1288; G-pass 1862/1862; S-pass 1216/1216; V-pass 3782/3782;
  J-pass 370/370. **0 losses across all 17,293 regression cases.**

### 2026-12-04 — Batch 6 (wave 1), continued: lane P's hand-ins in the inline files
Three more engine commits on `css21/b6-t` over `d08e883a`. None is on `T.txt` (it stays 13/80); they close
four of lane P's "Handed in" items that live in this lane's files. 0 losses on every pass list.

- **`68d1000b` §8.3 / §8.4 / §10.1** (`BoxEngine.Inline.cs` `FlushWrapperFragments`): when a negative
  horizontal margin makes an inline box's edge advance <= 0, the edge span is empty and was never folded
  into the wrapper's union rect, so the content edge already sits at `rect.Left`/`rect.Right`. The
  deflation by `margin + padding + border` ran unconditionally and subtracted the negative advance a
  second time: `#tl-control`/`#br-control` in containing-block-017/018 came out 65px wide against the
  30px green squares (2100 red pixels). The deflation is now floored at 0.
  **Moved (lane P hand-ins):** containing-block-017 (official + WPT) and containing-block-018 (WPT) from
  `fail` to `manualpending` with 0 red pixels. The official containing-block-018 twin is still `fail`
  with 1800 red pixels: under `direction: rtl` the split box's START-side border and padding are
  reserved on the wrong line (the first fragment's padding box must start at the right content edge).
- **`398b0bed` §10.1 / §9.4.2** (`BoxEngine.Inline.cs`): a non-replaced inline whose only children are
  white space and a float or an out-of-flow box took the general path, which folds fragments from text
  only, so an inline with `padding-left: 100px` recorded no `InlineFragmentBoxes` and the abspos box in
  its float resolved `left: 0; right: 0` against a 0-wide containing block. Such an inline now takes the
  empty-inline strut path when it has a non-zero horizontal edge (`HasNoInFlowInlineContent`); an
  edgeless one does not, so its zero-height line gets no strut (`EmptyRelativeInline_IsContaining-
  BlockAtItsLinePoint`).
  **Moved (lane P hand-in):** css/CSS2/positioning/abspos-float-with-inline-container.html (WPT).
- **`88279737` Appendix E step 10** (`Drawer.Text.cs:52`): the P/H/LABEL text-block path called
  `DrawOutline` directly; it now goes through `PaintOutline` like the seven call sites in `Drawer.cs`,
  so an outline on a `<p>` or heading paints after the stacking context's content (lane P's one-line
  request; no failing case was known for it).
- **No longer failing, from this batch's earlier commits:** `content-counter-009` /
  `content-counters-009` (WPT, lane G hand-in) pass since `a2246fec` (the `text.Length <= 20`
  fallback limit is gone: every uncovered character takes its own face).
- **Handed to other lanes:**
  - Tb: `c42-ibx-pad-000` (official + WPT) — `TableEngine.MeasureInlineIntrinsic` takes
    `Math.Max(cMax, w)` for a block child with an explicit `width: 200px`, so the cell measures ~580px.
  - Tb: `line-height-123` (WPT) — `<td><img/></td>` measures 0px wide, so the lime `<td>` background
    paints nothing under the image.
- **Not fixed, honestly:** `abspos-inline-007.xht` (WPT, lane P hand-in). The test's three
  `position: relative` spans lose their 1px borders and the first line wraps (a 120px bar drops to a
  second line) where the reference keeps one line of three bordered boxes. The spans hold `display:
  inline-block` children, so this is the relative-inline paint path in `Drawer.cs` (lane P's file), not
  line layout; left with lane P. containing-block-018's official twin: see above.
- **Checks (tip `88279737`):** units 966/966; css21 gate 51 + 1 expected-fail; wpt gate 86 + 2;
  lane list 13 pass / 67 fail of 80; T-pass 2037/2037; canary 963/963; T-route 205 (187
  manual-pending, 18 unsupported, 0 fail); Bd-pass 305/305; P-pass 1288/1288; Tb-pass 1860/1860;
  F-pass 3610/3610; G-pass 1862/1862; S-pass 1216/1216; V-pass 3782/3782; J-pass 370/370.
  **0 losses across all 17,293 regression cases.** (The first run of V-pass and J-pass was
  terminated from outside the test process, exit `0x40010004`, after the first four lists; both
  lists were re-run on their own to completion.)

### 2026-12-09 — Batch 7 (wave 1): Bd's logical space collapse, the first-line edge record; the metric snap re-diagnosed
Two engine commits on `css21/b7-t` over `9dc8e277`. `T.txt` stays 0/56 (the collapse moves cases on J's list); four
cases move elsewhere, `bidi-003` ×2 go as ruled. The metric-snap block was re-diagnosed and a fix that moves 16 of
its cases was built and measured, but it loses 5 regression cases, so it is parked as a patch (below).

- **`0f28c4c6` §16.6.1 phase I on the logical order (ruling 11)** (`BoxEngine.Inline.cs`, `Bidi.cs`): Bd's parked
  `bd-b6-logical-space-collapse.patch`, re-based on `1da6c254` (its nesting hunks had already landed).
  `ReorderForBidi` removes a collapsible space that follows another one, across inline-box boundaries and across the
  X9-removed RLE/LRE/RLO/LRO/PDF, before the reordering (`CollapseSpacesAcrossBoundaries`). The items it emits carry
  `SpacesCollapsed`, so the line loop does not collapse them again against their visual neighbour. Units
  `InlineRun_SpacesCollapseOnTheLogicalOrderBeforeReordering`, `InlineRun_SpacesCollapseAcrossExplicitBidiControls`.
  **Moved (on J.txt, not T.txt):** `white-space-bidirectionality-001` (official + WPT),
  `white-space-collapsing-bidi-001/002` (WPT). **Lost, as ruled:** `bidi-003` (official + WPT) on T-pass and R2-pass.
  Ruling 11 makes it defective `contradicts-target`; J records it. Its replacement `white-space-collapsing-bidi-003` ×2
  still passes.
- **`7a044082` the first line box's edges (TbG hand-in)** (`BoxEngine.Inline.cs`; one argument in `BoxEngine.Block.cs`;
  `LayoutNode.cs`): `CommitLine` records `LayoutNode.FirstLineEdges` (a `LineEdges`) on the block container whose run
  holds its first line box. X is relative to the content-box left edge and Y to its top:
  - `BandLeft`/`BandRight`: the line box's own edges, narrowed by the floats (§9.5), before 'text-indent' and
    'text-align';
  - `ContentLeft`/`ContentRight`: the inline content's extent after the indent and the alignment shift (centred,
    right, rtl; §16.1, §16.2);
  - `Top`, `Height`, `Baseline`.
  Null when the first line is inside a block child, or there is none. Units `LineEdgesTests` (3). No rendering
  change; `FirstLineStart` in `Drawer.Text.cs` (TbG's) can read it in place of the marker-slot guess that gives up
  on centred and rtl lines. Handed to TbG in `G-generated.md`.
- **The metric snap, re-diagnosed (29 cases; parked as `t-b7-normal-line-gap.patch` in the batch-7 shared notes
  folder).**
  - **Cause, for the image-row twins and `margin-percentage-inherit-001`.** `line-height: normal` is ascent +
    descent with no line gap (`GetLineHeight`, the strut, `InlineStrut`). §10.8.2 leaves 'normal' to the UA; every
    browser takes the font's line spacing, ascent + descent + the hhea line gap, so the strut keeps half the gap
    below the baseline. At the default 16px Arial that is 3.39 + 0.26 = 3.65px under a 15px or 100px image, and
    nearest-sampled images land on the next row, as the references' do. Lite's 3.39 lands a row higher.
  - **The patch.** 'normal' = ascent + descent + line gap (`TextMeasure.NormalLineHeight`). The gap is read from
    the font's `hhea` table (`TextMeasure.LineGap`), because an alias-edged Ahem strike reports a fitted 0.016px
    leading. The inline content area (§10.6.1, UA-defined) takes half the gap on each side
    (`TextMeasure.ContentArea`), so an inline under 'normal' is exactly as tall as a block line of its font. Without
    that, `inline-formatting-context-002..007` ×12 lose: their references draw a float block where the test draws
    an inline background. Units `NormalLineHeightTests` (2).
  - **Measured on T.txt: +16.** `c5502-imrgn-r-005`, `c5504-imrgn-l-005/006`, `c5505-imrgn-000`,
    `c5507-ipadn-r-004`, `c5509-ipadn-l-004`, `c5510-ipadn-000`, `margin-percentage-inherit-001`, each official +
    WPT.
  - **Measured on the regression lists: −5.** These are why it is parked (0-loss rule):
    - `bidi-border-collapse-004` (official + WPT, T-pass): the two tables must render identically;
    - `list-style-type-002` (WPT, canary): the hollow circle splits into 2 shapes;
    - `font-144` (WPT, T-route, manual-pending → fail): 96 red px, one row under span 'l';
    - `font-family-015` (WPT, T-route, manual-pending → fail): 11 red px.
    All four are subpixel placements, not wrong geometry. Arial lines become 18.4px instead of 17.875px, so every
    box below them sits at another fraction:
    - the same table or circle at a different fraction antialiases differently;
    - `font-144`'s Ahem spans are 16.016px tall (alias-fitted ascent + descent, `font-size-116`'s cause). Their
      background is placed from the unsnapped baseline, but `SnapToDevicePixelY` rounds the glyphs, and at the new
      fraction (386.49 + 16.016) the background's last row shows red.
    This is the seam batch 2 found (6J entry 9): paint snaps glyph ink while layout and backgrounds stay fractional.
    The other lanes' pass lists were not run on the patch.
  - **Next step.** Snap at paint the way browsers do. Line-box tops, inline content areas and atomic boxes go to
    device pixels together with the glyph baseline (`Drawer.cs`/`Drawer.Text.cs`, shared with P and TbG). Then land
    the patch and re-run every lane's pass list. Ahem has no line gap, so the Ahem suites are untouched by the patch
    itself.
  - **Still failing in the family after the patch:**
    - `c5502-imrgn-r-006` ×2;
    - the "HI" twins `c5502-imrgn-r-003`, `c5504-imrgn-l-003`, `c5507-ipadn-r-003`, `c5509-ipadn-l-003` ×2 each:
      the default font's space, 4.44px at 16px Arial, where the reference needs 5px; the UA default stays Arial
      (ruling 10);
    - `font-size-116`: the alias-fitted Ahem metrics;
    - `margin-em-inherit-001`, `padding-em-inherit-001` ×2 each: Arial at 40px reaches 9.13px below the baseline
      with the gap, and the reference's `height: 194px` needs 10. That is Blink's integer-rounded Times New Roman
      (asc 36 + desc 9 + gap 2, half-leading floored to the ascent).
- **Exclusion proposals for J** (in `J-judges.md`, "Handed in"):
  - `escapes-001` (official + WPT): the test's `font-family: "\"", '\'', serif` resolves to the serif face, but
    `ref-green-background.xht` declares no family. The pair matches only if the UA default family is serif;
  - `margin-collapse-020/021` (official + WPT): the test's `<p>` is `12pt serif` and the reference's is the
    default family. Ruling 10's reason (§15.3: the initial 'font-family' depends on the UA) covers both.
- **Not reached this batch, with what is known:**
  - `bidi-002` ×2, `bidi-004`: needs a per-line `Bidi.ReorderLines` pass in `CommitLine`, with §8.6 split-box
    edges on each visual fragment. `ReorderForBidi` still gates on single-line runs.
  - `c25-pseudo-elmnt-000` ×2, `escaped-newline-001` ×2, `c542-letter-sp-001` ×2, `c42-ibx-ht-000` ×2 (Appendix E
    per-line inline painting in `Drawer.cs`), `list-style-position-024` ×2 (an rtl inside marker), and
    `containing-block-018`. Also `absolute-non-replaced-width-028`, `abspos-inline-007` and
    `floats-line-wrap-shifted-001`. Their earlier diagnoses under "Handed in" stand.
  - `c42-ibx-pad-000` ×2 waits on lane S.
- **Checks:**
  - **`0f28c4c6`:** units 1031/1031; css21 gate 52/0; wpt gate 86 + 2; T.txt 0/56; T-pass 2365/2367 (`bidi-003` ×2,
    as ruled); canary 960/960; T-route 269 (251 manual-pending, 18 unsupported, 0 fail).
  - **`7a044082`:** units 1034/1034; gates 52/0 and 86 + 2; T.txt 0/56; T-pass 2365/2367 (the same two); canary
    960/960; T-route 269, 0 fail.
  - **Cross-lane on `7a044082`:** FP-pass 4937/4937; R2-pass 2380/2382 (`bidi-003` ×2, as ruled). The branch touches lane FP's `BoxEngine.Block.cs`
    and the shared `LayoutNode.cs`. R2 holds `bidi-003`.
