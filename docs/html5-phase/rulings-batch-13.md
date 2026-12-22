# S1 batch 13 rulings — S7 patch requests 1+2: UA sheet + presentational hints (`Lite/Parser.cs`)

Agent **S1 (Parser & fork)**. Branch `vibe/you-are-s1-parser-fork`, base `df9665e0` (batch 12
landed). Written **before** any code change, per truth rule §4.6. Before-measurement:
`Lite.Conformance/artifacts/s1-b13-before.json` on this tree — **1/32 pass, 31 fail** across the
S7 §4.3 target list (`s1-b13.terms`, 20 start-anchored terms), reproducing S7's banked
`s7-run-final.json` failures path-for-path.

Scope: S7's patch requests 1 (UA sheet additions) and 2 (`ApplyPresentationalHints` additions),
`docs/html5-phase/rulings-batch-7.md` §6 on `vibe/you-are-s7-layout-rendering`. S2's fork patch
request (TAGNAME_CASE) is queued as batch 14, not taken here.

## 1. Rulings per family (before-state → judgement)

| Family (paths) | Before | Ruling | Clause / mechanism |
|---|---|---|---|
| `flow-content-0/figure.html` (reftest) | fail | **target / engine** | REC §14.3.3: `figure` needs `margin: 1em 40px`; UA sheet gives `display: block` only (S7 examined). Ref confirms `body > div { margin: 1em 40px; }`. |
| `flow-content-0/div-align.html` (reftest) | fail | **target / engine** | REC §14.3 align hints: `align=center/left/right` on div/p/h1–h6 sets `text-align` **and** centres/aligns block descendants via auto margins (ref: `.center .test { margin: 0 auto; }`). Only `text-align` is mapped today. Descendant-margin semantics need either UA-sheet descendant rules or a post-parse hint pass — see §3. |
| list `type` hints — `li/ol/ul-type-supported(.xhtml)` ×6, `list-style-position-quirks-mode.html` (reftests), `lists-presentational-hints-ascii-case-insensitive.html` (testharness) | fail (8) | **target / engine** | REC §14.3.8: `type`→`list-style-type` absent entirely. ol/li: `1`→decimal, `a`→lower-alpha, `A`→upper-alpha, `i`→lower-roman, `I`→upper-roman (case-significant). ul/li: `disc`/`circle`/`square` matched **ASCII case-insensitively** — the test pins that `DiSc`→disc but `diſc` (U+017F)→invalid→inherits circle, so matching must lowercase both sides ordinally, NOT `OrdinalIgnoreCase`/`ToUpperInvariant` (both fold ſ→s). |
| hr family — `the-hr-element-0/{align,color,size,size-with-color-or-noshade,width}.html` (reftests), `hr.html`, `setting-overflow-visible.html` (testharness) | fail (7) | **target / engine**, one subtest **post-target** | REC §14.3.12 UA rule: `hr { color: gray; border-style: inset; border-width: 1px; margin: 0.5em auto; }` (verified against REC-html5-20141028; current sheet has only `border-top-width: 1px; border-top-color: gray; margin-top/bottom: 0.5em`). Hints: `color`/`noshade`/`size`/`align`. `hr.html` compares 18 computed properties against a ref div: `color` subtest **target** (REC includes `color: gray`); `overflow` subtest **post-target** — the 2014 REC hr rule has **no** `overflow` property (living-standard addition; recorded, not implemented, per no-silent-absorption). `setting-overflow-visible` control subtest (offsetLeft 50 vs 0) is the `margin: 0.5em auto` centering — target. |
| tables hints — `table-border-1`, `table-bordercolor-001`, `table-width`, `table-width-s` (reftests) | fail (4) | **target / engine** | REC §14.3.9: `border`/`bordercolor` hints absent (`width` hint exists; `table-width-s` needs its parsing checked during implementation). Paint-dependent reftests — flipping may need S7 paint cooperation; measured honestly in §4. |
| table direction — `table-direction`, `table-row-direction`, `table-row-group-direction` (reftests) | fail (3) | **target / engine** | REC §14.3.5: `dir=ltr/rtl`→`direction` unmapped (only `dir=auto` handled today). Ref renders with explicit `direction` CSS. |
| `the-br-element/br-clear-presentational-hints.html` (reftest) | fail | **target / engine** | REC §14.3.4: `br clear`→`clear` hint absent (`left`/`right`/`all`→`both`). |
| `hidden-elements.html` (testharness, 20 subtests; 11 fail before) | fail | **mixed**: hidden-list half + `div[hidden]` = **target / engine**; `source`/`track`-not-hidden + `embed[hidden]` halves = **post-target** | REC §14.3.1 (verified against REC-html5-20141028) lists `area, base, basefont, datalist, head, link, meta, noembed, noframes, param, rp, script, source, style, template, track, title` as `display: none` **plus** `[hidden] { display: none; }`. The 8 names already in the UA sheet pass today (proving `JsComputedStyle` reads the UA sheet for dynamic elements); the 7 missing (area, basefont, noembed, noframes, param, rp, template — source/track ruled below) are target. The test's `source`/`track` **should-not-be-hidden** subtests assert living-standard behaviour that **contradicts the 2014 REC** (which lists them display:none) → post-target with citation; implementing the REC list keeps them red, correctly. The `embed[hidden='']`/`embed[hidden=until-found]` subtests (inline 0x0, contentVisibility) are living-standard hidden= semantics → post-target. |
| `sections-and-headings/headings-styles.html` (testharness, 560/561) | fail (1 subtest, harness status 2) | **target / engine** (REC §14.3.7 sectioning-root heading margins) + **harness** residue on the one status-2 subtest | UA sheet has flat h1–h6 rules only; REC §14.3.7 reduces heading margins/font-size inside `article/aside/nav/section` nesting. The single failing subtest reports no assertion (harness status 2) — identified during implementation; the sectioning rules are target regardless. |
| replaced elements — `img_border_percent.xhtml`, `input-align-right-1/2.html` (reftests) | fail (3) | **target / engine** | REC §14.4: `align`/`border` hints on replaced elements absent (`img[align=left]`→float etc., `border`→border-width). Paint-dependent. |
| `tables/table-row-height.html` (reftest) | fail | **target / engine**, not root-caused | S7 marked family-level. `height` hint on TR exists; the row-height rules need examination during implementation — ruled target pending root-cause, recorded honestly if it survives this batch. |
| fieldset border/padding (S7 patch request 1 item; §4.5 joint family, 17 paths) | — | **target / engine, joint with S7 paint** | REC §14.3.13 `fieldset` border/padding absent from the UA sheet (margins only). Landed **only if** the before/after measurement over the whole fieldset family shows zero regressions on the currently-passing fieldset reftests; otherwise deferred to the joint S1+S7 batch with the reason recorded. |

## 2. What this batch implements (and what it defers)

**Implemented (Parser.cs only):**
1. UA sheet: `figure` margin (longhand — the sheet's convention); hidden list completed per the
   2014 REC §14.3.1 (area, basefont, noembed, noframes, param, rp, source, template, track) +
   `[hidden] { display: none; }`; hr rule replaced with the REC §14.3.12 rule in longhand
   (`color: gray`, inset borders 1px all sides, `margin: 0.5em auto` longhand).
2. `ApplyPresentationalHints`: list `type`→`list-style-type` (ol/li case-significant single
   chars; ul/li keywords lowercased-ordinally both sides; li follows its parent list via
   `TagOf` — the fork's `IElement.TagName` answers lowercase, S2's TAGNAME_CASE patch);
   `dir=ltr/rtl`→`direction` (keeping `dir=auto`); `br clear`→`clear` (`all`→`both`); hr
   `color`/`noshade`/`size`/`align` hints per the REC §14.3.12 text (size÷2 border widths with
   color/noshade, border-bottom-width 0 for size=1, height (size−2)px otherwise); table
   `bordercolor`→border-*-color and `border`→border widths (present-unparsable → 1px, 0 → none);
   replaced-element `border`→border widths and `align`→float/vertical-align per REC §14.4.
3. **Root-cause fix in `Hint()`** (found via the pins): the guard `!node.StyleOverrides.ContainsKey(property)`
   let UA-sheet values block their own presentational hints. `ExtractMatchedCssProperties`
   (Parser.Cascade.cs, runs earlier in Traverse at Parser.cs:1760) stamps matched rule values —
   **UA sheet included** — into `StyleOverrides` for the `s_extraProps` properties
   (list-style-type, border-*-style, float, clear…), so `ol { list-style-type: decimal }` and
   the new hr inset rule occupied the channel before any hint ran and the ContainsKey guard
   skipped the hint. The guard is now the author-declaration check alone
   (`PresentationalHintIsOverridden` — inline style + matching author/user-!important rules,
   UA origin skipped), which is exactly the §6.4.4 contract the comment already stated.
   Audit of existing hints: only `float` overlapped s_extraProps and the UA sheet declares no
   float, so no existing hint changes behavior; author declarations still block via
   `PresentationalHintIsOverridden` (selector matching verified in its body).

**Deferred with mechanisms (recorded, not silently dropped):**
- **ſ-keyword inheritance ordering**: with an invalid (non-ASCII) type the li must inherit the
  ul's *hinted* value; children traverse before the parent's hints run, and
  `InheritOverrideChannelIntoSubtree` skips children whose channel already holds the pre-hint
  UA stamp — so the li keeps `disc` instead of `circle`. Needs an ordering change in
  Parser.cs:2274 / StyleResolver.cs (S7 custody) — queued.
- **getComputedStyle exposure of override-channel values**: `JsComputedStyle.getPropertyValue`
  reads the cascaded `Style` with `TryResolveStyle` special cases only for position/float/clear;
  hint values in the override channel are invisible to computed-style reads for other
  properties. This is S7 §4.4's computed-style exposure item — **S2 custody** (JsComputedStyle.cs),
  patch request noted for the integrator.
- **div-align descendant auto-margins** and **table cell borders from the table's border
  attribute**: ancestor-attribute → descendant-style hints; the per-element hint architecture
  needs either UA-sheet descendant rules (selector-engine capability + case-insensitive
  attribute matching to verify) or a post-parse pass — examined, not landable cleanly this batch.
- **Sectioning-root heading rules (REC §14.3.7)**: not landed — `headings-styles.html` fails
  exactly 1/561 subtests with harness status 2 (no assertion text); the failing subtest must be
  identified before adding rules that could regress the 560 passing ones.
- **Auto-margin layout resolution**: `setting-overflow-visible.html`'s control subtest
  (hr.offsetLeft 50 vs 0) needs layout to resolve `margin: auto` centering — S7 layout scope;
  the style side (UA `margin: 0.5em auto`) is landed.
- **Paint-dependent reftest residue** (list markers, table borders paint, br-clear paint,
  replaced align paint, table-row-height): style hints landed; pixel flips measured in §4 —
  any residue is S7 paint scope.
- **fieldset border/padding** (S7 patch request 1 item): NOT landed — REC §14.3.13 rules change
  every fieldset's rendering and the family is joint with S7's rendered-legend paint; landing
  UA rules without the paint half risks regressing the currently-passing fieldset reftests.
  Queued for the joint S1+S7 batch S7's handover §7.1 already plans.
- **hr `overflow` subtest**: post-target (§1), not implemented.

## 3. Verification plan

After-measurement on the same 20 terms (`s1-b13-after.json`) + the whole fieldset family +
`html/rendering/non-replaced-elements/` slice against `C-pass.txt` baseline (S7's handover §7.2:
re-run only touched families) + parse/tokenizer gates + canary + full units. Zero losses
always; any regression on a currently-passing path reverts the responsible hunk.

## 4. Measurement log

| run | identity | result |
|---|---|---|
| before (`s1-b13-before.json`) | `df9665e0` | 1/32 pass, 31 fail (§1) |
| after (`s1-b13-after.json`) | post-fix | **6/32 pass** — new passes: `figure.html`, `table-bordercolor-001.html`, `the-hr-element-0/size.html`, `input-align-right-1/2.html`. Subtest-level: `hidden-elements.html` 11→4 failing (the 4 remainder are exactly the post-target source/track + embed subtests, now getting the REC-correct `none`); `hr.html` 2→1 (only the post-target `overflow` subtest remains); `lists-presentational-hints` valid-keyword subtests now pass (remainder: the ſ-inheritance ordering + S2 exposure items in §2) |
| pins `Html5Batch13PresentationalHintTests` (12) | post-fix | **12/12 pass** — incl. the ſ-discriminator pin (OrdinalIgnoreCase/ToUpperInvariant would fail it) and the Hint()-guard root cause (§2.3) |
| `html5-parse` gate | post-fix | **1,891/1,891** — unchanged |
| `html5-tokenizer` gate | post-fix | **7,052/7,053** — unchanged |
| canary (199 paths, `s1-b13-canary.json`) | post-fix | **155/155 in-scope, baseline held, 0 regressed, 0 missing** |
| rendering slice vs `C-pass.txt` | post-fix | **VALID evidence: `s1-b13-render-rerun.json`, completed:True at sourceRevision `54898d51`** (clean-tree re-run after the program identity-hazard notice invalidated the first report — see note below). 152/262 pass; baseline 129/129 in-scope held, 0 regressed, 0 missing. Diff vs S7's banked before-state on the 177 common paths: **5 fail→pass flips** (figure, table-bordercolor-001, hr/size, input-align-right-1/2), **0 regressions** |
| units full | post-fix | **1,314 passed / 0 failed** (1,302 baseline + 12 new pins) |

**Evidence-integrity note (program hazard notice, 2026-12-22):** the first slice report
(`s1-b13-render.json`) was written while this batch's fix/docs commits were landing mid-run and
came back `completed: False` — identity mismatch, not reusable evidence. The verdict above rests
on the clean-tree re-run (`s1-b13-render-rerun.json`, completed:True, sourceRevision `54898d51`),
which reproduced the identical outcome (152/262, 129/129 held, same 5 flips, 0 regressions).
Protocol adopted: clean tree + hands off during every evidence run; reports to /tmp while any
run is in flight (artifacts/ is inside the hashed tree).
