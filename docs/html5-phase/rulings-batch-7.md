# HB7 rulings — rendering & obsolete cluster triage (S7 first batch)

S7 (Layout & rendering), branch `vibe/you-are-s7-layout-rendering`, base `main` at `290630a5`.
Written 22 December 2026. Every number below is measured on this tree with the provisioned
harness (`Lite.Conformance/vendor/wpt` at pinned revision `4fea7806…` plus
`Lite.Conformance/artifacts/wpt-manifest.json{,.meta.json}`), start-anchored `@file` filters,
`--parallel 4`. Cluster report: `Lite.Conformance/artifacts/s7-run-final.json`
(identity `sourceRevision 1bf82242…`, `engineSha256 3c938bdf…`).

## 1. Batch scope and the P9 discovery

The brief's item 1 — the `Drawer.Text.cs` MarginBox→BorderBox hit-region registration fix
(patch request P9) — **was already landed on `vibe/encoding-hb1-floor`** as lane C batch 4
(commits `369603b2` + `3b78ea8c`, 21 December, with `rulings-batch-4.md` and four pinning
tests in `Lite.Tests/HitRegionMarginBoxTests.cs`). The eight-agent brief predates that
landing; `main` never received it.

This batch **cherry-picked both commits** onto this branch (`2b75b95c` fix, `1bf82242` docs;
parent `1e9acc23` is an ancestor of `main`, auto-merge clean, main's `::first-line` work in
the same painter preserved). An independent reimplementation had been built and both-ways
verified first (a registration-level pin test failed with `MarginBox` — region
`{Top=0,Height=134}` vs border box `{Top=16,Height=18}` — and passed with `BorderBox`); it was
discarded in favour of the canonical, already-reviewed commit. P9's own record remains
`rulings-batch-4.md`; this document records its re-verification on the new base (§5) and the
HB7 cluster triage that is this batch's real work.

## 2. Cluster measurement

Filter: 338 manifest paths under `html/rendering/` + `html/obsolete/` (terms file
`Lite.Conformance/artifacts/s7-rendering-terms.txt`), **minus two hanging pages** (§3).
Baseline: `Lite.Conformance/artifacts/lanes/html5/C-pass.txt` (604 paths).

| Outcome | Count |
| --- | --- |
| pass | **189** |
| fail | 95 |
| unsupported | 12 |
| timeout | 6 |
| **baseline** | **160/160 in-scope passing paths held — 0 regressed, 0 missing** |

Two runs were taken: one on the pre-cherry-pick binary (my independent fix, semantically
identical) and the final one on the rebuilt binary at `1bf82242`. The `engineSha256` differs
between them (`96205777…` vs `3c938bdf…`) and the **outcome diff is zero paths** — the
cherry-picked fix is behaviourally identical to the independent implementation, and the final
report's identity matches the branch HEAD.

## 3. Hanging pages (harness — P12, still open)

`html/rendering/non-replaced-elements/lists/lists-styles.html` and `lists-styles-quirks.html`
hang the worker indefinitely (both load `/html/rendering/support/test-ua-stylesheet.js`, whose
`testNameContext` walks `while (current != testsContainer)` — a loop that never terminates when
the engine's interop answers undefined instead of throwing on a null parent). The default kill
budget is 300 s **plus** a 300 s isolation re-run, so each hanger costs ~10 min of burnout; both
were excluded from the measurement. The other six `test-ua-stylesheet.js` users complete
(`resets.html` 376 subtests pass, `headings-styles.html` 560/561, `img-sizes-auto.html` pass,
`select-as-listbox-default-styles.tentative.html` 184 subtests pass).

**Patch request (integrator)**: add both paths to `Lite.Conformance/Wpt/test-timeouts.txt` at
10000 ms with the reason above. The file is tracked shared custody and was not edited here.

## 4. Family verdicts

Ruling before fix, per truth rules §4.6. "Examined" means the test/reference source was read
this batch; family-level routing is marked as such. REC citations name the W3C HTML 5.0
Recommendation (28 Oct 2014): rendering is REC ch. 14 (§14.3 non-replaced elements, §14.4
replaced elements, widgets); obsolete features are REC ch. 11.

### 4.1 Harness — 12 unsupported + 6 reviewed-budget timeouts

| Family | Paths | Verdict |
| --- | --- | --- |
| marquee `*-manual.html` | 7 | `harness` — manual/window; needs the K4 capture route |
| print reftests (`table-background-print`, `table-row-pagination-001/002-print`, `revoked-blob-print`, `input-date-baseline-print`) | 5 | `harness` — print media unsupported by the runner |
| reviewed kill budgets (`cdata-001/002.xhtml`, `fieldset-dynamic-pseudo`, `Document-documentElement-remove-clears-content`, `canvas-update-with-border-object-fit`, `select-label-appearance`) | 6 | `harness`/engine-perf queue — already in `test-timeouts.txt`; outcome is timeout under any budget |

### 4.2 Post-target — asserts behaviour the 2014 REC does not require

| Family | Paths | Why post-target |
| --- | --- | --- |
| customizable select (`min-size-empty-001/002` + refs, `select-1-block-size-001` + ref) | 6 | customizable `<select>` is a 2024+ WHATWG feature (examined) |
| `headingoffset-and-headingreset.html` | 1 | `:heading()` pseudo-class + `headingoffset` attribute are whatwg/html PR 11086, a 2024+ proposal (examined) |
| `field-sizing-placeholder-stretch.html` | 1 | `field-sizing` CSS property (2024+) |
| `.tentative` paths (`input-checkbox-switch-rtl`, `input-number-text-size`, `textarea-padding-bstart/bend/istart-moves-content-001`, `placeholder-opacity-default`) | 6 | the `.tentative` rule — a tentative test carries no REC obligation |
| `grid-template-propagation.html` | 1 | CSS grid is not in CSS 2.1 / the 2014 REC |
| `display-none-or-contents.html` | 1 | `display: contents` is CSS Display L3 |
| `li-text-align.html` | 1 | `text-align: match-parent` is post-2014 (examined) |
| `form-margin-quirk.html` | 1 | asserts through `writing-mode: vertical-lr` (CSS Writing Modes, post-2014) (examined) |
| `input-line-height-computed.html` | 1 | `computedStyleMap()` (CSS Typed OM) + used-value line-height clamping, both post-2014 (examined) |
| `unicode-bidi-ua-rules.html` (isolate half) | 1 (shared) | `unicode-bidi: isolate` is CSS Writing Modes L3; the 2014 REC §14.3.5 bidi rules are expressed with CSS 2.1 `embed`/`bidi-override`. The `dir`→`direction` mapping half is 2014-target but its computed-style exposure is S2 (§4.4) |
| `hidden-elements.html` (until-found half) | 1 (shared) | `hidden=until-found`, `contentVisibility`, and source/track-not-hidden are living-standard behaviour; the 2014 REC §14.3.1 lists `source`/`track` as `display: none`. The missing-UA-list half is target (§4.3) |
| `lists-styles.html`, `lists-styles-quirks.html` | 2 | content is post-2014 CSS (`:is()`, `@namespace`, logical properties, `match-parent`) **and** they hang the worker (§3) |
| `dimension-attributes.html` (timeout) | 1 (shared) | "maps to the dimension property" parsing expectations (`200.25in`→`200.25px`, `20.25e2`) go beyond the 2014 REC's dimension-value parsing; computed-style reads on `display:none` elements are S2 (§4.4) |

### 4.3 Target, engine — S1 custody (`Lite/Parser.cs`: UA sheet + `ApplyPresentationalHints`)

| Family | Paths | Clause / mechanism |
| --- | --- | --- |
| `figure.html` | 1 | REC §14.3.3: `figure` needs `margin: 1em 40px`; the UA sheet gives `display: block` only (examined) |
| `div-align.html` | 1 | REC §14.3 align hints: `align=center/left/right` must also centre/align block descendants via auto margins; only `text-align` is mapped (examined) |
| list `type` hints (`li/ol/ul-type-supported` + `.xhtml`, `lists-presentational-hints-ascii-case-insensitive`, `list-style-position-quirks-mode`) | 7 | REC §14.3.8: `type`→`list-style-type` presentational hint absent entirely; matching must be ASCII case-insensitive (examined) |
| `the-hr-element-0/` (`align`, `color`, `size`, `size-with-color-or-noshade`, `width`) | 5 | REC §14.3.12: UA `hr` rules (inset border, `0.5em auto` margins) and `color`/`noshade`/`size`/`width`/`align` hints (examined) |
| tables hints (`table-border-1`, `table-bordercolor-001`, `table-width`, `table-width-s`) | 4 | REC §14.3.9: `border`/`bordercolor`/`width` hints (family-level) |
| table direction (`table-direction`, `table-row-direction`, `table-row-group-direction`) | 3 | REC §14.3.5/§14.3.9: `dir=ltr/rtl` is not mapped to `direction` — `ApplyPresentationalHints` handles only `dir=auto` (examined) |
| `the-br-element/br-clear-presentational-hints.html` | 1 | REC §14.3.4: `br clear`→`clear` hint (family-level) |
| `hidden-elements.html` (UA-list half) | 1 (shared) | REC §14.3.1: `area`, `basefont`, `noembed`, `noframes`, `param`, `rp`, `template` missing from the UA sheet; no `[hidden]` attribute rule exists anywhere in the engine (examined) |
| `input-align-right-1/2`, `img_border_percent.xhtml` | 3 | REC §14.4: `align`/`border` hints on replaced elements (family-level) |
| `table-row-height.html` | 1 | REC §14.3.9 row height rules (family-level, not root-caused) |

### 4.4 Target, engine — S2 custody (`JsComputedStyle` / DOM IDL)

| Family | Paths | Clause / mechanism |
| --- | --- | --- |
| obsolete Document IDL (`document-applets`, `document-color-01/02/03`, `nothing.html` (`clear`, `captureEvents`…), `script-IDL-event-htmlfor`) | 6 | REC ch. 11 obsolete features: the IDL members are absent (`not a function` / wrong collection) (examined) |
| computed-style exposure (`unicode-bidi-ua-rules` computed half, `hidden-elements` computed half, `dimension-attributes`) | 3 (shared) | `getComputedStyle().unicodeBidi` returns `undefined`; `display` returns `""` for some elements; computed style on `display:none` subtrees (examined) |

### 4.5 Target, engine — S7 custody or joint (not root-caused this batch)

These were measured and family-routed but **not individually root-caused**; they are the next
batch's fix list, not claims of mechanism:

| Family | Paths | Suspected split |
| --- | --- | --- |
| fieldset/legend (`fieldset-border-gap-*`, `fieldset-overflow*`, `fieldset-painting-order`, `fieldset-containing-block`, `legend-*` …) | 17 | joint: UA `fieldset` border/padding rules absent (S1 — the sheet has margins only) **and** the rendered-legend border-gap paint behaviour (S7, REC §14.3.13) |
| frameset sizing (`large-cols/rows-abssize/percentage`) | 4 | S7 Layout: frameset row/col sizing (REC §14.3 frameset rules) |
| button layout (`anonymous-button-content-box`, `inline-level`, `input-type-button-clip`, `propagate-text-decoration`, `scrollable-button-centering`, `scrollbars`) | 6 | joint: button UA default styles (S1) + paint (S7) |
| input widgets (`input-checkbox-no-centering/zero-size`, `input-radio-no-centering`, `input-date-baseline(-min-height)`, `placeholder-text-overflow-ellipsis`, `text-control-flow-root`, `number-placeholder-right-aligned`, `input-image-inline-alt`) | 9 | joint S1/S7; `input-date-*` also touches date-state support |
| select/option rendering (`option-add-label(-quirks)`, `option-label-and-text`, `option-only-label`, `option-label-whitespace-2`, `select-multiple-covered-by-abspos`, `select-1-line-height`, `select-button-min-height-001`, `select-display-inline`, `select-empty`) | 9 | joint S1/S7 (REC §14.4/§14.5 list-box rules) |
| form controls (`select-sizing-001`, `text-transform`) | 2 | S7: replaced-element sizing / paint of control values (examined: `select-sizing-001` cites the list-box rules; `text-transform` asserts control values are not transformed) |
| images/objects (`space.html`, `abs-pos-transferred-max-width-…`, `object-fallback-text-decoration`) | 3 | S7 Layout/paint edge cases |
| video sizing (`video-default-object-width/height-constrained-by-max-*`) | 2 | **blocked on capability**: `Lite/Media` has `SimulatedMediaBackend` only (lane C batch 3 handover) — not schedulable as lane fixes |

## 5. Verification (all on `1bf82242`, rebuilt binary)

| Gate | Result |
| --- | --- |
| Units (`--filter` per class family) | HitRegion 11, MarginBox 5, HitTest 5, ClickTarget 8, Cursor 10, Layout 152, Box 127 — **all pass** (includes the cherry-picked `HitRegionMarginBoxTests`) |
| `css21` curated gate (mandatory: `Drawer.Text.cs` moved) | **52/52**, 0 expected-fail, 0 unexpected-pass |
| `css21-full --media screen --catalog wpt` media canary (`@artifacts/css-canary.paths`, 6 video fixtures) | **4/4 candidates passed** |
| `^uievents/` slice, before (MarginBox) → after (BorderBox), this base | **18/73 → 18/73, path-level 0 lost, 0 gained, 0 outcome diffs** (reports `s7-uievents-before.json` / `s7-uievents.json`) |
| HB7 cluster vs `C-pass.txt` baseline | **160/160 held, 0 regressed, 0 missing** |

The uievents identity is the expected result and mirrors batch 4's finding on the older base
(16/73 → 16/73 there; `main` has since gained two passes from other work): S4's
`BrowserWindow.RegionClaimsPoint` consumer guard already refused the margin-shaped claim, so
the registration fix changes no click outcome — it removes the bad data at the source. **S4
handoff**: the guard is now defence-in-depth and can be re-evaluated at S4's discretion; it was
kept, per batch 4's decision, and verified to agree with the new registration.

**S2 handoff**: no `LayoutNode` projection change this batch — the only engine change is the
hit-region registration box in `Drawer.Text.cs` (paint/hit geometry, not projection).

## 6. Patch requests opened

1. **S1 — UA sheet additions** (`Lite/Parser.cs` `UserAgentStylesheet`): `figure` margin;
   REC §14.3.1 hidden list (`area`, `basefont`, `noembed`, `noframes`, `param`, `rp`,
   `template`) + a `[hidden]` rule; REC §14.3.12 `hr` rules; `fieldset` border/padding;
   §14.3.7 heading margins in sectioning roots.
2. **S1 — `ApplyPresentationalHints` additions** (`Lite/Parser.cs`): list `type`→`list-style-type`
   with ASCII case-insensitive matching; `hr color/noshade/size/width/align`; table
   `border`/`bordercolor`/`width`; `br clear`; replaced-element `align`/`border`;
   `dir=ltr/rtl`→`direction`; `div`/`p`/`h1–h6` `align` descendant centering via auto margins.
3. **S2 — computed-style exposure** (`JsComputedStyle.cs`): `unicodeBidi`, complete `display`,
   dimension properties on `display:none` subtrees.
4. **S2 — obsolete Document IDL** (REC ch. 11): `applets`, `fgColor`/`bgColor`/`linkColor`/
   `vlinkColor`/`alinkColor`, `clear`, `captureEvents` & friends, `HTMLScriptElement.event`/
   `htmlFor`.
5. **Integrator — `Wpt/test-timeouts.txt`**: the two hanging `lists-styles*.html` pages at
   10000 ms (§3).

The largest single lever on the cluster is patch request 1+2: roughly 20 of the 95 fails are
UA-sheet/presentational-hint gaps in one file.

## 7. Handover

1. The next S7 batch should root-cause the §4.5 families, starting with fieldset/legend
   (17 paths, joint with S1's UA sheet half) and the frameset sizing four.
2. Do not re-measure the cluster wholesale: `s7-run-final.json` is the banked before-state;
   re-run only the families a landed patch request touches, against `C-pass.txt`.
3. The two hanging pages stay excluded from any cluster run until the integrator lands the
   `test-timeouts.txt` entries or P12 (hard per-entry wall-clock kill) lands.
4. `docs/html5-phase/eight-agent-plan.md` exists only in the parent checkout
   (`C:/Repos/Lite`), uncommitted — every agent worktree lacks it. Whoever owns the program
   documents should commit it.

---

**Addendum (22 December 2026, batch 2 — see [rulings-batch-7b.md](rulings-batch-7b.md) §4):**
this document's cluster slice (`s7-rendering-terms.txt`, 338 terms from a manifest walk) missed
188 vendor-tree pages, mostly testharness-kind (`hidden-elements.html`, `hr.html`,
`setting-overflow-visible.html`, `unicode-bidi-ua-rules.html`, `dimension-attributes.html`, the
obsolete `document-*` pages, `resets.html`, …). Several §4 citations above (hidden-elements
11/20, unicode-bidi 130/130, the document-* fails, resets 376 pass) came from the killed
prefix-filter run's partial output, not from the banked `s7-run-final.json`; both coincidentally
report 302 paths. The baseline claim (160/160 held) and every flip attribution (figure,
table-bordercolor-001, hr/size, input-align-right-1/2) are inside the 302 and were re-verified
in batch 2. The complete 519-term slice (`s7-rendering-terms-v2.txt`, tree-derived) is batch
3's measurement, with the 181 newly-covered paths labeled first-measurement pending.
