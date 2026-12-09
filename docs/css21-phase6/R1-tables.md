# Lane R1: tables route queue (batch 7)

Route lane R1 of batch 7 ([README](README.md#batch-7-from-8-december)): the table family's manual-pending and
unsupported cases, decided by machine checks only. No engine changes. Branch `css21/b7-r1`, worktree
`.claude/worktrees/b4-bd`, base `9dc8e277`.

Queue: `Lite.Conformance/artifacts/lanes/R1.txt` — 222 cases (101 official, 121 WPT): 218 manual-pending,
4 unsupported. Regression list: `R1-pass.txt` (1,880 cases).

## Owned files

- `Lite.Conformance/Css21/VisualChecks.Tables.cs`
- `scripts/css21_pass_conditions/tables.py`
- `Lite.Tests/Css21TableRouteChecksTests.cs` (new; the unit tests of R1's kinds)
- `docs/css21-phase6/R1-tables.md` (this file)

## Edits outside owned files

Each in its own commit, kept minimal.

- `scripts/gen_css21_pass_conditions.py` (lane J's driver), commit `4c9ec610`. **Why:** a route-queue case is a
  *reviewed* manual-pending entry in `css21-pass-condition-reviews.json`, and the driver copied reviewed entries
  without running `visual_check`, so no new template could reach them. A template written for the route queue
  now marks its check `routeQueue`; `route_queue_check` attaches such a check to a reviewed manual-pending entry
  that has no check of its own (drops `manualPending`, rewrites the note) and removes a stale one otherwise. Older
  templates that match 29 fallback sentences (blink `text-decoration-041..069`, indented `inline-block-004/005`)
  do not opt in, so those stay manual as the ledger intends. The marker never reaches the JSON. Regeneration with
  no opted-in template is byte-identical. Every route lane can use the same marker
  (hand-over note in the batch notes folder: `b7-r1-route-queue-mechanism.md`).
- `Lite.Conformance/Css21/VisualChecks.Core.cs` (lane J's), commit `d2da830b`: one line in `Evaluate`'s
  dispatch, `_ when TableKinds.Contains(check.Kind) => TableCheck(...)`, so R1's kinds dispatch inside the
  Tables file and Core needs no further edit for them. Same commit, `Lite.Tests/Css21CoverageTests.cs`: one line
  in `PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute` registers `VisualChecks.TableKinds` as known
  kinds (the test hardcodes the kind list).

## Check kinds added (VisualChecks.Tables.cs, tables.py)

Each reads the engine's table structure (cells, rows, captions) for **where** to look and the render for
**what** painted there, and returns unsupported when the structure the sentence names is not there.

| Kind | Sentences | Reading |
| --- | --- | --- |
| `caption-position` | "the "Filler Text" appears/is above/below the box", "the word "ABOVE" is above the box", "… below the blue box and does not extend beyond the box's right edge", "blue text (with the words …) appears above the three-by-three grid" | the needle's element must be in a table caption (§17.4); its painted ink is compared with the table grid (union of row groups/rows), which must paint as a filled box ≥85% (variant `box`, optional box colour) or lay out rows×cols cells (variant `grid`); optional right-edge containment; optional text colour (≥80% of the strong ink chromatic and within 30° of the hue) |
| `cell-text-align` | "Filler Text … aligned to the left/right within the box", "… horizontally justified within the box", "… at the bottom of the box", "… horizontally centered", "… horizontally and vertically centered in each of the boxes", "… in the top-left corner of each of the boxes", "… vertically aligned to the top/middle/bottom of their boxes / the box" | for every element holding the needle, the ink inside its cell's box (border box less border and **specified** padding — Lite realises `vertical-align` by growing the used top padding, so the layout's content box already sits on the text) against that box: left/right ≤ 2px + 0.1em, centre ±3px, justify = every line but the last reaches both edges (raw row projection; one line is not a pass), bottom/top gap ≤ 0.35em + 2px, middle gaps agree within 0.2em + 2px |
| `cell-fill` | "the two middle rows/columns of the table are blue", "only the square in the middle of the column below is blue", "the table below has two blue columns on the left and two purple columns on the right" (and rows) | each cell's interior (border box less 3px) dominant colour; cells with no area paint nothing and are not counted; lines grouped by top (rows) or left (columns); an exact colour list, or the middle `count` lines all the colour and an equal number of outer lines each side with no cell of it |
| `stack-sequence` | "the blue square below is stacked on top of / below the orange box", "… stacked above/beneath either one or two orange squares and has one orange square above/underneath it" | the shapes below the instructions must form one vertical stack (gaps < 4px); its centre column read as colour runs (runs < 4px are borders); for "the orange box" touching same-colour groups merge, for "one or two squares" they count; exact accepted sequences; the subject block must be square (±2px) |
| `row-border` | "there is a blue border around the topmost/bottommost row of a three-by-three table. There should be no blue anywhere else.", "… across the top/bottom of the middle row …" | the table must lay out 3×3 cells; every point of each stated edge line (top/bottom across the row, outer left/right for a ring) needs a ≥2px run of the colour within 8px; no pixel of the colour farther than 8px from those lines |

The generator also routes "the middle column of the three-by-three grid is blue" to the existing
`middle-cell-color` kind, and `text-baseline` now also finds the one-word filler "FillerText"
(`table-height-algorithm-011`).

**Calibration corpus reading.** `css21-llm-calibration` holds 115 table-family renders (81 baseline, 34
deliberately broken); every one has a no-red sentence. None of its 811 sentences maps to an R1 route-queue
template (`visual_check` run over the corpus index: 0 hits), so the corpus cannot exercise these kinds. The
no-false-pass evidence is the unit tests below: each kind passes a correct render and fails deliberately
broken renders of its own family. One test caught a real false pass before commit: a black caption read as
"blue" (the shade rule takes any achromatic pixel as any hue); the text-colour rule now needs chromatic ink.

## Progress

Commits: `4c9ec610` (driver opt-in, outside), `d2da830b` (dispatch hook, outside), then the commit below.

### Commit 3 (route-queue checks, first families)

55 of the 222 cases now carry a machine check: **41 pass, 14 fail** (engine failures, handed to TbG below).
No case became residue in this commit.

Readings (local, regenerated pass conditions not committed):
- units 1,036/1,036 (7 new in `Css21TableRouteChecksTests`);
- curated gates: css21 52 passed / 0 failed, wpt 86 passed + 2 expected-fail;
- `R1.txt`: 0 → 41 pass (18/101 official, 23/121 WPT), 14 fail, the other 167 unchanged (manual-pending);
- `R1-pass.txt` 1,880/1,880, `canary.txt` 960/960: no loss;
- cross-family: `block-formatting-contexts-011` (both copies; R4's family, the official copy matches the caption
  template) still passes on its twin; `caption-side-002/003` (both) pass on the new caption reading.

- **Pass (41):** `caption-side-001` (both; was unsupported), `caption-side-example-001`, `caption-side-inherited-001`,
  `caption-side-initial-001`, `table-caption-001`, `table-intro-example-004` (WPT);
  `column-horizontal-alignment-001/002/004`, `data-alignment-002/004` (WPT), `table-height-algorithm-011` (both;
  was unsupported), `table-height-algorithm-015`; `table-visual-layout-005/006/009`, `table-columns-example-002`,
  `table-organization-001/002` (WPT); `table-header-group-002/003`, `table-footer-group-002/003`. Both copies
  unless marked WPT.
- **Fail (14):** `collapsing-table-borders-011..014` (WPT), `data-alignment-001/003` (WPT),
  `table-height-algorithm-016/017/018` (both), `table-visual-layout-016` (both).
- **Not yet worked (167):** see "Remaining queue".

Also moved to the new caption reading, still passing: `caption-side-002/003` (both copies; were `text-below-box`).
The official copies of `data-alignment-001..004`, `table-intro-example-004`, `table-organization-001/002` and
`block-formatting-contexts-011` gain a check too, but each has a reftest twin, which still decides them.

## Handed in

To lane **TbG** (engine), each with the honest check's reading:

- `data-alignment-001/003` (WPT): a cell with its own `height` ignores `vertical-align` (§17.5.3). `td { height:
  10em; vertical-align: bottom }` paints "Filler Text" at the top (gaps T2 B146 in the 160px cell); `middle`
  likewise (003). The same shape without a cell height aligns correctly (the unit tests use that shape).
- `table-height-algorithm-016/018` (both): a **rowspan** cell ignores `vertical-align` (bottom in 016: T2 B80 in
  the 92px cell; middle in 018: T2 B178 in the 192px cell).
- `table-height-algorithm-017` (both): a wrapped two-line cell is not centred by `vertical-align: middle` (the
  `#medium` div sits at 85..144.6 in the 52.9..146.9 cell, gaps T35 B7; the one-line cells beside it centre
  correctly).
- `table-visual-layout-016` (both): a `rowspan="2"` cell in the last row of its `tbody` spans into the next
  `tbody` (its box runs 89.9..125.9, over the next group's row), and the next group's cell gets no box at all, so
  only two squares paint. §17.2.1/§17.5: a row-spanning cell cannot extend past its row group.
- `collapsing-table-borders-011..014` (WPT): in the collapsing model the 1px black inner vertical cell edges
  paint straight through the 10px blue row-group border at every column junction (011: x=70 is black from y=68,
  the blue band's top, downwards). §17.6.2.1: the wider blue edge wins the junction, so the blue line must be
  continuous. The blue edges are otherwise where the sentence says.

## Exclusion proposals

None yet (no case in this commit is residue).

## Remaining queue (167 cases)

Not worked in this batch; each still reads MANUAL-PENDING (or unsupported) exactly as before. By family:

- table-anonymous-block (8 sentences, 16 cases), fixed-table-layout (8 sentences, 14 cases), separated/collapsing
  border model (8 cases), table-layout-* (10 cases), border-spacing (8 cases), table-borders-001..005,
  table-layer-transparency (12 cases), table-visual-layout-001/004/011/013/014/023, table-height-algorithm-026..030,
  table-valign, table-margin-003, table-percent-width, tables-002/003/004, empty-cells, columns-001,
  column-border, border-collapse-004 / -applies-to-003, border-conflict-element-021a / -example-002,
  table-intro-example-001..003, table-caption-003 / -margins-001, row-visibility-004, c5525-fltwidth-000/002,
  missing-cell-rendering-001, table-background-edge-and-border-model-001, table-backgrounds-bs-row-002,
  table-anonymous-whitespace-001.
- 15 cases state no "passes if" sentence (page prose only): `border-conflict-element-002/037/038`,
  `border-spacing-initial-002`, `table-anonymous-objects-209`, `table-caption-002`, `table-margin-001/002`
  (both copies where present).
- Likely residue on a first read (to be confirmed with the checks tried): `tables-101/102` ("green boxes with
  snowflakes"), `c5525-fltwidth-002` ("roughly in the middle"), `fixed-table-layout-006` ("appear to have the same
  width"), `border-conflict-example-002` ("border and cell shading may vary").
