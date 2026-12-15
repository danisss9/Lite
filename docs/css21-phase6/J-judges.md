# Lane J: judges and evidence (no engine changes) (batch 3)

Merges 6.M ([6M-judges.md](6M-judges.md)) and 6.X ([6X-evidence.md](6X-evidence.md)). Branch `css21/b3-j`, worktree `C:\Repos\Lite\.claude\worktrees\b3-j`.
Case list `Lite.Conformance/artifacts/lanes/J.txt` (pass list `J-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Batch 8 (lane J, 11 December)

Base `5aad01d4`, branch `css21/b8-j`, worktree `C:\Repos\Lite\.claude\worktrees\b4-j` (reused). Queue, in the
order the README sets: the residue triage of the route lanes' exclusion proposals, then the ruling sheet,
then `J.txt` (17 failing). No engine change.

### 1. The residue triage: 146 proposal case copies, four buckets

R1 and R4 proposed nothing. R2 proposes 78 copies ("Exclusion proposals (78 remaining residue cases)"), R3 22
residue cases plus 37 it handed to J, R5 6. Counted per case copy — both corpora separately — that is **146**;
the lanes' own arithmetic reads 139 because their notes list a few twins once, and one of them
(`text-decoration-087`) is listed by two families.

| Bucket | R2 | R3 | R5 | Copies | Where it goes |
|---|---|---|---|---|---|
| 1. Judge gap, fixed in J's files this batch | 0 | 4 | 0 | **4** | §2: `inlines-007`, `outline-color-001/002`, `border-bottom-color-057` now route by machine |
| 2. Judge gap, for wave 2 | 52 | 56 | 4 | **112** | §3: named per route lane |
| 3. Engine fact missing | 25 | 0 | 2 | **27** | §4: a side channel for lane T, and one harness fact |
| 4. True residue | 2 | 1 | 0 | **3** | [rulings-batch8.md](rulings-batch8.md) rows 3 and 4 |
| **Total** | **79** | **61** | **6** | **146** | |

The four §2 cases were the only proposals this batch's judge files could decide. The 34 copies that already
route but fail stay in bucket 2 unless they need an engine fact (the `c527-font` family) — the route exists
there and reads the case wrongly, which is a wave-2 judge fix, not residue. Two of bucket 2's 112 pass today
and need nothing: the WPT `inlines-007` twin (whose sentence reads "Test passes if there is no red", not the
`.htm` copy's "Below this line") and the official `border-color-applies-to-008` that row 3 names as the
replacement. 110 of the 112 are open.

Two further cases of the same engine class sit on `J.txt` as lane T's hand-ins rather than in a proposal:
`escapes-001` ×2 and `margin-collapse-020/021` ×2 (the initial `font-family` depends on the UA default, which
ruling 10 covers). They are named with bucket 3 (§4).

### 2. What J's files fixed this batch

Five changes, each with the unit test named beside it. The regenerated `css21-pass-conditions.json` is not
committed (the integrator regenerates it); the generator reproduces it byte-identically, which was checked.

- **`pass_sentence` reads the sentence the page states** (`scripts/css21_pass_conditions/core.py`,
  `scripts/test_css21_pass_conditions_core.py`):
  - the first `<p>` that says "passes if" wins over an earlier should/must paragraph, which can be a
    prerequisite (`font-052`: "Test fonts must be installed for this test: FAIL" precedes "passes if there are
    exactly seven PASS words below");
  - "Test passes there is …" (the one case whose sentence drops the "if"): `text-decoration-relative-001`;
  - with no stating `<p>`, the whole body text is the sentence, `<script>`/`<style>`/`<head>`/`<title>`
    removed (`bidi-list-001`: "This list has three items / And should be right-aligned / With bullets to the
    right"). A template must then read every statement the page makes, so no single item is read alone.
- **The no-red scan reads "Below this line there should be no red."** (`NO_RED_ONLY`): `inlines-007`. The
  scan's region is already everything below the instructions, which is what the sentence names.
- **The driver yields a manual-pending fallback to a machine route** (`machine_route` in
  `scripts/gen_css21_pass_conditions.py`): a template check (batch 7's rule), the no-red scan, or the
  embedded `#test`/`#reference` colour pair. The scan and the pair require exactly ONE stated paragraph,
  because a second states a condition neither can see (`c5520-brdr-b-000`). The yield also reaches a fallback
  the ledger file never held — the entries reviewed in place in the conditions file, recorded "page prose
  only" when the vendored page lacked the sentence it states now (`outline-color-001/002`,
  `border-bottom-color-057`). A record marked `hold` is never superseded.
- **`WptVisualPage.InlineUserSheet`** (`WptVisualPage.cs`, `ConformanceTests`): a userstyle case can state its
  prerequisite sheet inline in a `<pre>` after "set your user style sheet to the following", as Hixie's
  `html-precedence-004/005` do. The text of that `pre` is the sheet; a `pre` holding markup, not right after
  the statement, or empty is no prerequisite. `html-precedence-004` still states three conditions in three
  paragraphs and its template reads one, so it takes a recorded `hold` and stays manual-pending;
  `html-precedence-005` is ruling-sheet row 1.
- **`text.py` loses the `first-line-selector-017` template**: it read the first of the two stated hover points
  (the text, not the block's empty right-hand side), which is a partial reading. The unit test pins that the
  sentence stays out until the second point exists.

Effect on the regenerated conditions file: 113 entries change.
- 12 cases gain a machine route — the four proposals above, plus eight outside the proposals:
  `border-conflict-element-002/037/038` and `table-visual-layout-018` (the no-red scan), `counter-increment-053`,
  `eof-005` and `first-line-pseudo-007/008` (a template check).
- 56 record a condition the page states without gaining a route (`unstated` → `visual`/`no-red`/
  `compound-no-red`): the body fallback is the reader's half of the wave-2 work in §3.
- One takes the `hold` (`html-precedence-004`), four gain a check, and one loses the check it can no longer
  make (`html-precedence-004`'s `text-color`).

### 3. Bucket 2: the judge gaps for wave 2 (112 copies)

Every fix is named with its file. The lead item for R2 and R3 is the same one: **the sentence is now readable,
but the ledger record hides it.** `pass_sentence` reads these pages, and the driver merges
`css21-pass-condition-reviews.json` over its own proposal, so a record with `sentence: null` keeps the
template away from the text. Refreshing those records (`scripts/gen_css21_manual_reviews.py`) comes before
any template work below.

**R2 — 52 copies** (`scripts/css21_pass_conditions/text.py`, `Lite.Conformance/Css21/VisualChecks.Text.cs`):

1. The 24 sentence-less cases, with the reading each needs once its record carries the sentence:
   - `bidi-list-001/002/003`, `list-bidi-000`: "And should be right-aligned … With bullets to the right" —
     the marker side and each line's right edge;
   - `text-align-bidi-001`: "This text should be left-aligned" — the bidi paragraph's left edge;
   - `bidi-unicode-bidi-004`: "Two identical lines: First Second First Second" — two lines identical, in the
     visual order the page states;
   - `text-decoration-085/086/088`: "should be underlined … should NOT be underlined" — the underline band
     under the first two lines and absent under the last two;
   - `text-decoration-relative-001`: an orange line under the words "Filler Text" and none between the blue
     boxes — a positive and a negative region;
   - `font-family-015`: "a green ע character … next to two different overlapped gray Xs" — the paint log's
     glyph run and the overlap;
   - `font-weight-015`: "There should be a green line to the right of this text" — a line's position.
2. `text-decoration-087` ×2: one solid orange line under text of mixed `vertical-align` — the band splits at
   the size change today.
3. `font-052`, `font-family-rule-004a`: the "passes if" paragraph now wins (§2), so the condition is the right
   one; each still needs its template — "exactly seven PASS words" (a word-count read) and the CSSTest Verify
   harness sentence.
4. `bidi-first-letter-001` ×2: "the rightmost half of the rightmost compound … should be blue" — the
   half-glyph read from the paint log's glyph box, not from the bitmap.
5. `combining-characters-002` ×2: an uppercase 'O' with a combining acute — the glyph count and the composed
   outline from the paint log.
6. `control-characters-002` ×2: one character per box — the paint log's run count per box.
7. `bidi-004a`: "two blocks should be identical, including overflow" — compare the overflow region too.
8. `font-size-114`, `-115`, `-117`: growth, two identical columns, and a taller inline box — width and height
   bands at sub-pixel steps (`TextInBox`'s `monotonic-grow` covers only the first shape).
9. `font-weight-017`, `-018`: monotone darkness left to right — ink density per line.
10. `font-family-012`: "two straight lines below should be the same length" (two touching 1px box-drawing
    strokes) — merge on the stroke join, not on colour.
11. `font-family-016`: the lines must say "PASS" in Wingdings/Symbol — the run's typeface is in the paint log.
12. `font-style-rule-001` ×2: a three-way disjunction (an upright box, a slanted box, an italic marker) — the
    check must accept any one of the three.
13. `font-style-applies-to-003` ×2: `PaintedFont` needs the bitmap as well as the paint log to pair the italic
    run with the marker; `Evaluate` (J's `VisualChecks.Core.cs`) does not pass one. J hands the bitmap at the
    dispatch and R2 reads the marker.
14. `unicode-bidi-applies-to-010` ×2: `TextInk` needs the paint log from the same dispatch (the "PASS PASS"
    visual order), with the right-hand marker read from the bitmap.
15. `inline-formatting-context-010b`: "Check or uncheck as many checkboxes as you want" — an `InteractionSpec`
    step that clicks a checkbox; the state after the click is machine-readable.
16. `first-line-selector-017`: two hover points (the text and the block's empty right side) — the template
    returns in wave 2 when `InteractionSpec` can name the second point.
17. `c563-list-type-001` ×2: "the two columns should look the same, except for alignment" — the column
    comparison ignoring the offset.
18. `c564-list-img-000` ×2: "Each bullet should look as described" — four different image bullets, each
    against the image the page names.

**R3 — 56 copies** (`scripts/css21_pass_conditions/visual.py`, `Lite.Conformance/Css21/VisualChecks.Visual.cs`):

1. Backgrounds, 30 copies, all with the record-refresh lead item above: `background-table-001..003` ×2 ("This
   text should have a green background" — the green region against the text's box),
   `background-color-176` ×2 ("1 (and only 1) wide orange rectangle" — count and width),
   `background-attachment-004..008` ×2 (the scroll protocol already performs the scroll; the fixed image's
   position against the moving box needs a per-tick read).
   Two of the groups state no condition at all, so they need a reviewed sentence before any check can attach
   (the same route the batch-7 sheets used, minus the picture): `background-alpha-001..005` ×2 ("This document
   has a white background overlayed with an image with a multi-bit alpha channel" — the construction only; the
   check is the alpha overlay read from the bitmap over the white page), and `background-iframes-001` ×2 (the
   page's whole content is "PASS XXXX FAIL" — the check reads the child document's background, a harness side
   channel that resolves the iframe's document).
2. `border-color-shorthand-001`, `outline-layout-005` ×2, `background-color-139`: "the same color" with no
   `id="reference"` element, so `RunSelfTest`'s pair lookup finds nothing and the case routes but fails. J
   attaches the uniform box pair at the dispatch; R3 reads the two named boxes (`subject-box`/`border-ring`
   uniform mode).
3. `outline-style-010` ×2: "the outline is dotted", where the 15px outline runs past the page's left edge —
   read the three sides that are visible. The batch-7 `border-ring` reader already excludes a truncated side;
   this case reaches `subject-box`.
4. `outline-width-039/040/061/062` ×2: the outline (2in/5cm) is wider than the 800×600 page, so
   `same-dimension` cannot see the far edge — measure the width from the two visible sides and the page width.
5. `outline-017`, `-018` ×2 and `outline-003` ×2: the parent's outline is clipped at the page edge, so
   `outline-pair` cannot compare the left sides — the clipped-side exclusion again. `outline-003` has no
   template at all yet.
6. `background-position-201` ×2: an animation — the harness has no animation clock, so this is either two
   ticks through the interaction protocol or a sheet row.
7. `ltr-borders-001` ×2: "the shape of the boxes below match the same shape at any scale" — a scale-invariant
   read, which the shape judges do not have.

**R5 — 4 copies** (`scripts/css21_pass_conditions/generated.py`, `VisualChecks.Generated.cs`):

1. `inline-block-004`, `-005` ×2: "Make your window an inch or two bigger …" — a viewport resize, which the
   harness can perform (the two-render protocol the page-scroll family uses). The sentence states both states,
   so read both.

### 4. Bucket 3: the engine facts (27 copies)

- **Small caps, the used variant and the generic family — 25 copies** (`c527-font-000/003/004/005/006/007/10`
  ×2, already routed through `painted-font`; `font-variant-002/003` ×2; `font-variant-004`;
  `font-005/019/021` ×2). `PaintLog.Entry` records the typeface, size, bold and italic, and nothing else the
  sentence asks for: not the variant the painter used, not the glyph scale it applied for a simulated
  small-caps face, not the resolved family behind `cursive`/`monospace`. **Side channel for lane T**: add
  `variant`, the resolved family and the per-run glyph scale to the entry; `font-005/019/021` compare x-heights
  across three runs, so the entry also needs the run's ink box (or its ascent and descent).
- **`:visited` styling — 2 copies** (`link-visited-selector-002` ×2). The sentence ("no red … even after
  navigating to the 'Filler Text' link") needs a navigation step the harness has no history for, and a visited
  state the route never creates. Not a judge gap and not in CSS 2.1's rendering scope alone; an HTML-track
  item.
- **The UA default font — 4 cases on `J.txt`** (`escapes-001` ×2, `margin-collapse-020/021` ×2, handed in by
  lane T). Ruling 10's ground; the tests' references declare no family, so the comparison needs the UA
  default recorded rather than assumed.

### 5. Bucket 4: the residue (3 copies)

`border-color-applies-to-008` (WPT) and `white-space-mixed-004` ×2 are ruling-sheet rows 3 and 4. Nothing is
written to `css21-applicability.json` until the user rules.

### 6. Left open

- **The ruling sheet waits for the user.** `rulings-batch8.md` holds four rows and nine failing cases; nothing
  is written to `css21-applicability.json` before the rulings. Row 2 (the edge-blend budget) needs J's judge
  change after it, and row 1's alternative replacement (`html-precedence-004`) cannot be recorded until R5
  lands a three-statement reading, which this batch's `hold` records.
- **`J.txt`'s engine and harness cases are unchanged:** `abspos-001`, `c565-list-pos-001`,
  `cross-domain-iframe-paint-order.sub.html` and the `cascade-*` support-file proposal from batch 7.
- **The wave-2 hand-off is §3 and §4**, per route lane and per side channel.

### Readings

All at `css21/b8-j` (`78d9e7b9`: three code commits, then the ledger's `hold` record), one conformance process
at a time, screen medium, against the regenerated conditions file.

- **Python sentence tests:** 12/12 (`python -I scripts/test_css21_pass_conditions_core.py`). The generator
  reproduces `css21-pass-conditions.json` byte-identically, so the readings below use its own output.
- **Units:** 1131 passed, 0 failed. The suite takes about forty minutes on this machine; `Es2020Tests`'
  `ProfileReadiness_KeepsOtherStandardsOutOfEs2020Blockers` runs the whole profile and takes most of it.
- **Curated gates:** css21 52 passed, 0 failed, 0 expected-fail; wpt 86 passed, 0 failed, 2 expected-fail,
  0 unexpected-pass.
- **The twelve routed cases:** 12/12 pass — the four proposals (`inlines-007`, `outline-color-001/002`,
  `border-bottom-color-057`) and the eight outside them, each with the reading its detail names.
- **The reader's four further routes** (unreviewed pages whose one stated paragraph is now read, so the scan
  decides them): `block-in-inline-003`, `blocks-018`, `blocks-019`, `margin-collapse-031` — 4/4 pass.
  `page-break-margins-003` states a compound condition but is not an official-catalog candidate, so its entry
  is inert.
- **`J.txt` (17):** 16 fail, 1 manual-pending (`html-precedence-004`, the recorded hold). No new pass: rows 1
  and 2 of the ruling sheet are unruled, and `cascade-001/004/006/010/011` still lack the vendored
  `support/cascade.css` (batch 7's integrator proposal).
- **`J-pass.txt`:** 484/484. **`J-route.txt`:** 24 manual-pending, no fail. **`canary.txt`:** 960/960.
- **The 146 proposal copies:** 6 pass, 108 manual-pending, 32 unsupported. The six are `inlines-007` ×2 (the
  `.htm` copy through this batch's reader, the `.xht` twin on its own "no red" sentence), `outline-color-001/002`,
  `border-bottom-color-057` and the official `border-color-applies-to-008` that sheet row 3 names. The 32
  unsupported are the 14 `c527-font` cases that name the paint-log fact they need, the 14 `outline-*` cases that
  name the viewport edge, and the 4 "same-color without an embedded pair".
- **Losses:** 0. The conditions diff takes no route and no check away from any case except
  `html-precedence-004`'s deliberate hold (on `J.txt`, which reports it manual-pending), and the pass list and
  the canary hold.
- **Lane lists not re-run:** R1–R5's pass lists. The batch edited none of their files, and the conditions diff
  removes no route and no check outside the hold above, so no pass-list case can lose its reading.
- The reports are `Lite.Conformance/artifacts/b8-*.json` (ignored).
  `css21-pass-condition-reviews.json` is committed — it is the authored ledger, and the `hold` is a record a
  regeneration must not lose. `css21-pass-conditions.json` is regenerated and not committed (the integrator
  regenerates it after the merge); `python -I scripts/gen_css21_pass_conditions.py` produced the file these
  readings ran against, and it reproduces it byte-identically.

## Batch 7 (9 December)

Base `9dc8e277`, branch `css21/b7-j`, worktree `C:\Repos\Lite\.claude\worktrees\b4-j` (reused). Queue: the batch-7 ruling sheet's "record now" rows, the residue exclusion kind, the calibration-found oracle bugs, then the judge misreads on `J.txt`.

### 1. Rulings recorded (`css21-applicability.json`)

- `1e03b073`, rows 2–7, 9–11, 13–17, 20, 21, 23–25, 27, 28: 40 rows, each with the rationale "Reviewed 2026-12-09 (user ruling, batch 7 sheet): …". `media`/`requirementIds` are cleared on the optional and later-feature rows.
  - **optional:** `table-sizing-with-adjacent-floats`, `font-matching-rule-009` ×2, `bidi-alt-001` ×2, official `first-line-pseudo-012/013`.
  - **later-feature:** `table-anonymous-objects-211`, `floats-wrap-bfc-with-margin-006/007.tentative`, `float-percentage-resolution-quirks-mode`, the 8 `floats-clear-multicol` cases (the 4 passing siblings included), `content-inherit-002`, `first-child-selector-003`, `syntax/colors-007.html`.
  - **defective, superseded-in-profile:**
    - official `border-width-011/012` and `outline-width-096` (their WPT twins);
    - official `first-letter-punctuation-184` (official -183/-185);
    - official `text-indent-percent-001` (its WPT twin).
  - **defective, self-contradiction:**
    - WPT `pseudo-007` (its official copy);
    - `s-11-1-1b-002/003/004` (-001/005/006/008/009);
    - `letter-spacing-080` ×2, `position-relative-035` ×2 and `z-index-abspos-009` ×2, each replaced by a case in its own corpus.
  - **defective, contradicts-target:**
    - `bidi-003` ×2 (`white-space-collapsing-bidi-003`);
    - `border-conflict-element-001d` (-001/001a/b/c).
- Row 1:
  - `c8dc9fb0`: twinDefect route for official `margin-bottom-applies-to-012..015`, with `lines-spaced` blue/orange (fail → pass ×4).
  - `507a655a`: the WPT copies are recorded defective, self-contradiction, each replaced by its official copy (authored-equivalent).
- `ValidateReviews` passes. Every replacement passes in `baseline-e5b48342` (official -012..015 after `c8dc9fb0`).
- Obligation replay of the baseline against the new applicability file (scratch script, because the generator refuses stale evidence):
  - screen: failing 83 → 74, implemented 42 → 44 (`css21.5.11.1`, `css21.9.8.2`), untested 62 → 69;
  - **`css21.10.3` is left with no mapped case**: its only case was ruled out of profile (row 21). It is a new untested blocker, for the integrator.
- **Left for later recording:** rows 12, 22 and 26 (they wait on lane fixes).

### 2. Residue exclusion kind `no-machine-oracle` (`62da84cf`, `28d5bca5`)

- The schema, `Css21Inventory.ValidateReviews` and `Evaluate` accept the kind **only** with a recorded user ruling. The validator checks:
  - a `noMachineOracle` record holding `sentence`, `reason`, distinct non-empty `attemptedChecks`, and `ruling {date, sheet, row}`;
  - that the date is a valid `yyyy-MM-dd`;
  - that the sheet is a `docs/….md` path without `..`, and holds a `| {row} |` line;
  - that the rationale cites "Reviewed {date} (user ruling".
- The record on any other classification is rejected.
- `Evaluate` lists these cases apart from the others.
- The profile's `css21Exclusions` counts `defective` and `noMachineOracle` separately; `reportFormatVersion` goes 3 → 4. This edit is outside my owned files: `ProfileRunner.cs`, in its own commit.
- Unit test: `Review_NoMachineOracleNeedsARecordedUserRulingAndCountsApart`. No case is recorded under the kind yet.

### 3. Calibration-found oracle bugs

Neither reproduces at `e5b48342`:
- `padding-top-applies-to-008/010` (×4) pass through `lines-spaced` horizontal lines (`226b1460`, batch 6);
- official `c5525-fltmult-000` has a reviewed `redScan: false` + cross-section route since `0ddf80af` (23 Nov), which postdates the calibration baseline (21 Nov). Both copies pass.

The same class (red that is test content) still failed four `J.txt` cases. `491ad420` gives them reviewed `redScan: false` entries:
- official `colors-006`: its twin's reftest decides (fail → pass);
- `border-conflict-example-001` ×2 and official `dom-hover-001`: fail → manual-pending, never a pass.

### 4. Judge misreads (fail closed, a unit test for every check changed)

| Commit | Judge | Cases (fail → pass) |
|---|---|---|
| `bdf1d950` | `FindTextBelow` (core): an exact normalized match first, then contains | `viewport-002/003` ×4 |
| `888189ca` | reviewed `edge-letter` leftmost `א` route | `bidi-first-letter-005` ×2 |
| `b533a684` | `corners` (R4 `Flow.cs`): merge the touching pieces of a colour, then read squares covering each corner point | `box-offsets-abs/rel-pos-001` ×4 |
| `5322a74a` | `same-width-corner` (R4 `Flow.cs`): the top-level A/B boxes inside the smallest container | WPT `block-replaced-width-003/004`, `inline-block-replaced-width-004`, `inline-replaced-width-004` |
| `a154571c` + `36135096` | `CoreColor` moved to core (R5 `Generated.cs`, pure move); `first-line-color` (R2 `Text.cs`) reads the core ink, not the antialiased blend | `first-line-selector-001` ×2 |
| `5eb5acef` | reviewed `look-same` columns route | `character-representation-001` ×2 |
| `5b3be886` | `text-ink`'s bullet clause (R2 `Text.cs`) locates the word in the paint log's visual text | `bidi-override-003/004` ×2 |

### Edits outside owned files

- `Lite.Conformance/Profile/ProfileRunner.cs` (`28d5bca5`): adds `css21Exclusions` and bumps the report version.
- `VisualChecks.Flow.cs`, lane R4 (`b533a684`, `5322a74a`): `Corners`, `MergeTouching`, `SameWidthCorner` (made internal).
- `VisualChecks.Generated.cs`, lane R5 (`a154571c`): `CoreColor` moved out, no behaviour change.
- `VisualChecks.Text.cs`, lane R2 (`36135096`, `5b3be886`): `DominantOf`; `TextInk`'s bullet-right branch and `PaintedWordBox`.

R2, R4 and R5's pass lists were run (readings below).

### Still failing on `J.txt`, and why

- **Harness/vendor prerequisites** (not judges):
  - official `cascade-001/004/006/010/011`: `html4/support/cascade.css` is missing from the vendored 2011 snapshot. `scripts/restore-css21-support.py` collects only `<link>`/`src`/`url()`/`@import` references, never the PREREQUISITE `<a href>`, so `UserStyleSession` finds no sheet. Their WPT copies pass with `css/CSS2/cascade/support/cascade.css`.
  - WPT `html-precedence-004/005`: the user sheet is given inline in a `<pre>` ("set your user stylesheet to the following"), with no link, so `UserStyleSession` returns null.
  - Both are proposals for the integrator: restore the support file, and teach `UserStyleSession` to read the `<pre>`.
- **Engine, to hand over:**
  - `table-anonymous-block-015` ×2: heights 200 vs 18 (TbG);
  - `text-align-white-space-007`: red visible (T);
  - `content-counters-018`: only one line renders (G);
  - `c64-uri-000`: the background `url()` lines paint red (S).
- **Serving divergence:** `content-177`, `abspos-001`.
- **Ruled or waiting on lanes:** the remaining cases. Rows 12, 22 and 26 are recorded once their lanes land.

### Readings

All on the final commit `5b3be886`, one conformance process at a time:

- **Units:** 1034 passed, 0 failed.
- **Curated gates:** css21 52 passed, 0 expected-fail; wpt 86 passed, 2 expected-fail.
- **`J.txt` (77):**
  - 27 fail → pass and 3 fail → manual-pending (`border-conflict-example-001` ×2, official `dom-hover-001`);
  - 47 still fail (see above).
- **`J-pass.txt`:** 416/416.
- **`J-route.txt`:** 58 manual-pending, no new fail.
- **Canary:** 958/958.
- **Pass lists of the lanes whose files I edited:** R2-pass 2380/2380, R4-pass 5004/5004, R5-pass 3304/3304.
- **Losses:** 0.
- **`gen_css21_obligation_status.py --dry-run`:** it refuses to decide without evidence reports. The scratch replay of the `e5b48342` baseline against the new applicability file is the reading above (failing 74, implemented 44, untested 69). The judge moves add to it on the next full run; statuses were not written.
- **`css21-pass-conditions.json`:** regenerated locally and not committed (the integrator regenerates it).

## Batch 6 opens with (3 December)

Base: the batch-6 setup commit on `main` (after `8fa453d4`, 390 failing). Branch `css21/b6-j`, worktree `C:\Repos\Lite\.claude\worktrees\b4-j` (reused). Queue: `J.txt` (51 failing). Route list: `J-route.txt` (run it, no new fail). Read "Handed in" first.

- **Routing (batch 6).** The splitter now routes the cases that F's notes list as "bounced back" to the lane whose notes hold them (`CASE_LANES` in `scripts/split-css21-lanes.py`). New on `J.txt`, already diagnosed in your notes: `margin-collapse-clear-000/004/006/010` (`BarsMatch`'s 14px threshold), `margin-collapse-145..148` (`LookSame`'s band splitter), `padding-top-applies-to-008/010`, `padding-bottom-applies-to-008` (`lines-spaced` wants vertical lines), and `margin-bottom-applies-to-012..015` (a shared reference that cannot match; a proposal).
- **From lane Tb:** `basic-css-table-001` (the `bar-grid` judge), `table-sizing-with-adjacent-floats` (the reference follows browsers; a proposal), `table-anonymous-objects-211` (conflicts with `table-cell-002`; a proposal).
- **From lane Bd:** `text-align-bidi-008/009/010` (the engine justifies them right).
- **From lane F:** `floats-wrap-bfc-with-margin-006/007.tentative` (the hold proposal).
- The hit-testing cases you diagnosed (`hit-test-floats-003/005`, the block-in-inline hittest family) went to P as engine work.
- Fail closed, a unit test for every new check kind. Still waiting on the user's ruling: your batch-5 proposals, the four `inline-svg-*` cases.

## Batch 5 opens with (27 November)

Base: the batch-5 setup commit on `main` (after `01be3d90`). Branch `css21/b5-j`, worktree `C:\Repos\Lite\.claude\worktrees\b4-j` (reused). Queue: `J.txt` (43 failing). Route list: `J-route.txt` (run it, no new fail). Read "Handed in" first.

- **Land the batch-4 judge hand-ins.** They are now on `J.txt`, under the fail-closed rule, with a unit test for every new check kind:
  - lane V's background audit: the `ImageTiled` period cap for `background-013/023`, the `grid-topright` row period for `-028`, the `{"to":"bottom"}` + `variant: left` route for `-046/049/067/072/079/084`, and a timer pump for `background-root-101/102/103`;
  - lane S's `pseudo-007`, `character-representation-001` and `at-charset-034`;
  - lane Tb's `collapsing-table-borders-008/010` (the `cell-border` check ignores `Edge: top`) and `column-horizontal-alignment-003/005`.
- `border-width-011/012` and `outline-width-096` (official) encode the 2011 computed-value rule, which conflicts with their passing WPT twins: write the exclusion proposal.
- **Do not touch** the `direction-unicode-bidi-007/008` needles: lane Bd lands them with its X10 change.
- The engine cases that were on J's list moved to G (`border-left-width-applies-to-010`) and Tb (`border-spacing-083/084/095`, `-applies-to-015`).

## Batch 4 opens with (25 November)

Base `6c764fd3`, branch `css21/b4-j`, worktree `C:\Repos\Lite\.claude\worktrees\b4-j`. Queue: `J.txt` (26 failing). Route list: `J-route.txt` (run it, no new fail). Your batch-3 progress and hand-ins below still stand; read "Handed in" first.

- **Still blocked:** `text-align-applies-to-007/012/013/015` wait for lane Tb. Tb's batch-3 fixes (`c0b8e804`, `d32b5ac2`) resolve table percentage widths against the containing block, but the 12 passing siblings `...-006/008/009/010/011/014` still paint at x=798. A bordered `width: 100%` table is still sized as a content box. Act when Tb notes the border-box fix here.
  _Resolved in wave 2 (`a107aac0`): Tb's hand-in (`17410c72` on `css21/b4-tb`) says the content-box width is the conforming one and no engine change is coming; see "Batch 4, wave 2" under Progress._
- Then the 26 on `J.txt`, and the exclusion proposals for any case that survived two batches.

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
- `escapes-001` (official + WPT, on T.txt): an exclusion proposal on ruling 10's grounds (§15.3: the initial 'font-family' depends on the UA; Lite's default stays Arial). The test's `p { font-family: "\"", '\'', serif }` resolves to the serif face, while `../reference/ref-green-background.xht` declares no family, so the white-on-green box differs in size unless the UA default is serif. The diagnostic half (green, no red) holds. From lane T (batch 7).
- `margin-collapse-020`, `-021` (official + WPT, on T.txt): the same proposal. Geometry and margin collapse match. The only difference is the `<p>` line: the test sets `font: 12pt serif`, and `margin-collapse-020-ref.xht` gives its `<p>` no family (Arial here). From lane T (batch 7).
- `bidi-override-003`, `-004` (official + WPT, on Bd.txt): judge misreads; the render is right since Bd's `a6d94fc3`. Both paint PASS with the bullet right of it (x 537-543 at y 55-61, PASS ink 486-526). `VisualChecks.TextInk` takes the needle's box from `FindNodeByText`, the FIRST element whose descendant text holds it. For 003 that is the `ul.override`, whose box (to x≈560) encloses the marker, so `s.Left >= box.Right` never holds. It should measure the text's own ink (or the innermost element). For 004 the source text is the logical 'SSAP' that the rtl override paints as PASS, so the tree search for 'pass' finds nothing. It needs the painted (visual) text. From lane Bd (batch 6).
- `bidi-first-letter-005` (official + WPT, on Bd.txt): judge misread. `p.test` is `unicode-bidi: bidi-override; direction: ltr` over 'אבב', so the first letter א paints LEFTMOST, and it is blue (paint log: 'א' at x=8, then 'בב' at x=26; blue ink at 8-26). The pass condition's `edge-letter` check has an empty `Side` ('the  ink is blue'), which `EdgeLetter` reads as rightmost, so it finds the black ב. Set `Side: leftmost` for both copies. From lane Bd (batch 6).
- `bidi-alt-001` (official + WPT, on Bd.txt since batch 3; survived two batches, an applicability proposal): the test needs a broken `<img>` (`src=""`, `width=0`) to render its `alt` text as inline text that the bidi override reorders ('elbadaer' reads 'readable'). The engine paints no alt text at all ('Three lines of ' then ' text' at x=109 on each line). The zero-width image keeps a placeholder that makes each line about 120px tall, so the judge counts 6 ink bands. HTML's rendering of a broken image's alt text is outside CSS 2.1; the test says so itself ('The rendering of replaced content is out-of-scope for CSS'). Proposal: rule it out of scope, or route it to the HTML track. From lane Bd (batch 6).
- `white-space-bidirectionality-001` (official + WPT), `white-space-collapsing-bidi-001` and `-002` (WPT) against `bidi-003` (official + WPT, **on Bd-pass and the canary**): an applicability ruling. The references disagree on when spaces collapse. `white-space-bidirectionality-001` is CSS 2.1 §16.6.1's own example (`<bdo dir=ltr>A <bdo dir=rtl> B </bdo> C</bdo>` → 'A  BC'). It needs the cross-boundary collapse to run on the LOGICAL order, before the reordering (css-text-3 phase I), with no second collapse against the visual neighbour. `white-space-collapsing-bidi-001` (`x RLO x PDF x` → 5 cells) also needs the spaces on either side of RLO/PDF to collapse. `bidi-003`'s reference ('aaa bbb ccc ␠RLO␠lll … ddd ␠PDF␠mmm' against span controls) holds only with the engine's current VISUAL-order collapse. With the logical collapse, the space before the PDF paints at the start of span b's fragment instead of the end of span a's. Same advance, so the glyphs shift one space inside their boxes. wpt.fyi stable, Edge 158 (8 December 2026): `bidi-003` FAIL, `white-space-collapsing-bidi-001` FAIL, `white-space-bidirectionality-001` PASS, `white-space-collapsing-bidi-002` PASS. Chrome, Firefox and Safari had no stable run in the search API. Proposal: rule `bidi-003` (and `white-space-collapsing-bidi-001`, which Edge also fails) as contested. Then Bd lands the logical collapse: the patch is in the batch-6 shared notes folder as `bd-b6-logical-space-collapse.patch`. It moves `white-space-bidirectionality-001` (official, and the WPT one now that fork patch 018 applies `dir`). It also moves `white-space-collapsing-bidi-001`, and `-002`, whose rtl embedding keeps its trailing space at level 3 ('x␠␠xx'; the engine paints 'x␠x␠x' today, `dir` applied).  On Bd-pass, the canary and T-pass it lost only `bidi-003` x2; the other pass lists were not run on it. From lane Bd (batch 6).
- `replaced-intrinsic-001` and `-002` (official + WPT; **002 is on F-pass**): an applicability ruling. Both want an SVG with no width, height or viewBox in an `<object>` (SVG 1.1's 100%x100%) at the containing block's 150x150. Browsers give it CSS 2.1 §10.3.2's default 300x150 (wpt.fyi `master`, Edge 158 of 2 December 2026: 001 and 002 fail; the Chrome, Firefox and Safari runs were still in flight when read), and dbaron's `visudet/replaced-elements-all-auto` pins 300x150 for the same kind of SVG in an `<img>`. 002 passes today only because an `<object>` holding an SVG is not rendered (its fallback text hides under the green square); with it rendered (`e1911cb3`..`bbf9886a` on F's branch) 002 shows red beside the square, 004 and 005 pass, and 001 fails either way. F scoped SVG support to `<img>` (`41dd2679`) so 002 keeps passing. Proposal: rule on 001/002 as superseded; when they are held, `<object>` SVG support returns and `replaced-intrinsic-004/005` (official + WPT) pass with it. From lane F (batch 6).
- `block-replaced-width-003`, `-004`, `inline-block-replaced-width-004`, `inline-replaced-width-004` (WPT, on F.txt): the pages render correctly on F's branch and the `same-width-corner` judge cannot pass them in any engine. `VisualChecks.SameWidthCorner` reads only `TopLevel(components)`, which drops every component whose box lies inside another's; the black container's border ring encloses the blue and orange boxes, so it always reads "0 blue and 0 orange box(es)". No case has ever passed through it: the six official same-width-corner cases pass by their WPT twins. The check needs to take the coloured boxes from all components and the container as the smallest one enclosing them. From lane F (batch 6).
- `float-percentage-resolution-quirks-mode` (WPT, on F.txt since batch 3): no engine lane can fix it. The test has no doctype, and its title states the rule: "in quirks mode a float should resolve its percentage height against its first ancestor with a defined height". The engine has no quirks mode at all (no `compatMode`, no quirk rules), so the float's `height: 100%` computes to auto and the red parent shows. An exclusion proposal: outside CSS 2.1 (the help link is CSS 2.2). From lane F (batch 6).
- `floats-clear-multicol-000`, `-001`, `-balancing-000`, `-balancing-001` (WPT, on F.txt since batch 3): all four lay out CSS multi-column boxes (`column-width: 100px`, `column-gap`, `column-fill`); outside CSS 2.1. An applicability ruling. From lane F (batch 6).
- `cross-domain-iframe-paint-order.sub.html` (WPT, on F.txt): evidence, not a verdict. The local run does not substitute the test's `{{hosts[alt][www]}}:{{ports[http][0]}}` src (nothing under Lite.Conformance expands it for the css suites), so the frame never loads and the case cannot pass locally whatever the engine does. Its paint-order half is handed to P. From lane F (batch 6).
- A unit flake, for whoever owns the test: `Css21CoverageTests.VisualChecks_CenteredCatVariantMatchesTheCasesOwnTile` died once with a native `AccessViolationException` in `sk_bitmap_get_pixel_color` (`VisualChecks.CompleteCatTile`), test 202 of the run under three other lanes' load; the same build passed 962/0 on the re-run. From lane F (batch 6).
- `floats-wrap-bfc-with-margin-001` (WPT, on F.txt; the curated css21 gate's expected fail) passes on F's branch from `3e8d1638` with `bba062c5` on, and `-001a.tentative`, `-002.tentative` and `-003.tentative` with it. The manifest entry `Lite.Conformance/Css21/css21-manifest.txt` gives for it ("passed only while script-built boxes rendered unstyled on both sides; the BFC negative-margin push-below rule and the rtl rows are not implemented yet") is stale, and the gate now reads 51 passed, 0 failed, 0 expected-fail, 1 unexpected-pass. Not edited on F's branch. From lane F (batch 6, second sitting).
- Two flakes of 3 December seen again on 4 December, each green on its own re-run: the wpt gate's `lite/html5/details-toggle.html` failed at 13:06 and 14:34 ("document parsing queues a toggle notification only for details with an open attribute", 2 of 3 subtests; a toggle-event timing race) and read 86 + 2 both times when re-run alone; the unit `AccessViolationException` above recurred at 13:21 and the same build read 966/0. From lane F (batch 6, second sitting).
- `floats-wrap-bfc-with-margin-006/007.tentative` (WPT, your hold proposal) do not move under F's `3e8d1638`: the `margin-left: -50px` in a 50px block beside a 25px float sets a lower bound of 50 on the auto-width BFC's border box, 0 + 50 + 25 passes 50, and the BFC goes below the float, which the cases' own assertion forbids ("the BFC roots fit next to the floats"). Through `--render` they differ from the green square by 11250 and 10000 pixels. From lane F (batch 6, second sitting).
- `pseudo-007` (official + WPT): the WPT test's `<link rel="match" href="universal-selector-002-ref.xht">` is a blue-border reference for a different case, not this green-text `div:fiRsT-cHiLd`; the engine lowercases the pseudo name (patch 010) and the diagnostic passes, only the twin fails. From lane S (batch 4).
- `character-representation-001` (official + WPT): the pass condition is `lines-same, count 2`, but the test renders two identical characters on ONE line (`div:before { content:"\611B" }` before the literal 愛); the judge finds 0 ink bands below the instructions. From lane S (batch 4).
- `dom-hover-001`: reviewed MANUALPENDING, but the self-describing "no failure red" check sees the page's intended red before the scripted hover/removal; exclude it from the red heuristic. From lane S (batch 4).
- `first-child-selector-003` (WPT): `:root:first-child` — CSS 2.1 §5.11.1 says "the first child of some other element", so the root (whose parent is the document, not an element) does not match under CSS 2.1; the test expects Selectors 3+ behaviour. Needs a ruling before touching the core fork's `IsFirstChild`. From lane S (batch 4).
- `colors-007` (WPT): needs CSSOM color canonical serialization (`#000000` → `rgb(0, 0, 0)`) plus `#1000` as a 4-digit RGBA color (Color 4), which conflicts with patch 011's CSS 2.1 rejection of 4-digit hex (color-030 family). From lane S (batch 4).
- `first-letter-selector-014` (official + WPT): the stated condition is "the two lines of text below look identical", and they render identically. The check counts 4 ink lines where it compares 2, because each line's 32px `vertical-align: top; line-height: 64px` first letter sits centred in its 64px box, below the top-aligned rest of the line (§10.8.1). Each line is two ink bands, so the line-band count needs to allow a tall first letter. From lane G (batch 5).
- `character-encoding-018` (WPT): the WPT twin says "ignore the @charset declaration" (apply the sheet), the official twin says "ignore the stylesheet" — same bytes, opposite expectations; the official copy is in S-pass. From lane S (batch 4).
- `at-charset-001`, `at-charset-041`, `character-encoding-028` (WPT): these twins assert BOM-over-HTTP while official `character-encoding-028` pins HTTP-over-BOM (in S-pass); the same sheet bytes cannot satisfy both. From lane S (batch 4).
- `at-charset-034` (official + WPT): the diagnostic is green; the twin reftest fails on the reference graph (same `filler-text-below-green.xht` that at-charset-049 passes) — needs a judge look. From lane S (batch 4).
- `content-counters-018` (official only): the two shapes now render identically and the stated pass
  condition holds, but the self-describing check counts "1 ink lines below the instructions (the
  stated condition compares 2)" (lane G).
- `content-inherit-002` (WPT): the reference needs `td { content:'PASSED' }` + `td:after
  { content: inherit }` to render PASSED, while 12.2 computes content to `normal` on elements; a
  reviewed defect or ruling is needed (lane G).
- `content-159` (XHTML `<style>` quotes) and `first-letter-selector-000` (empty CDATA box): the
  6.X XML path (lane G).

- `font-family-015.xht` (WPT) sits in the lane lists as **manual-pending**, not failing — no queue
  action. For the record: its 11-red-px residue is a metric-environment artifact, not an engine
  bug; with 'line-height: 0' the serif strut pokes 0.7226px above the ע's fallback box and the
  pixel snap exposes 11 exact-red fringe pixels. The engine reading is §10.8.1-exact; Lite's
  fallback chain (Courier New → Consolas → Lucida Sans Unicode) narrowly misses the face whose
  box would dominate the strut's (6.J batch-2 diagnosis, carried into batch 3). From lane T.
- `direction-unicode-bidi-007`, `direction-unicode-bidi-008` (official + WPT): `css21-pass-conditions.json`
  holds pre-X10 `painted-order` needles generated by `scripts/gen_css21_bidi_expectations.py` that
  disagree with the tests' own reference PNGs (`support/direction-unicode-bidi-016.png` shows
  `!"i18n activity "نشاط التدويل، W3C`, and `-017.png` shows `اختبار ,i18n activity" نشاط التدويل"!`).
  These stale needles currently block UAX #9 X10 level-run boundaries (`unicode-bidi-002`, +2) under
  the 0-loss rule (from Bd).
- `margin-collapse-clear-000/004/006/010` (official html4 + WPT, from F): the render matches the
  stated condition ("each coloured bar matches a same-coloured box"), but `BarsMatch` only accepts
  a matching component wider than 14px. The silver box is the 10px `padding-right` strip of
  `.parentof2and3` (the orange child covers the rest), so the 5x50 silver bar finds no "box" by
  that threshold. Accept a same-height component at least as wide as the bar.
- `margin-collapse-132/133/145/146/147/148` (official html4 + WPT, from F): `LookSame`'s band
  splitter groups top-level shapes by vertical gaps, but the test and control columns sit side by
  side with contiguous bands, so every shape lands in one band ("1 ink lines ... compares 2");
  the renders and band colours match. Same family as the 145–148 hand-off from 6C; extends to
  132/133.
- `padding-top-applies-to-008`, `padding-bottom-applies-to-008`, `padding-top-applies-to-010`
  (official + WPT, from F): the `lines-spaced` check requires `Height > 3 * Width` (vertical
  lines), but these tests paint HORIZONTAL `border-top` lines. The render has the required space
  between them; the judge sees 0 lines.
- `height-014`, `max-height-014`, `min-height-014` (official + WPT): already handed by 6C — the
  stated 1pt band is below the shape detector's minimum height.
- `hit-test-floats-003/005` (WPT): already handed by 6B — `elementFromPoint` over floats returns
  "error"; hit testing, not layout.
- `block-in-inline-client-rects-001`, `block-in-inline-hittest-002`,
  `block-in-inline-hittest-float-002`, `block-in-inline-hittest-margin`,
  `block-in-inline-hittest-relpos-zindex` (WPT, from F): `getBoundingClientRect` reads 0 for the
  block-in-inline pieces and `elementsFromPoint` misses their margins — DOM geometry/hit testing,
  not the layout boxes (which the renders show in place).
- `css/CSS2/generated-content/content-177.xht` (on G.txt): the local evidence diverges from upstream. Upstream serves `.xht` as `application/xhtml+xml`, where a CDATA section is literal; the regression server serves it as `text/html` (ConformanceServer.cs 89) and the style-text cleanup then HTML-decodes it (Parser.cs ~489, `HtmlDecode` before the CDATA markers are stripped). So `.test:before { content: 'TEST &#x46;&#x41;&#x49;&#x4c;' }`, written inside `<style><![CDATA[...]]></style>`, reaches the engine as 'TEST FAIL' where the test ("Generated Content: Entities") and its reference need the literal. Either the emulation should decode only outside CDATA sections, or the case needs a ruling; other `.xht` cases with character references inside a CDATA style block are affected the same way. The case has a second, engine cause with lane G (G-generated.md). (from lane P)
- `css/CSS2/zindex/z-index-abspos-009.xht` and its official twin (on P.txt, 216 red pixels in both): the red is exactly a one-pixel ring of the root element's own red border, which the page's geometry leaves exposed. html is 55x55 (35 + two 10px borders) at (372.5, 80) in the 800px render; the abs-pos div is 53x53 (15 + two 9px paddings + two 10px borders) at its static position (10,10) less its 19px negative margins, i.e. (373.5, 80.5) — one pixel inside html on every side, 4 x 55 - 4 = 216 pixels. Appendix E paints the root's border in step 1, under the z-index:-1 div of step 2, so no conforming paint order hides that ring. Everything else is as the page's comment asks ("under the <body> box but above the canvas and <html> backdrop"): the div's green swatch covers the canvas swatch and body's green border covers the div's red. For review: the stated condition ("completely-filled green square and no red") cannot be met by these boxes — whether a one-pixel ring of the root's border is tolerated, or the case needs a ruling. No engine change proposed. (from lane P)
- `css/CSS2/positioning/abspos-001.xht` (on P.txt): local evidence diverges from upstream again, same serving cause as content-177 above. The file is XML (`<div class="abs"/>`, `<div class="flow"/>`): under `application/xhtml+xml` each is an empty element; served as `text/html` the solidus is ignored and the two divs open, wrap the rest of the page and take the text with them — three text lines and no green stripe instead of one line and a green stripe. The official twin `css21-official/html4/abspos-001.htm` (explicit end tags) reads "no failure red" and is judged through this WPT twin, so both are on P.txt for one serving reason. Same class in P.txt: `absolute-non-replaced-width-028.xht` and `abspos-replaced-width-margin-000.xht` (self-closing non-void elements; those two have engine causes as well). No engine change proposed. (from lane P)
- `css/CSS2/positioning/position-relative-035.xht` and its official twin (on P.txt): the test and its reference disagree, not the engine. `#div2` is `position: relative; top: 16px` and 60px tall (three 20px lines in its 5em column); `#div3` (orange, one line, `padding-top: .25em`) stays at its flow position 109.9 and Appendix E paints the positioned `#div2` at step 8 over the step-3 `#div3`, so the black box covers the orange line's top 16px — exactly what the test asserts ("relative positioning has no effect on the boxes which follow"; the space is preserved, and the box paints on top of it). The reference instead gives its black box `margin-top: 2em`, a real 32px margin that pushes the orange line BELOW the black box (66..126 then 130..150), i.e. it consumes the space the test says is preserved. Engine geometry matches the test's own arithmetic; nothing to fix. For review: the reference cannot match the test in any conforming renderer. (from lane P)
- `css/CSS2/box-display/viewport-002.xht`, `viewport-003.xht` and their official twins (on P.txt): the judge matches the wrong text run. The page's instruction paragraph reads `Test passes if this page can be scrolled to the words "Bottom of page".`, so `FindTextBelow(root, "Bottom of page")` (VisualChecks.cs 760) returns that paragraph's `#text` node first, and `PageScrollCheck` checks THAT box: the diagnostic reads `box 16..33,875` — top 16, bottom 33.875, the paragraph's line. The named text the page must scroll to is the `div` at y 2033..2051 (verified by probe: html content 2051.75, div content 2033.88..2051.75), so the layout and the page extent are right and the case's stated condition holds. A prefer-exact-match (or last-match) rule in `FindTextBelow` would fix all four. (from lane P)
- `css/CSS2/positioning/absolute-replaced-width-030/031/032.xht` (on P.txt): the replaced element is inline SVG (`<svg:svg height="50"><svg:rect .../></svg:svg>`); the engine renders no SVG content, so only the black containing-block border and a 250-pixel sliver of the expected blue/orange are drawn (the triage reads expected-only blue 10000 + orange 10000). The README's batch-3 note already parks the four inline-svg cases with 6.X for a scope decision; these three are the same feature gap, not positioning. No engine change proposed. (from lane P)
- `css/CSS2/box-display/root-canvas-001.xht` and its official twin (on P.txt): the page embeds a second document in `<object type="text/html" data="support/root-canvas-001a.html">`; the engine creates the object box but renders no embedded document, so the parent div's red background shows (25600 red pixels) where the reference has the inner document's green square and white text. §9.1.1 (one viewport per canvas) is why the test exists; supporting embedded documents is an engine feature, not a positioning defect. No engine change proposed. (from lane P)
- `css/CSS2/positioning/absolute-non-replaced-height-013.html` (on P.txt): `top: 50%; bottom: 50%; height: 100px; margin: auto` in a 100px containing block. The engine takes the §10.6.4 negative-slack branch (margin-top 0, margin-bottom -100) and puts the green box at y 50..150; the reference (`ref-filled-green-100px-square`) needs it at 0..100, i.e. equal negative margins (-50 each), which is what browsers do. The spec's "unless this would make them negative" clause reads the other way, so whether to follow the reference or the text needs your ruling before an engine change. (from lane P)
- `text-align-applies-to-007/012/013/015` — lane Tb's table-width fix has landed
  (`c0b8e804` + `d32b5ac2`): an inline-table's `width: 100%` now resolves against the containing
  block like its display:table twin, so -007 passes both corpora; -012/013/015 still show the
  6.M-diagnosed ink-at-body-edge render (judge compares viewport edges). Your container-read fix
  is unblocked. — from Tb
- `css/CSS2/tables/border-collapse-offset-001.xht` (pass list) — stale ref proposal: the WPT
  checkout's `border-collapse-offset-001-ref.xht` is the pre-correction mozilla original
  (height:30px), while the maintained official suite corrected the same ref to height:34px
  (border-collapse-offset-001.htm). The corrected pair demands "a collapsed cell's specified
  height also covers its half-borders"; under it the official twin renders 0-diff (engine fix
  ready) but this WPT twin flips to fail against its stale ref. Exclusion of the WPT twin (or a
  ref restore override) unblocks the height rule; the full diagnosis is in Tb-tables.md under
  "Parked". — from Tb
- `border-conflict-example-001` (official + WPT) — judge red-scan vs legitimate red: the page is
  the §17.6.2.1 worked example, where 1px red cell borders tie against each other on the plain
  interior edges and legitimately survive (the spec figure embedded in the page shows the same
  red lines). The judge's "798 red pixels" diagnostic treats any red as failure; it needs to
  compare against the embedded `border_conflict_example_001.png` (or scope the red-scan to the
  region's expected winners). The engine render matches the figure's winners on every inspected
  edge. — from Tb
- `column-horizontal-alignment-003/005` (official + WPT) — the engine centers exactly: the cell's
  content box is 13..133 and the paint log puts 'Filler Text' (70.2px wide) at x=37.9 =
  13 + (120−70.2)/2, dead centre. The judge reads "gaps 2px and 656px" — its container walk
  measures against a ~720px box (the 6.M AlignCenter parent-walk family), not the 120px cell.
  Same container-walk fix as text-align-bidi-002..004. — from Tb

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
- From lane V (batch 4, re-run on `e470f447` + V's commits): all of the background hand-ins above
  are unchanged and still unlanded on the judge side; the renders still match the sentences. Fresh
  evidence: `background-013` at `artifacts/b4v-bg013.png` (98px period, bottom row complete) and
  `background-028` at `artifacts/b4v-bg028.png` (top-right cat complete). No engine change is
  proposed for `background-013/023/028/046/049/067/072/079/084` or official
  `background-root-101/102/103`. The inset/outset painter fix in `d8c5ebe3` does not touch these.
- `margin-bottom-applies-to-012..015` (WPT, on F.txt): they share `margin-bottom-applies-to-009-ref.xht` (two full-width 10px bars 50px apart), but 012 is a 200x200 `inline-block` with a 10px bottom border, so the pair cannot match by construction. The stated condition ("space between the blue and orange lines") holds in our render. Judge reading. (from F)
- `text-align-applies-to-007/012/013/015` (batch 4) — **no engine border-box change is coming;
  the render is already right, so act now.** A bordered `display: table` / `inline-table` with
  `width: 100%` IS a content-box width (CSS 2.1 §10.2 "specifies the content width"; §17.4 puts
  'width' on the table box; only the HTML `<table>` element is border-box, through the UA sheet).
  Measured on the same page (784px container, `border: solid` = 3px): Chromium 156 gives the
  `display: table` and the `inline-table` an offsetWidth of 790, and the `<table>` 784; Lite's
  `--geom` gives 790 / 790 / 784, identical. So `…-006/008/009/010/011/014` painting their
  right-aligned text out to x=795 (border box to 798) past the body's 792 content edge is the
  conforming render. A judge that compares against the BODY's content edge will flip them. Read
  the edge of the box the page names instead — "aligned to the right/left side of the box" — that
  is, the table box's own content edge (for -015, the caption's; for -012/013, the cell's).
  The ink then lines up exactly in all 12 siblings and in -012/013/015. — from Tb

- `collapsing-table-borders-008/010` (official + WPT): the `cell-border` check (`VisualChecks.CellBorder`) reads the whole border ring of every middle-column cell (cells 1, 4, 7) and wants it blue, but only the column's TOP edge is blue by design (`#col { border-top: 10px solid blue }` on a 3x3 collapsed table) — `check.Edge == "top"` is only used in the description, never in the check. On the engine side the column's top border joins the conflict at the table's top edge (`ResolveCollapsedBorders`: `top = Dominant(top, Bd(columnBorders, "top"))`) and its 10px beats the cells' 1px black. The fix is to read only cell 1's top edge when `Edge` is `top`. (from Tb; diagnosed from the code, render not inspected)
- `inlines-011`, `inlines-012` (official + WPT): the `cats-on-bar` check (`VisualChecks.CatsOnBar`) needs a green component at least 8px tall, but the only green the test can show is the strut's descent under the image: `support/cat.png` is an opaque RGB 98x99 image in a 98px-wide paragraph with `font-size: 20px; line-height: 1`, so the bar below the cat is the default font's descent less its half-leading, about 3-4px in any engine. The check can never pass as written; it should accept a thin bar (or read the band directly below the image). From lane T (batch 5).
- `floats-wrap-bfc-with-margin-006/007.tentative` (WPT, on F.txt): the two tentative cases want an auto-width BFC with a large negative START margin (`margin-left: -50px` beside a right float in a 50px wrapper; -007 mirrors it) to stay beside the float, its border box 75px wide in a 50px containing block. The non-tentative `floats-wrap-bfc-with-margin-001` (on the css21 gate as the expected-fail) and its reference assert the opposite for the same shape: every margin of -17px or less, on either side, wraps the BFC below the float with width `30 - 2 - v`. The engine's start-margin prop-up (`FitBfcBesideFloats`, a15a1138) follows `-001` on the start side. Proposal: hold -006/-007 as non-interoperable tentative cases unless the user rules for them over `-001`. (from F, batch 5)
- `table-anonymous-objects-211` (WPT) against `table-cell-002` (official + WPT, passing): the two cannot both pass. 211 wants an `<img class="table-cell">` to act as inline content inside an anonymous cell (row 2 must match row 1, whose images sit inline in real cells); table-cell-002 wants `img { display: table-cell }` to be a 15px cell that completes a solid blue square. As inline content the image sits on a line box with a strut, so the square's second row grows and the shape is no longer rectangular (Tb tried the CSS Display 3 §2.4 "used value inline" mapping for every table-internal keyword: 211 passed, both table-cell-002 copies failed). Browsers split: wpt.fyi stable (1 December 2026) has 211 passing in Firefox 161 only, failing in Chrome 158 and Safari 27.2. Tb kept the mapping for `table-column(-group)` only (commit `2f60879b`, outline-applies-to-016/017). An applicability ruling or an exclusion for one of the two is needed. — from Tb (batch 5)
- `basic-css-table-001` (official + WPT): the render is right and the `bar-grid` judge (`VisualChecks.BarGrid`) is not. The test gives every black cell a 1px gray border and leaves `border-spacing` at its initial 0, so the nine cells touch and their borders join the table's 1px gray border: the grid is ONE connected ink component. The judge counts 2 shapes (the black caption bar + the grid) and wants 10 (bar + 9 separate cells). Browsers paint it the same way. The grid read needs to split the cells on the gray border lines (or count the 3x3 black interiors inside the one component). — from Tb (batch 5)
- `table-sizing-with-adjacent-floats` (WPT, reftest): the reference follows browsers, not CSS 2.1. A table whose only cell has `width: 100px` and no content follows a 50x50 and a `clear: right` 200x50 right float in a 250px container. The reference shrinks the table to 50px and places it beside both floats. CSS 2.1 §17.5.2.2 makes a cell's specified width (100px) its minimum width, so the table cannot fit in the 50px gap and goes below the floats. Lite does that, and the test's own sentence (blue and green do not overlap) holds. An applicability ruling is needed. — from Tb (batch 5)
- `direction-unicode-bidi-007/008` (official + WPT) — **landed by lane Bd (batch 5)** with the X10 engine change, in one commit on `css21/b5-bd`: your batch-4 patch (`j-b4-bidi-x10-needles.patch`, per-level-run sos/eos for W7 and N1/N2 in `scripts/gen_css21_bidi_expectations.py`) applied as written, then `gen_css21_bidi_expectations.py` and `gen_css21_pass_conditions.py` re-run. Exactly the four 007/008 entries changed in `css21-pass-condition-reviews.json` and in `css21-pass-conditions.json`; all four still pass. `J-pass.txt` 340/340. (from Bd)
- `text-align-bidi-008/009/010` (official + WPT): the engine justifies these right. The paint log has every non-last line at the content-box left edge (x=631) with the justified width, and the last line start-aligned at the right; since `71255bd7` the Hebrew/Arabic lines also paint in visual order. The `justify` check (`VisualChecks.Justify`) misreads the ink: (1) 008 (Latin): line 1's band starts at 642, not 631, because its first glyph 'T' is dropped from the band, and the lines' ink edges move ±1-3px with side bearings; (2) 009 (Hebrew): `InkBandsOf` splits every line into two bands because the letter tops differ (10 bands for 5 lines); (3) 010 (Arabic): the dots above and below the letters make bands of their own (`727..729`, `765..767`). Proposal: read the bands from the subject's line boxes (or merge components whose vertical extents overlap a line pitch) and compare the line extents with a glyph-bearing tolerance. Renders: `--render css/CSS2/text/text-align-bidi-00N.xht x 800 600`. (from Bd, batch 5)
- `character-representation-001` (official + WPT): the font fallback is fixed on lane T (batch 6): both U+611B runs (the `div:before` `content: "\611B"` and the literal `&#24859;`) now paint the same real glyph from the system CJK face (`SKFontManager.MatchCharacter`, `TextMeasure.FaceForChar`); the paint log still names the run's primary face (Arial). The two glyphs are identical side by side at y=64 (x=8 and x=24, 16px). The judge still fails both copies: 'the two lines render identically: 5 ink bands below the instructions' — it reads the strokes of one 16px CJK glyph as five ink bands. Render: `--render css/CSS2/syntax/character-representation-001.xht x`. (from T, batch 6)
- `letter-spacing-080` (official + WPT): the test itself renders two crisp, aligned 20px Ahem boxes 120px apart (`font: 20px/1em Ahem; margin-left: 6em; letter-spacing: 6em` — both control and test rows match). Its linked WPT reference `letter-spacing-007-ref.xht` sets `margin-left: 96px` instead of `120px`, so the pair cannot match in any conforming engine. Defective WPT reftest link; needs applicability/defect review. Render: `--render css/CSS2/text/letter-spacing-080.xht x`. (from T, batch 6)

- `box-offsets-abs-pos-001`, `box-offsets-rel-pos-001` (official html4 + WPT, from F via P): the render is right. The four 25px blue squares sit on the four corners of the yellow padding box (158..182 / 333..357, x and y). The `corners` judge (`VisualChecks.Corners`) counts connected blue components, and the white `TL`/`TR`/`BL`/`BR` text inside each square cuts it into several (the T's bar reaches the square's left edge at 158), so it reads 10 squares where there are 4. Browsers draw the same glyphs in the same place. Proposal: count the squares as the blue components' bounding boxes merged per corner (or ignore components under about 5px), or fill the glyph holes before counting. (from P, batch 6)
- `content-counter-004` (official + WPT): a ruling on the `square` glyph. Both copies hinge on the
  WPT twin's reftest; the official copy's own self-describing check passes. The reference draws
  twelve `li { list-style-type: square; list-style-position: inside }` markers, the page twelve
  `span:before { content: counter(c, square) }` (its spans are `display: block`), so the test takes
  the UA's `square` marker and its `square` counter symbol for the same glyph. The engine paints a
  list marker as a figure (`DrawBulletMarker`, 6×7 px at 16px) and the counter symbol as the font's
  U+25AA (3×4 px); nothing else differs (twelve rows, the same lines and left edge). No other case
  compares the two: 14 pages use `counter(…, square)` (`content-008`, `content-024`,
  `content-counters-004`, their copies and two chapter pages) and none carries a literal ▪. Aligning
  them is a list-marker paint calibration: the `square` marker as the font glyph (then it differs
  from the `disc`/`circle` figures and follows the page's font), or the counter symbol as a figure
  inside generated content. Which rendering governs is J's call; G takes the calibration as a
  follow-up once it is ruled. From lane G (batch 6, wave 2).

## Edits outside owned files

- `docs/css21-phase6/Tb-tables.md`, `G-generated.md`, `Bd-bidi.md`, `S-cascade.md`, `V-visual.md`:
  one "Handed in" block each (the engine causes below). No code outside the owned list.
- Batch 5: `Lite/Scripting/Dom/JsWindow.cs` and `Lite/Scripting/JsEngine.cs` gain a read-only probe,
  `NextOneShotTimerMs` (how soon the earliest pending `setTimeout` is due), in a commit of its own with
  `EventLoopTests.NextOneShotTimerMs_ReadsThePendingTimeoutOnly`. It changes no timer and no behaviour;
  the harness reads it to let load-time timeouts run before a snapshot. Tests in `Lite.Tests/Css21CoverageTests.cs`.
  One "Handed in" line each in `S-cascade.md` and `T-text.md`.

## Progress

### 1. Judges read the border, spacing, list, bidi-line, alignment and table sentences

The queue is one family per kind of misread; each fix reads the render as the sentence states it and
was checked by eye against a dumped render. Nothing moved to pass without the render shown correct.

- **Segmentation (thin ink).** `Components` keeps 1px components on request (`keepThin`); `solid-line`
  (border-*-width-092/014, the 1px and 1pt lines), `border-sides` (the `double` 1px sub-lines), and
  `look-same` (the hollow counters) read them. `border-style-003/004/007/008` pass (the bottom `double`
  sub-lines and the template's `single` → `solid`), as do the counters (`content-counters-003`).
- **Segmentation (touching same-colour bars).** `bar-gap` splits a merged non-rectangular component
  into its column runs, recovering a 1px marker that fills a 1px gap: `border-spacing-003` (official +
  WPT).
- **Shade families.** `solid-line` and `one-shape` (with `shades`) merge touching bands of one hue:
  `border-{top,right,bottom,left}-style-007/008` and `border-style-rendering-001/002` (official + WPT).
  `solid-line` also reads the stated count and the `short` variant (`border-{left,right}-width-047`,
  `border-{top,bottom}-width-047`).
- **Rings.** `border-ring` splits two NESTED rings (outer segments touch the union extent, the inner
  ones sit inside it) and ignores ink strictly inside the ring (the "Filler Text" in a dotted outline):
  `border-016/017/018`, `border-left/right-016/017`, `border-bottom/top-017` (the dashed `line-pair`
  clusters the two parallel lines by row/column), and the outline's inner glyphs.
- **Marker bullets.** `line-marker` accepts a dashed/dotted line (a row of ≥3 dash/dot segments) and a
  bullet anywhere on the left, not vertically aligned (the sentence says so): `border-{top,bottom}-
  applies-to-010`, `border-{top,bottom}-color-applies-to-010`, `border-{top,left,right,bottom}-style-
  applies-to-010` (official + WPT).
- **Shape tests.** `round-dot` reads corner emptiness from the bitmap (the engine's 7px disc has a 5x5
  solid core whose bbox edges are all inked): `list-style-type-001`, `list-style-applies-to-005/006`,
  `list-style-type-applies-to-005/006` (official + WPT). `gradient-lighter` reads the nested fills of the
  black-bordered cells and perceived luminance over the blue–cyan band: `table-visual-layout-007`.
- **Container walks.** `align-center` walks to the nearest ancestor wide enough for the text (it used to
  skip the body via `parent.Parent`) and allows ~5px glyph side bearings: `text-align-bidi-002/003/004`
  (official + WPT).
- **Text reads.** `painted-order` compares each line of a multi-line reviewed needle in order
  (`direction-unicode-bidi-026/027`); `painted-only` folds case for the stated words and compares quote
  characters one by one (`content-142`, `quotes-applies-to-005/006`); a new `painted-bullet` reads the
  counter's square bullet glyph (`content-008`); a new `painted-columns` compares the paint log's TEXT
  per column (`list-style-type-017` — the columns' glyphs rasterize a subpixel apart, so a pixel read
  rejects the correct render); `hanging-indent` ignores the enclosing box border, finds the marker at
  the item's content edge and requires the second line under it (`list-style-position-020/022`);
  `text-band` targets only the innermost elements that render the word, and accepts the element's own
  border edge as the line "above" the word in a tall cell (`c5518-brdr-t-001`, `c5520-brdr-b-001`);
  `text-baseline` skips an explicitly white filler and reads only text ink inside the cell's border
  (`table-height-algorithm-031/032`); `lines-same` falls back to a column read for a side-by-side pair
  (`clipping-017`, with the crop's boundary row skipped).
- **A new route for a red-by-design page.** `cross-section` reads four colour blocks and the row of four
  bars below them, matching the colours in source order; the reviewed entry for
  `c5525-fltmult-000` sets `redScan: false` (the red block is the test) and names the check.
- **Not a pass, by eye.** Seven diagnoses were wrong about the render and stay failing, with hand-offs:
  `border-spacing-083/084` (ex resolves at 0.5em in `border-spacing` — 75px — while the marker div's ex
  is Ahem's 0.8em — 120px), `border-spacing-095.html` (a colspan cell paints 140px), `border-spacing-
  applies-to-015` (the orange caption paints nothing), `border-left-width-applies-to-010` (no marker
  paints), `direction-unicode-bidi-028` (line 1 is not overridden), `table-visual-layout-008` (rtl
  columns laid out ltr), `first-letter-punctuation-184` (only the symbol is green) and
  `outline-style-applies-to-008` (the dotted outline's right side is solid).
- **Still waiting.** `text-align-applies-to-007/012/013/015` stay as they are until lane Tb records in
  this file that the table-width fix landed. (Tb's own progress names the inline-table fix
  `d32b5ac2` and says 012/013/015 then need the judge's container read; the display:table siblings
  `…-006/008/009/010/011/014` are untouched by that fix, so a viewport→content-edge switch alone
  would still flip 12 passing cases. Nothing about the width fix has been handed in here yet.)
- **Exclusion proposals still waiting on the user:** `s-11-1-1b-002/003/004`, the four `inline-svg`
  WPT cases and `font-matching-rule-009`. Nothing was added to `css21-applicability.json`.
- **New check kinds:** `painted-bullet`, `painted-columns`, `cross-section` (unit tests
  `VisualChecks_PaintedBulletAndColumnsReadThePaintLog` and
  `VisualChecks_CrossSectionMatchesBarsToBlocksInSourceOrder`; `cross-section` registered in
  `PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute`).
- **Readings:** units 800/800; css21 gate 51 + 1 expected-fail; wpt 86 + 2 expected-fail; lane list
  64/76 official + 50/66 WPT (114/142, from 0); `J-pass.txt` 206/206 (141 + 65); canary 963/963
  (497 + 466); the 1,921-case affected-kind sweep (all cases using a changed kind) reports 0 new
  failures and 131 new passes.

### Case-by-case, final

- **Pass now (114).** `border-016/017/018`, `border-{left,right}-016/017`, `border-bottom-017`,
  `border-top-017`, `border-{top,right,bottom,left}-style-007/008`, `border-style-003/004/007/008`,
  `border-style-rendering-001/002`, `border-{top,bottom,left,right}-width-092`,
  `border-{top,bottom}-width-014` (official), `border-{top,bottom,left,right}-width-047` (WPT),
  `border-{top,bottom}-applies-to-010`, `border-{top,bottom}-color-applies-to-010`,
  `border-{top,left,right,bottom}-style-applies-to-010`, `border-spacing-003`,
  `border-spacing-applies-to-014`, `c5518-brdr-t-001`, `c5520-brdr-b-001`, `c5525-fltmult-000`,
  `clipping-017`, `content-008`, `content-142`, `content-counters-003`, `direction-unicode-bidi-026/027`,
  `list-style-type-001`, `list-style-applies-to-005/006`, `list-style-type-applies-to-005/006`,
  `list-style-type-017` (official), `list-style-position-020/022`, `quotes-applies-to-005/006`,
  `table-height-algorithm-031/032`, `table-visual-layout-007`, `text-align-bidi-002/003/004` — each in
  its official and/or WPT copy as the queue carries it.
- **Fail (28), by cause.** Engine, handed in: `border-left-width-applies-to-010` ×2 (G: no marker
  paints), `border-spacing-083/084` ×4, `border-spacing-095.html`, `border-spacing-applies-to-015` ×2
  (Tb: ex in `border-spacing`, colspan width, missing second caption), `direction-unicode-bidi-028` ×2
  (Bd: line 1 not overridden), `table-visual-layout-008` ×2 (Bd/Tb: rtl column order),
  `first-letter-punctuation-184` (S: first-letter extent), `outline-style-applies-to-008` ×2 (V: the
  dotted outline's right side is solid). Waiting: `text-align-applies-to-007/012/013/015` ×8 (lane
  Tb). Exclusion proposals waiting on the user: the four `inline-svg` WPT cases.

### Batch 4, wave 2 (26 November)

Base `e470f447` (`main` after wave 1). Queue `J.txt`: 24 failing (10 official, 14 WPT). Every render
below was dumped (`--dump-renders`) and read by eye against its sentence before any judge change.

**Commits.**

- `b91d336c` **border-ring reads short dotted sides on their outer edge** (§18.4, §8.5.3). The ring
  judge demanded three components per dashed/dotted side. `outline-style-applies-to-008`'s 10px dotted
  outline round one text line has 38px sides (room for one dot between the corners), and the `t` of
  "Filler Text" touches the ring's inner edge and bridges the right side's two dots into one component.
  A side with fewer than three components is now read on its OUTER edge line (one pixel in from the
  union extent, which content inside the ring never reaches) for runs of the ring's colour; two runs
  with a 2px+ gap are a broken side. The batch-3 diagnosis "the right side is solid" was the judge's
  merge, not the render: the right side's outer column breaks at y 55..63. The outline's left 2px sit at
  x<0 and are clipped by the canvas, as a 10px outline at x=8 must be. Unit
  `VisualChecks_BorderRingReadsShortDottedSidesOnTheirOuterEdge` (a solid right side still fails).
- `25e05d47` **direction-unicode-bidi-028's needle keeps the inline div inside the override** (§9.10).
  `.test div { display: inline; unicode-bidi: normal }` opens no embedding, so the block's
  `bidi-override` covers it. The derivation split every nested div off as a block paragraph; it now
  reads the nested div's `display`. The new needle is one line with both copies mirrored, which is what
  `support/direction-unicode-bidi-028.png` shows and what the paint log reads. Only the two 028 entries
  change. The batch-3 note "line 1 is not overridden" (handed to Bd) was the stale needle, not the
  engine.
- `a107aac0` **align-right reads the bordered table box the sentence names** (§9.2.1, §10.2, §17.4).
  On a table page the judge used to walk past the cell/caption to the root (content edge 0/800) and
  read the table's whole ink, borders included. The 12 display:table siblings passed only because
  their table border reached 798, within 2px of 800. The judge now walks from the deepest element
  carrying the text up to the filler subject and takes the first box that paints a border, the "box"
  of "aligned to the left/right side of the box". It reads the glyph ink inside that box's content box
  against its content edge. Lane Tb's hand-in (`17410c72` on `css21/b4-tb`, in this file once merged)
  confirms a bordered `width: 100%` display:table is content-box by spec, Lite's geometry matches
  Chromium's (790/790/784), and no engine change is coming. So the judge change was safe on this
  branch: the 12 siblings were run and still pass, now against the table's own content edge. Unit
  `VisualChecks_AlignRightReadsTheBorderedTableBox`.

**Not committed: stale needles for `direction-unicode-bidi-007/008` (needs a decision).** Bd's batch-3
hand-in is right. Worked by hand under UAX #9 with X10 level runs (sos/eos from the higher adjacent
level), 007 reads `!"i18n activity "<ar>، W3C` and 008 reads `<ar2> ,i18n activity" <ar1>"!`. These
are exactly `support/direction-unicode-bidi-016.png` and `-017.png`, the images the pages embed. The
reviewed needles were derived without X10 (the quote neutrals took the paragraph direction across the
embedding boundary), and the engine paints that stale order. Both official and WPT copies of 007/008
therefore **pass on renders that differ from their reference images** (dumped and compared by eye: the
test line and the reference line on the page are in different orders). The derivation fix
(per-level-run sos/eos for W7 and N1/N2) changes exactly these four entries and no other needle. It
sits as a patch in the shared notes folder, `j-b4-bidi-x10-needles.patch` (`git apply
--ignore-whitespace`, then run `gen_css21_pass_conditions.py`). Committing it alone turns 4 passing
cases into fails, which the 0-loss rule would revert. It should land with Bd's X10 engine change
(`unicode-bidi-002`, +2), which these needles block, or on its own if the user accepts 4 honest
losses. The user's ruling is needed.

**Still failing (engine; renders checked by eye, judges read them right).**

- `border-left-width-applies-to-010` (official + WPT): the empty `display: list-item` div paints its
  square but no marker. §12.5.1 puts no line-box condition on the marker box. Lane G (handed in batch
  3, still open).
- `border-spacing-083/084` (official + WPT): the table's `border-spacing: 7.5ex` resolves at 75px
  (ex = 0.5em) while the marker div's `7.5ex` in the same `font: 20px Ahem` is 120px (Ahem's ex is
  0.8em). Lane Tb.
- `border-spacing-095.html` (WPT): the `colspan="3"` cell with `width: 100px` and 20px spacing paints
  its green content 140px wide, not 100. Lane Tb.
- `border-spacing-applies-to-015` (official + WPT): the second `display: table-caption` (orange)
  paints nothing; only the blue caption shows. Lane Tb.
- `first-letter-punctuation-184` (official): only U+166D is green. That is correct under current
  Unicode, so it becomes an exclusion proposal, below.
- inline-svg (4 WPT): `-100-percent-in-body` paints no SVG; `-intrinsic-size-100-percent-1` draws the
  rect with the wrong aspect (red bands either side); `-margin-padding-border` ignores the `<svg>`'s
  CSS border/padding/margin (the red container border shows). Ruled 20 November: keep applicable,
  engine queue. No lane owns SVG, so the splitter keeps routing them here. See the proposals.

**Exclusion proposals (for the user's ruling; nothing written to `css21-applicability.json`).**

- **New: `css21-official/html4/first-letter-punctuation-184.htm` → defective, `superseded-in-profile`.**
  - Citation: CSS 2.1 §5.12.2 includes in `:first-letter` the punctuation Unicode classes Ps, Pe, Pi,
    Pf and Po. Unicode 12.0 recategorized U+166D CANADIAN SYLLABICS CHI SIGN from Po to So. WPT removed
    the twin for that reason in `680484ac6f` (2019-04-25, "Remove test for U+166D after update to
    Unicode 12").
  - Detail: the case asserts that U+166D, T, U+166D all take the first-letter style, which holds only
    under Unicode < 12. .NET 8 and Python 3.13 (Unicode 17) both give So; no current engine can pass.
  - Replacement: no maintained twin (WPT deleted it). `css21.5.12.2` is carried by the passing official
    siblings `first-letter-punctuation-183/185` (on `G-pass.txt`) and the WPT
    `first-letter-punctuation-*` family; relation `authored-equivalent`.
- **Still waiting (earlier batches):** `s-11-1-1b-002/003/004` (defective upstream references) and
  `font-matching-rule-009`.
- **inline-svg (4 WPT) — re-ask.** The 20 November ruling (keep applicable, engine queue) stands, but
  the cases have now survived batches 3 and 4 with no engine lane owning inline SVG sizing. Either
  assign them to a lane for batch 5 (V or P: replaced-element sizing, §10.3.2/§10.6.2), or rule them
  later-feature (the sizing rules they exercise come from SVG 1.1 §IntrinsicSizing, not CSS 2.1).
- The engine cases above (`border-left-width-applies-to-010`, `border-spacing-083/084/095`,
  `border-spacing-applies-to-015`) also survived two batches, but each is a real CSS 2.1 bug whose
  conforming render browsers produce. No defective/optional reading applies; recommend keep
  applicable, route to G/Tb.

**Case by case (24).** Pass now (10): `outline-style-applies-to-008` ×2, `direction-unicode-bidi-028`
×2, `text-align-applies-to-012/013/015` ×2. Fail (14): `border-left-width-applies-to-010` ×2 (G),
`border-spacing-083/084` ×4, `border-spacing-095`, `border-spacing-applies-to-015` ×2 (Tb),
`first-letter-punctuation-184` (proposal), inline-svg ×4 (proposal).

**Readings (HEAD `a107aac0`, net8.0).**
- Units: 888/888.
- Curated gates: css21 51 passed + 1 expected-fail; wpt 86 passed + 2 expected-fail.
- Lane list `J.txt`: 10/24 (5/10 official + 5/14 WPT, from 0/24).
- `J-pass.txt`: 324/324 (207 + 117).
- Canary: 963/963 (493 + 470).
- `J-route.txt`: 57/57 still manual-pending, no new fail.
- Every case of each changed kind:
  - border-ring 96/96; the only flips are the two outline-008 copies;
  - painted-order 56/56; the only flips are the two 028 copies;
  - align-right 35/35; the only flips are 012/013/015 in both corpora.
- Cross-lane: every file changed (`VisualChecks.cs`, `Css21CoverageTests.cs`,
  `gen_css21_bidi_expectations.py`, the two pass-condition JSON files) is J-owned or J's tests. No other
  lane's pass list applies; the per-kind sweeps cover every case those judges read.
- Edits outside owned files: none.


### Batch 5, wave 2 (2 December)

Base `aee34c3c` (`main` after wave 1). Queue `J.txt`: 43 failing (23 official, 20 WPT), plus the wave-1
hand-ins `first-letter-selector-014` and `inlines-011/012` (both corpora): 49 cases. Every render was
dumped (`--dump-renders`) and read by eye against its sentence before any judge change.

**Commits.**

- `580006c0` **read-only timer probe** (outside owned files, its own commit): `JsWindow.NextOneShotTimerMs`
  / `JsEngine.NextOneShotTimerMs` report how soon the earliest pending `setTimeout` is due. Unit
  `EventLoopTests.NextOneShotTimerMs_ReadsThePendingTimeoutOnly`.
- `dadb11c0` **load-time timeouts run before the snapshot** (`WptVisualPage.SettleLoadTimers`). A person
  reads a self-describing page after its load-time script has run; `background-root-101/102/103` switch the
  root from red to green in `<body onload="setTimeout(test, 5)">`, and the two frames after load take no
  wall-clock time. The harness now pumps while a one-shot timer is due within 50 ms (bounded by 200 ms).
  Intervals (`background-position-201`, "animated") and later timeouts are untouched. All 29 timer pages in
  both corpora keep their verdicts; the official `background-root-101/102/103` pass through their twin reftests.
- `25de8b8e` **judges read the batch-5 hand-ins** (`VisualChecks.cs`):
  - `image-tiled` grid variants (§14.2.1): a box two tiles wide (`background-013/023`: 196px for the 98px
    cat) or two rows tall (`-028`: 198px for the 99px cat) holds too few periods for the profile read. The
    new `TileLattice` read matches the case's own `support/cat.png`: the named corner tile is whole, and every
    lattice position matches the image wherever the box shows it. A single unrepeated tile fails.
  - `cell-border` with `edge: top` (§17.6.2): the column's blue top border is the top edge of the column's
    first cell only; the read was every middle cell's whole ring. `collapsing-table-borders-008/010`.
  - `align-center` on a table page (§9.2.1, §17.5): the filler subject was the table, whose ink includes
    the cell's blue border, measured against the body ("gaps 2px and 656px"). The box the sentence names is
    the bordered cell; the glyph ink is read inside its content box, as `align-right` does.
    `column-horizontal-alignment-003/005`.
  - `look-same` (§10.8.1): `first-letter-selector-014`'s 32px top-aligned first letter in a 64px line box
    sits below the rest of the line, so each line is two bands. An even band count above 2 compares its two
    halves as composite pictures; unequal halves or an odd count still fail.
  - `cats-on-bar` (§10.8.1): `inlines-011/012`'s bar is the strut's descent under an opaque image, 3-4px
    (measured 98x3 and 98x4). A bar is now 3px+ tall and wider than tall (`inlines-001`'s 98x16 image border
    still reads), and the cat's strokes must reach the 4 rows directly above it.
  - `text-color` anchor `above`: the element whose whole text is the filler.
- `696c5be9` **routes**:
  - `background-046/049/067/072/079/084` (official + WPT): the generator's template scrolled
    `bottom-right`, which removes the left tile column the sentence names ("scrolled down … the cat in the
    left bottom corner"). It now scrolls `{"to": "bottom"}`; only these 12 entries change. This is a
    `SCROLL_TEMPLATES` line, apart from the bidi needle code, so lane Bd's `direction-unicode-bidi-007/008`
    needle commit rebases cleanly.
  - official `pseudo-007`: the reviewed ledger entry sets a new `twinDefect` reason (the generator passes it
    through; `SelfTestOracle` then skips the twin) and the stated check `text-color green, anchor above`. The
    WPT twin links `universal-selector-002-ref.xht`, the blue-border reference of another test. The render
    shows green "Filler Text" (§4.1.3 / §5.11.1, `div:fiRsT-cHiLd`).

**Not judge misreads (handed in).**
- `at-charset-034` (official + WPT) → S: both renders paint "Filler Text" black. The page's own
  `div { color: green }` after the `@import` of the FE FF-prefixed sheet is lost. The batch-4 note "the
  diagnostic is green" read only the red scan.
- `character-representation-001` (official + WPT) → T: both U+611B runs paint with `face=Arial`, which has
  no CJK glyph, so the page shows two .notdef boxes; SimSun, MS Gothic and Malgun Gothic are installed. No
  judge can tell that render from a wrong character, so the case stays failing. Once real glyphs paint, the
  `lines-same` read will need a side-by-side glyph read (the two adjacent glyphs make one column band).
- Observation, no hand-in: in `column-horizontal-alignment-003/005` the cell text paints at the top of the
  120px cell. The sentence states only horizontal centring, so the judge does not read it.

**Exclusion proposals (for the user's ruling; nothing written to `css21-applicability.json`).**

- **`css21-official/html4/border-width-011.htm`, `border-width-012.htm`, `outline-width-096.htm` →
  defective, `superseded-in-profile`.**
  - Citation: the 2011 REC's §8.5.1 and §18.4 make the computed `border-width`/`outline-width` 0 when the
    style is `none`/`hidden`. That rule was withdrawn: the CSS2 errata (`REC-CSS2-20110607-errata.html#s.6.2.1`)
    and CSSWG issues w3c/csswg-drafts#2768 and #11494 make the computed width the specified absolute length,
    so an inheriting child with a visible style gets the full width. The maintained WPT copies
    (`css/CSS2/borders/border-width-011/012.xht`, `css/CSS2/ui/outline-width-096.xht`) were revised to cite
    the errata and the issues, and their references draw the 2em/50px border and the 20px outline.
  - Detail: the official copies paint that border/outline red and assert "no red", so they need the
    withdrawn rule; the WPT copies need the current one. No render satisfies both, and the WPT copies pass
    now (on `V-pass.txt`).
  - Replacement: the three WPT copies, relation `maintained-twin` (same stems, same structure, errata
    expectation).
- **`css/CSS2/selectors/pseudo-007.xht` (WPT) → defective, reference defect.**
  - Citation: §5.11.1 / §4.1.3. The test sets `div:fiRsT-cHiLd { color: green }` and states "the Filler
    Text above is green", but links `universal-selector-002-ref.xht`, a page with 10px blue borders round the
    viewport and the text. No conforming render matches that reference.
  - Replacement: `css21-official/html4/pseudo-007.htm` (same document, judged by its stated check, passing
    now); relation `authored-equivalent`.
- **`css21-official/html4/first-letter-punctuation-184.htm` → defective, `superseded-in-profile`** (from
  batch 4, unchanged): U+166D moved from Po to So in Unicode 12.0; WPT removed the twin (`680484ac6f`).
  Replacement: the passing `first-letter-punctuation-183/185` and the WPT `first-letter-punctuation-*` family.
- **Relayed from lane F:** `floats-wrap-bfc-with-margin-006/007.tentative` (WPT, on `F.txt`) conflict with the
  non-tentative `-001` for the same shape. F proposes holding them as non-interoperable tentative cases
  (see "Handed in").
- **Still waiting:** the four `inline-svg-*` WPT cases (left as they are), `s-11-1-1b-002/003/004`,
  `font-matching-rule-009`.

**Case by case (49).** Pass now (33): `background-013/023/028` ×2, `background-046/049/067/072/079/084` ×2,
`background-root-101/102/103` (official), `collapsing-table-borders-008/010` ×2,
`column-horizontal-alignment-003/005` ×2, `first-letter-selector-014` ×2, `inlines-011/012` ×2,
`pseudo-007` (official). Fail (16): `at-charset-034` ×2 (S), `character-representation-001` ×2 (T),
`border-width-011/012` and `outline-width-096` (official; proposal), `first-letter-punctuation-184`
(official; proposal), `pseudo-007` (WPT; proposal), inline-svg ×4 (waiting on the user's ruling).
`J.txt` alone: 43 → 13 failing (30 of its 43 pass: 16/23 official, 14/20 WPT).

**Readings (HEAD `696c5be9`, net8.0).**
- Units: 936/936 (7 new tests).
- Curated gates: css21 51 passed + 1 expected-fail; wpt 86 passed + 2 expected-fail.
- Lane list + hand-ins: 33/49 (17/26 official + 16/23 WPT), from 0/49.
- Every lane's pass list, the canary and every route list in one run (17,407 cases; the judge and the
  snapshot settle can reach any case): Bd 299/299, F 3608/3608, G 1857/1857, J 340/340, P 1282/1282,
  S 1214/1214, T 2029/2029, Tb 1847/1847, V 3782/3782, canary 963/963. All 1,149 route cases
  (J-route 57 included) stay manual-pending/unsupported: no new fail.
- Every case of the changed check kinds (926: image-tiled, cell-border, align-center, look-same,
  cats-on-bar, text-color): 21 new passes, all on the list above; 0 losses.
- The 29 timer pages (both corpora) keep their verdicts.
- Losses: 0.


### Batch 6, wave 1 (3 December)

Base `67ef22a8` (the batch-6 setup on `main`). Queue `J.txt`: 51 failing (23 official, 28 WPT), 0/51 passing at
the base. Every render was dumped (`--dump-renders`) and read by eye against its sentence before any judge
change; each changed judge got a unit test with a passing and a failing render.

**Commit: judges read the batch-6 hand-ins** (`VisualChecks.cs`, `gen_css21_pass_conditions.py`, the
regenerated `css21-pass-conditions.json`, tests in `Css21CoverageTests.cs`):

- `look-same`, new variant `columns` (§8.3.1): "the following two **columns** should look the same" puts the
  test and control cells side by side, each a stack of touching aqua/fuchsia/purple bands, so the row
  splitter saw one band. The generator now marks the "two columns" sentences (`variant: columns`; exactly 10
  entries change: `margin-collapse-145..148` ×2 and `c411-vt-mrgn-000` ×2, the latter on `F-route.txt`). The
  judge splits on a horizontal gap; exactly two columns must result and they compare pixel-wise. Unit
  `VisualChecks_LookSameColumnsCompareSideBySideColumns`.
- `lines-spaced` (§8.4): when neither colour has a vertical line, it reads horizontal lines (border-top /
  border-bottom strips) and the space across them; both colours must share the orientation.
  `padding-top-applies-to-008/010`, `padding-bottom-applies-to-008` (both corpora). Unit
  `VisualChecks_LinesSpacedReadsHorizontalLines`.
- `bars-match` (§8.3.1, §9.5.2): "the coloured bars on the left … the coloured boxes in the black box". The
  bars are the thin shapes left of the black box (the largest shape); a thin shape inside it belongs to a
  box. A box is wider than 14px as before, or a narrower strip at least as wide as the bar, inside the box and
  level with it (top and height within 2px). The silver box of `margin-collapse-clear-000/004/006/010` is the
  parent's 10px `padding-right` strip beside the orange child. Unit
  `VisualChecks_BarsMatchAcceptsANarrowLevelStripInTheBox` (a strip 50px off its bar still fails).
- `bar-grid` (§17.6.1): touching 1px gray cell borders inside the table's gray border make one lattice; when
  the shapes are the bar plus one lattice, the lattice's direct children are the grid's boxes, read only if
  exactly rows×cols of them sit inside it. `basic-css-table-001` (both corpora). Unit
  `VisualChecks_BarGridReadsTheCellsOfOneBorderLattice` (eight holes fail).
- `justify` (§16.2, §9.4.2): the lines are now the paint log's baselines inside the justified block's content
  box, and each line's extent is all the ink in its slot (a quarter pitch below the previous baseline to a
  quarter pitch below its own). The component read lost every glyph whose antialiased 1px strokes split into
  thin pieces (`T`, and the `x`/`.` touching the right edge in -008), split Hebrew lines in two (-009) and
  made Arabic dots bands of their own (-010). The read also requires the justified lines to reach the content
  box's edges (the sentence: "line up with the box edges"), so centred lines of equal width fail. Read by
  eye: all lines run 631..791 and the last line sits on the rtl start edge. `text-align-bidi-008/009/010`
  (both corpora). Unit `VisualChecks_JustifyReadsEachPaintedLineInTheBox` (justify ltr/rtl pass; left and
  centred fail). The component read stays as the fallback when no paint log reaches the judge.

**Exclusion proposals (for the user's ruling; nothing written to `css21-applicability.json`).**

- **`css/CSS2/margin-padding-clear/margin-bottom-applies-to-012/013/014/015.xht` (WPT) → defective, reference
  defect.**
  - Citation: §8.3 ("margin-bottom … applies to all elements except elements with table display types other
    than table-caption, table and inline-table"). The tests put a 10px orange bottom border on a 200px
    `inline-block` (012), `table` (013), `inline-table` (014) and `table-caption` (015) with `margin-bottom:
    50px` inside a wrapper with a blue bottom border.
  - Detail: all four link `margin-bottom-applies-to-009-ref.xht`, which draws a FULL-WIDTH orange 10px bar
    right under the paragraph and the blue bar 50px below it. A conforming render has a 200px orange line at
    the bottom of a 200px box. Lite (dumped): orange x 8..208 at y 250..260, blue x 8..792 at y 310..320,
    50px apart in all four, which is the stated condition. No conforming render matches that reference.
  - Official copies `css21-official/html4/margin-bottom-applies-to-012..015.htm` are judged through these
    twins, so they fail too. Their stated sentence ("space between the blue and orange lines") reads with
    `lines-spaced`, which now reads horizontal lines. Proposal for them: a reviewed `twinDefect` entry (as
    for official `pseudo-007` in batch 5), so the stated check decides. Not applied: it waits on this ruling.
  - Replacement for the WPT copies: the official copies, judged by their stated check; relation
    `authored-equivalent`.
- **`css/CSS2/floats/table-sizing-with-adjacent-floats.html` (WPT) → defective, `browser-behaviour
  reference`** (from Tb, render confirmed here).
  - Citation: §17.5.2.2 (auto table layout: a cell whose specified `width` W exceeds its minimum content width
    has minimum width W) and §9.5 (a table's border box must not overlap the floats' margin boxes; it moves
    below them when it does not fit).
  - Detail: the only cell is `width: 100px`; the floats leave a 50px gap in a 250px container. The reference
    shrinks the table to 50px beside the floats, which needs a column narrower than its specified width.
    Lite places the 100x100 table below both floats; the sentence ("blue and green boxes do not overlap")
    holds. Browsers produce the reference.
  - Replacement: none in the suite for this float/table interaction; the §17.5.2.2 minimum-width rule is
    carried by the passing table-sizing cases on `Tb-pass.txt`. Alternative ruling: keep it applicable and
    route it to Tb as browser-compat work.
- **`css/CSS2/tables/table-anonymous-objects-211.xht` (WPT) vs `table-cell-002` (official + WPT, passing)**
  (from Tb): mutually exclusive for `<img>` with a table-internal `display` (211 needs the image inline in an
  anonymous cell, CSS Display 3 §2.4; table-cell-002 needs it to be a 15px cell, CSS 2.1 §17.2). wpt.fyi
  (1 December 2026): 211 passes only in Firefox 161. Proposal: 211 → optional/`later-level` (the rule it
  tests is CSS Display 3's, not CSS 2.1's); table-cell-002 stays. Replacement: none needed for CSS 2.1.
- **`css/CSS2/floats/floats-wrap-bfc-with-margin-006/007.tentative.html` (WPT)** (relayed from F, render
  confirmed here: the first BFC wraps below the float, red shows): `.tentative` cases that assert the
  opposite of the non-tentative `floats-wrap-bfc-with-margin-001` (the css21 gate's expected-fail) for the
  same shape. Proposal: hold them as non-interoperable tentative cases, outside the CSS 2.1 target, unless
  the user rules for them over `-001`.
- **Still waiting (unchanged, left as they are):** `border-width-011/012`, `outline-width-096`,
  `first-letter-punctuation-184`, WPT `pseudo-007` (batch-5 proposals); the four `inline-svg-*` cases;
  `s-11-1-1b-002/003/004`; `font-matching-rule-009`.

**Hand-ins to other lanes:** none. No engine bug was found; every newly passing render was read by eye.

**Case by case (51).** Pass now (30): `margin-collapse-145/146/147/148` ×2,
`margin-collapse-clear-000/004/006/010` ×2, `padding-top-applies-to-008/010` ×2,
`padding-bottom-applies-to-008` ×2, `basic-css-table-001` ×2, `text-align-bidi-008/009/010` ×2.
Fail (21), all waiting on a ruling: `margin-bottom-applies-to-012..015` ×2, `table-sizing-with-adjacent-floats`,
`table-anonymous-objects-211`, `floats-wrap-bfc-with-margin-006/007.tentative` (the new proposals above);
`border-width-011/012`, `outline-width-096`, `first-letter-punctuation-184`, `pseudo-007` (WPT), inline-svg ×4
(earlier proposals). `J.txt`: 0/51 → 30/51 (15/23 official + 15/28 WPT).

**Readings (net8.0).**
- Units: 957/957 (5 new tests).
- Curated gates: css21 51 passed + 1 expected-fail; wpt 86 passed + 2 expected-fail.
- Lane list `J.txt`: 30/51 (15/23 official + 15/28 WPT), from 0/51.
- Every lane's pass list, the canary and every route list in one run (17,479 cases; a judge change can reach
  any case): Bd 305/305, F 3610/3610, G 1862/1862, J 370/370, P 1288/1288, S 1216/1216, T 2037/2037,
  Tb 1860/1860, V 3782/3782, canary 963/963. All 1,149 route cases (J-route 57 included) stay
  manual-pending/unsupported: no new fail.
- Every case of the changed check kinds (214: look-same, lines-spaced, bars-match, bar-grid, justify):
  30 new passes, all on `J.txt` and listed above; 0 losses. The other non-passing cases of those kinds were
  already failing on other lanes' lists (P `margin-collapse-clear-001/002/003/007/008/009`, Bd
  `bidi-border-collapse-001..004`, Tb `margin-right-applies-to-015`, G `content-counters-018`) or stay
  unsupported (`c411-vt-mrgn-000` ×2, `content-counter-001`).
- Cross-lane: every file changed (`VisualChecks.cs`, `gen_css21_pass_conditions.py`,
  `css21-pass-conditions.json`, `Css21CoverageTests.cs`) is J-owned or J's tests; all pass lists ran anyway.
- Edits outside owned files: none.
- Losses: 0.
