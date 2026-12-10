# Lane F: flow: block, margins, floats and clear (batch 3)

Merges 6.B ([6B-floats.md](6B-floats.md)) and 6.C ([6C-block.md](6C-block.md)). Branch `css21/b3-f`, worktree `C:\Repos\Lite\.claude\worktrees\b3-f`.
Case list `Lite.Conformance/artifacts/lanes/F.txt` (pass list `F-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 7 (lane FP)

Lanes F and P folded (README, "Batch 7"). Branch `css21/b7-fp`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f`,
base `ff765717`. Queue `FP.txt` (30 failing: 9 official, 21 WPT, from the `e3c6af6f` baseline), pass list
`FP-pass.txt` (4,951), route list `FP-route.txt` (275). Owned files: this note's and
[P-positioning.md](P-positioning.md)'s lists together. Reports: `Lite.Conformance/artifacts/b7fp/`
(`a1` = the inline-SVG commits, `b1` = ruling 12, `c1` = the branch tip, including every lane's pass list).

### Commits

| commit | what | spec | moved |
| --- | --- | --- | --- |
| `b004bb56` | equal vertical auto margins even when negative (ruling 19) | §10.6.4, §10.6.5 | `absolute-non-replaced-height-013` |
| `91f16a42` | an abspos box's static position follows its parent's 'direction', the over-constrained and negative-margin rules its containing block's | §10.3.7, §10.1 | with the two below: `absolute-replaced-width-030/031/032` |
| `95f835c4` | an inline `<svg>` root sizes from its width/height/viewBox like an SVG image; a missing attribute is no 300/150 hint | §10.3.2, §10.6.2, SVG 1.1 §7.12 | `inline-svg-100-percent-in-body`, `-intrinsic-size-100-percent-1/2`, `-margin-padding-border` (with the next) |
| `ae96be14` | inline `<svg>` painting: its own background/border/padding, percentage lengths, preserveAspectRatio | §8.3–§8.5, SVG 1.1 §7.8, §7.10 | (ruling 8, with the above) |
| `7c746814` | revert of `41dd2679`: an SVG document in an `<object>` is a replaced element again (ruling 12) | §10.3.2 | `replaced-intrinsic-003/004/005` ×2; `-002` ×2 turns red (ruled) |
| `692e48c6` | the style attribute outranks a matched rule's override-channel write | §6.4.3 | `c5525-fltwidth-003` ×2 |
| `a1e9364e` | an in-run float that does not fit drops below the line's top/bottom-aligned boxes too | §9.5.1 rule 7, §10.8.1 | `z-index-020` ×2 |

Each commit has its unit test, named in its message. Each test asserts the geometry or pixel the
old code got wrong; they were not re-run against the pre-fix engine.

### Edits outside owned files, for the merge

| file | owner | commit | edit |
| --- | --- | --- | --- |
| `Lite/Parser.cs` | – | `95f835c4` | SVG branch: a missing width/height attribute writes no override |
| | | `7c746814` | `<object>` branch: an SVG document loads as `node.Vector` (revert of `41dd2679`) |
| `Lite/Rendering/SvgRenderer.cs` | – | `ae96be14` | viewBox fit (`ApplyViewBox`), percentage lengths (`GetLength*`) |
| `Lite/Drawer.cs` (shared painting) | – | `ae96be14` | the SVG case paints `PaintBlockDecorations` first |
| | | `7c746814` | the OBJECT case paints a vector too (revert) |
| `Lite/Extensions/DrawCommandExtensions.cs` | – | `7c746814` | the object table-column fix-up counts a vector (revert) |
| `Lite/Parser.Cascade.cs` | S | `692e48c6` | `ProcessRules`/`ParseCssTextForFlexProps` skip a property the style attribute declares (`IsShadowed`, `InlineDeclarationsOf`) |
| `Lite/Layout/BoxEngine.Inline.cs` | T | `a1e9364e` | both `PlaceInRunFloat` calls pass `max(.., maxTopH, maxBottomH)` as the line height |

Shared painting (`Drawer.cs`) and the cascade (`Parser.Cascade.cs`) changed, so every lane's pass list
was read on the tip (below).

### Readings (branch tip `a1e9364e`, `b7fp/c1-*`)

All with `--suite css21-full --media screen --filter @…` unless named otherwise. One conformance process
at a time; no `wpt serve`, no baseline, no HTML5 gate.

| check | reading |
| --- | --- |
| units | 1,068 passed, 0 failed |
| gate css21 | 52 passed, 0 failed, 0 expected-fail, 0 unexpected-pass |
| gate wpt | 86 passed, 0 failed, 2 expected-fail, 0 unexpected-pass |
| `FP.txt` | 19 of 30 pass (was 0); `completed: true` |
| `FP-route.txt` | 267 manual-pending, 8 unsupported, no fail |
| `canary.txt` | 960 of 960 |
| every lane's pass list (FP, T, S, TbG, J, R1–R5; union 16,741) | 16,739 pass; the 2 fails are `replaced-intrinsic-002` official + WPT, the case ruling 12 calls defective |

Earlier readings: `a1` (after `b004bb56`..`ae96be14`): units 1,067/0, gates 52/0 and 86/0/2, `FP` 9/30,
`FP-pass` 4,951/4,951, canary 960/960, route 267+8. `b1` (after `7c746814`): units 1,066/0, `FP-pass`
4,949/4,951 (only `replaced-intrinsic-002` ×2), canary 960/960, `FP` 14/30, route 267+8. The readings
of `91f16a42`, `95f835c4` and `ae96be14` were taken on the three together (ruling 8 needs all three).
All seven ruling-8 cases also `--compare` MATCH 0 px against their references.

### Handed in (for the integrator)

- **Ruling 12, `replaced-intrinsic-001..005`** (after `7c746814`; official and WPT behave alike):
  - pass: `replaced-intrinsic-003`, `-004`, `-005` (×2 each);
  - fail: `replaced-intrinsic-001` (×2) — still fails, it failed before `41dd2679` too;
  - turn red: `replaced-intrinsic-002` (×2) — was in `FP-pass`, the case the ruling names defective.
  - `visudet/replaced-elements-all-auto` stays green. `css21-applicability.json` is not edited; row 12 is
    the integrator's.

### Still failing in `FP.txt` (11), with causes

| case | cause | goes to |
| --- | --- | --- |
| `abspos-024` ×2 | positioning is now right (green stripe at the right edge, no red: `--compare` differs only in the text line). The paragraph in `<body dir="rtl">` ends with ".": UAX #9 rule N1/N2 resolves that neutral to the paragraph's RTL direction, so it shows at the line's left (".Test passes …"); Lite keeps it at the right | Bd (bidi reordering of a trailing neutral) |
| `root-box-002` ×2 | `html` is a `display: table` with a 1em red top border, `html:before` its `table-caption` with `margin: 0 auto -1.2em` and a white background that must cover the border. Lite shrinks the caption to its min-content width (offsetWidth 16, one word a line) instead of the table's 200px, so red shows either side of it. The reference shrinks the same way, so only the red differs | Tb (§17.4: a caption's auto width with auto margins fills the table wrapper's width) |
| `root-canvas-001` ×2 | needs an `<object type="text/html">` embedded document (a nested browsing context); Lite renders only images and SVG in `<object>` | parked: embedded documents (the iframe `ChildPage` path is where it would start) |
| `overflow-propagation-001b/c` | the setup script does `b.style = "…"`, which needs WebIDL `[PutForwards=cssText]` on `style`; confirmed in the source | parked: HTML track (script) |
| `inherit-static-offset-003` | `top: inherit` from an ancestor declaring `3.125em`: the cascade hands the child the ancestor's *specified* "3.125em", resolved against the child's font (§6.2 says the computed value is inherited). Stamping `inherit` for top/right/bottom/left in `StampOwnInheritOverRelativeLengths` fixes it but reopens `dynamic-top-change-002/003` (official + WPT: the script's later `top` change no longer reaches `#red`), so it was reverted | S (cascade: inherited offsets as computed lengths without freezing a later dynamic change) |
| `replaced-intrinsic-001` ×2 | ruling 12 outcome above | integrator |

### Found, not fixed (for S)

`ParseCssTextForFlexProps` stores a raw declaration value with `!important` still attached
(`clear: both !important` → override "both !important" → `GetClear` None). Seen while writing the
`692e48c6` unit; the unit does not assert it.

## Batch 6, second sitting (4 December)

"Continue" after the stop below. Same branch, worktree, queue and rules. The queue then held 23
failing cases: the four `floats-wrap-bfc-with-margin` cases, the lane's own, and 19 that wait on
another lane or a ruling. This sitting closes the four: **the lane has no failing case of its own
left.** It took five commits, four of them outside CSS 2.1 (three flexbox fixes and one in the
cascade), because three of the four cases fail on the reference's side as much as on the
testcase's.

Reports: `Lite.Conformance/artifacts/b6f/`, `a1` to `e1` (each commit's readings; the other
lanes' pass lists were read in the `e1` run), `b1r` and `d2r` (a wpt gate re-run on its own,
after a flake).

### The four `floats-wrap-bfc-with-margin` cases: one picture, two layout modes

Each is a dholbert reftest pair. The testcase is CSS 2.1: a 14px float and an auto-width
`display: flow-root` BFC in a 30px inline-block, the BFC carrying one horizontal margin (−30 to
14 in 001, −16 to −1 in 001a, 15 to 28 in 003). The reference is not: a flex mock-up, as its
stylesheet says ("We use 'flex: 1' (on a flex item) to mock up the fill-available-space
block-layout behavior in the testcase"), built by an `onload` script, with `row-reverse` standing
in for a float on the inline-end side and `flex-wrap: wrap` for a BFC that goes below the float.
A case passes only when the testcase's floats are placed right **and** the reference's flexbox
lays out right. The first sitting read only the testcase's side.

**The testcase's side: where an auto-width BFC goes beside floats** (commit D, `3e8d1638`). The
first sitting left this alone for want of a principled threshold at −17. The rule is in Gecko's
source (`nsBlockFrame::ISizeToClearPastFloats`,
`BlockReflowState::ComputeFloatAvoidingOffsets`, `FloatAvoidingBlockFitsInAvailSpace`), and it is
what the test author encoded:

- each inline edge of the BFC's border box is the further of the floats' intrusion on that side
  and the BFC's own margin there (a margin may lie under a float), and its width is §10.3.3's
  answer for the space between those edges;
- a negative total inline margin sets a lower bound on that border box, the "prop up" of §10.3.3:
  margins plus border box make up the containing block's width, which cannot be negative;
- the box stays beside the floats while the intrusions plus that border box stay within the
  containing block, and goes below them past that, where §10.3.3 has the full width.

Beside a 14px float in a 30px block the 16px band takes `margin-left: -16px` and no more: at
−16 the box is the band; at −17 the lower bound is 17, 14 + 17 passes 30, and the box goes below
the float, 47px wide. That is the threshold. CSS 2 leaves the choice open ("does not define when
a UA may put said element next to the float or by how much said element may become narrower");
the engine now does what Gecko, WebKit and Blink do, which is what the non-tentative 001 pins. The
engine used to prop every such box up to the block's width less its margins first and ask about
overlap after, so at −16 a 46px box met the float and dropped below it.

D also closes a §10.3.3 gap it met on the way: an auto width the space cannot hold clamps at 0,
the equation is over-constrained, and in an rtl containing block `margin-left` is the value
ignored. `LayoutBlockCore` solved that margin only for a known width, so with `margin-left:
22px` in the 16px band beside a right float the 2px border box sat at 22, inside the float (the
seventh group of 003).

**The reference's side: three flexbox gaps, and a cascade one.**

| commit | what | spec |
| --- | --- | --- |
| A `959887c0` | `align-content: start` and `end` reach flex layout: AngleSharp.Css 1.0 drops the declaration, and `GetAlignContent` had no such keyword, so every wrapped line was stretched | Flexbox 1 §8.4, Box Alignment 3 §4.1 |
| B `b8e94bf8` | a reversed line's cursor steps back by the item just placed; it now places each item after the previous item's outer box | Flexbox 1 §9.5 |
| C `6b59e93b` | a row's main axis ran from the left edge unless reversed: an rtl row came out mirrored and an rtl `row-reverse` ran the wrong way | Flexbox 1 §5.1, CSS Writing Modes 3 §7.2 |
| E `bba062c5` | the first commit's rescue reached the parse-time cascade only; an element the engine styles again (built by script at load, as this reference does; restyled by a class change) is styled from the engine's rule table, which is built from AngleSharp's declarations and had lost it | Flexbox 1 §8.4, Box Alignment 3 §4.1 |

Each was found by rendering the pair and measuring. After B, C and D the testcase and the
reference of 001 agreed on all 56 boxes' integer offsets and still differed in 2186 pixels per
group of containers: the reference's aqua box on page rows 28–44, the testcase's on 22–38. That is
the stretched second line (17.5) against the packed one (12). After E the pair renders with 0
differing pixels, as do 001a, 002 and 003.

### Per-commit readings

| commit (reports) | units | css21 gate | wpt gate | lane list | F-pass | canary | F-route |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A (`a1`) | 964/0 | 51 + 1 | 86 + 2 | 29/52 | 3610/3610 | 963/963 | 187 + 8, no fail |
| B (`b1`, `b1r`) | 965/0 | 51 + 1 | 85 + 1 + 2, then 86 + 2 on its own | 29/52 | 3610/3610 | 963/963 | 187 + 8, no fail |
| C (`cc2`) | 966/0 | 51 + 1 | 86 + 2 | 29/52 | 3610/3610 | 963/963 | 187 + 8, no fail |
| D (`d2`, `d2r`) | 970/0 | 51 + 1 | 85 + 1 + 2, then 86 + 2 on its own | **30/52** (002) | 3610/3610 | 963/963 | 187 + 8, no fail |
| E (`e1`) | 971/0 | 51 + 0, 1 unexpected-pass | 86 + 2 | **33/52** (001, 001a, 003) | 3610/3610 | 963/963 | 187 + 8, no fail |

D also read Bd-pass, 305/305. A, B and C move no case of the lane list by themselves: the
references need all of them, and the testcases need D.

Flakes, each re-run on its own before it was counted: the wpt gate lost
`lite/html5/details-toggle.html` twice (B at 13:06, D at 14:34; `document parsing queues a
toggle notification`, a toggle-event timing race; 86 + 2 both times on the re-run). The unit run
for C (`cc1`) died with the native `AccessViolationException` in `sk_bitmap_get_pixel_color`
(`VisualChecks_CenteredCatVariantMatchesTheCasesOwnTile`), the flake handed to J on 3 December;
`cc2` read 966/0.

### Every lane's pass list on the branch tip

Rule 4's cross-lane check, on `bba062c5`. The second sitting changes the cascade
(`Parser.Cascade.cs`, in A and E) and flex layout (`FlexEngine.cs`), so every lane's pass list
was read once more, on the tip. Files changed since the base (`git diff --name-only
67ef22a8..HEAD`): those of the first sitting plus `Lite/Parser.Cascade.cs`, `Lite/Layout/
FlexEngine.cs` and the new unit file `Lite.Tests/FlexTests.cs`.

| list | report | read (4 December) | result |
| --- | --- | --- | --- |
| `P-pass.txt` | `e1-P-pass` | 14:57–14:59 | 1288/1288 |
| `T-pass.txt` | `e1-T-pass` | 14:59–15:02 | 2037/2037 |
| `J-pass.txt` | `e1-J-pass` | 15:03–15:03 | 370/370 |
| `S-pass.txt` | `e1-S-pass` | 15:03–15:05 | 1216/1216 |
| `Tb-pass.txt` | `e1-Tb-pass` | 15:05–15:08 | 1860/1860 |
| `G-pass.txt` | `e1-G-pass` | 15:08–15:10 | 1862/1862 |
| `Bd-pass.txt` | `e1-Bd-pass` | 15:10–15:11 | 305/305 |
| `V-pass.txt` | `e1-V-pass` | 15:11–15:36 | 3782/3782 |
| the eight together | | | **12,720/12,720, 0 losses** |

### Edits outside owned files, for the merge

| file | commit | edit |
| --- | --- | --- |
| `Lite/Parser.cs` | `959887c0` | `ParseState.RawAlignContents`: the raw `align-content` declarations, by canonical selector |
| `Lite/Parser.Cascade.cs` | `959887c0` | the collector scans `align-content` too; `ProcessRules` defers a dropped one and `ApplyRescuedAlignContents` stores it in cascade order unless shadowed |
| | `bba062c5` | `CollectRulesFromSheet` merges the dropped declaration into the engine's rule table, where the rescued `background` shorthand already was |
| `Lite/Extensions/DrawCommandExtensions.cs` | `959887c0` | `GetAlignContent` maps `start` and `end` to `flex-start` and `flex-end` |
| `Lite/Layout/FlexEngine.cs` | `b8e94bf8` | the reversed-line cursor advances by each item's outer main size plus the gap and spacing |
| | `6b59e93b` | a row's main cursor starts at the container's inline start edge; `row-reverse` under `rtl` runs left to right |

All five are behavior corrections in their own right, each with a unit test that fails without
it (`Lite.Tests/FlexTests.cs`). B and C change flex layout for every page, not only these
references: `FlexEngine.cs` belongs to no CSS 2.1 lane, so they are recorded here for the
integrator's review. Known limits of the `align-content` rescue, shared with the `background`
and `list-style` ones it copies: only `<style>` text is scanned (a linked sheet is not), a
selector that declares it in two rules is left alone, and `!important` is not carried.

### Handed out (second sitting)

Each has its line under "Handed in" in the receiving lane's notes.

- **S:** the two `Parser.Cascade.cs` edits above, with their limits.
- **J:** `floats-wrap-bfc-with-margin-001` passes, so the curated gate's expected-fail entry
  goes stale (below).
- **J:** the two flakes of 3 December seen again, each green on its own re-run (the wpt gate's
  `lite/html5/details-toggle.html` twice, the unit `AccessViolationException` once).
- **J:** `floats-wrap-bfc-with-margin-006/007.tentative` (still with J's hold proposal) do not
  move under D: the −50px margin in a 50px block beside a 25px float sets a lower bound of 50
  on the border box, and 0 + 50 + 25 passes 50, so the BFC goes below the float, which the
  cases' own assertion forbids ("the BFC roots fit next to the floats"). Through `--render` they
  differ from the green square by 11250 and 10000 pixels.

### Still fails, honestly (batch 6, after the second sitting): 19 of 52

- **Owned, open: none.** Every case left is blocked outside the lane.
- **Waiting on a ruling (8: four cases, official + WPT):** `replaced-intrinsic-001`, `-003`
  (also Tb), `-004`, `-005`.
- **Render right, judge-blocked (4):** `block-replaced-width-003/004`,
  `inline-block-replaced-width-004`, `inline-replaced-width-004` (the `same-width-corner` judge).
- **Not runnable locally (1):** `cross-domain-iframe-paint-order.sub.html`.
- **Needs a feature no lane owns (1):** `float-percentage-resolution-quirks-mode` (quirks mode).
- **Outside CSS 2.1 (4):** `floats-clear-multicol-*`.
- **Another lane's file (1):** `floats-line-wrap-shifted-001` (T).

## Batch 6, second sitting: stop

Five engine commits on `css21/b6-f`, then this notes commit. Lane list **33/52** (6/10 official
+ 27/42 WPT): 0/52 at the batch base `67ef22a8`, 29/52 at the first sitting's stop, 33/52 now;
this sitting gained 4 (`floats-wrap-bfc-with-margin-001`, `-001a.tentative`, `-002.tentative`,
`-003.tentative`) and gave back none. Losses: 0, in the final state, on `F-pass.txt`,
`canary.txt`, `F-route.txt`, both curated gates and every other lane's pass list. Nothing was
pushed or merged, and no history was rewritten: the branch is the twelve commits it was plus
this sitting's five.

**For the integrator:**

- `Lite.Conformance/Css21/css21-manifest.txt` still gives `floats-wrap-bfc-with-margin-001` as the
  curated gate's expected fail ("passed only while script-built boxes rendered unstyled on both
  sides; the BFC negative-margin push-below rule and the rtl rows are not implemented yet"). It
  passes now; the css21 gate reads 51 passed, 0 failed, 0 expected-fail, 1 unexpected-pass until
  J's entry is retired. Not edited here.
- The `--geom` probe and the reftest snapshot disagreed on this reference (identical integer
  offsets against a 6px difference in the picture). The snapshot is the judged one; the unit test
  of `bba062c5` reproduces its reading (a script-built container's second line at the stretched
  17.5). Which style pass the probe's `offsetTop` reads was not traced.
- The stash list is as it was: `stash@{0}` is the 3 December rollback, safe to drop; `stash@{1}`
  is older and unrelated.

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-f`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f` (reused). Queue: `F.txt` (52 failing). Route list: `F-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). 114 cases left `F.txt` (to J 32, P 30, Tb 26, T 18, S 6, G 2), so the queue is now F's own: `normal-flow` (22 WPT), `visudet` (9), `floats-clear` (6), `floats` (5).
- `floats-wrap-bfc-with-margin-006/007.tentative` moved to J for your hold proposal.
- `intrinsic-size-with-anonymous-block`: `<canvas>` is now an inline replaced element (lane S, `ead2225f`); re-diagnose it.
- `blocks-026` (official + WPT): the author `background` of a `display: block` input does not paint over the native control face in `Drawer.cs`. Fix it as an edit outside owned files (its own commit, every lane's pass list), or leave it diagnosed.
- `floats-line-wrap-shifted-001`: the break re-entry is in T's `BoxEngine.Inline.cs`; coordinate through T's notes if you take it.

## Batch 6 progress (3 December)

**The lane did not start at the base.** When this session opened, `css21/b6-f` was seven commits
past `67ef22a8`: an earlier lane F session (branch created 11:33, last write 12:49) had worked
this queue, committed seven fixes with `WIP-CHECKS` where the readings belong, rolled the tree
back to `e1911cb3` (uncommitted) and stopped without writing anything here. Nothing of it was
deleted. The in-flight state is `stash@{0}` on purpose ("lane F b6 first attempt ..."; a patch
copy sits beside this session's tools): an unused `SvgImage.PercentWidth` property and two
hand-in lines, which are re-added below after being checked against the tip. The scratch
tools and reports of this session live outside the repo, except the reports under
`Lite.Conformance/artifacts/b6f/` (`h0` = the inherited tip, `c1`.. = each commit of this session,
`x1`/`x2` = every other lane's pass list on the last commit).

### Inherited commits (read together on their tip `bbf9886a`, not one by one)

| commit | what | files outside F's own |
| --- | --- | --- |
| `2c1492bd` | an iframe whose height computes to auto takes §10.6.2's 150px (block-/float-replaced-height-007) | none |
| `e1911cb3` | SVG images in `<img>` and `<object>` are replaced elements sized from optional intrinsics (10.3.2, 10.6.2, 10.4) | `Drawer.cs`, `DrawCommandExtensions.cs`, `SvgImage.cs`, `LayoutNode.cs`, `Parser.cs` |
| `acfb3502` | a canvas paints its own background; an undrawn bitmap is transparent (clear-on-replaced-element) | `Drawer.cs`, `CanvasRenderer.cs` |
| `bffa0372` | linear-gradient length stops and stop fixup (the reference of clear-on-replaced-element) | `Drawer.Backgrounds.cs`, `DrawCommandExtensions.cs` |
| `64fc90b2` | a replaced child's shrink-to-fit width follows its specified height and ratio (intrinsic-size-with-anonymous-block) | `BoxEngine.Inline.cs`, `IntrinsicSizer.cs` |
| `768bbb90` | an inline-block's auto horizontal margins are 0 (inline-block-non-replaced-width-002) | `BoxEngine.Inline.cs` |
| `bbf9886a` | `object` width/height attributes map to the width/height properties (inline-block-replaced-height-008) | `Parser.cs` |

Every commit, inherited and this session's, also adds its unit test to a shared unit file
(`Lite.Tests/LayoutTests.cs` or `BackgroundPaintTests.cs`); the column leaves those out.

Read on `bbf9886a` before any commit of this session: units 959/0; gates css21 51 + 1, wpt
86 + 2; lane list 26/52 (7/10 + 19/42); canary 963/963; F-route 187 + 8, no fail; **F-pass
3608/3610: `replaced-intrinsic-002` (official + WPT) lost.** The earlier session's own `c1`/`c2`
reports agree: its `c2` run, on the rolled-back tree, shows the same two.

### Commit 41dd2679 — an SVG document is a replaced image in an `<img>` only; an `<object>` keeps its fallback

- **Losses cleared (2):** `replaced-intrinsic-002` (official + WPT) passes again.
- **Given back (4):** `replaced-intrinsic-004` and `-005` (official + WPT) fail as at the base.
- **What changed:** 002 passed at the base only because an `<object>` holding an SVG was not
  rendered: its fallback text lay hidden under the page's green square. `e1911cb3` made that
  object a replaced element at CSS 2.1 §10.3.2's default size, 300x150 (HTML §4.8.6: a resource
  the user agent cannot display falls back to the element's content), and its red rectangle showed
  beside the square. Browsers render it that way too (wpt.fyi `master`, Edge 158 of 2 December
  2026: 001 and 002 fail, 003–005 pass; the Chrome, Firefox and Safari runs were still in flight
  when read), and dbaron's `visudet/replaced-elements-all-auto` pins 300x150 for the same kind of
  SVG in an `<img>`. Two cases cannot both pass, and the rule keeps the passing one (as lane Tb
  kept `table-cell-002` over `table-anonymous-objects-211` in batch 5): the `<object>` path is
  the base engine's again, a bitmap still loads as a replaced element with the attribute mapping
  of `bbf9886a`. The ruling is proposed to J (below); 004/005 come back with it.
- **Edits outside owned files:** `Parser.cs` (the `<object>` branch), `Drawer.cs` (the OBJECT
  case), `DrawCommandExtensions.cs`.
- **Checks:** units 960/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt
  86 + 2; lane list 5/10 official + 17/42 WPT (22/52); F-pass 3610/3610; canary 963/963;
  F-route 187 manual-pending + 8 unsupported, no fail.

### Commit b4767c27 — the root `<svg>` is a replaced element that takes `display` from the cascade

- **Moved (4):** WPT `inline-block-replaced-width-002`, `-003`, `inline-replaced-width-002`, `-003`.
- **What changed:** the parser forced `display: block` on every `<svg>` through the override
  channel, which beat the author's `inline-block` and `inline`. A block-level svg has no line box,
  so the strut's descent that §10.8 puts under an atomic inline box (its bottom margin edge on
  the baseline) was missing: the references show a 3px gap between the svg's blue rectangle and
  the next block (the same gap as under their `<img>`s), the test pages none. The root svg is
  now a replaced element (§9.2.2) whose width/height attributes stay presentational hints
  (300x150 by default); an inline-level one is sized on its line like an `<img>` (§10.3.2) with
  `auto` margins 0, and a block-level one exactly as before.
- **Exposure read:** 44 passing WPT cases hold an `<svg>` (F-pass 15, P-pass 26, canary 6, T, V
  and J 1 each, with overlaps). 34 give it no `display` rule: 27 are absolutely positioned and 3
  floated (both blockify the root, so nothing changes for them), and the 4 in normal flow
  (`css-e-notation-test-1` and three crashtests) are all on F-pass or the canary. The other 10
  declare `block` (unchanged), `inline-block` or `inline` (the six `*-replaced-height-009` and
  `*-width-007/008/009` cases, all on F-pass or the canary).
- **Render right, still red (4):** `block-replaced-width-003/004`, `inline-block-replaced-width-004`
  and `inline-replaced-width-004` now paint blue over orange at one width, but they are decided
  by `same-width-corner`, a judge that cannot pass (handed to J).
- **Edits outside owned files:** `Parser.cs` (the SVG branch).
- **Checks:** units 961/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt
  86 + 2; lane list 5/10 official + 21/42 WPT (26/52); F-pass 3610/3610; canary 963/963;
  F-route 187 + 8, no fail.

### Commit 25ce329f — a `<video>` is a replaced element sized by CSS from its width/height attributes

- **Moved (1):** WPT `video-controls-paint-order`.
- **What changed:** this is not a stacking case. The parser wrote a forced inline-block of
  300x150 (or the attributes' pixels) into the override channel, which beat the author's
  `video { width: 95px; height: 95px }`: the face painted 300x150 in the test and in the
  reference alike, so the 100px green box that must cover the video landed beside it and only
  the controls bar (present in the test alone) differed. The attributes are now the intrinsic
  dimensions (HTML §4.8.9; the default object size 300x150) and the replaced sizing path reads
  the cascade, as for a canvas (lane S's `ead2225f`): one specified dimension takes the 2:1
  intrinsic ratio, and `display` is the cascade's.
- **Exposure read:** five WPT css cases hold a `<video>`; two are passing (`video-paint-order`,
  `video-needs-layout-crash`), both by the same accident and both still green.
- **Edits outside owned files:** `Parser.cs` (the VIDEO branch).
- **Checks:** units 962/0 on the re-run (1 new test, fails on the pre-fix engine). The first
  units run of this commit stopped at its 202nd test with a native `AccessViolationException`
  in `Css21CoverageTests.VisualChecks_CenteredCatVariantMatchesTheCasesOwnTile`
  (`sk_bitmap_get_pixel_color`), a judge test that builds its own bitmaps and had passed in the
  two runs before; the same build then ran 962/0. It is a flake under load that this lane did
  not chase; it is worth a look by whoever owns that test. Gates css21 51 + 1, wpt 86 + 2;
  lane list 5/10 official + 22/42 WPT (27/52); F-pass 3610/3610; canary 963/963; F-route
  187 + 8, no fail.

### Commit 33997262 — a text input's author background paints instead of its native white face

- **Moved (2):** `blocks-026` (official html4 + WPT twin).
- **What changed:** the case was diagnosed in batch 5 as a `Drawer.cs` matter and is fixed as
  one. `PaintInput` filled a text control's content box with opaque white before anything else,
  so `background: green` never showed: a white hole inside the input's 100px green border. The
  fill now takes the author's background colour and covers the padding box (§8.1, §14.2: the
  background extends to the padding edge), the way `PaintButton` already did; with no author
  background declared the native white face stays. `PaintTextarea` still paints white
  unconditionally; no case in this queue asks for more.
- **Edits outside owned files:** `Drawer.cs` (`PaintInput`). Shared painting: every lane's pass
  list was read on this commit as the branch tip (readings below).
- **Checks:** units 963/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt
  86 + 2; lane list 6/10 official + 23/42 WPT (29/52); F-pass 3610/3610; canary 963/963;
  F-route 187 + 8, no fail.

### Re-diagnosed: `intrinsic-size-with-anonymous-block` (passes, inherited)

With `<canvas>` an inline replaced element, the test's `height: 100%` canvas resolves to the
100px inline-block's height and takes 100px width by its 1:1 ratio (§10.3.2, §10.6.2; §9.2.1.1
skips the anonymous block around it). It passes since the inherited `64fc90b2`: the
inline-block's shrink-to-fit width (§10.3.9, `IntrinsicSizer`) used to measure the canvas at its
10px bitmap width, so `#test` came out 10px wide and its green square did not cover the canvas.
The batch-5 note ("canvas is not a replaced image to `IntrinsicSizer`") held at that base; lane
S's `ead2225f` closed it, and the width was what remained.

### Handed out (batch 6)

Each has its line under "Handed in" in the receiving lane's notes.

- **J:** `replaced-intrinsic-001` and `-002`, one applicability ruling (002 is on F-pass; 004
  and 005 wait for it).
- **J:** the `same-width-corner` judge cannot pass: `block-replaced-width-003/004`,
  `inline-block-replaced-width-004`, `inline-replaced-width-004` render correctly and stay red.
- **J:** `float-percentage-resolution-quirks-mode` (the engine has no quirks mode; exclusion
  proposal) and `floats-clear-multicol-000/001/balancing-000/balancing-001` (multi-column, outside
  CSS 2.1).
- **J:** `cross-domain-iframe-paint-order.sub.html` is not runnable locally (its cross-origin src
  template is not substituted), and a unit flake in a judge test.
- **P:** `cross-domain-iframe-paint-order.sub.html`, the paint-order half (iframe content above a
  later in-flow block's background).
- **Tb:** `replaced-intrinsic-003`: its reference is a 2x2 table whose cells measure an `<img>`
  without width attributes as 0.
- **T:** `floats-line-wrap-shifted-001` (the break re-entry is in `BoxEngine.Inline.cs`).

### Still fails, honestly (batch 6): 23 of 52

- **Owned, open (4):** `floats-wrap-bfc-with-margin-001`, `-001a.tentative`, `-002.tentative`,
  `-003.tentative`. The references are dholbert's flex mock-ups; their script states the rule:
  a negative inline-axis margin of −17 or less on an auto-width BFC pushes it below the float
  (its content width there is 28px plus the margin's absolute value, past the 30px container), −16
  to −1 is non-interoperable, and 0 to 14 stays beside. The engine's batch-4 rule absorbs a
  negative margin toward the float and keeps the box beside it, which is what keeps
  `-004/005/008/009` green. I could not derive a principled threshold at 17 from §10.3.3, so I
  left this alone rather than guess at a rule that `F-pass` is protecting. `-001` is the curated
  gate's expected fail; its recorded reason ("the BFC negative-margin push-below rule and the rtl
  rows are not implemented yet") is stale, that rule landed in batches 4 and 5.
  _Closed in the second sitting (above): the threshold follows from Gecko's placement rule, and
  the references needed three flexbox fixes and one in the cascade._
- **Waiting on a ruling (8: four cases, official + WPT):** `replaced-intrinsic-001`
  (fails in Edge too), `-003` (also Tb), `-004`, `-005`.
- **Render right, judge-blocked (4):** the four `same-width-corner` self-tests above.
- **Not runnable locally (1):** `cross-domain-iframe-paint-order.sub.html`.
- **Needs a feature no lane owns (1):** `float-percentage-resolution-quirks-mode` (quirks mode).
- **Outside CSS 2.1 (4):** `floats-clear-multicol-*`.
- **Another lane's file (1):** `floats-line-wrap-shifted-001` (T).

### Every lane's pass list on the branch tip

Rule 4's cross-lane check, on `33997262`. The branch changes the parser (`Parser.cs`) and shared
painting (`Drawer.cs`, `Drawer.Backgrounds.cs`, `DrawCommandExtensions.cs`, `CanvasRenderer.cs`),
through this session's commits and the inherited ones alike, so every lane's pass list was read,
once, on the tip. That reading covers the seven inherited commits too.

Files changed since the base (`git diff --name-only 67ef22a8..HEAD`): `Lite/Parser.cs`,
`Lite/Drawer.cs`, `Lite/Drawer.Backgrounds.cs`, `Lite/Extensions/DrawCommandExtensions.cs`,
`Lite/Rendering/CanvasRenderer.cs`, `Lite/Media/SvgImage.cs`, `Lite/Models/LayoutNode.cs`,
`Lite/Layout/BoxEngine.Block.cs` (F), `BoxEngine.Floats.cs` (F), `BoxEngine.Inline.cs` (T),
`IntrinsicSizer.cs` (T), and the shared unit files `Lite.Tests/LayoutTests.cs` and
`BackgroundPaintTests.cs`.

| list | report | read (3–4 December) | result |
| --- | --- | --- | --- |
| `P-pass.txt` | `x2-P-pass` | 00:24–00:26 | 1288/1288 |
| `T-pass.txt` | `x1-T-pass` | 23:32–23:37 | 2037/2037 |
| `J-pass.txt` | `x1-J-pass` | 23:37–23:38 | 370/370 |
| `S-pass.txt` | `x1-S-pass` | 23:38–23:40 | 1216/1216 |
| `Tb-pass.txt` | `x1-Tb-pass` | 23:40–23:43 | 1860/1860 |
| `G-pass.txt` | `x1-G-pass` | 23:43–23:46 | 1862/1862 |
| `Bd-pass.txt` | `x1-Bd-pass` | 23:46–23:47 | 305/305 |
| `V-pass.txt` | `x1-V-pass` | 23:47–00:23 | 3782/3782 |
| the eight together | | | **12,720/12,720, 0 losses** |

`F-pass.txt` (3610/3610), `canary.txt` (963/963) and `F-route.txt` (187 + 8, no fail) were read per
commit; their last readings are the ones under commit 33997262. With them these are all nine pass
lists there are. The first P-pass reading (`x1-P-pass`, 23:30–23:32, 1288/1288) lies on disk marked
`completed: false`: this session was still writing these notes while it ran, and the runner marks a
report incomplete whenever any file in the worktree changes during a run. Nothing else changed;
P-pass was read again with the tree untouched, as `x2-P-pass` above.

## Batch 6 stop

Four engine commits on `css21/b6-f`, then this notes commit. Lane list **29/52** (6/10 official +
23/42 WPT): 0/52 at the batch base `67ef22a8`, 26/52 on the inherited tip `bbf9886a`, 29/52 now.
Against the inherited tip that is 7 gained (`inline-block-replaced-width-002/003`,
`inline-replaced-width-002/003`, `video-controls-paint-order`, `blocks-026` official + WPT) and 4
given back (`replaced-intrinsic-004/005`, official + WPT, pending J's ruling), plus the two the tip
had lost on `F-pass.txt` (`replaced-intrinsic-002`, official + WPT) restored.
Losses: 0, in the final state, on `F-pass.txt`, `canary.txt`, `F-route.txt`, both curated gates and
every other lane's pass list. Nothing was pushed or merged, and no history was rewritten: the branch
is the seven inherited commits plus this session's four.

**Edits outside owned files, for the merge** (each in the commit that needed it; the first three
commits also touch `BoxEngine.Block.cs`):

| file | commit | edit |
| --- | --- | --- |
| `Lite/Parser.cs` | `41dd2679` | the `<object>` branch loads bitmaps only |
| | `b4767c27` | the SVG branch stops forcing `display: block` |
| | `25ce329f` | the VIDEO branch writes an intrinsic size, not a forced box |
| `Lite/Drawer.cs` | `41dd2679` | the OBJECT case paints an image, not a vector |
| | `33997262` | `PaintInput` fills the padding box with the author's background |
| `Lite/Extensions/DrawCommandExtensions.cs` | `41dd2679` | the `<object>` replaced-image test follows `IsReplacedImage` |

**For the integrator:**

- The seven inherited commits' messages say `WIP-CHECKS` where the readings belong. Their readings,
  taken together on their tip before this session's first commit, are above ("Inherited commits"),
  and the cross-lane reading at the end of this batch covers them as well.
- `stash@{0}` ("lane F b6 first attempt ...") belongs to this worktree, not to the branch: the
  earlier session's rollback of the tree to `e1911cb3`, an unused `SvgImage.PercentWidth` property
  and two hand-in lines. Nothing in it is needed by the branch (the rollback was not taken, and the
  two lines are re-added above in fuller form), so it is safe to drop when the batch is integrated.
  `stash@{1}` is older and unrelated; leave it.
- `Lite.Conformance/Css21/css21-manifest.txt` still gives `floats-wrap-bfc-with-margin-001` as the
  curated gate's expected fail with the reason "the BFC negative-margin push-below rule and the rtl
  rows are not implemented yet". That rule landed in batches 4 and 5; the case fails for the
  threshold described under "Still fails". Not edited here (not F's file).
- `PaintTextarea` still paints its white face unconditionally; `blocks-026` asks for `<input>` only.

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-f`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f` (reused). Queue: `F.txt` (177 failing). Route list: `F-route.txt` (run it, no new fail). Read "Handed in" first.

- `margin-collapse-through-for-various-height-values.tentative` (WPT) is on `F.txt` only because it hit the 10 s testharness timeout under baseline load. It takes 7.5 s alone, and the batch-4 base times out the same way under load. Making it faster is welcome but not required.
- Then: `normal-flow` (38 WPT), `margin-padding-clear` (26), `floats-clear` (18), `floats` (14), `margin-collapse-clear` (10).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-f`, worktree `C:\Repos\Lite\.claude\worktrees\b4-f`. Queue: `F.txt` (192 failing). Route list: `F-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

**Returned under the 0-loss rule** (reverted on `main`; re-land each only with its lost cases passing):
  - `25b4b754` negative clearance through a collapsing chain: it turned `margin-collapse-164` (official + WPT, manual-pending) red. Its 4 WPT gains (`adjoining-float-*`, `negative-clearance-after-adjoining-float`) come back with it.
  - `e8010ed8` the BFC border-box fit beside floats: it lost `new-fc-beside-float-with-margin-rtl`. Its gains were `floats-wrap-bfc-with-margin-004/005/008/009`.
- **Closed outside the lane:** `0f8146cc` (on `main`) places a mid-line float only when the glued content after it fits, so the nowrap-float item is done (`float-nowrap-7` passes).
- Then: `normal-flow` (38 WPT), `margin-padding-clear` (28), `floats-clear` (23).

## Owned files

- Lite/Layout/BoxEngine.Block.cs
- Lite/Layout/BoxEngine.Floats.cs
- Lite/Layout/BoxDimensions.cs
- Lite/Layout/CssUnits.cs

## Opens with (parked findings)

- Clusters: `normal-flow` (43 WPT), `margin-padding-clear` (33), `floats` + `floats-clear` (43),
  `margin-collapse` + `margin-collapse-clear` (20), `css/CSS2/visudet` (10).
- **Stale notes from batches 1–2 (verified 23 November):** `margin-collapse-145..148`,
  `margin-collapse-132/133` and `margin-collapse-clear-000/004/006/010` are judge readings (see
  Handed in / J); the `float-nowrap-3/4/8/9` family and `c5525-fltinln/fltmrgn` now match their
  references here, so the T `ch` landing is unblocked and no `Drawer.cs` edit was needed.
- `margin-collapse-162`: the float inside a self-collapsing chain must ride the chain bottom, and
  the chain's escape value must span the joins across it.
- `no-clearance-due-to-large-margin` (+`-after-left-right`): a cleared first child whose
  hypothetical is past an *external* float must let its margin collapse through its parent's top
  edge; the chain walker severs a cleared child's margin unconditionally.
- `new-fc-separates-from-float-2/3` and `adjoining-float-nested-forced-clearance-002`: the
  "BFC that cannot fit separates like clearance" edge conditions.
- `margin-collapse-134` (table row 2) and `blocks-025` (percentage height in an auto-height
  cell) belong to Tb; the replaced/SVG family and the multicol cases are outside the lane.
- `hit-test-floats-003/005`: `elementFromPoint` over floats returns "error" (J).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `list-style-applies-to-017`, `list-style-image-applies-to-017`, `list-style-type-applies-to-017`,
  `list-style-position-applies-to-017` (WPT): the list item beside a block-level float keeps its
  full-width content box, so the marker paints off the left edge (lane G).
- `padding-left-applies-to-010` (official + WPT, on F.txt): after G's `71383010` the outside marker sits
  left of the blue border line in both test and reference, so only the vertical layout differs. The
  reference (`#div1 { display: list-item }` holding an empty block div) lays out an extra empty line
  above the block child, so its blue and orange lines start about 21px lower than the test's. The
  test's list item, which has padding and a border, gets no such line. §12.5.1 gives an outside
  marker no line box of its own when the first child is a block (lane G, batch 5).
- Both G lines above are closed in G (batch 6, wave 2); neither was flow. `02d66909` removes the
  marker line an item added above an empty in-flow block child (`padding-left-applies-to-010`), and
  `51c21394` makes the list-item painter read where layout had already put the first line beside
  the float (the four `-017` cases). One painter gap is left, recorded in `G-generated.md`: beside a
  float, an outside marker of an item with start-aligned inline children, and any marker of a
  centred or rtl item, are still measured from the item's box. From lane G.

- `float-nowrap-7` (WPT, 1): a right float inside nowrap text paints over the line instead of
  shortening it — the same float-in-nowrap bug as `float-nowrap-3/4/8/9` from the reverted `ch`
  fix (6.D). Fix this first; lane T then lands `ch` (the case also sizes its 10ch/5ch boxes with
  the `ch` unit, whose fix is parked on yours). From lane T.
- `css/CSS2/zorder/z-index-020.xht` and its official twin (on P.txt): what is left is the float's vertical position. After lane P's Appendix E step-10 outline change the fuchsia ring matches the reference exactly and so does every other box; the blue `.float` (`float: left; margin-left: 75px; margin-top: 0`) has the right left edge (86) but its top is 62 in the engine and 86 in the reference. Engine geometry, test container content origin (11,11): the `.outline` block occupies y 56..141 with `margin-bottom: -80px`; the aqua `.inline` inline-block (100px tall, `vertical-align: bottom`, `margin-bottom: -75px`) sits at y 61..161 in both images. Lane P's reading of the reference: its line box is 61..86 (25px — the inline-block's margin box) and the float, which does not fit beside the inline content of that line, goes below it; the engine makes the line 61..161 and puts the float at the line top. Two parts, the first lane T's: the height of a line box holding a bottom-aligned atomic inline with a negative bottom margin; then yours: a float that follows inline content on a line and does not fit beside it. (from lane P)
- `table-valign-001` (official) — float placement, not tables: four `float: left` tables (plus a
  10px control float) inside a shrink-wrap float container stack VERTICALLY instead of beside
  each other (geom: offsetTop 33.9/133.9/233.9 at offsetLeft 0). The container's shrink-to-fit
  width under-measures the float run, so each new float "wraps". The table boxes' own widths
  measure correctly (26.68/40.02); the wrap decision is the float-placement width code. — from Tb
- `line-height-oof-descendants-001` (WPT): under `p { font-size: 20px; line-height: 0 }` each paragraph's one line box is 0px tall but holds text, so it EXISTS (§9.4.2) and the paragraph's top and bottom margins do not adjoin: they must not collapse through it (§8.3.1). Both renders collapse them: the test stacks all four paragraphs at y=20 and the reference (plain `<p>Some paragraph</p>` x3 + one more) puts the last three at y=40. The collapse-through test in `BoxEngine.Block.cs` needs to treat a block with a text-bearing line box as non-empty even when its content height is 0. From lane T (batch 5).
- `c5525-fltwidth-003` (official + WPT): `p { float: left; width: 50% }` with `<p style="float: right">` inside `.b`, followed by an inline green image. Expected: the paragraph floats right (x 400-792) and the image sits at the top left. Lite lays the paragraph out at x 8-400 and the image at x 400, so the paragraph is placed as a LEFT float. Tb did not find a table cause or check whether the inline style loses in the cascade (S) or the float side is placed wrong (F). — from Tb (batch 5)

- `css/CSS2/normal-flow/canvas-paint-order.html` (WPT): passes after lane S batch 5 (`ead2225f`) - `<canvas>` is an inline replaced element sized by CSS (it was forced to `display: block` with the attribute size in the inline-style channel). That commit also adds `CANVAS` to `IsReplacedImage` in your `BoxEngine.Block.cs` (one line). `clear-on-replaced-element` and `intrinsic-size-with-anonymous-block` (your list) still fail with the canvas change. From lane S (batch 5).

## Edits outside owned files

- **Lite/Layout/IntrinsicSizer.cs** (commit 5db69e6a, one return expression in `OuterMinMax`):
  the outer (margin-box) width now adds signed horizontal margins instead of clamping them at 0,
  and `auto` reads 0. Merge-next expect: a shrink-to-fit float or abs box whose content has a
  negative horizontal margin is that much smaller (margin-right-007); `margin-005` and
  `margin-right-112` pin the auto side. F-pass 1645/1917 and canary green with it in.

## Progress

### Commit 93190245 — percentage margins in a nested empty chain use its own containing width

- **Moved (4):** `margin-bottom-103` and `margin-bottom-104` (official html4 + WPT twins).
- **What changed:** §8.3 makes a percentage margin resolve against the containing block's
  WIDTH. `FirstInFlowSiblingChain` recursed with the width it was handed, so an empty child's
  `margin-bottom: 50%` inside a 2in wrapper resolved against the body (392px instead of 96px)
  and the sibling after it landed a wrapper-width too low. The walk now resolves each level's
  own content width (`ContentWidthOf`, §10.3.3: specified width, else the containing block
  minus non-auto horizontal margins/border/padding) before reading the children's margins.
- **Still fails, honestly:** the float/percentage cases in the queue (`float-percentage-
  resolution-quirks-mode`) are not this path; the `margin-em-inherit` family still needs the
  parse-time AngleSharp fix (6.K).
- **Checks:** units 792/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 2/77 + 2/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 25b4b754 — negative clearance when the cleared margin is the float's chain

- **Moved (4):** WPT `adjoining-float-before-clearance`, `negative-clearance-after-adjoining-float`,
  `adjoining-float-new-fc`, `adjoining-float-nested-forced-clearance`.
- **What changed:** §9.5.1 rule 4 (a float occurring between two collapsing margins is positioned
  as if an empty anonymous in-flow block took part) means a cleared box whose top margin is still
  in that chain would have pulled the float down to its own hypothetical top, so clearance IS
  introduced. `ClearanceBottom` now returns the raw float bottom (it was clamped at the cursor, so
  the box could never move back up), and the cleared box is placed exactly on that bottom —
  §9.5.2's second permitted reading, "set exactly to the amount necessary to place the border edge
  even with the bottom outer edge of the lowest float", whose note allows negative clearance.
- **Reading chosen where the suite disagrees:** §9.5.2 permits both readings. The negative one
  applies only where nothing is committed above the float and the box has no top border/padding
  (the float and the cleared margin are the first thing in the box). With committed content above
  the float the Microsoft-era `clear-clearance-calculation-001/003` assert the first reading
  ("the margin is collapsed with previous in-flow children ... placed at the point of the
  resulting collapsed margin") and are kept green.
- **Still fails, honestly:** `no-clearance-due-to-large-margin` (+`-after-left-right`) needs the
  other half: a cleared first child whose hypothetical is past an *external* float must let its
  margin collapse through its parent's top edge (the parent's border box then starts at the
  child's top). The chain walker still severs a cleared child's margin unconditionally.
  `new-fc-separates-from-float-2/3` and `adjoining-float-nested-forced-clearance-002` remain.
- **Checks:** units 793/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 2/77 + 6/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 2c6e7ffc — over-constrained rtl block solves margin-left and keeps its left edges

- **Moved (6):** `block-non-replaced-width-004`, `block-in-inline-margins-002a`,
  `block-in-inline-margins-002b` (official html4 + WPT twins).
- **What changed:** §10.3.3 ignores and solves `margin-left` when the horizontal equation is
  over-constrained under the containing block's `direction: rtl`. The rtl branch derived a
  content edge that subtracted the box's own left border and padding a second time (a 110px
  inner box in a 100px rtl parent landed 20px too far left) and never stored the solved margin.
  It now solves `margin.Left` and recomputes the content edge from it.
- **Checks:** units 794/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 5/77 + 9/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 396077ce — block-level out-of-flow static position follows the line it interrupts

- **Moved (2):** `block-non-replaced-width-001` (official html4 + WPT twin).
- **What changed:** §10.6.4 with §9.7: an absolutely positioned `<div>`'s hypothetical box is
  block-level, so its static position is the containing block's content edge at the flow position
  after the inline content preceding it. The inline run recorded the pen, putting
  block-non-replaced-width-001's absolute bar beside the inline-block. Boxes with no inline
  content before them keep the line start (the body-level abs square ahead of an inline-table —
  `height-width-inline-table-001a..e` stay green).
- **Checks:** units 795/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 6/77 + 10/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit e8010ed8 — BFC beside a float checks its border-box rectangle, not the free band

- **Moved (4):** WPT `floats-wrap-bfc-with-margin-004`, `-005`, `-008.tentative`,
  `-009.tentative`.
- **What changed:** §9.5 requires a BFC's BORDER box to avoid every float's margin box, but
  `FitBfcBesideFloats` measured only the containing block's free band and ignored the box's own
  horizontal margins. It now resolves the border rectangle (rtl anchors at the band's right
  edge, zero-area floats block nothing) and moves down one float bottom at a time.
- **Still fails:** `-006`/`-007` (negative start margin with the float outside the wrapper's
  containing block) and `-001..-003` (flex-based references, 6.K `align-content`).
- **Checks:** units 796/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 6/77 + 14/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

### Commit 5db69e6a — shrink-to-fit outer width counts signed margins and treats auto as zero (edit outside owned files)

- **Moved (2):** `margin-right-007` (official html4 + WPT twin).
- **What changed:** §10.3.5 — a float's shrink-to-fit width follows its content's outer
  (margin-box) width. `IntrinsicSizer.OuterMinMax` clamped negative margins to 0 (the empty block
  with `border-right: 2px; margin-right: -2px` measured 2px, so the float's black border passed
  its own red border). Signed margins now count; `auto` reads 0 as before (`margin-005`,
  `margin-right-112` pin that side).
- **Checks:** units 797/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1
  expected-fail, wpt 86 + 2; lane list 7/77 + 15/139; `F-pass.txt` 1645/1645 + 1917/1917;
  `canary.txt` 497/497 + 466/466.

## Batch 5 progress

Base `09f649f8`: lane list 0/62 official + 1/115 WPT (the 1 is the load-timeout case
`margin-collapse-through-for-various-height-values.tentative`, which passes run alone); route list 185
manual-pending + 8 unsupported. Builds and checks here run with `-f net8.0` on `Lite.Tests` and
`Lite.Conformance` (about 20 s) instead of the whole solution.

### Commit bef7cb1c — a zero-height block that holds a line box does not self-collapse

- **Moved (1):** WPT `visudet/height-applies-to-010a`.
- **What changed:** §8.3.1 makes a box's top and bottom margins adjoin only with "no in-flow children",
  and §9.4.2 keeps a line box with text as content. The layout fold treated every block whose border
  box came out 0px tall as self-collapsing, so a `height: 0` list item that still paints its "PASS"
  line let the next list's 48px top margin collapse through it with the 16px above (that list landed
  16px high, on top of the second one). The fold now also needs `HoldsInFlowContent` to be false:
  non-collapsible text, an atomic inline, a `<br>`, an inline with non-zero horizontal
  margin/padding/border, or a block child that is a BFC, has height, or itself holds content.
- **Checks:** units 908/0 (1 new test); gates css21 51 + 1 expected-fail, wpt 86 + 2; lane list
  0/62 + 2/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary 493/493 + 470/470.

### Commit d47b03cc — clearance decided at the hypothetical position lets the margin collapse through parents

- **Moved (2):** WPT `no-clearance-due-to-large-margin`, `no-clearance-due-to-large-margin-after-left-right`
  (the batch-3/4 "chain walker severs a cleared first child's margin" item).
- **What changed:** §9.5.2 tests clearance at the hypothetical position, where the box's margin has
  collapsed through every ancestor top edge §8.3.1 allows. The level that anchors a chain now hands the
  walk a `ClearanceProbe` (floats, the flow position the chain hangs from, the margins already
  collapsed above). A cleared descendant whose hypothetical border edge is at or past every float it
  names joins the chain, and the decision is recorded (`JoinedChainWithoutClearance`) so its own level
  places it as an uncleared first child on the escaped chain. The probe goes blind — the old severing
  reading — when a float sits in the walked chain (§9.5.1 rule 4 is then decided at layout, which keeps
  `margin-collapse-164` and the four negative-clearance cases where they were), when the anchoring child
  is itself cleared, and for siblings reached through a self-collapser's bottom margin.
- **Checks:** units 910/0 (2 new tests); gates css21 51 + 1, wpt 86 + 2; lane list 0/62 + 4/115;
  F-route 185 + 8, no new fail (`margin-collapse-164` still manual-pending); `F-pass.txt`
  1660/1660 + 1941/1941; canary 493/493 + 470/470.

### Commit 1485a925 — a float and later siblings in an escaped collapsing chain sit on the chain's origin

- **Moved (1):** WPT `adjoining-float-nested-forced-clearance-002`. `margin-collapse-162` (official +
  WPT) also gets its geometry right, but the catalog holds it manual-pending, so it stays on the route
  list with no new fail.
- **What changed:** §9.5.1 rule 4 positions a float between two collapsing margins as if an empty
  anonymous block took part, and §8.3.1 makes the whole set adjoining. When a first-child chain had
  already escaped through the parent's top edge, the direct-child float path still placed the float at
  `runY + the FULL pending chain`, and a block joining the chain descended by the chain's growth, so the
  float and a later 50px-margin sibling landed a chain-escape below the parent's top edge. `mc162`'s
  green float covered 54 of its 64px control box. The float paths now place at the chain's anchored
  bottom (`pending` minus the escaped share) and record that same offset for the fold's ride; a block
  joining the escaped chain sits at `runY`.
- **Checks:** units 911/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt 86 + 2;
  lane list 0/62 + 5/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary
  493/493 + 470/470.

### Commit c79cfac2 — a zero-width float absorbs an auto BFC's negative start margin

- **Moved (1):** WPT `floats/zero-width-floats-positioning.tentative`.
- **What changed:** §10.3.3 props an auto-width BFC's border box up to the containing-block width minus
  its inline margins, and §9.5 says a zero-width float cannot be overlapped and shortens no band. In a
  125px block with a 0x50 left float, a 25x50 right float and a BFC with `margin-left: -50px`, the
  propped 175px border box no longer fit over the BFC's 100px height and dropped below both floats
  (red). The negative start margin is now absorbed at the zero-width float's edge when the propped box
  would be pushed below a real float, so the BFC keeps the 100px band at the container origin.
  `zero-width-floats` (both margins negative, propping fits) stays green.
- **Checks:** units 912/0 (1 new test, fails on the pre-fix engine); gates css21 51 + 1, wpt 86 + 2;
  lane list 0/62 + 6/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary
  493/493 + 470/470.

### Commit 8efc3b0b — a BFC that cannot fit beside an adjoining float separates its top margin

- **Moved (2):** WPT `floats/new-fc-separates-from-float-2`, `-3`.
- **What changed:** §9.5 requires a BFC's border box to avoid every float and §9.5.2 separates a margin
  like clearance when the box is placed below a float. A BFC whose top margin was still in the open
  chain a float sits in (§9.5.1 rule 4) was placed at its margin-inflated hypothetical position, so
  `-2`'s 12345px margin pushed its green BFC far below the 200x150 float and `-3`'s inner 100px margin
  carried two wrappers to 100px instead of clearing the 50x30 float. Placement now probes the band at
  the chain bottom; when the margin would put the border box past that fit position the margin is
  severed and the box rides the float's bottom. A negative margin that leaves the box overlapping is
  left to `FitBfcBesideFloats` at its hypothetical position, and one that lifts it above the float is
  untouched (`floats-wrap-bfc-with-margin-010`). A borderless wrapper whose first in-flow block
  descendant is such a BFC does not pass that descendant's margin up when the BFC cannot fit. Probe
  calls use a copy of the float list because `FitBfcBesideFloats` retires floats it passes.
- **Checks:** units 914/0 (2 new tests, both fail on the pre-fix engine); gates css21 51 + 1, wpt 86 + 2;
  lane list 0/62 + 8/115; F-route 185 + 8, no new fail; `F-pass.txt` 1660/1660 + 1941/1941; canary
  493/493 + 470/470.

### Handed out (batch 5)

- P: `block-in-inline-relpos-002` (official + WPT). The relpos float inside a relpos inline drops the
  inline's offset: `PropagateRelativeOffsets` (`BoxEngine.Normalize.cs`) returns early for a non-static
  hoisted box. Also `margin-collapse-clear-001/007` (official + WPT), the same 45px abs-pos marker-bar
  difference as `-002` against the shared reference.
- J: `floats-wrap-bfc-with-margin-006/007.tentative`. The tentative cases contradict the non-tentative
  `-001` (margins of -17px or less wrap on either side); proposed to hold them.

### Still fails, honestly (batch 5)

- **Owned, open:** `floats-line-wrap-shifted-001` (§9.5.1 rule 6: the float after a wrapped `<nobr>`
  line; the break re-entry is in T's `BoxEngine.Inline.cs`, and the case also sizes with `ch`).
  `margin-collapse-162` is geometrically right now but the catalog keeps it manual-pending, so it
  cannot flip on the lane list (route list, no new fail).
- **Closed in this batch (batch 5):** `no-clearance-due-to-large-margin` (+`-after-left-right`),
  `adjoining-float-nested-forced-clearance-002`, `zero-width-floats-positioning`,
  `new-fc-separates-from-float-2/3`.
- **Diagnosed, outside the lane (no lane owns the file):** `blocks-026` (official + WPT). The geometry
  is right (the `display: block` input is 592x500 with its 100px border); the input's author
  `background: green` does not paint over the native control face in `Drawer.cs`, so a white 392x300
  hole shows. For the integrator.
- **Not diagnosed:** `intrinsic-size-with-anonymous-block` (a `<canvas>` with `height: 100%` beside an
  anonymous block; canvas is not a replaced image to `IntrinsicSizer`, which lane T owns).
- **Bounced back by the splitter and already diagnosed in other lanes' notes:** the T-held
  `blocks-018/019`, `c42-ibx-*`, `c5505-imrgn`, `c5506-padn-t`, `margin-collapse-020/021`,
  `margin-right-114`, `block-in-inline-align-last-001`; the P-held `display-none-002`,
  `box-offsets-*-001`, `float-root`, `margin-collapse-clear-002/003/008/009`; the Tb-held table
  applicability cases (`float-applies-to-005/006/015`, `clear-applies-to-015`, `floats-wrap-bfc-006`,
  `*-applies-to-007/008/010/014/015`, `margin-collapse-134`, `blocks-025`); the J-held judge readings
  (`margin-collapse-145..148`, `margin-collapse-clear-000/004/006/010`, `margin-bottom-applies-to-012..015`,
  `padding-*-applies-to-008/010`, `hit-test-floats-003/005`); S's `blocks-001` and the `*-em-inherit`
  pair; the SVG/replaced family and the multicol cases.

## Batch 5 stop

Five engine commits on `css21/b5-f`, all in owned files (`BoxEngine.Block.cs`, `BoxEngine.Floats.cs`,
plus the shared unit file): lane list **7 new passes** (0/62 + 8/115, from 0/62 + 1/115). Losses: 0 on
every list. Cross-lane rule: the branch changes only F's block/float partials, `Lite.Tests/LayoutTests.cs`
and docs (the P and J hand-in lines), with no cascade, parser or `Drawer.cs` change, so `F-pass.txt` is
the only owning-lane list.

Each commit was read with units, both curated gates, the lane list, `F-route.txt`, `F-pass.txt` and
`canary.txt`; `floats-wrap-bfc-with-margin-010` caught the third engine change's negative-margin edge
mid-batch and stayed green in the final state. The unit suite stalled once in the unrelated
`ProfileReadiness_KeepsOtherStandardsOutOfEs2020Blockers` JSON path under machine load; the same run
completed 914/0 on retry.

## Batch 4 progress

Base `6c764fd3`: lane list 0/65 official + 0/127 WPT; route list 185 manual-pending + 8 unsupported.
Builds here need `-p:LiteQuickJsPrebuilt=true -p:LiteQuickJsPrebuiltSource=C:\Repos\Lite\Lite.QuickJs\runtimes\win-x64\native\litequickjs.dll`
(no MinGW gcc on this machine) and the `Lite.Conformance\vendor` junctions to the main checkout.

### Commit 641d2f4f — negative clearance re-landed, keeping margin-collapse-164

- **Moved (4):** WPT `adjoining-float-before-clearance`, `negative-clearance-after-adjoining-float`,
  `adjoining-float-new-fc`, `adjoining-float-nested-forced-clearance` (the reverted `25b4b754` gains).
- **Why 164 went red, and the rule now:** §9.5.2 permits two clearance amounts (the greater of
  float-bottom and hypothetical position, or "alternatively" exactly the float bottom). Hixie's
  `margin-collapse-164` assumes the first; the four mstensho WPT cases assume the second, and their
  structures are otherwise the same (a float and a cleared sibling inside a borderless box). The
  engine takes the alternative only where the chain is anchored at a BFC root's content edge or at
  preceding content; the new `TopChainHeldByAncestorEdge` keeps the first reading when an in-flow
  ancestor's top border or padding holds the chain. That is an engine policy between permitted
  readings, not a spec requirement. 164's cleared block now sits 48px below the bordered content
  edge, as in its in-page control, and both twins stay manual-pending.
- **Checks:** units 861/0 (2 new tests); gates css21 51 + 1 expected-fail, wpt 86 + 2; lane list
  0/65 + 4/127; F-route 185 manual-pending + 8 unsupported, no new fail; `F-pass.txt` 1657/1657 +
  1929/1929; `canary.txt` 490/490 + 473/473.

### Commit d53d71cc — BFC border-box fit re-landed, with negative margins toward a float absorbed

- **Moved (4):** WPT `floats-wrap-bfc-with-margin-004`, `-005`, `-008.tentative`, `-009.tentative`
  (the reverted `e8010ed8` gains). `new-fc-beside-float-with-margin-rtl` (Bd-pass) passes again.
- **Why the rtl case was lost, and the fix:** the batch-3 check laid the auto-width BFC's
  `margin-left: -20px` into the band, read a 20px overlap with the left float and pushed the box
  below it. An auto-width BFC fills the band, and a negative margin on a side a float bounds is now
  absorbed by the float's intrusion: the border edge stays on the band edge, and layout gets a band
  widened by the absorbed margin so §10.3.3 lands the box there.
- **Checks:** units 863/0 (2 new tests); gates css21 51 + 1, wpt 86 + 2; lane list 0/65 + 8/127;
  F-route no new fail (185 + 8); `F-pass.txt` 1657/1657 + 1929/1929; canary 490/490 + 473/473;
  `Bd-pass.txt` 129/129 + 141/141.

### Commit 0eb3873a — auto margins beside floats report used values to the containing-block edges

- **Moved (1):** WPT `auto-margins-used-values-with-floats.tentative` (6/6 subtests).
- **What changed:** §10.3.3 with §9.5 (CSSWG issue 9174): an `auto` margin of a BFC in the band
  beside floats resolves within the band, but its used value runs to the containing block's
  content edge, so the float's intrusion counts in it. Only the stored `Box.Margin` changes (what
  `getComputedStyle` reads); the box does not move.
- **Checks:** units 864/0 (1 new test); gates css21 51 + 1, wpt 86 + 2; lane list 0/65 + 9/127;
  F-route no new fail; `F-pass.txt` 1657/1657 + 1929/1929; canary 490/490 + 473/473.

### Handed out (batch 4)

- P: `margin-collapse-clear-002/003/008/009`, abs-pos marker bars paint 1px low against the
  reference; every box matches.
- J: `margin-bottom-applies-to-012..015`, the shared reference cannot match by construction.
- T: `intrinsic-size-float-and-line` and `table-valign-001`, max-content must sum floats beside
  each other and the line (`IntrinsicSizer.ContentMinMax`).

## Batch 4 stop

Three engine commits on `css21/b4-f` (all in owned files): lane list **9/192** (0/65 official +
9/127 WPT, from 0/192). Every commit was read with units, both gates, the lane list, F-route,
`F-pass.txt` and `canary.txt`; `Bd-pass.txt` was also read for the BFC re-land, which held Bd's
lost case. Cross-lane rule: the branch changes only `BoxEngine.Block.cs` and `BoxEngine.Floats.cs`
(F), the shared unit file and docs, so F-pass is the only owning-lane list; no `Drawer.cs` change.

**Still fails, honestly (owned):** `no-clearance-due-to-large-margin` (+`-after-left-right`; the
chain walker severs a cleared first child's margin before knowing whether clearance is needed),
`new-fc-separates-from-float-2/3`, `adjoining-float-nested-forced-clearance-002`,
`zero-width-floats-positioning` (the auto-BFC "props up" rule for a negative START margin pushes
it below; Chrome absorbs it at the zero-width float's edge), `floats-wrap-bfc-with-margin-006/007`,
`margin-collapse-162`. The SVG/replaced family, the multicol cases and the cross-lane items listed
under batch 3 stand.

## Batch 3 stop

Eight engine commits on `css21/b3-f` (the ninth is the outside-owned `IntrinsicSizer.cs` edit).
Lane list **22/216** pass (from 0/216): 7/77 official + 15/139 WPT. Every commit was read with
units, both curated gates, the lane list, `F-pass.txt` and `canary.txt`; no pass-list or canary
losses in the final state. Units need the `vendor/test262` and `vendor/html5lib-tests` junctions
to the main checkout (they are gitignored and absent from a fresh worktree).

**What moved:** `margin-bottom-103/104`, four `adjoining-float-*`/negative-clearance cases,
`block-non-replaced-width-001/004`, `block-in-inline-margins-002a/b`, four
`floats-wrap-bfc-with-margin-*`, `margin-right-007` (official+WPT twins where they exist).

**Out of the lane (not fixable here, listed for the integrator's regenerated list):**
- the SVG replaced family (`replaced-intrinsic-001/003/004/005`, `block-replaced-height-007`,
  `inline-block-replaced-height-007/008`, `inline-replaced-height-007`,
  `float-replaced-height-007`, `block-replaced-width-003/004`,
  `inline-block-replaced-width-002/003/004`, `inline-replaced-width-002/003/004`, the ten
  `visudet/replaced-elements-*` cases): SVG images are not decoded (6C's parked root cause) and
  §10.3.2's ratio rules are missing — media layer, integrator scope;
- `floats-clear-multicol-*` (4): CSS Multi-column Layout, outside CSS 2.1;
- judge readings and table/inline/font/positioning cases are in the other lanes' "Handed in"
  notes (J, Tb, T, P, S).


