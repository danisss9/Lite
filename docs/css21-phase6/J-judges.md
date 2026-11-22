# Lane J: judges and evidence (no engine changes) (batch 3)

Merges 6.M ([6M-judges.md](6M-judges.md)) and 6.X ([6X-evidence.md](6X-evidence.md)). Branch `css21/b3-j`, worktree `C:\Repos\Lite\.claude\worktrees\b3-j`.
Case list `Lite.Conformance/artifacts/lanes/J.txt` (pass list `J-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite.Conformance/Css21/VisualChecks.cs
- Lite.Conformance/Wpt/WptVisualPage.cs
- Lite.Conformance/Css21/SelfTestOracle.cs
- Lite.Conformance/Css21/AnimatedImageCheck.cs
- scripts/gen_css21_pass_conditions.py
- Lite.Conformance/Css21/css21-pass-conditions.json and css21-pass-condition-reviews.json (sole writer)
- Lite.Conformance/Css21/css21-applicability.json (sole writer, and only after the user rules)
- Lite.Conformance/Css21/OfficialCatalog.cs, scripts/restore-css21-*.py, the suite lock and catalog

## Opens with (parked findings)

Your list holds the failing cases whose render matches the sentence but whose check misreads it.
The splitter routes them here by name (`JUDGE_NAMES` in `scripts/split-css21-lanes.py`). The
diagnoses are in [6M-judges.md](6M-judges.md) under "Handed in". By the kind of judge fix:

- **Segmentation:**
  - touching same-colour 1px bars (`border-spacing-*`);
  - groove/ridge shades split in two;
  - nested dashed boxes, and parallel dashed lines merged into one;
  - dropped 1px/1pt lines (`*-width-092/014`);
  - the 50x8 line (`*-width-047`);
  - the `-applies-to-010` bullets beside borders;
  - 1px-tall `double` sub-lines.
- **Shape tests:**
  - the round-dot disc (`list-style-type-001` family): test corner emptiness instead;
  - `GradientLighter`'s hue band (`table-visual-layout-007/008`).
- **Container walks:**
  - `AlignCenter`'s parent walk (`text-align-bidi-002..004`);
  - `text-align-applies-to-007/012/013/015`. **Wait for lane Tb's table-width fix**: a judge-only
    change flips 12 passing siblings.
- **Text reads:**
  - two-line `PaintedOrder` (`direction-unicode-bidi-026..028`);
  - `painted-only` case and quote tokens (`content-142`, `quotes-applies-to-005/006`);
  - the needles of `content-008`, `content-counters-003` and `list-style-type-017`;
  - `hanging-indent` (`list-style-position-020/022`);
  - `text-band` needle targets (`c5518`/`c5520`);
  - the white caption (`table-height-algorithm-031/032`);
  - `outline-style-applies-to-008`;
  - `clipping-017`'s side-by-side bands;
  - `c5525-fltmult-000`, which needs `redScan: false` plus a two-region comparison.
- **Character category:** `first-letter-punctuation-184`. U+166D is `Po` in the suite's tables but
  `So` in .NET 8, so it needs a category override or a reviewed defect.

**Exclusion proposals.**
- A case that survives two batches in its engine lane comes to you with its diagnosis.
- Write a defective/optional proposal, with citation and replacement, for the user's ruling.
- Nothing goes into `css21-applicability.json` until the user rules.
- Already waiting: `s-11-1-1b-002/003/004` (defective upstream references), inline-svg (4 WPT cases)
  and `font-matching-rule-009`.

**Fail closed.**
- A judge change may only move a pass to unsupported or fail. It never manufactures a pass, unless the
  render is shown correct against the sentence.
- Every new check kind needs a unit test.
- `PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute` must hold.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

- From lane V (batch 3), `background-013/023` (official + WPT): render verified — the cat tiles at
  period 98 in the 196px box; `ImageTiled`'s `BestPeriod` caps the search at `region.Width / 2`
  (96 after the 3px inflate), so it can never see the 98px period. Scan one repeat
  (`region.Width - 8`) instead of half the box.
- From lane V (batch 3), `background-028` (official + WPT): render verified correct (top-right cat
  complete). The `grid-topright` variant measures its row window with the COLUMN period (98) while
  the row period is 99, producing the huge profile diff; use the measured row period as
  `grid-bottom` already does.
- From lane V (batch 3), `background-046/049/067/072/079/084` (official + WPT): render verified at
  `#div1.scrollTop = 200` — the bottom-left cat is complete. The pass condition scrolls
  `{"to":"bottom-right"}`; scrolling right removes that left column, so no complete cat can sit at
  the crop's left edge. The route should be `{"to":"bottom"}` with `variant: left`.
- From lane V (batch 3), `background-root-101/102/103` (official only): the self-test route snapshots
  before `body onload="setTimeout(test, 5)"` runs. `PumpUntil(!Waiting())` returns immediately for a
  document without `reftest-wait`, so the 5 ms timer never fires; the WPT twins pass because they
  wait on `reftest-wait`. The official route needs to pump load + the timer (or a few frames) before
  its snapshot. `background-root-103` also needed the `lang` re-cascade, which lane V fixed in
  `ca8797f7`; only the timer remains for that copy.
- From lane V (batch 3), `border-width-011/012` and `outline-width-096` (official copies): these
  encode the 2011 REC's computed-value rule (`border-width`/`outline-width` compute to 0 when the
  style is `none`/`hidden`), while the maintained WPT twins cite the errata and their references draw
  the 20–32px border/outline. The WPT twins are currently passing on `V-pass.txt`; the two
  expectations are mutually exclusive, so this needs a ruling/exclusion proposal for the official
  copies. Official `border-width-010` is different: its invalid `border: red solid -1px` shorthand
  must be dropped (§4.2) and that is a real engine bug, handed to S.

## Edits outside owned files

## Progress
