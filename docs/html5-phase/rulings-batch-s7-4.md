# Rulings — batch s7-4 (P1 hint-key border visibility + P2 headless child-page layout trigger)

Date: 2026-12-23. Agent: S7 (Layout & rendering). Base: main `f4c48af1` (post-Integration
Window 2) + this batch's changes. Naming: post-window convention `rulings-batch-s7-N.md`.
Written before code per truth rule §4.6; pin results and the verification battery are
recorded in §5 (appended at commit time).

## 0. Provenance

Both items are patch requests from S1's batch-15 analysis, routed by the coordinator
(2026-12-22/23). S1's request docs (on `vibe/you-are-s1-parser-fork`):
- `docs/html5-phase/patches/s1-b15-s7-border-box-hint-visibility.md` (R7/R12)
- `docs/html5-phase/patches/s1-b15-s7-child-page-layout.md` (R11)
S1's batch 15 itself landed on their branch as `39f637cf` + `d762d9e3` (base `f4c48af1` +
`926e5517`); the iframe frameborder + UA `iframe {2px inset}` half remains parked on
`wip/b15-iframe-border` @ `0bb2050a` pending P1.

## P1 — GetBorderSideWidth honours presentational-hint keys (real elements only)

**Ruling: target / engine (S7 custody: `Lite/Extensions/DrawCommandExtensions.cs`).**

Mechanism (verified by code read on `f4c48af1`):
- `GetBorderSideWidth` (:2545) honoured `StyleOverrides` keys only when UNMARKED —
  excluding both `CascadeAppliedProps` and `HintAppliedProps` (:2562-2563 pre-batch).
- Consumers: `GetOwnBorderWidth` → `GetBorderWidth` → layout geometry (`node.Box.Border`,
  BoxEngine), Drawer paint, AND `JsComputedStyle.getPropertyValue` used-value reads
  (`JsComputedStyle.cs:52-55` return `_node.Box.Border.*`). Border-STYLE reads
  (`GetBorderStyleSide`) go through `TryResolveStyle` first, which reads `StyleOverrides`
  without marking checks — styles already saw hints; widths did not. Asymmetric with the
  margin/padding path (`GetSizeOrDefault` checks `TryResolveStyle` first — S1's evidence 3).
- Hint marking: the presentational-hint pass stamps `HintAppliedProps` (Parser.cs:2336);
  `StyleResolver.DeclaresOwnValue` treats hint-marked keys as own declared values.
- Already-stamped hint border widths on main today (blast radius): hr `size` → width ÷ 2
  (Parser.cs §14.3.12, :2462-2465), hr `size=1` → bottom 0px, table `border`,
  replaced-element `border` (int.TryParse parsing; S1's batch-15 PixelLength refinement
  lands on their branch).

Fix (as landed): honour hint-marked keys **for real elements only** — S1's proposed
variant ("honor hint keys only for real elements (non-pseudo, non-anonymous)"). The
condition becomes: key present AND not cascade-marked AND (not hint-marked OR node is not
a `#`-prefixed synthesized box). Pseudo/anonymous boxes keep the pre-batch behaviour
exactly, so the documented Acid2 constraint (honouring marked keys globally broke Acid2's
pseudo/anonymous boxes) cannot fire through this change. Cascade-marked keys stay excluded.
Unmarked inline-mutation keys keep working unchanged.

Target basis: HTML 5.0 REC §14.3 presentational hints are author-level declarations whose
used values must be visible in geometry, paint and computed used reads; WPT
`iframe-frameborder.html` (13 subtests) and `pixel-length-attributes.html` border families
pin the expected values. CSS 2.1 §6.4.4 (hints lose only to author declarations — the hint
pass's own guard already enforces that before stamping).

## P2 — EnsureLayout recurses into ChildPage roots (headless layout trigger)

**Ruling: target / engine (layout-trigger path). Custody note: `JsEngine.cs` lives in
`Lite/Scripting/`, outside S7's original custody list. The coordinator granted a written
one-batch custody exception per §4.1 (2026-12-23, Window-3 coordination message): the
EnsureLayout recursion is layout-trigger logic S7 root-caused; S3 should review the s7-4
commit. S1's request doc addresses "S7 (Layout) / S3 (JsEngine) — cc S2".**

Mechanism (verified by code read + diagnostics):
- `JsWindow.getComputedStyle` (JsWindow.cs:776-780) triggers layout via the STATIC
  `JsEngine.Instance?.EnsureLayout()` — not the receiving window's engine. The conformance
  harness relies on Instance being the top-level page engine after load
  (`HeadlessPage.cs:38`).
- `EnsureLayout` (JsEngine.cs:1710 pre-batch) laid out `_root` only. `BoxEngine.Layout`
  has exactly three call sites engine-wide: DrawToBitmap ×2 (paint), EnsureLayout. There
  is NO parse-time layout (verified diagnostically: child boxes are zero before any
  layout trigger).
- Paint lays out child roots: `PaintIframe` (Drawer.cs:2084) → `DrawToBitmap(cw, ch,
  page.Root, page.Viewport)` → `BoxEngine.Layout(root, w, h)` (Drawer.cs:95), with cw/ch
  from the frame node's `Box.ContentBox` (`Math.Max(1, round)`) and
  `page.Viewport.ViewportHeight = ch` synced first.
- Headless: no paint → child roots never laid out on script-triggered layout →
  Box-backed computed reads of child-document elements read 0. This blocks S1's batch-15
  WPT cases: `iframe-body-margin-attributes.html` child subtests and the
  `pixel-length-attributes.html` iframe/frame/body families (once its harness read path
  is fixed — S2's court per S1's R9/R12).

Fix (as landed): after `BoxEngine.Layout(_root, …)` in `EnsureLayout`, walk the tree; for
each node with a `ChildPage`: cw/ch = `Math.Max(1, round(node.Box.ContentBox.Width/Height))`;
`page.Viewport.ViewportHeight = ch`; `BoxEngine.Layout(page.Root, cw, ch)`; recurse into
`page.Root` (nested frames). Mirrors PaintIframe exactly. `display:none` subtrees are
skipped (mirrors `PaintNode`'s early return — paint never lays those out). Deliberately
does NOT call the child engine's own `EnsureLayout` (that would lay out at the parse-time
`innerWidth/innerHeight`, not the frame's actual content box). Re-entrancy safe: the
`_layingOut` guard covers the whole method; the recursion calls `BoxEngine.Layout`
directly. Idempotent like the existing root re-layout.

Diagnostics that shaped the fix (all on the pre-fix binary unless noted):
- Child boxes are zero before any layout trigger — no parse-time layout exists.
- `JsEngine.Instance` does not switch during `contentDocument`/`contentWindow` access or
  `DrainTree` in the tested flows; the parent-Instance condition is the harness condition.
- With the fix, a parent-realm read of a child element returns the spec-correct used value
  at the frame's content-box size (92px = 50% of 200−16 body margins in the diagnostic
  page; pins zero the body margin for clean arithmetic).

## 4. Out-of-scope observations (flagged, not fixed here)

1. **Child-window script-visible `innerWidth/innerHeight`** are set only at construction
   from parse-time defaults (width/height attributes or 300×150; `JsWindow.cs:86-87`);
   `UpdateViewportSize` callers are BrowserWindow only, top-level engine. Script-visible
   viewport sync for nested contexts is a separate question — flagged to S2. This patch
   fixes LAYOUT (box-backed reads), not innerWidth values.
2. **Iframe `display:none` does not materialize** through document `<style>` or inline
   style in this engine (diagnostic: `GetDisplay` returns Block, frame lays out at the
   300px default). Pre-existing style-channel quirk, likely its own WPT failure family —
   flagged to S1/S2. The P2 recursion keeps its display:none guard regardless (mirrors
   PaintNode; matters for display:none ANCESTORS of frames).
3. **Script-set inline styles on child-document elements** do not reach layout (diagnostic:
   script-inserted grandchild frame with `setAttribute('style', 'width:100px…')` laid out
   at the 300px default while `NeedsStyleResolution` was false). Pre-existing style-channel
   gap in child documents — flagged to S1/S2; not the layout-trigger gap. Width/height
   ATTRIBUTES on script-inserted frames do reach layout (IframeTests 304px pattern).
4. **S1's R8 ruling accepted**: the batch-3 residue observation (img `width=50%` →
   "100px") is not a defect — img width/height are dimension-mapped, percentages allowed.
   My flag is closed; no code.

## 5. Verification

Unit pins (new file `Lite.Tests/Html5S74HintBorderChildLayoutTests.cs`, 6 pins):
- P1: hr `size=4 color=red` hint honoured in Box geometry (2px all sides) AND
  JsComputedStyle used read ("2px"); hr `size=1` zero bottom honoured with other sides
  keeping UA 1px (both-ways); cascade-marked override still excluded (Acid2 guard, 3px
  author value wins over marked 5px); unmarked inline override still honoured (5px).
- P2: headless parent-realm `contentWindow.getComputedStyle` on a child element reads
  100px (frame content box 200, body margin zeroed) vs 0px pre-fix; nested script-built
  grandchild frame (attribute-sized 100×50) reads 50px through two recursion levels.
- Result: **6 passed, 0 failed** (filtered run `--filter "Html5S74"`).

Evidence battery (logs in `Lite.Conformance/artifacts/s7-b4-*.log`, slice reports in
`s7-b4-complete/`). **All results recorded 2026-12-23:**

| Check | Result |
|---|---|
| Unit pins (`--filter "Html5S74"`) | **6 passed, 0 failed** |
| Filtered units | Acid 9/9, Iframe 26/26, Border 82/82, Layout 158/158, Table 146/146 — all green |
| css21 gate | **52 passed, 0 failed** (mandatory gate holds) |
| Media canary (6 css/CSS2 `<video>` fixtures) | 4/4 applicable PASS, exit 0 |
| Complete 519-term slice vs `s7-w2-complete` | 435 paths, identical set; **exactly 1 diff: `the-hr-element-0/size-with-color-or-noshade.html` fail→pass** (P1 making the hr size hint visible in Box-backed reads — the intended effect); **0 pass→fail regressions**; outcomes 252 pass / 164 fail / 12 unsupported / 6 timeout / 1 empty |
| C-pass.txt baseline | held in all 9 chunks (0 regressed, 0 missing) |
| `--suite acid` | acid1 PASS; acid2 + acid2-scrolled FAIL — **pre-existing on main `f4c48af1`, proven by control run** (below) |

**Acid2 control experiment (mandatory for P1, turned into a program finding):** the first
acid run skipped all cases (acid files not vendored in this worktree — fixed with a
`vendor/acid` junction to the main checkout, same pattern as the `vendor/wpt` junction).
With cases running: acid2 35541 differing pixels (7.404%), acid2-scrolled 33508 (6.981%).
Acid2's source contains **no presentational-hint attributes and no iframes**, so neither
P1 nor P2 can fire on it through their intended paths. Control run on the clean tree
(both engine files reverted, rebuilt): **identical pixel counts** (35541 / 33508).
Re-applied the batch, rebuilt: identical counts again, pins 6/6 still green. **Conclusion:
the acid2 render breakage predates this batch — it comes from the Window 1/2 merges, and
my changes are acid-neutral (pixel-identical).** acid1 passes throughout, so the harness
and baselines infrastructure works. Action for the coordinator: the acid2 baselines need
either a regression fix (bisect the window merges) or visual sign-off + re-approval
(`--update-baselines` requires visual sign-off per AcidRunner's own comment — not done
here, not S7's unilateral call). Render artifacts: `artifacts/acid2-render.png` etc.

## 6. Joint follow-ups

- S1's parked iframe half (`wip/b15-iframe-border` @ `0bb2050a`: UA `iframe {2px inset}` +
  frameborder hint) can land once P1 is verified — joint measurement on one identity with
  this slice as canary (S1's proposal; fold into the batch-16 window).
- S1's batch-15 re-run requests on `d762d9e3`: lists slice (li/ul flip, ol held),
  `iframe-body-margin-attributes.html` (main-body case flips; child cases need P2 — this
  batch), `iframe-marginwidth-marginheight.html` (window[0].document TypeError — S2/S3
  custody per S1). Planned as a cherry-pick verification on top of this batch's commit.
- Joint batch 16 (fieldset/legend): S1 ready; order = unit pins explicit CSS first → S1's
  UA half (REC §14.3.13) → joint WPT measurement; canary = the 26 passing fieldset paths
  from `s7-b2-afterS1.json`; zero regressions before any flip claim. Window to be named
  staggering around chunked runs.
