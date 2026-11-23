# Lane P: positioning and viewport (batch 3)

Merges 6.D ([6D-positioning.md](6D-positioning.md)). Branch `css21/b3-p`, worktree `C:\Repos\Lite\.claude\worktrees\b3-p`.
Case list `Lite.Conformance/artifacts/lanes/P.txt` (pass list `P-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Layout/BoxEngine.Positioned.cs
- Lite/Layout/Viewport.cs
- Lite/Layout/ElementScrollState.cs
- Lite/Drawer.cs: the stacking-context walk (`PaintChildrenSorted`, `CollectStackingItems`,
  `EstablishesStackingContext`, `PaintThroughClippers`) and the scrollbar painters

## Opens with (parked findings)

- Clusters: `positioning` (23), `abspos` (7), `box-display` (6), `visufx` (5), `overflow-applies-to`.
- The viewport scrollbar's own gutter (`background-bg-pos-207`). It changes the initial containing
  block of every tall page, so run the whole canary before and after.
- Vertical scrolling for `max-height`-clamped `auto` boxes.
- `containing-block-017/018`: a large red box is visible. The cause is abs-pos containing-block
  placement, at the inline fragments' padding-edge corners (6M → 6D).
- `outline-layout-002`, `content-177`: Appendix E paint order for outlines and stacked abs-pos boxes.
- `top/left/right/bottom/position-applies-to-005/006/015`: lane Tb owns the table-display variants (6E
  took them). Hand on any that are still on this list.

Status at open (23 November): the viewport gutter and the `max-height` scroll items were already in
this branch (`3de075c2`, `7a30ea2d`; `background-bg-pos-207` is on `V-pass.txt`). `outline-layout-002`
is on V.txt and `content-177` on G.txt; their cause is this lane's stacking walk, so they are worked
here and will show as gains on V's and G's lists. `top/left/right/bottom/position-applies-to-005/006/015`
are not on P.txt.

## Worktree

- `Lite.Conformance/vendor/{acid,html5lib-tests,manifest-venv-3.15,test262,wpt}` were absent from
  `b3-p` (they are git-ignored, so a fresh worktree does not get them). Without them units read
  767/24 and every official case's WPT twin fails with a 404. Junctions to the main checkout's
  directories were created as the sibling worktrees have them. Nothing is written under `vendor/`.
- **Do not use `git stash` in these worktrees.** The stash stack is shared by every worktree of the
  repository. A `git stash push` / `pop` here raced with lane G's at 13:22: lane G popped lane P's
  edit and lane P popped lane G's `Drawer.cs` hunk. Both were restored without loss (see the notice
  in [G-generated.md](G-generated.md)). To read a test against pre-fix code, swap the file from a
  saved copy instead (`artifacts/b3p/units.sh --pre`).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

## Edits outside owned files

## Progress

### 23 November 2026 — commit 73f2d95d (batch 3)

**73f2d95d — a split inline's containing block takes its first and last fragments.** §10.1: the
containing block of an abs-pos box whose ancestor is an inline is "the bounding box around the
padding boxes of the first and the last inline boxes generated for that element". `ContainingBlockOf`
took the union of every text fragment under the inline and laid the border outside it, so for an
inline split over lines the corner-anchored boxes landed on the corners of all its lines (60px left
and 209px right of the fragment edges §10.1 names). It now runs from the first line fragment's start
padding edge to the last fragment's end padding edge (start and end under the inline's own
'direction'), between the first fragment's top and the last fragment's bottom.
- Moved: `containing-block-031` (official) — 40000 red pixels → no failure red. It is routed to
  manual-pending ("four distinct green squares" needs recorded evidence), so it is not a pass.
- Still failing, less red: `containing-block-017` (official + WPT) 3775 → 2100; `containing-block-018`
  (WPT) 3900 → 2100; `containing-block-018` (official) unchanged at 3900. The squares now sit where
  §10.1 puts them; the red left is lane T's (an inline fragment with a negative margin is 35px too
  wide) and, for the official 018, lane Bd's (the inline boxes of an rtl line stay left-to-right).
- Handed to other lanes: `containing-block-017/018` + twins and the rtl fragment boxes to
  [T-text.md](T-text.md); the official `containing-block-018` to [Bd-bidi.md](Bd-bidi.md);
  `abspos-containing-block-initial-004c/d/005b/d` + twins (anonymous table wrappers paint a
  `display:table` root's border) to [Tb-tables.md](Tb-tables.md); the stash notice to
  [G-generated.md](G-generated.md).
- Readings: units 794/0 (793 committed tests + one uncommitted local probe; the two new
  `SplitInlineContainingBlock_*` tests fail on the pre-fix code); css21 51 + 1 expected-fail;
  wpt 86 + 2 expected-fail; lane list 86 cases — 0 gains, 0 losses, 1 to manual-pending, 4 with
  less red; `P-pass.txt` 1240/1240; `canary.txt` 963/963.