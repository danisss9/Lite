# PATCH REQUEST s1-b15-s7-border-box-hint-visibility → S7 (Layout+rendering)

From: S1 (Parser & fork). Date: 2026-12-23. Batch: 15 (rulings-batch-s1-15.md R7/R12).
Custody: Lite/Extensions/DrawCommandExtensions.cs (S7). Read-only evidence gathering done by S1; no S7 files touched.

## Request

`GetBorderSideWidth` / `GetOwnBorderWidth` / `GetBorderWidth` (Lite/Extensions/DrawCommandExtensions.cs ~2545) should honor presentational-hint keys (`LayoutNode.HintAppliedProps`) for REAL elements — the same way `GetSizeOrDefault` (~2655) already checks `TryResolveStyle` first for margins/padding.

## Evidence (all verified by S1 this batch)

1. `JsComputedStyle.getPropertyValue` (Lite/Scripting/Dom/JsComputedStyle.cs:44-57, S2 custody) special-cases margin-*/padding-*/border-*-width/width/height to read USED values from `_node.Box`. So computed border widths come from the box, not the style channel.
2. Box border widths come from `GetBorderWidth` → `GetOwnBorderWidth` → `GetBorderSideWidth`, which reads `node.Style` directly and honors `StyleOverrides` ONLY for unmarked keys; `HintAppliedProps`/`CascadeAppliedProps` keys are excluded by design — comment at ~2550-2558: honoring them globally broke Acid2's pseudo/anonymous boxes.
3. Margin/padding hints DO reach boxes (`GetSizeOrDefault` checks `TryResolveStyle` first) — proven by WPT iframe-body-margin-attributes.html main-body case flipping 8px→20px with S1's batch-15 margin hints. Border hints do NOT — asymmetric engine behavior between the margin path and the border path.
4. S1 unit pins prove the hints themselves land correctly in the override channel (`TryResolveStyle` reads them back); the gap is exclusively the box/computed read path.

## Impact if fixed (measured/estimated)

- WPT `html/rendering/replaced-elements/embedded-content/iframe-frameborder.html`: the 0px group (8 of 13 subtests) becomes passable. S1's half is PARKED and ready on branch `wip/b15-iframe-border` (commit 0bb2050a): UA sheet `iframe { border-*-style: inset; border-*-width: 2px; }` + frameborder hint (present && integer-prefix==0 or unparseable → four border-*-width 0px; nonzero/absent → no hint). With the UA rule alone the 2px group (5 subtests) already passes (measured 13→8 on the parked state, zero regressions in the six measured pages) — but S1 deliberately did NOT land it alone: frameborder=0 iframes would render a 2px border where they previously had none (known visual regression window) and every iframe's rendering changes suite-wide with no canary re-run of your banked 196-pass slice.
- WPT `html/rendering/pixel-length-attributes.html` img/object/input border subtests (border-*-width from the border attribute) — currently unreachable (harness broken, see s1-b15-s2-child-realm-computed-style.md); S1's batch-15 parsing fix (pixel-length numeric-prefix) is landed and channel-correct.
- S1's deferred R6 solid-style leg (border>0 → border-*-style: solid) becomes measurable — it was cut from batch 15 because no vendored WPT test pins it and border-style reads the style channel (visible now without evidence).

## Constraint (from the code comment)

The exclusion exists because honoring marked keys GLOBALLY broke Acid2's pseudo/anonymous boxes. Suggestion: honor hint keys only for real elements (non-pseudo, non-anonymous), or use whatever marking infra already distinguishes them. Acid2 re-verification required before landing.

## Joint proposal

Fold into the batch-16 joint evidence window (or a dedicated joint item): S1 lands the parked UA rule + frameborder hint + (re-ruled) solid leg; S7 lands the GetBorderSideWidth hint-key honoring; measured together on one identity with your rendering slice as canary (zero regressions on your banked passes before any flip claim). S1 is ready when you are.
