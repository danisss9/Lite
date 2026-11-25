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

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

- `box-offsets-abs-pos-001`, `box-offsets-rel-pos-001` (official html4 + WPT, from F): the stated
  corner squares are found 10 times where 4 are expected — the absolute/relative corner offsets
  duplicate in the render (or the detector counts the pairs); layout, not flow.
- `display-none-002` (official html4 + WPT, from F): a `display:none; position:fixed` div still
  paints its red background. §9.7: "'display' has the value 'none' ... the element generates no
  box" — the fixed-position pass must skip display:none before the positioned layout.
- `margin-percentage-inherit-001` (official html4 + WPT, from F): the percentages, inherit and
  positions are right; the only pixels are one bottom row of the green rectangle (y=282 vs 281,
  200 px) — a subpixel height/background rounding.
- `float-root` (WPT, from F): `:root { float: right }` — the root float is ignored; the reference
  floats the body right with `margin-top: 0`. §9.5.1 says a UA MAY treat the root float as none;
  the suite asks for the other reading, so the root/body float has to be routed.
- `zero-width-floats-positioning.tentative` (WPT, from F): a BFC with `margin-left: -50px` beside
  a zero-width left float and a 25px right float: ours paints green from the viewport edge
  (border box -50..100) where the reference starts at the body content edge (an 8px strip). The
  border-box position of a float-adjacent BFC with a negative start margin.
- `auto-margins-used-values-with-floats.tentative` (WPT, from F/6C): parked — tentative
  (csswg#9174); needs the band-aware §10.3.3 auto-margin solve (start side against the float
  band, end side against the full containing block).

## Edits outside owned files

## Progress
