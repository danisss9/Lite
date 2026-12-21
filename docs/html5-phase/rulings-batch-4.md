# Batch 4 rulings — a margin takes no pointer, Lane C

Closes **patch request 9** (`Lite/Drawer.Text.cs:54`). Branch `vibe/encoding-hb1-floor`, from `main`
at `1e9acc23`; one code commit and this record.

## 1. The defect and the change

`PaintTextBlock` — the painter shared by H1–H6, P and LABEL — registered its hit region from
`box.MarginBox`. It was the only margin-box registration in the engine. CSS 2.1 §8.1 puts a margin
outside the element's own box, so a paragraph with a 100px bottom margin answered for everything in
that 100px: mousedown, mouseup, click, the hover target and the input-action dispatch all landed on
the paragraph. That is why `uievents/order-of-events/mouse-events/click-on-body.html` wanted
`<body>` and got `<p id=guineapig>`.

The registration is now the **border box** — the box the element occupies and paints, padding
included. Not the content box: an in-flow child or a line box is *inside* the border box, so nothing
in this change reasons about them, and an empty block of zero height stays legitimately unclickable.

**Lane B's consumer-side filter is kept untouched** (`BrowserWindow.RegionClaimsPoint`, and the same
filter in `HitRegion.CursorAt`): the claim shape "inside the margin box, outside the border box" is
still refused on all five topmost-region loops. It is now defence in depth rather than the mechanism,
and the two agree about which box is clickable — which is the one thing this fix had to avoid
breaking, because the *cursor* and the *target* read the same question through different paths.

## 2. Measurement

`^uievents/` is the slice, measured before and after on the same tree with `--parallel 2`:

| | pass | fail | unsupported | timeout | total |
| --- | --- | --- | --- | --- | --- |
| before (`1e9acc23`) | 16 | 50 | 6 | 1 | 73 |
| after | 16 | 50 | 6 | 1 | 73 |

**Path-level: 0 lost, 0 gained.** `click-on-body.html`, `click-on-div.html` and `click-on-html.html`
— the three that lane B's consumer filter is holding up — are still green. Reports:
`artifacts/uievents-before.json`, `artifacts/uievents-after.json`.

That the slice does not move is the expected and correct result, and it is worth being explicit about
why: the filter refuses the margin-shaped claim, so a click in a paragraph's margin *already*
reached the right element. What the registration defect kept alive is every consumer that does not
go through those five loops — the input-action dispatch among them — and the round-trip the filter
had to do on every point. The fix removes the bad data rather than filtering it five times.

## 3. The tests, and proof that they pin the change

New file `Lite.Tests/HitRegionMarginBoxTests.cs` (4 tests). They read the **regions the painter
produced**, not what a click resolves to, precisely because a click-level assertion cannot
distinguish a correct registration from one the consumer filter is covering for:

1. `ParagraphRegion_IsTheBorderBox_AndTheMarginIsNotInIt` — the region's bottom is the border box's
   bottom, and `marginBox.Bottom − borderBox.Bottom` really is the 80px the fixture declares.
2. `TextInsideTheBlock_IsInsideTheBlockRegion` — the centre of the paragraph's text run and a point
   on the padding edge are both inside the region. This is the **over-shrink guard**: text becoming
   unclickable is invisible in a render and obvious here.
3. `TheMarginGap_BelongsToNobody_NotTheParagraph` — a point 50px into the bottom margin is inside the
   margin strip and outside the region.
4. `HeadingAndLabelUseTheSameRule` — H1 and a block-level LABEL, so a partial edit back to the margin
   box in the shared painter cannot slip through.

**Negative check (the tests fail without the fix).** Reverting line 61 to `box.MarginBox` and running
the same filter:

```
FAIL HeadingAndLabelUseTheSameRule: <H1> region bottom: expected 36,8 but got 76,8
FAIL ParagraphRegion_IsTheBorderBox_AndTheMarginIsNotInIt: expected 18,4 but got 98,4
FAIL TheMarginGap_BelongsToNobody_NotTheParagraph: the margin gap must not be part of the paragraph
1 passed, 3 failed
```

The deltas are exactly the fixture margins (40px and 80px). `TextInsideTheBlock…` passes either way,
which is right — it guards the other direction.

## 4. Gates

| Gate | Result |
| --- | --- |
| `css21` (mandatory — `Lite/Drawer.Text.cs` is the paint path) | **52 passed, 0 failed, 0 expected-fail, 0 unexpected-pass** |
| `HitRegionTargetTests` | 5 passed |
| `Cursor` | 10 passed |
| `HitRegion` (both filters together) | 11 passed |
| `HitRegionMarginBoxTests` (new) | 4 passed |
| `^uievents/` | 16/73, path-identical to before |

A margin-box region becoming a border-box region cannot move a CSS approved render — margins still
paint, this is hit testing — and `css21` confirms that on this tree rather than by argument.
