# HB11 rulings — a crossed press clicks the nearest common ancestor

Lane B (environment), batch HB11. Branch `html5/hb8-form-encoding` continues as the delivery branch.
All numbers are measured on this tree with the provisioned harness (`Lite.Conformance/vendor/wpt` at
the pinned revision plus `Lite.Conformance/artifacts/wpt-manifest.json`) and start-anchored filters
read from a file.

**The brief:** the crossed-press rule the previous batch diagnosed but did not take — hold the
mousedown target across the press, target `click` at the nearest common inclusive ancestor, and key
activation off the retargeted target rather than off the mouseup node. The coordinator's four
constraints (no double dispatch on the ordinary path, activation follows the retargeting, a press that
never ends must not hijack the next click, no shared ancestor means no click) are the shape of the
implementation, and each has a test.

## 1. The clause and the observed defect

UI Events §3.5: the `click` event is dispatched at the nearest common inclusive ancestor of the
`mousedown` and `mouseup` targets; the element's activation behaviour runs because the click targets
*it*. HTML's activation behaviour is defined on the event's target, so retargeting and activation are
one decision, not two.

Before this batch the engine dispatched `click` at whatever the pointer was over at release and ran
that element's activation:

```
click_event_target_siblings    expected: mousedown@red_div,mouseup@blue_div,click@div_container,…
                               observed: mousedown@red_div,mouseup@blue_div,click@blue_div,…
                               then the link pair's "click" followed link2's href and the sequence
                               truncated at mousedown@link1,mouseup@link2
click_event_target_child_parent expected: … mousedown@link_container2,mouseup@link2,click@link_container2
                               observed: … mousedown@link_container2,mouseup@link2      (no click)
```

## 2. Implementation

`Lite/BrowserWindow.cs` only (this lane's custody):

1. `_pressTarget` — the node the press started on, set in `OnMouseDown` from the region the press
   claimed.
2. `ResolveClickTarget(upIndex, x, contentY)` — the release region's node, then
   `NearestCommonElement(press, release)`: walk up from the press target, take the first candidate
   that is an inclusive ancestor of the release target **and** has a DOM identity (a `TagName` that
   does not start with `#`). Anonymous block and line boxes stand in for their element, so a press on
   one child of a block-level link and a release on its sibling clicks the link rather than the
   anonymous box the layout put between them. Returns `(null, -1)` when the two share no element —
   the "no click at all" answer, not a click at the root.
3. Activation runs on **that target's own hit region** when the release point lies inside it
   (`clickIndex`), or dispatches the click without activation when it does not. Because the same
   region index is used when press and release agree, the ordinary path is byte-identical to before:
   one click, one activation.
4. Clearing, per the coordinator's third constraint: `_pressTarget = null` at the top of every
   `OnMouseDown` (a press that goes to a frame or a scrollbar leaves nothing behind), when the
   pointer leaves the frame in `OnMouseMove`, at the top of `Navigate`, and after every release.

## 3. Verdicts

| Case | Verdict | Clause |
|---|---|---|
| `uievents/click/click_event_target_siblings.html` | **pass** (was `fail`) | UI Events §3.5 (`click` targets the nearest common inclusive ancestor); HTML §4.8 activation behaviour applies to that target. |
| `uievents/click/click_event_target_child_parent.html` | **pass** (was `fail`) | Same clause pair, the ancestor/descendant direction. |
| Same-document link activation dispatches **no `click` event** | **queued, not taken** | The `Href` branch navigates and breaks before the click dispatch. Found while pinning the anchor case: `<a>` activation here is a bare navigation, so any `uievents/click/*` page that listens for the click on a link is blocked by it. Next item. |

No classification work in this batch and no profile status touched.

## 4. Measurement, with provenance

Before-state: base commit **`d5822993`** (content-identical to the integrated `1e9acc23`), produced by
`git stash push Lite/BrowserWindow.cs`, rebuild, run, `git stash pop`. One source file; named because
a click/activation change reaches the input path and the reader should not have to guess which files
made the before-state. After-state: the same tree with the change. Slice:
`--filter "@Lite.Conformance/artifacts/lanes/html5/B-hit.terms"` (`^uievents/`, 73 cases).

| Outcome | before (`d5822993`, `BrowserWindow.cs` stashed) | after |
|---|---|---|
| pass | 16 | **18** |
| fail | 50 | 48 |
| unsupported | 6 | 6 |
| timeout | 1 | 1 |

Exactly two changes, both `fail → pass` (`click_event_target_siblings.html`,
`click_event_target_child_parent.html`); zero regressions among the 16 paths that were green before.

Gate: `--filter "@…/B-pass.terms" --baseline …/B-pass.txt` → `31/31 held, 0 regressed, 0 missing`
(two paths promoted). Units on the same build: `ClickTargetTests` 7/7, `HitRegionTargetTests` 5/5,
`Click` 15/15, `Cursor` 10/10, `Event` 38/38, `Hover` 4/4, `Focus` 5/5, `TestDriver` 7/7,
`Scroll` 18/18, `Form` 121/121, `FetchSurface` 11/11.

## 5. The tests, and which of them would notice a regression

`Lite.Tests/ClickTargetTests.cs`, 7 tests. On the pre-change tree three fail:

- `CrossedPress_TargetsTheNearestCommonAncestor` — `click@blue` instead of `click@container`.
- `CrossedPress_DoesNotActivateTheReleaseTarget` — the link pair truncates at `mouseup@link2`
  (the pre-change engine followed `link2`), and the fragment navigation must not happen.
- `CrossedPress_WhoseAncestorIsALink_ActivatesThatLink` — press one child of a block-level link,
  release its sibling: no navigation before, `#target` after. This is the "activation follows the
  retargeted target" direction the coordinator asked for, and it is why the ancestor walk skips
  anonymous boxes: with the naive `CommonAncestor` the shared ancestor was the anonymous block the
  layout inserts, which has no node key, so nothing was dispatched at all.

The other four are guards that pass either way and exist so the *new* mechanism cannot rot:

- `PressAbandonedOutsideTheFrame_DoesNotHijackTheNextRelease` — press red, pointer leaves the frame,
  release over blue: `click@blue`, i.e. the abandoned press is not the ancestor of a later release.
- `PressTargetRemovedBeforeRelease_NeverClicksTheRemovedNode` — `mousedown@gone` is the last the
  removed node hears; the click never targets it and never falls back to the root.
- `SamePressAndRelease_StillTargetsThatElement`, `SamePressAndRelease_OnALink_StillNavigates` — the
  ordinary path, unchanged.

## 6. Parked

- `cors/` — still on the coordinator's unwritten wptserve handler list. Unchanged, not waited on.
- The link-activation gap in §3 — the next item in this lane's file, and it needs its own decision
  about ordering (dispatch the click, then navigate, and honour `preventDefault`).
- No new cluster measurement: `B.terms` is still pending a regeneration from a full run, so the
  2,973-case queue is not re-measured and no queue-level delta is claimed. The slice above is a
  sub-cluster A/B.

## 7. Exact commands

```bash
# units
dotnet run --project Lite.Tests/Lite.Tests.csproj -c Release --no-build --framework net8.0 -- --filter ClickTargetTests
# slice, after
dotnet run --project Lite.Conformance/Lite.Conformance.csproj -c Release --no-build --framework net8.0 -- \
  --suite html5 --filter "@Lite.Conformance/artifacts/lanes/html5/B-hit.terms" --parallel 4 \
  --report artifacts/lanes/html5/uievents-cross-after.json
# slice, before (base d5822993)
git stash push Lite/BrowserWindow.cs
dotnet build Lite.Conformance/Lite.Conformance.csproj -c Release
#   … same command, --report artifacts/lanes/html5/uievents-cross-before.json
git stash pop && dotnet build Lite.Conformance/Lite.Conformance.csproj -c Release
# gate
dotnet run --project Lite.Conformance/Lite.Conformance.csproj -c Release --no-build --framework net8.0 -- \
  --suite html5 --filter "@Lite.Conformance/artifacts/lanes/html5/B-pass.terms" \
  --baseline Lite.Conformance/artifacts/lanes/html5/B-pass.txt --parallel 4
```
