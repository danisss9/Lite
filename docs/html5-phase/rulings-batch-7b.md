# HB7 rulings, part B — S7 batch 2: S1 style side re-verified, override-channel inheritance refresh, DomTests.OffsetLeft ruled, coverage correction

S7 (Layout & rendering), branch `vibe/you-are-s7-layout-rendering`. Batch base `ec0a6d01`
(batch-1 HEAD `f0193162` + cherry-picked S1 batch-13 style side `5272f9bd`). Written
22 December 2026. Machine note: this batch's long runs were repeatedly killed externally
(exit 127, no crash record — consistent with another agent's broad dotnet cleanup; the
program hazard notice describes the same class of incident). All measurements below were
taken with a chunked, self-retrying runner (`Lite.Conformance/artifacts/s7-run-chunks.sh`);
every reported number comes from a `completed: true` report.

## 1. S1 batch-13 style side, cherry-picked and re-verified (`ec0a6d01`)

S1 landed patch requests 1+2 (UA sheet + `ApplyPresentationalHints`, `Lite/Parser.cs` only) on
`vibe/you-are-s1-parser-fork` as `5272f9bd`. Cherry-picked here as `ec0a6d01` (clean
auto-merge). Re-verified on this tree rather than trusted:

| Check | S1's claim (their tree) | This tree |
| --- | --- | --- |
| Rendering-slice flips | 5 fail→pass: figure, table-bordercolor-001, hr/size, input-align-right-1/2 | **identical 5 flips, 0 regressions** (`s7-run-final.json` → `s7-b2-afterS1.json`, 189→194/302) |
| Baseline | 129/129 held | **160/160 held, 0 regressed, 0 missing** (`C-pass.txt`) |
| Pins `Html5Batch13PresentationalHintTests` | 12/12 | **12/12** |

## 2. DomTests.OffsetLeft — ruled test order-dependency, not an engine bug (S3's flag)

S3 flagged `DomTests.OffsetLeft_MeasuresAgainstTheOffsetParentPaddingEdge` failing on the base
tree. Reproduced in isolation: expected `50,0,d`, got `27.490234375,0,d`. Root cause: the test
expects Ahem's 1em squares but never registers Ahem; it passed historically only because
alphabetically-earlier test classes (`AbsPosContainingBlockTests`, `BackgroundPaintTests`,
`Bidi*`, `CascadeTests`) register `Ahem.ttf` **persistently** and the runner orders tests by
class name. Proven both ways on this tree: `--filter OffsetLeft` alone FAILS (fallback font
measures "12345" at ~5.5px a digit); `--filter Edge` — which runs
`AbsPosContainingBlockTests.SplitInlineContainingBlock_UnderRtlTakesTheFirstFragmentsEndEdge`
(registers Ahem) before `DomTests` — PASSES 43/43 with exactly `50,0,d`. The engine's
offsetLeft/offsetParent geometry is correct (CSSOM View §10).

Fix: the test now registers `Ahem.ttf` itself (`Lite.Tests/DomTests.cs`), mirroring
`AbsPosContainingBlockTests.LayoutAhem`; verified passing in isolation. **Custody note**:
`DomTests.cs` is shared `Lite.Tests/**` — flagged to the coordinator; the edit is test-only,
no engine change.

## 3. Override-channel inheritance refresh (S1 batch-13 §2 handoff) — S7 custody

S1's hint-guard fix lets a presentational hint overwrite a UA-stamped channel value on the
element itself, but the **child** still kept the stale inherited stamp:
`InheritOverrideChannelIntoSubtree` skipped any child whose channel already held the property,
so `<ul type=circle><li>` kept the li's pre-hint inherited `disc` instead of the ul's hinted
`circle`.

Fix (`Lite/Models/LayoutNode.cs` + `Lite/Layout/StyleResolver.cs`, both S7 custody):
- `LayoutNode` gains `InheritedChannelProps` — channel keys whose value was stamped by parent
  inheritance (cleared in `RebindForTraverse`).
- `InheritFromParentOverrides` marks its stamps; `InheritOverrideChannelIntoSubtree` now
  **refreshes** a child's channel value when it is inheritance-stamped and no own writer has
  touched it since — own cascade (`CascadeAppliedProps`), own hint (`HintAppliedProps`) and
  script inline style (`JsInlineStyleProps`) all still win, and the child's own cascade
  declaration check is unchanged.

Measured flips (fresh binary): `ol-type-supported.html`, `ol-type-supported-xhtml.xhtml`
(in the banked 302-path slice) and `lists-presentational-hints-ascii-case-insensitive.html`
(lists prefix slice, outside the 302 — see §4) → **PASS**. Units green: Layout 152, Box 127,
Cascade 40, Style 74, List 50, Html5Batch13 12, OffsetLeft 1.

Remaining list failures routed to **S1 follow-up patch request**: `ul/li-type-supported(.xhtml)`
need keyword coverage S1's mapping lacks — `none` → `list-style-type: none`, and li accepting
**both** keyword sets parent-independently (the WPT ref maps `<li type=1>` inside a `<ul>` to
decimal and `<li type=disc>` inside an `<ol>` to disc). **REC-verification caveat**: the tests
cite the living standard (#lists); the 2014 REC §14.3.8 keyword table must be checked before
landing (`none` is REC-recognized per REC-html5-20141028; the li parent-independence needs the
REC text confirmed). `li-text-align.html` = post-target (`text-align: match-parent`).
`list-style-position-quirks-mode.html` = quirks-mode rule, not root-caused.

## 4. COVERAGE CORRECTION to rulings-batch-7.md

The batch-1 cluster slice (`s7-rendering-terms.txt`, 338 terms derived from a
`wpt-manifest.json` walk) **missed 188 vendor-tree pages** — mostly testharness-kind pages
(`hidden-elements.html`, `hr.html`, `setting-overflow-visible.html`,
`unicode-bidi-ua-rules.html`, `dimension-attributes.html`, the obsolete `document-*` pages,
`resets.html`, dialog/slot/multicol/marquee pages…). Several batch-1 §4 citations
(`hidden-elements` 11/20, `unicode-bidi-ua-rules` 130/130, the `document-*` fails, `resets`
376 subtests pass) came from the **killed prefix-filter run's partial output**, not from the
banked `s7-run-final.json` (302 paths); both coincidentally report 302. The baseline claim
(160/160 held) remains valid for the paths it covers, and every batch-1 flip attribution
(figure, table-bordercolor-001, hr/size, input-align-right-1/2) is inside the 302 and
re-verified in §1.

Correction: `s7-rendering-terms-v2.txt` (519 terms) derived from the vendor **tree**
(excluding ref pages, support files, the two hanging `lists-styles*.html`, `TODO-lists.html`).
The complete-slice run was attempted but repeatedly killed externally (§machine note); the
181 newly-covered paths are **identified but not yet measured** — labeled first-measurement
pending, no before/after claim made. One partial observation from a killed run:
`iframe-body-margin-attributes.html` fails with body `marginwidth`/`leftmargin` hints unmapped
(marginTop expected 20px got 8px/0px) — routes to S1 (`ApplyPresentationalHints`), to be
confirmed in batch 3's complete slice. Batch 3 should use the chunked retry runner
(`s7-run-chunks.sh`) for the complete slice.

## 5. setting-overflow-visible.html — ruled on REC analysis, measurement pending

Outside the banked 302 slice (see §4), so not re-measured this batch. The control subtest
(`hr.offsetLeft` 50, `clientHeight` 50) depends on the hr UA rule carrying `overflow: hidden`
(BFC containment of the `hr::before` float) — a living-standard addition; S1 verified the 2014
REC §14.3.12 hr rule has **no** `overflow` property. Per no-silent-absorption the
overflow-dependent subtests are **post-target**; the `margin: 0.5em auto` centering half is
target and its layout auto-margin resolution remains to be verified empirically in batch 3
(BoxEngine already carries §10.3.3 auto-margin logic — the open question is the hr-specific
interaction, not the general mechanism).

## 6. Rendered-legend feature (fieldset/legend family) — root-caused, deferred to joint batch 3

18 failing paths in `the-fieldset-and-legend-elements`. **Root cause: the engine has zero
fieldset/legend-specific code** — the UA sheet gives fieldset `display: block` + margins only,
and no layout or paint code knows the rendered-legend concept. The reftests use **explicit
CSS** (`fieldset { border: 1em solid green }`, `legend { margin: … }`), so they test the
rendered-legend algorithm itself, not UA defaults: first legend child out-of-flow in the top
border area, fieldset content inset below the legend extent, top border not painted behind the
legend (border gap), plus interactions (legend margins, tall legend, `position: relative`,
overflow, painting order, abspos-in-legend, display variants, list-item numbering).

**Deferred, not attempted this batch**: implementing rendered-legend positioning risks
regressing the **26 currently-PASSING fieldset/legend paths**, which pass today with generic
in-flow layout (`legend-position-relative-2`, `legend-float`, `legend-display-none-rendering`,
`legend-list-item`, `legend-painting-order`, all `fieldset-content-box-*`, `fieldset-baseline`,
`fieldset-dynamic-baseline`, `fieldset-max-block-size`, `fieldset-resize`, `sticky-content`,
…). S1 likewise deferred the fieldset UA border/padding half to the joint batch. **Batch 3
proposal**: dedicated joint S1+S7 batch; canary = the 26 passing paths (enumerable from
`s7-b2-afterS1.json`); insertion points `BoxEngine` block layout (`LayoutChildrenImpl`) +
`Drawer` border painting (`DrawBorders`); unit pins with explicit CSS first, WPT flips second.

Post-target in the family: `fieldset-vertical.html` (`writing-mode: vertical-lr`),
`grid-template-propagation.html` (CSS grid), `empty-scrollable.html` (`all: initial` — the
`all` shorthand is not in CSS 2.1).

## 7. Verification (final binary, this batch's code)

| Gate | Result |
| --- | --- |
| Banked 302-path slice, chunked with retries (6 chunks) | **196 pass / 88 fail / 12 unsupported / 6 timeout** (189 batch-1 → 194 +S1 → 196 +this batch) |
| Baseline `C-pass.txt` per chunk | **160/160 in-scope held across all 6 chunks (37+30+37+24+17+15), 0 regressed, 0 missing** |
| vs +S1 state (302 common paths) | **2 flips (ol-type-supported ×2), 0 lost passes**; +1 flip in the lists prefix slice (§3) |
| `css21` curated gate (mandatory — `StyleResolver.cs` is shared with CSS layout) | **52/52**, 0 expected-fail, 0 unexpected-pass |
| `css21-full` media canary (`@artifacts/css-canary.paths`) | **4/4 candidates passed** |
| `^uievents/` slice vs batch-1 after-state | **18/73 → 18/73, path-level 0 diffs** (`s7-b2-uievents.json` vs `s7-uievents.json`) |
| Units | Layout 152, Box 127, Cascade 40, Style 74, List 50, Html5Batch13 12, OffsetLeft 1 — **all pass** |

## 8. Patch requests and flags

- **S1 follow-up**: list-type keyword coverage (`none`; li both keyword sets
  parent-independently) — REC §14.3.8 text verification required before landing (§3).
- **S1 follow-up**: body/iframe `marginwidth`/`marginheight`/`leftmargin`/`topmargin` hints
  (first-measurement observation, §4) — confirm in batch 3's complete slice.
- **Integrator** (open from batch 1): `test-timeouts.txt` entries for `lists-styles.html` +
  `lists-styles-quirks.html`; the complete slice may reveal more hangers (batch 3, chunked
  runner).
- **Coordinator**: `DomTests.cs` edit in shared `Lite.Tests` custody (test-only, §2); the
  external dotnet kills disrupting evidence runs (§machine note) — worth a program-wide word.
