# PATCH REQUEST s1-b15-s7-child-page-layout → S7 (Layout) / S3 (JsEngine) — cc S2

From: S1 (Parser & fork). Date: 2026-12-23. Batch: 15 (rulings-batch-s1-15.md R11).

## Request

Trigger `BoxEngine.Layout` for CHILD page trees on the HEADLESS / script-read path. Paint-time layout of child trees already works (see finding 1) — the gap is that nothing lays out a child root unless the page is painted, so in the headless conformance harness every Box-derived computed value on a child-document element reads 0.

## Evidence (verified by S1 this batch)

1. **Paint path is fine:** `Drawer.PaintIframe` (Lite/Drawer.cs:2084) recursively calls `DrawToBitmap(cw, ch, page.Root, page.Viewport, _renderScale)`, and `DrawToBitmap` runs `BoxEngine.Layout(root, ...)` at its start (Drawer.cs:95-103). So child trees ARE laid out when painted — iframe reftests are not affected by this gap.
2. **Headless/script path is the gap:** `JsEngine.EnsureLayout` (Lite/Scripting/JsEngine.cs:1715-1728) lays out `_root` only — no recursion into `ChildPage` roots. `WireChildFrames` (Lite/Parser.cs:1292+) wires JS parent context + load events only. In the headless harness nothing paints, so child boxes stay zero.
3. `JsComputedStyle.getPropertyValue` (Lite/Scripting/Dom/JsComputedStyle.cs:44-57) reads margin-*/padding-*/border-*-width/width/height from `_node.Box` — for child-document elements in a headless run that box is never computed → 0px.
4. S1 pin `ChildDocument_OriginSheetsAndOwnHintsApply` (Lite.Tests/Html5Batch15DimensionListHintTests.cs) proves the child pipeline is otherwise correct: child bodies DO receive the origin sheets (cascaded UA body margin reads 8px) and their own presentational hints (override channel reads 20px) via ParseChildPage → ParseOpenedDocument → InjectOriginSheetsDom (Parser.Cascade.cs:134). The hint/parse path is NOT the gap; only the Box-backed read path is empty.
5. WPT impact: `html/rendering/non-replaced-elements/the-page/iframe-body-margin-attributes.html` child cases (2 of 3 subtests — the child body should compute 20px from its own attributes; reads 0px), and `html/rendering/pixel-length-attributes.html` iframe/frame/body families once the harness is fixed (see s1-b15-s2-child-realm-computed-style.md).

## Questions for the owners

- Should the parent's `JsEngine.EnsureLayout` recurse into `ChildPage` roots (laying out each child at its frame box size), or should the child's own engine be triggered when a parent script reads child geometry? (S3/S2 to advise; S1 notes each child page has its own JsEngine and its own viewport state — PaintIframe syncs `page.Viewport.ViewportHeight` to the frame box before painting, so a layout trigger must do the same or size from the frame node's box.)
- Alternative (S2): `JsComputedStyle` could fall back to the resolved style channel when the node's tree has had no layout pass — but that changes used-value semantics; owner's call.

## Note

S1's batch-15 margin hints now propagate iframe marginwidth/marginheight to the child body (R4 corrected target, WPT-pinned) — the hints are correct and in the channel; this request is purely about making Box-backed reads see them on the headless path.
