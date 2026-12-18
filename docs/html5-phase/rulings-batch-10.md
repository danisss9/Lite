# HB10 rulings — hit-region geometry and event-target identity

Lane B (environment), batch HB10. Branch `html5/hb8-form-encoding` continues as the delivery branch.
Every number below is measured on this tree with the provisioned harness
(`Lite.Conformance/vendor/wpt` at the pinned revision plus
`Lite.Conformance/artifacts/wpt-manifest.json`) and start-anchored filters read from a file, never
substrings.

**The brief:** `uievents/order-of-events/mouse-events/click-on-body.html` is unblocked and is this
lane's file; the same hit-region defect sits under every click, hover and focus case in the cluster,
so it pays more per line than another `cors/` pass.

## 1. What the case was actually asserting

The page exposes a 100px strip of `<body>` under a paragraph (`#guineapig { margin-bottom: 100px }`,
`body { background-color: blue }`, a second paragraph so the margin cannot collapse) and does one
thing:

```js
document.body.addEventListener('click', function (event) {
  assert_equals(event.target, document.body, 'target of click event must be the body element');
  assert_equals(event.eventPhase, Event.AT_TARGET, 'click event must propagate to the body element at the Target Phase');
  ...
});
await test_driver.click(document.body);
```

`test_driver.click(document.body)` clicks the **centre of the element's own border box**, which for
this page lands in the margin gap. Two separate assertions, and the recorded detail text had been
showing both failing with `expected Element node <body>` / `got Element node <body>` — the same
serialisation on both sides, which is the signature of an identity failure, not a wrong element.

## 2. Diagnosis 1 — a block's margins take the pointer

Measured on this page (temporary diagnostic, deleted before the commit): `body` border box
`16 → 152.8`, `#guineapig` `16 → 34.4`, viewport 800×600, so the click at `y = 84` is inside the
100px gap that is meant to be `<body>`. The click reported `guineapig@84`.

`Lite/Drawer.Text.cs:54`:

```csharp
_hitRegions.Add(CursorRegion(box.MarginBox, node, node.Href, node.NodeKey));
```

It is the only registration in the painter that uses `MarginBox`; every other one
(`Drawer.cs:408`, `Drawer.Text.cs:111`, `Drawer.cs:1163`, `Drawer.cs:1852`) uses `BorderBox`. Those
regions are not `CursorOnly`, so the margin box answered for `mousedown`, `mouseup`, the click, the
hover target (`HitTargetNode`) and the `InputAction` dispatch — one registration, five consumers,
which is why the defect sat under the whole click/hover/focus family and not just this page.

## 3. Diagnosis 2 — a trusted event's target was not the element's wrapper

With the geometry fixed the click reached `<body>`, and the case **still** failed, now visibly on
identity. Discriminated with a temporary diagnostic on the same markup:

| Click path | `e.target === document.body` | expando set on `document.body` visible on `e.target` | `e.target === e.currentTarget` | geometry |
|---|---|---|---|---|
| `document.body.click()` (script) | **true** | `bodywrap` | true | 136.79 |
| `__lite_testdriver({op:'click'})` (trusted) | **false** | `none` | true | 136.79 |

Same document, same node (`1 + 1 = 2` reads: `document.body === document.body`,
`document.body === document.documentElement.lastElementChild`,
`document.getElementById('guineapig').parentNode === document.body` are all true, and
`DocumentState.ForDomNode(document.Body)` is reference-equal to the layout tree's body), same engine
(`JsEngine.Instance == engine`), so the difference had to be the wrapper:

```csharp
// BrowserWindow.DispatchClickWithCoords (and, identically, DispatchKeyEvent)
evt.target = new Scripting.Dom.JsElement(engine.RawEngine, node);
```

`new JsElement(...)` bypasses `JsElement.For`, whose `ConditionalWeakTable` is the per-realm identity
cache, so each trusted event minted a second wrapper for a node that already had one. Consequences
beyond this page: `event.target === el` is false for every user-agent-generated click and key, and a
script-set expando (`el.__x = …`) is invisible on the target it just clicked — a class of failure
that reads as "the engine targeted the wrong element" while the element is right.

## 4. Fixes, both in this lane's custody

1. **`Lite/BrowserWindow.cs`** — `RegionClaimsPoint(region, x, contentY)` refuses one claim shape
   only: a point inside the node's margin box and outside its border box. Applied to all five
   "topmost region" loops (mousedown, range start, mouseup, the click/`InputAction` loop,
   `HitTargetNode`). Regions for widget sub-rects, inline fragments, the dropdown, the scrollbar and
   the frame overlay are untouched — they sit outside the margin box and answer exactly as before.
2. **`Lite/Models/HitRegion.cs`** — `CursorAt` takes an optional `claims` predicate so the cursor is
   honest over the same gaps; `BrowserWindow.CursorSpecAt` passes the same refusal.
3. **`Lite/BrowserWindow.cs`** — `DispatchClickWithCoords` and `DispatchKeyEvent` build their target
   with `JsElement.For(engine.RawEngine, node)`. (The same `new JsElement(...)` pattern survives in
   `EditingCommands.cs` — a freshly *created* node that has no canonical wrapper yet, so it is
   correct — and in Lane A's `JsTreeWalker.cs:284,466`, which is routed, not touched.)

## 5. Verdicts with the governing clause

| Case | Verdict | Clause |
|---|---|---|
| `uievents/order-of-events/mouse-events/click-on-body.html` | **pass** (was `fail`) | UI Events §3.5 `click` targets the element under the pointer; CSS 2.1 §8.1 — a margin is transparent and outside the border edge, so the pointer in the gap is over `<body>`; DOM `Event.target` is the element's own wrapper (identity), not a per-dispatch copy. |
| `uievents/order-of-events/mouse-events/click-on-div.html` | **pass** (was `fail`) | Same clause pair, the `<div>` case of the same family. |
| `uievents/order-of-events/mouse-events/click-on-html.html` | **pass** (was `fail`) | Same clause pair, the `<html>` case. |
| `uievents/click/click_event_target_{siblings,child_parent}.html` | **fail, diagnosed** | UI Events §3.5: `click` is targeted at the nearest common inclusive ancestor of the `mousedown` and `mouseup` targets. This engine dispatches it to the `mouseup` target, and for sibling pairs it dispatches nothing. Next batch's first item (§7). |
| `uievents/order-of-events/mouse-events/click-order.html`, `click-cancel.html` | **fail, unrelated** | Event ordering / default-action cancellation; not hit testing. Not claimed. |

No case was reclassified, and no profile status was touched: this batch has no classification work in
it.

## 6. Measurement

`--filter "@Lite.Conformance/artifacts/lanes/html5/B-hit.terms"` (`^uievents/`, 73 cases), fixes
stashed then restored, one manifest, one build each way:

| Outcome | before | after |
|---|---|---|
| pass | 13 | **16** |
| fail | 53 | 50 |
| unsupported | 6 | 6 |
| timeout | 1 | 1 |

Per-case diff: exactly three changes, all `fail → pass`
(`click-on-body.html`, `click-on-div.html`, `click-on-html.html`); zero paths regressed, zero left the
queue. Reports: `artifacts/lanes/html5/uievents-{before,after}.json` (gitignored — the facts that must
survive are this table and `lanes/B.md` §1.5).

Gate, on the fixed tree: `--filter "@…/B-pass.terms" --baseline …/B-pass.txt` →
**`29/29 held, 0 regressed, 0 missing`** with the three new paths promoted to `B-pass.txt`. Unit
filters on the same build: `HitRegionTargetTests` 5/5, `Cursor` 10/10, `Event` 38/38, `Hover` 4/4,
`Click` 8/8, `Focus` 5/5, `TestDriver` 7/7, `Scroll` 18/18.

## 7. Parked, with reasons

- **Crossed-press click target** (§5, last row). Diagnosed, not taken: it is `OnMouseUp` and the
  region loop's `break`, it needs the mousedown target remembered across the press, and it interacts
  with activation behaviour (a click on a common ancestor that is not activatable must not navigate).
  Two cases in this slice plus the `click_order`-style family; worth a batch of its own, not a tail
  end.
- **The rest of `^uievents/`** — 50 `fail`, 6 `unsupported` (all `manual/window`: K4 evidence, the
  capture tool is still unbuilt and is the coordinator's call), 1 `timeout`
  (`mouse/crashtests/retrieve_coords_after_moving_target_outside_subdoc_and_hide_the_subdoc.html`,
  budget-undetermined). 14 of the 50 are `status 2` harness timeouts inside families that do report
  some subtests (`textInput/*`, `dblclick_event*`, `keyboard-click-event.html`), i.e. the remaining
  work there is event streams this engine never emits, not geometry.
- **`cors/`** — blocked on the coordinator's wptserve handler list (patch request 6), unchanged.
- **No new cluster measurement this batch**: `B.terms` is pending a regeneration from a full run, so
  the 2,973-case queue is not re-measured here and no queue-level delta is claimed. The `^uievents/`
  slice above is a sub-cluster A/B, not a queue count.

## 8. Exact commands

```bash
# units (own tests + the filters this batch touches)
dotnet run --project Lite.Tests/Lite.Tests.csproj -c Release --no-build --framework net8.0 -- --filter HitRegionTargetTests
# the slice, A/B (stash the two fix files to take the "before" side)
dotnet run --project Lite.Conformance/Lite.Conformance.csproj -c Release --no-build --framework net8.0 -- \
  --suite html5 --filter "@Lite.Conformance/artifacts/lanes/html5/B-hit.terms" --parallel 4 \
  --report artifacts/lanes/html5/uievents-after.json
# the gate
dotnet run --project Lite.Conformance/Lite.Conformance.csproj -c Release --no-build --framework net8.0 -- \
  --suite html5 --filter "@Lite.Conformance/artifacts/lanes/html5/B-pass.terms" \
  --baseline Lite.Conformance/artifacts/lanes/html5/B-pass.txt --parallel 4
```
