# Lane S: selectors, cascade and syntax (batch 3)

Merges 6.K ([6K-cascade.md](6K-cascade.md)). Branch `css21/b3-s`, worktree `C:\Repos\Lite\.claude\worktrees\b3-s`.
Case list `Lite.Conformance/artifacts/lanes/S.txt` (pass list `S-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Parser.Cascade.cs
- Lite/Layout/StyleResolver.cs
- Lite/Layout/PropertyTable.cs
- Lite.AngleSharp.Css/**: a new fork patch takes the next number in its README and comes with a
  regression test that fails on the pristine source

## Opens with (parked findings)

- Clusters: `syntax` (11), `cascade` (14), `selectors` (6), `html-attribute` (4).
- `html-precedence-003`: a presentational `<font color=green>` paints red, because the attribute loses
  (6M).
- `computed-float-position-absolute`: `getComputedStyle(...).float` is undefined (6B; routed here).
- `table-visual-layout-012`: a later, lower-specificity `background` shorthand beats a more specific
  `background-color`. The cause is AngleSharp's shorthand expansion order (6E).
- `first-letter-selector-011..014`: a selector list that mixes a pseudo-element part with a normal part
  is lifted whole, so the normal part never reaches the cascade (6F).
- `before-after-001`: `div:before:after` is invalid and must generate nothing (6F).
- Dynamic generated content (6F; coordinate with lane G):
  - the string form `setTimeout('run()', 0)` throws;
  - an inserted element, or a class change, needs its own generated box.
- The `data:` URL `;` split in the raw-background rescue (with lane V).

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

## Edits outside owned files

- `Lite/Parser.cs`: `ApplyPresentationalHints` now consults
  `Parser.PresentationalHintIsOverridden` (owned `Parser.Cascade.cs`) instead of the element's
  computed style, and reads the hint-overriding rules from `node.OwningDocument?.StyleRules`
  (the same pair `StyleResolver.Apply` reads). Shared with the HTML5 track; **the HTML5 gate
  was not rerun** (lane rules).
- `Lite/Scripting/Dom/JsComputedStyle.cs` (commit 2): the CSSOM computed-style wrapper — no
  batch-3 lane owns it. Adds the `float`/`cssFloat`/`clear` IDL attributes, the §9.7
  float→none used-value rule, and an initial-`none` fallback for elements that never cascaded.

## Progress

### Batch 3, commit 1 - presentational hints cascade as author rules of specificity zero (§6.4.4)

- **Spec:** CSS 2.1 §6.4.4: for the cascade, a presentational hint counts as an author rule of
  specificity 0 placed at the start of the author sheet. So it loses only to an author
  declaration of the property that matches the element (a rule or the style attribute) and to a
  user `!important` declaration; UA declarations, user normal declarations and every INHERITED
  value lose to it.
- **Root cause:** `ApplyPresentationalHints` consulted the element's COMPUTED style and
  suppressed the hint whenever it was non-empty/non-`auto`. The computed value includes
  inheritance and every origin, so `<font color="green">` inside `div { color: red }` (the
  `div` rule does not even match the font element) stayed red, and the user sheet's
  `* { color: red }` (user normal < author normal) beat the hint too
  (html-precedence-003).
- **Fix:** `Parser.PresentationalHintIsOverridden(element, property, rules)` walks the element's
  own document's rule snapshot (`node.OwningDocument?.StyleRules` dynamically, the ambient
  `CssRules` mid-parse — the same pair `StyleResolver.Apply` reads): an author or user
  `!important` declaration of the property that matches the element (through the style
  attribute, a direct property, or a shorthand that expands to it) overrides the hint. The
  unit test caught a first cut reading the ambient `Parser.Current.CssRules`, which during a
  JS-triggered `RefreshPresentationalHints` is another page's state and wrongly suppressed the
  re-applied hint (DocumentColor_BodyAttributeChangeRepaints) — hence the explicit rules
  parameter.
- **Moved (2):** `css21-official/html4/html-precedence-003.htm` and
  `css/CSS2/cascade/html-precedence-003.xht` now reach their reviewed MANUALPENDING status
  (the fail-closed selftest route no longer sees the red paint; the userstyle prerequisite
  itself stays manual, as reviewed). The official twin additionally still misses its
  `html4/support/html-precedence-003.css` vendor file — that part stays with 6.X.
- **Still fails, honestly:** the other 70 queue cases are untouched by this commit.
- **Checks:**
  - Build: succeeded.
  - Units: 792 passed, 0 failed, including the new
    `CascadeTests.PresentationalHint_OriginPrecedence` (hint beats inherited author value and
    user normal; loses to an author declaration and to user `!important`; the user sheet's
    `font { text-decoration: underline }` still applies).
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Lane S: 30/31 official and 40/41 WPT still fail; the queue's other html-precedence twin
    (`css/CSS2/cascade/html-precedence-003.xht`) joins the official one at MANUALPENDING —
    the run reported 0 passing candidates because both cases left the failing pool.
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).
  - Cross-lane pass lists (the hint pass reaches every hint-carrying page):
    `Tb-pass.txt` 1,788/1,788, `F-pass.txt` 3,562/3,562, `V-pass.txt` 3,769/3,769
    (2,294 official + 1,475 WPT). No losses.

### Batch 3, commit 2 - `getComputedStyle().float`/`.clear` resolve and report `none` out of flow (§9.7)

- **Spec:** CSS 2.1 §9.7: when `position` is `absolute` or `fixed`, the used value of `float`
  is `none`; the CSSOM reports used values, so an out-of-flow element reads `none`. float and
  clear are non-inherited with initial value `none` (property definitions, §9.5.1/§9.5.2).
- **Root cause:** `JsComputedStyle` exposed no `float`/`cssFloat`/`clear` IDL attributes, so
  `getComputedStyle(el)['float']` was `undefined` (`'float' in gCS` false) and the two WPT
  cases failed their first assertions. A dynamically created element that never cascaded also
  carries no `float` entry, which read as `""`.
- **Fix:** the accessors resolve through the node's cascade; an absolute/fixed `position`
  resolves float to `none`; an empty resolution falls back to the initial value `none`.
- **Moved (2):** `css/CSS2/floats/computed-float-position-absolute.html` (1 subtest),
  `css/CSS2/floats/inheritance.html` (4 subtests).
- **Edits outside owned files:** `Lite/Scripting/Dom/JsComputedStyle.cs` (no batch-3 lane owns
  it; named for the integrator).
- **Checks:**
  - Build: succeeded.
  - Units: 793 passed, 0 failed, including the new
    `DynamicStyleTests.ComputedFloat_ReportsNoneOutOfFlowAndResolvesInFlow`.
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Spot check of the two moved cases: both PASS (1/1 and 4/4 subtests); the rest of lane S is
    unchanged by this commit.
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).

### Batch 3, commit 3 - a raw-`background` expansion cascades per longhand at its rule's position (§14.2 / §6.4.1)

- **Spec:** CSS 2.1 §14.2.1: the `background` shorthand resets every longhand it does not
  name; §6.4.1/§6.4.3: declarations compete by origin, `!important`, specificity and source
  order — the winner per LONGHAND is the declaration at the highest cascade position that
  mentions it.
- **Root cause (not the fork — probed first):** AngleSharp's computed cascade is correct
  (`#cell { background-color: blue }` over `td { background: orange }` computes blue), but
  the engine's own two `background` paths — the raw rescue for shorthands AngleSharp dropped
  and `ParseCssTextForFlexProps`' declared-text expansion — wrote `background-color` into
  `StyleOverrides` in DOCUMENT ORDER, so the lower-specificity `td` rule's expansion stomped
  the higher-specificity `#cell` longhand (the painter and `getComputedStyle` read
  `StyleOverrides` first: `table-visual-layout-012` painted orange).
- **Fix (owned `Parser.Cascade.cs`):** both paths now record the raw value with their rule's
  `CascadeEntry` (style, specificity, source order, origin) and a post-pass
  (`ApplyRescuedBackgrounds`) applies them in cascade order, skipping every longhand a
  higher-ranked matching rule or the style attribute already declares
  (`IsShadowed`, shared with the :link/dynamic post-pass). The writes keep `StoreProp`'s
  retractability contract (`CascadeAppliedProps`), which a first cut missed and
  `BackgroundRestyleTests.RestyledBackgroundShorthand_RetractsItsParseTimeLonghands` caught.
- **Fork patch: none** — the suspected shorthand expansion order in AngleSharp
  (`ComputeExplicitStyle`/`CssStyleDeclaration`) turned out correct; no patch 014.
- **Moved (2, lane Tb's list):** `css21-official/html4/table-visual-layout-012.htm`,
  `css/CSS2/tables/table-visual-layout-012.xht` (hand-in line added to Tb-tables.md).
- **Checks:**
  - Build: succeeded.
  - Units: 794 passed, 0 failed, including the new
    `CascadeTests.ShorthandExpansion_CascadesPerLonghand` (specificity, equal-specificity
    source order, and `!important` beats a higher-specificity normal longhand); the existing
    `BackgroundRestyleTests` hold.
  - Curated gates: `css21` 51/0/1 xfail, `wpt` 86/0/2 xfail.
  - Spot checks: both `table-visual-layout-012` copies PASS;
    `css/CSS2/backgrounds/background-reset-001.xht` (the rescue guard's own case) still passes.
  - Lane S: unchanged by this commit (30 official + 40 WPT still fail).
  - `S-pass.txt`: 1,187/1,187 (617 official, 570 WPT). Canary: 963/963 (497 official,
    466 WPT).
  - Cross-lane pass lists (backgrounds reach every page): `V-pass.txt` 3,769/3,769
    (2,294 official + 1,475 WPT), `Tb-pass.txt` 1,788/1,788 (841 official + 947 WPT).
    No losses.
