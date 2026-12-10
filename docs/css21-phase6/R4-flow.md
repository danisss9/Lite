# Lane R4: block flow, margins, floats and positioning route queue (batch 7, wave 2)

Branch `css21/b7-r4`, worktree `.claude/worktrees/b4-s`, base `ff765717`. No engine changes.
Queue: `R4.txt`, 276 cases (132 official, 144 WPT). Baseline at base: 0 pass, 268 manual-pending, 8 unsupported.
Regression list: `R4-pass.txt` (5,034 cases).

## Owned files

- `Lite.Conformance/Css21/VisualChecks.Flow.cs`
- `scripts/css21_pass_conditions/flow.py`
- `Lite.Tests/Css21FlowRouteChecksTests.cs` (new: the unit tests of R4's kinds and widened readings)
- `docs/css21-phase6/R4-flow.md` (this file)

## Edits outside owned files

One commit of its own, kept minimal (R1's pattern):
- `Lite.Conformance/Css21/VisualChecks.Core.cs`: one line in `Evaluate`'s dispatch,
  `_ when FlowKinds.Contains(check.Kind) => FlowCheck(...)`, so R4's kinds dispatch inside the Flow file.
- `Lite.Tests/Css21CoverageTests.cs`: `known.UnionWith(VisualChecks.FlowKinds)` registers them as known kinds.

No driver edit: the route-queue opt-in (`routeQueue`, R1) and the manual-pending yield (R2) are already on the base.

## Check kinds added or widened (VisualChecks.Flow.cs, flow.py)

| Kind | Sentences | Reading |
| --- | --- | --- |
| `edge-box` (new) | "there is a box at the top/bottom of the page", "… a green stripe on the right side of the page", "… a filled blue square below this text", each optionally "… and a marker bullet on its left-hand side / inside it"; overflow-applies-to-010's box with an optional marker; box-generation-003's marker "does not have a blue background" | the one sizable component of the stated colour anywhere on the page (offset boxes can sit above the instructions; without a colour: the one shape of 20x20 or more outside the instruction paragraph). 'at' an edge: within 1px of it. 'side': in that half of the page and within 10px of its edge (the body margin). 'below': under the instruction text. Optional shape: square (±2px), stripe/bar (3:1), filled (rectangular). Marker: a 2..24px ink piece within 40px left of the box, level with it, on a background that is not the box's (§12.5.1); or inside the box's left half |
| `box-relation` (new) | "the blue box fills the entire area of the (wide hollow) orange box/rectangle", "… is completely shifted below …", "there is a green box above a blue box below" | the largest component of each colour below the instructions. fills: A's bounds equal B's interior (inner edges read along A's middle row and column) within 1px. below: A.top ≥ B.bottom. above: A.bottom ≤ B.top + 1, with horizontal overlap of at least half the narrower box |
| `color-bands` (new) | "the following square/box should contain exactly two/three bands, one yellow, one lime(, one orange)" | the largest component below the instructions is a border ring; every row of its interior is one colour (≥98%); the runs of rows (≥2px) are exactly the stated colours, each once, in any order. The table's test and control columns share each row, so a disagreeing column fails |
| `same-width-corner` (widened: `Variant: "centered"`) | "the blue and orange boxes … are the same width, and they are horizontally centered inside the black box" | the existing reading, with both boxes' centres within 2px of the container's horizontal centre in place of the corner clause |
| `lines-spaced` (widened, new fields only) | "… and there is a marker bullet between the blue and orange lines", "… on/to the left-hand side of the orange box/line / the blue box", "the orange line has a marker bullet to its left-hand side", "… on all four sides" | `Bullet` between/left-of-a/left-of-b places the marker against the lines. `Variant: "rings"` reads nested four-sided rings: on each side a scan from A's outer edge inward crosses A, then 3px or more of neither colour, then B. A marker sentence over four-sided borders (margin-applies-to-010) falls back to the ring reading. A check without the new fields reads exactly as before |

Templates mapping queue sentences onto **existing** judges (all `routeQueue`):
- `marker-bullet` (min-height-applies-to-010 WPT, z-index-applies-to-010);
- `text-marker` with needle "filler text" (display-003);
- `shape-relation` corner of a "rectangle" (absolute-non-replaced-width-009) and "on the right-hand side of"
  (position-relative-008);
- `one-shape` "a filled green square" (block-non-replaced-width-008) and "a perfectly rectangular blue box"
  (blocks-027/028; the pages paint navy, so this one uses the hue-preserving `shades` reading);
- `stack-order` joined with "and if they are" (z-index-stack-003);
- `look-same` test/control pair (margin-collapse-141/164);
- `one-shape` "a single green band" (margin-collapse-143).
  - `margin-collapse-151` is deliberately not mapped: its two shrink-to-fit floats sit at different
    sub-pixel x, so identical "TEST" text antialiases differently (pixels differ at (+37,+54), #008080 vs
    #bcdede) while both boxes are 114px wide with the same bands. A pixel reading would misread it.

## Calibration corpus and negative control

- **Corpus** (`css21-llm-calibration`, 641 manifest cases, 202 distinct sentences): 3 sentences reach R4
  templates, on 7 renders: `position-applies-to-003/004` and `bottom-applies-to-007` (truth pass), and
  `padding-left-applies-to-010`, `float-applies-to-005/006/015` (truth fail). No sentence reaches
  `box-relation`, `color-bands`, `look-same`, `one-shape`, `shape-relation` or `stack-order` through R4's
  templates. The known-fail renders were read with the real checks (see Progress).
- **`FP.txt`**: no FP case's pass condition changes under R4's templates (the regenerated JSON differs from
  base on 0 of its 30 cases), so no R4 check can decide one. The run is recorded in Progress.
- **Outside the queue**: the regenerated JSON gives 88 cases outside `R4.txt` a check (79
  `*-applies-to-001..015` and `padding-left-applies-to-010` official, 9 `compound-no-red`). Every one has a
  reftest twin, which still decides it (`SelfTestOracle` uses a stated check only without a twin).

## Progress

### Commits 1–4: first route-queue checks (block flow, positioning, markers, margin-collapse bands)

The commits:
1. the checks and templates (`VisualChecks.Flow.cs`, `flow.py`);
2. the Core dispatch hook and coverage line (outside owned files);
3. the unit tests;
4. these notes.

The hook comes after the checks because it names `FlowKinds`, so a hook-first commit would not build. The
regenerated `css21-pass-conditions.json` is not committed.

**75 of the 276 cases now pass** (35 official, 40 WPT). 0 fail; the other 201 are unchanged (193 manual-pending,
8 unsupported).

- **Pass (both copies unless marked):**
  - `top/bottom/left/right/position-applies-to-008`, `top/bottom/left/right/position-applies-to-010`,
    `float-applies-to-010`, `clear-applies-to-010` (WPT);
  - `margin-applies-to-010`, `margin-top/bottom/left/right-applies-to-010`, `padding-applies-to-008/010`,
    `padding-bottom-applies-to-010`;
  - `overflow-applies-to-010`, `z-index-applies-to-010`, `min-height-applies-to-010` (WPT), `display-003`,
    `box-generation-003`;
  - `absolute-non-replaced-width-009`, `block-non-replaced-width-008`, `block-replaced-width-001`,
    `position-relative-008` (WPT), `blocks-027/028` (WPT), `z-index-stack-003`;
  - `position-001`, `position-002`, `visibility-001`;
  - `margin-collapse-117`, `-118`, `-141`, `-143`, `-164`.

Readings (local, on the final code):
- units 1,068/1,068 (6 new in `Css21FlowRouteChecksTests`);
- curated gates: css21 52 passed / 0 failed; wpt 86 passed + 2 expected-fail;
- `R4.txt`: 0 → 75 pass, 0 fail, 8 unsupported unchanged (`c411-vt-mrgn-000`, `c414-flt-ln-000/001/003`, both
  copies);
- `R4-pass.txt` 5,034/5,034 and `canary.txt` 960/960: no loss;
- **negative control** `FP.txt`: 1/30 passes, `margin-collapse-through-for-various-height-values.tentative`. It
  is a testharness case (72 subtests) whose pass condition R4 does not touch, a known load-timing flake; no R4
  check decides any FP case;
- **calibration corpus**, read with the real checks on the corpus PNGs (layout tree parsed from the vendored page,
  a scratch test that is not committed):
  - the 3 truth-pass renders (`position-applies-to-003/004`, `bottom-applies-to-007`) pass;
  - the 4 known-fail renders are rejected: `padding-left-applies-to-010` (bullet between the lines, not left of
    blue) and `float-applies-to-005/006/015` (no box painted).

  **0 false passes.**
- cross-family: 88 cases outside the queue gain a check, all with a reftest twin that still decides them; none
  changes verdict (the pass lists hold).

## Handed in

None: no honest check failed. (`margin-collapse-151` looked like a failure under a pixel reading, but the
difference is sub-pixel glyph antialiasing; see above. It stays manual-pending for a geometry reading.)

## Exclusion proposals

None yet: no case was ruled residue in this batch.

## Remaining queue (201 cases: 193 manual-pending, 8 unsupported)

Not yet worked; each reads exactly as at base.
- **css1 `c55xx` borders and rulers** (`c5511`–`c5524`, both copies). Several pages state more than one condition
  in separate paragraphs (`c5520-brdr-b-000`: "two blue lines directly under it" then "a single thin blue line").
  The extracted sentence holds only the first, so reading it alone would be a partial check. These need a
  per-paragraph reading or become residue.
- **Floats:** `float-001/002/004`, `floats-020/021/102/103` (corner plus "text flows around"), `c414-flt-000..003`,
  `c5525-*`, `c414-flt-ln-*` (same-colour, unsupported).
- **Positioning:** `position-003/005` (shrink-to-fit plus "below the orange line"), `position-fixed-002`,
  `position-relative-002`, `abspos-006`, `position-absolute-005`, `containing-block-017/018/031`.
- **Others:** `margin-collapse-151` (a geometry reading of test vs control), `-154`; `block-non-replaced-height-002/006`;
  `margin-backgrounds-001`; `display-initial-001`; `overflow-001/006`; `height-036`; `min-height-014`;
  `replaced-elements-001`; `visibility-descendants-001`; `visibility-collapse-001` (interaction);
  `block-in-inline-vertical-align-001`; `c43-center-000`; `c5526*`; `floats-110/137/151`; `c411-vt-mrgn-000`.
- **About 60 cases with no `<p>` pass sentence** (prose in a `div`/`span`, or several statements). Examples:
  `abspos-inline-001..006`, `block-in-inline-004..006` (hover/click), `floats-104..106/140`, `margin-collapse-032/162/163`,
  `overflow-007/008/009` (scroll), `z-index-abspos-006/008`, `max-width-109`, `replaced-min-max-001`,
  `c5518..c5522-ibrdr-*`. They need either a driver-level sentence reader (lane J's file) or exclusion proposals.
