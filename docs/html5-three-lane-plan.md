# HTML 5.0 to 100%: a three-lane parallel plan

Prepared 17 December 2026. This is a planning document only: it changes no profile
requirement, no applicability classification, and no claim. `html5ProfileReady` stays false
until the closing gate in §8 runs on one build identity. The milestone definitions remain in
[html5-conformance-plan.md](html5-conformance-plan.md); the cross-track order remains
[conformance-status.md](conformance-status.md#roadmap-to-full-conformance-written-11-november-2026).
This document only answers one question: how three agents work at once without producing
evidence that is not evidence.

## 1. What "100%" means, exactly

`html5ProfileReady` is computed, not declared. `ProfileRunner.EvaluateHtmlReadiness` returns a
blocker list, and the flag is true only when that list is empty:

| Blocker family | Emitted when |
| --- | --- |
| `html5-clause-inventory-incomplete` / `html5-test-inventory-incomplete` | the matching `coverage` flag is not true (**both true today**) |
| `html5-no-included-requirements`, `html5-missing-dependency:<id>` | the profile lost its applicable requirements, or a declared dependency is not an `included` requirement |
| `untested:<id>` / `failing:<id>` | an `included` html5 requirement is not `implemented` (**127 applicable today, 1 implemented**) |
| `no-mapped-evidence:<id>` | a requirement carries no test mapping and no named reason (**37 today**) |
| `missing-or-failing-evidence:<id>:<suite>:<path>` | a mapped test has no identity-matched passing evidence for the requirement (**the bulk of the 6,057 recorded on 10 December**) |

Three consequences the lanes must internalise:

1. A green gate is not readiness. The suite gate may run in `--baseline` mode (no reviewed
   pass regresses) while 5,250 cases still fail. That is a working mode, never a result.
2. Expected failures, `manual-pending`, `unsupported`, `timeout`, `empty` and `crash` never
   count as success. Each one leaves its `missing-or-failing-evidence` blocker standing.
3. The final flip needs `claim: "conforming"` and is a separate act from the last fix. The
   `releaseReady` decision is separate again and belongs to neither lane.

100% therefore means, on one identity: every expanded case of the 5,500 `included` sources
passes or carries a reviewed reclassification with provenance; all 127 applicable
requirements are `implemented` under the whole-family rule with evidence; zero blockers;
`--require-html-ready` green; the identity banked.

## 2. Measured position (the only numbers this plan trusts)

Applicability and profile counts were recounted from the tracked files in this checkout on
17 December. Engine counts come from the last complete queue run, `html5-results.json`,
identity `e803607e` (19 November, revision `e803607e5fb9`), and are marked **stale** because
Phase 0 (10 December) landed after them. Refreshing them is Wave 0's job — do not plan
against stale numbers past Wave 0.

| Artifact | Position | Trust |
| --- | --- | --- |
| `Wpt/html5-applicability.json` | 12,575 entries: 5,500 `included`, 1 `mixed`, 5,629 `post-target`, 1,422 `profile-excluded`, 23 `regression-only`; `inventoryComplete: true` | current |
| `Profile/html5-sections.json` | 762/762 sections reviewed, `reviewComplete: true` | current |
| `Profile/lite-html5-css21-es2020-profile.json` | 136 `html5.*` requirements: 127 `included`, 9 `profile-excluded`; status 1 `implemented`, 126 `untested`; 37 without mapped tests; `claim: development-non-conforming` | current |
| Full queue run | 7,743 expanded cases: 1,648 pass (21.3%), 5,250 fail, 345 unsupported, 339 empty, 157 timeout, 4 crash | **stale** |
| `Wpt/html5-baseline-passes.txt` | 1,392 banked passing paths (the no-regression gate) | needs re-bank |
| `html5-parse` gate (10 Dec) | 1,746 pass + 141 ledger-accepted AngleSharp-dependency cases (ledger: 141 accepted, 0 stale, 0 mismatched, 0 unreviewed) | current |
| `html5-tokenizer` gate (10 Dec) | 7,053 runs, 6,619 pass, 403 `errors-differ` (reviewed error-stream readings), 31 token failures, 30 ledger-pass, 1 pinned runner exclusion | current |
| Units (16 Dec) | 1,148 pass, 0 fail — run did not finalise, so it is not banked evidence. A full run today stalls after `Es2020Tests` and never reaches the CSS/HTML fixtures; the stall is a P1 under §5.4, not a failure | needs a fix, then a re-run |
| CI | 16-shard `html5-baseline` + aggregator gate (`--queue`, the expanded list the runner writes) | current |

Per-package queue, from the stale run (this is the shape of the work, not the current score):

| Package | Non-pass | Package | Non-pass |
| --- | --- | --- | --- |
| scripting-1 | 370 | forms | 501 |
| syntax/parsing | 135 | editing/dnd | 312 |
| speculative-parsing | 118 | browsing-the-web | 219 |
| infrastructure/urls | 103 | browsers/history | 115 |
| html/dom/elements | 98 | the-window-object | 89 |
| document-metadata | 90 | browsers/windows | 58 |
| dynamic-markup-insertion | 84 | interaction/focus | 44 |
| webappapis/scripting | 75 | fetch/* | 83 |
| embedded-content | 542 | encoding legacy-mb (5 families) | 921 |
| rendering non-replaced/replaced/widgets | 222 | dom/events/* | 61+ |
| rendering/the-details-element | 23 | obsolete | 14 |

One fact looked like it dominated the plan: **931 encoding records across 116 distinct files were one
capability** — the legacy multibyte decoders (Big5 283, EUC-KR 255, Shift_JIS 149, EUC-JP 130,
ISO-2022-JP 104). Measured on 17 December, that package is already on `main`
(`Lite/Encoding/WhatwgLegacyDecoders.cs` and `Tables/`, landed 10 December) and `big5-decode.html`
passes 3,000/3,000 subtests, so the 921 figure is a working example of what the stale bank costs:
the largest single package in the plan is not outstanding work. The same spot checks show three
of the four banked `crash` cases already gone. Re-measure before sequencing anything.

## 3. The three lanes

The cut is by **dependency coupling and file custody**, because three agents editing one
engine is a custody problem first and a workload problem second. Counts are deliberately
unequal; §3.3 says how they rebalance.

| Lane | Mission | Expanded cases | Non-pass | Harness-blocked | Requirements touching it |
| --- | --- | --- | --- | --- | --- |
| **A — spine** | parser, DOM authority, scripting, document metadata: K1/K2 residuals | 2,214 | 1,602 | 202 | 108 |
| **B — environment** | browsing contexts, navigation, forms, editing/selection, dependency suites | 3,089 | 2,670 | 496 | 23 (plus the harness all lanes need) |
| **C — paint & media** | layout/paint, embedded content and media, encoding decoders, obsolete residue | 2,440 | 1,823 (902 after the encoding package) | 147 | 81 |

These are `scripts/split-html5-lanes.py`'s own counts on the 19 November run; the authoritative
queue is `Lite.Conformance/artifacts/lanes/html5/<lane>.txt`. Requirements are counted by
`implementationAreas`: 90 of the 127 applicable families name more than one lane's files, 64 of
them A+C (parser **and** layout), which is why §4.6 makes family flips a co-signed act rather
than a lane-local one.

### 3.1 Custody

Primary custody is exclusive. A file with one owner is edited by that owner only; everyone
else files a patch request (§4.1).

| Lane | Files |
| --- | --- |
| A | `Lite/Parser.cs`, `Lite.AngleSharp/native/src/**` (the vendored fork), `Lite/Scripting/{JsEngine,QuickJsInterop,EventDispatcher,HttpModuleLoader,BrowserModuleFetcher,ModuleFetchOptions}.cs`, `Lite/Scripting/Dom/{JsElement,JsDocument,JsRange,JsTreeWalker,SelectorEngine,JsEvent,JsEventTarget,JsMutationObserver,WebIdlInterfaces,JsDomImplementation,JsNamedNodeMap,JsCollections,JsHtmlAllCollection,JsDomParser,JsComputedStyle,JsConsole,JsErrors,JsBase64,StructuredClone,ObserverRegistry,JsResizeObserver,JsIntersectionObserver}.cs` |
| B | `Lite/BrowserWindow.cs`, `Lite/Interaction/**`, `Lite/Network/**`, `Lite/Models/{DocumentState,Page,HitRegion}.cs`, `Lite/Scripting/Dom/{JsWindow,JsWindowProxy,JsHistory,SessionHistory,JsLocation,JsNavigator,JsWorker,JsXmlHttpRequest,JsFetch,JsUrl,JsUrlSearchParams,JsStorage,JsMessageChannel,JsPluginArray,JsBlob,JsFormData,JsFileList,JsSelection,EditingCommands,JsStyle,JsStyleSheet}.cs` |
| C | `Lite/Layout/**`, `Lite/Drawer*.cs`, `Lite/Parser.{Cascade,Fonts,GeneratedContent}.cs`, `Lite/Rendering/**`, `Lite/Media/**`, `Lite/Extensions/DrawCommandExtensions.cs`, `Lite/Encoding/**`, `Lite/EncodingSniffer.cs`, `Lite/EncodingLabels.cs`, `Lite/EncodingNames.cs`, `Lite/Models/{LayoutNode,MediaQueryEvaluator,DomAttributeDictionary}.cs`, `Lite/Scripting/Dom/JsCanvasContext2D.cs` |

Shared, nobody owns alone: `Lite.Conformance/**` (suite selectors, aggregator, profile
runner), `Lite.Tests/**` (each lane adds its own test files only), `Wpt/html5-applicability.json`,
`Wpt/html5-baseline-passes.txt`, the profile, `scripts/**`, `.github/workflows/**`, and the two
docs that record state (`html5-conformance.md`, `html5-section-backlog.md`).

### 3.2 Why not "one lane per milestone"

H1–H9 overlap the same files: H1 (DOM) and H2 (scripting) both live in `Parser.cs` and the
fork; H4 (forms) needs both `JsElement` and `FormLayout.cs`. Three milestone lanes would spend
their time rebasing. The area cut above keeps one writer per file for everything that matters,
and the milestone list survives as the *ordered package list inside each lane*.

### 3.3 Elasticity

Fixed lanes, movable packages. At every wave boundary, with both owners' written agreement in
the batch sheet, one package may transfer:

- **C → A**: encoding decoders are already C's first package; if C's residue lags, `html/semantics/{tabular-data,grouping-content}` (layout-coupled) stay put and `document-metadata`-style API rules move to A.
- **B → C**: the editing/selection block (1,124 cases, 494 of B's harness-blocked entries) is the designated transferable package. If B is a wave behind after browsers, editing moves to C (it shares caret geometry with C's layout and the undo journal with A's DOM).
- **A → B**: `html/semantics/forms` (501) can move to B once B owns constraint validation and submission encodings. Default: forms stay in B.

No lane may take a package outside the table without writing the reason in
`docs/html5-phase/lanes/<lane>.md` and getting the integrator's sign-off.

## 4. The shared spine

### 4.1 Patch requests

Shared-file changes travel as diffs, the way `docs/css21-phase6/patches/` already works:

1. Requester writes `docs/html5-phase/patches/<lane>-<batch>-<slug>.diff` plus a one-paragraph
   ruling (clause, failing assertion, why the shared file must change).
2. Owner applies it inside its own batch, or hands custody for one batch in writing.
3. The requester re-runs its cluster against the owner's commit before closing its batch.

Custody of `Lite/Parser.cs` is A's. Custody of the fork is A's. A request that needs neither
(the common case) never touches them.

### 4.2 Fork patches

Every deviation from upstream AngleSharp v1.7.3 is a numbered patch with its html5lib/WPT
evidence in the `Lite.AngleSharp/README.md` table (001–005 and successors). A lane that needs a
tree-construction or tokenizer change proposes the patch; A lands it and extends the table in
the same commit. Never rebase the fork inside a conformance batch.

### 4.3 Branches and worktrees

- Start point is `main`, never a CSS batch branch. One worktree per lane (`html5-a-spine`,
  `html5-b-environment`, `html5-c-paint`), matching the established `html5-k2-h1` practice.
- Lane branches are long-lived for the program; each batch is a commit series on top.
- `docs/html5-phase/` carries `README.md` (the lane map and this protocol), `lanes/{A,B,C}.md`
  (live queue, custody, ruling log) and `rulings-batch-<n>.md` (the batch's decisions).
- This checkout is on `css21/b9-row1b` with uncommitted work in `Lite/EncodingLabels.cs`,
  `Lite/Network/DataUri.cs`, `Lite/Scripting/Dom/JsXmlHttpRequest.cs` and a new
  `Lite/Network/XhrTextResponse.cs` — Lane B and Lane C territory. Land or park it before a
  lane takes custody of those files.

### 4.4 Integration cadence

After every landed batch pair, one identity runs: units, `html5-parse`, `html5-tokenizer`, the
16-shard `html5` queue with `--baseline Wpt/html5-baseline-passes.txt`, `aggregate-html5-baseline.py --gate`,
`--suite profile`, and `run-es2020.py --require-ready` (K1 touches script scheduling).

Merge order: **A → C → B**. Spine first (everything rebases on the parser), paint second
(layout consumes parser output), environment last (the widest surface, the least entangled).
A cross-lane regression goes to its owning lane and is fixed before any new feature work; the
6 November comment-projection regression (≈ −215 CSS cases) is the precedent for why.

### 4.5 Canary

Every lane re-runs a fixed stratified sample (≈200 passing paths spread across all three
lanes, generated once in Wave 0) before declaring a batch green. Zero losses, always.

### 4.6 Truth rules

- **Ruling before fix.** Each case is judged `target` (must pass), `post-target` (2014 REC does
  not require it — reclassify with citation), `defective` (the test contradicts the REC — record
  the contradiction), `harness` (testdriver/manual/HTTPS needed), or `engine` (a real bug).
  Written in the batch's ruling sheet before the code changes.
- **Whole-family flips with co-sign.** A requirement flips to `implemented` only when every
  mapped test in its family passes. Joint A+C families are co-signed by both lanes in the
  batch sheet. One lane's green cluster never flips a second lane's requirement.
- **Both ways for every oracle.** A judge or expectation change ships with a fixture that must
  still fail when the engine is wrong.
- **No silent absorption.** A later-spec assertion stays `post-target` with a citation; it never
  becomes a target requirement because a pinned test asserts it.
- **No cross-track edits.** HTML lanes never touch `css21.*`/`es2020-*` requirements, CSS
  suites, expected-failure lists, or CSS artifacts. The CSS lanes never touch `html5.*`.

## 5. Lane briefs

Each brief is self-contained: hand it to the agent as its standing instruction.

### 5.1 Lane A — spine

**Mission.** Make the parser, the DOM authority and scripting correct against the 2014 REC:
K1's residual (style-sheet-blocked scripts, async/defer ordering, nested `document.write`,
speculation) and K2's completion (one authoritative DOM, no projection divergence).

**Queue (non-pass, stale run).** `html/semantics/scripting-1` 370; `html/syntax/parsing` 135;
`html/syntax/speculative-parsing` 118; `html/infrastructure/urls` 103; `html/dom/elements` 98;
`html/semantics/document-metadata` 90; `html/webappapis/dynamic-markup-insertion` 84;
`html/webappapis/scripting` 75; `dom/**` (nodes, events, ranges, collections, traversal);
`html/dom/documents` 29; `html/semantics/{links,selectors,text-level-semantics}` 85;
`html/the-xhtml-syntax` 15; `html/syntax/charset` 15.

**Order.** (1) re-bank and trip the `dom/**` clusters to their real post-Phase-0 state;
(2) K1 residuals that drain scripting-1 in families; (3) speculative parsing; (4) dynamic markup;
(5) `html/dom` reflection and `document-metadata`; (6) `dom/events` and `ranges` residuals;
(7) url/infrastructure; (8) xhtml syntax. Each package closes with its cluster rerun, manifest
flips, and `Lite.Tests` pins.

**Non-goals.** Layout, paint, media, encoding decoders, forms UI, `window.open` semantics.

**Exit.** Zero non-pass in lane A's queue except reviewed reclassifications; all lane-A-only
requirements `implemented`; joint A+C families co-signed with C; parse and tokenizer gates
green with the exclusion list shrinking, never growing.

### 5.2 Lane B — environment

**Mission.** Make browsing contexts, navigation, forms, editing and the dependency suites
behave as HTTP-visible user-agent behaviour: K3 (`window.open`, joint session history, frame
document identity across open/close), form submission and constraint validation, `fetch`/CORS/
cookies/File API semantics, hit-testing and focus, and the evidence harness those need.

**Queue.** `html/semantics/forms` 501; `html/editing/dnd` 312; `html/browsers/browsing-the-web` 219;
`html/browsers/history` 115; `the-window-object` 89; `browsers/windows` 58; `interaction/focus` 44;
`fetch/*` 83; `selection/**` and the editing remainder; `cookies` 40; `FileAPI` 67; `uievents` 72;
`sandboxing` 17; `offline` 17; plus the harness workstream in §5.4.

**Order.** (1) K3 browsing contexts and history — the cheapest large cluster and the gate on
`html/browsers`; (2) cookies/url/`FileAPI`/`uievents`/mimesniff dependency suites, each entry
checked against the 2014 dependency snapshot first (later bindings go `post-target` with a
reason); (3) forms: value sanitization is done, the remainder is `valueAsDate`, email/IDN
validity, color/number formatting, activation and event order, cloning steps, submission
encodings, constraint validation, keygen; (4) focus and hit-testing; (5) editing/selection and
drag-and-drop behind testdriver.

**Non-goals.** Parser and DOM internals (A), layout geometry (C), encoding tables (C).

**Exit.** Zero non-pass in lane B's queue except reviewed reclassifications; every `html/browsers`
and forms family `implemented`; K4-recorded evidence for every manual case in its queue;
testdriver-driven cases running unattended in CI.

### 5.3 Lane C — paint and media

**Mission.** Make rendering and media obey §14's rendering section and the replaced-element
rules, and finish the encoding dependency: legacy multibyte decoders, embedded content and
media states (2014 semantics), obsolete-element processing, and the layout-coupled semantics
residue.

**Queue.** `encoding` 931 records over 116 files, 921 of them in five legacy-mb families (one capability, now landed);
`html/semantics/embedded-content` 542; `html/rendering/non-replaced-elements` 112;
`replaced-elements` 60; `widgets` 50; `the-details-element` 23; `html/semantics/tabular-data` 28;
`grouping-content` 24; `interactive-elements` 23; `html/obsolete/**` 14.

**Order.** (1) encoding decoders, generated from the WHATWG index, then the 10 residuals;
(2) `embedded-content`: `img`/`iframe`/`object`/`embed` loading, sizing and fallback;
(3) media ready/network states, `MediaController`/`mediagroup`, text tracks (the one declared
dependency, `html5.dependency.html-editing-apis`, must stay `included` and `implemented` for
`--require-html-ready` to clear);
(4) rendering's UA-stylesheet families, coordinated with the CSS lanes through the integration
baseline because they share layout and paint; (5) obsolete processing; (6) layout-coupled
semantics residue.

**Non-goals.** Parser and scripting (A), navigation and history (B), CSS 2.1 case work.

**Exit.** Zero non-pass in lane C's queue except reviewed reclassifications; encoding family
green with the label table unchanged in behaviour; rendering families `implemented` under the
whole-family rule with the CSS track's integration baseline showing no CSS regression.

### 5.4 The harness workstream (duty lane)

845 cases on the last run were `unsupported`/`empty`/`timeout`/`crash`, and 37 requirements
have no mapped test. This is not engine work and no lane can absorb it silently. It is the
**duty lane's** work for the wave, rotating A → B → C at each wave boundary:

1. Triage every non-fail, non-pass outcome to `harness` (testdriver input automation, HTTPS
   or multi-origin serving, memory-bounded sharding), `manual` (K4 capture), `defective`
   (record the contradiction), or `engine` (hand back to the owning lane with the clause).
2. `crash` and `timeout` are P1: reproduce, file, and fix before new features that wave.
3. Unmapped requirements: find the test, or write the named reason the REC clause has none.
4. K4 tool: one native capture tool for both tracks — renders the case on Windows, takes the
   reviewer's verdict, hashes the screenshot/recording into `ExecutionEvidence` against the
   build identity, and accepts reviewed equivalent replacements. Build it early: it gates every
   manual case in B and C, and the CSS track needs it too.

Exit for a wave: no `crash`, no unexplained `timeout`, every `unsupported` and `empty` carries a
named owner and reason.

## 6. The batch protocol

Every batch, every lane, the same nine steps. This is the css21 loop, unchanged.

1. **Select.** Take the lane queue from the newest banked run (`artifacts/lanes/<lane>.txt`).
   Choose the top *capability*, not the top count.
2. **Reproduce.** Run the cluster on one identity with `--report`; keep the outcome lines.
3. **Rule.** Judge each family member `target` / `post-target` / `defective` / `harness` /
   `engine`. Write it down before coding.
4. **Fix or reclassify.** Engine fix, or a classification edit with citation and provenance
   date, in `Wpt/html5-applicability.json`.
5. **Pin.** Focused `Lite.Tests` cases. Judges and oracles get both-ways fixtures.
6. **Verify.** Cluster rerun with `--baseline` (0 losses vs the lane's own pass list), units,
   parse, tokenizer, canary.
7. **Flip.** Manifest entries and requirement statuses under the whole-family rule, co-signed
   where joint. Update the lane doc's queue and the batch sheet.
8. **Commit.** `fix(html5): <the behaviour> (§<clause>)` plus `docs(html5): <the batch record>`,
   in the repository's existing style.
9. **Integrate.** Hand the branch to the integrator; the integration baseline runs before the
   next batch starts.

No batch closes on a filtered run. No batch closes without the canary.

## 7. Waves and gates

**Wave 0 — spine and truth (serial; all three lanes contribute read-only).**
Land or park the in-flight cross-lane work; settle the native bridge stamp, because an
uncommitted `litequickjs.dll.build.json` makes every identity unreproducible; build once; run
units (to completion), parse, tokenizer, the 16-shard queue, aggregate `--gate`, and
`--suite profile`; run `scripts/split-html5-lanes.py` (routing table in the script, emitted
lists in `artifacts/lanes/html5/`); triage the non-fail outcomes; produce the lane blocker
ledger by routing each `missing-or-failing-evidence` path to its lane.
*Exit:* one identity, gates green-or-baselined, lane files generated, blocker ledger committed
as documentation, queue re-banked.

**Wave 1 — open the big three in parallel.** A: K1 residuals + `dom/**` re-bank. B: K3 browsing
contexts and history. C: encoding decoders then `embedded-content`. Duty: A builds the K4
skeleton.
*Exit:* each lane's largest cluster measurably down with zero cross-lane regressions; the
`encoding` family green.

**Wave 2 — depth.** A: speculative parsing, dynamic markup, `html/dom` reflection. B: dependency
suites then forms. C: media states, rendering UA-stylesheet families. Duty: B.
*Exit:* forms and `html/browsers` largely green; the profile shows the first whole-family flips
beyond the single implemented requirement.

**Wave 3 — the long tails.** A: events/ranges/traversal, url/infrastructure, xhtml. B: focus,
editing/selection, dnd on testdriver. C: obsolete processing, layout-coupled residue, rendering
cleanup with the CSS track. Duty: C.
*Exit:* every lane queue is 0 engine cases; remaining entries are reviewed reclassifications or
K4-recorded manual verdicts.

**Wave 4 — closure.** Re-bank `html5-baseline-passes.txt` at the full
included set; run the full unfiltered queue without `--baseline`; drain the last
`no-mapped-evidence` requirements; land K4 evidence for both tracks.
*Exit:* zero blockers from `EvaluateHtmlReadiness` on one identity.

**Wave 5 — the flip.** Set `claim: "conforming"` in a dedicated commit after the audit: schema
audit, gate-hygiene invariants, identity match across every evidence file, `--require-html-ready`
green, `run-es2020.py --require-ready` still green, CSS track unchanged. Then, separately,
consider `releaseReady`.

## 8. Definition of done

Per lane: queue empty of engine cases; its requirements `implemented` (joint families
co-signed); its entries in `html5-baseline-passes.txt` final; its ruling sheet committed; its
`Lite.Tests` pins green; canary clean.

Program: 127/127 applicable requirements `implemented` with identity-matched evidence; every
included case passing or reclassified with citation; zero readiness blockers; parse and
tokenizer gates green with reviewed ledger entries only; units green; ES2020 and CSS 2.1 flags
unchanged or improved; one identity across every artifact.

## 9. Risks

| Risk | Why it bites | Countermeasure |
| --- | --- | --- |
| Evidence layer, not the engine, blocks readiness | the CSS review found exactly this on 15 November | Wave 0 files the blocker ledger by lane; K4 built in Wave 1, not at the end |
| Stale queue numbers | Phase 0 postdates the only complete run | no planning against the 19 November numbers past Wave 0 |
| Fork patch conflicts | two lanes wanting tree-construction changes | numbered patches, A lands them, no rebases inside a batch |
| Shared-file churn in `JsEngine.cs` / `Parser.cs` | three writers, one method table | exclusive custody, patch requests, merge order A→C→B |
| Harness-blocked cases rot | 494 in B alone; `empty`/`timeout` hide real bugs | duty lane rotates; crashes and timeouts are P1 |
| Cross-track regression | the comment-projection precedent cost ≈215 CSS cases | canary + integration baseline after every merge; cross-track walls |
| Unreproducible identity | the rebuilt native stamp is uncommitted, so this checkout's `nativeBuildSha256` differs from `main` | Wave 0 commits the rebuilt stamp and DLL or restores the pinned hash before any evidence is banked |
| Green-gate complacency | `--baseline` mode looks like success | readiness is computed; no lane may claim the flag |

## 10. Commands

```powershell
# one identity
dotnet build Lite.sln -c Release
dotnet run --project Lite.Tests -c Release --no-build -- --report Lite.Conformance/artifacts/unit-results.json
dotnet run --project Lite.Conformance -c Release --no-build -- --suite html5-parse --report Lite.Conformance/artifacts/html5-parse-gate.json
dotnet run --project Lite.Conformance -c Release --no-build -- --suite html5-tokenizer --report Lite.Conformance/artifacts/html5-tokenizer-gate.json

# the queue, one shard per process, then the gate
dotnet run --project Lite.Conformance -c Release --no-build -- --suite html5 --list-queue Lite.Conformance/artifacts/html5-queue.txt
dotnet run --project Lite.Conformance -c Release --no-build -- --suite html5 --shard 0/16 --baseline Wpt/html5-baseline-passes.txt --report Lite.Conformance/artifacts/html5-results-0-of-16.json
python scripts/aggregate-html5-baseline.py Lite.Conformance/artifacts/html5-results-*-of-16.json --gate --queue Lite.Conformance/artifacts/html5-queue.txt --output Lite.Conformance/artifacts/html5-baseline.md --evidence Lite.Conformance/artifacts/html5-results.json

# a lane cluster: --filter takes '^prefix' (start-anchored) and '@file' (one term per line)
dotnet run --project Lite.Conformance -c Release --no-build -- --suite html5 --filter "@Lite.Conformance/artifacts/lanes/html5/A.terms" --baseline Lite.Conformance/artifacts/lanes/html5/A-pass.txt --report Lite.Conformance/artifacts/lane-a-run.json

# readiness
dotnet run --project Lite.Conformance -c Release --no-build -- --suite profile --evidence Lite.Conformance/artifacts/unit-results.json --evidence Lite.Conformance/artifacts/wpt-results.json --evidence Lite.Conformance/artifacts/html5-results.json --require-html-ready
```

## 11. Wave 0 first actions

**Landed 17 December:** the lane router (`scripts/split-html5-lanes.py`), the anchor and
`@file` filter grammar in the runner (`Wpt/FilterTerms.cs`, `--suite html5`), the partition
test (`Lite.Tests/FilterTermTests.cs`), and `docs/html5-phase/` with the three lane documents.
The remaining steps need a quiet tree and the toolchain:

1. Park the in-flight XHR/encoding work on its own branch; confirm `main` is the lane start point.
2. Settle the native bridge stamp. MinGW-w64 gcc 16.2.0 is present on this machine and the DLL
   was rebuilt locally, so `Lite.QuickJs/runtimes/win-x64/native/litequickjs.dll.build.json` is
   modified and uncommitted — which means this checkout's `nativeBuildSha256` differs from
   `main` and no evidence collected here matches the lane identity. Either commit the rebuilt
   stamp and DLL or restore the pinned hash; the no-toolchain route is `LiteQuickJsPrebuilt=true`
   plus `verify-quickjs-prebuilt.ps1`.
3. Build once; run units to completion, parse, tokenizer; record the identity.
4. Run the 16-shard queue and aggregate; commit nothing but the refreshed baseline pass list.
5. Re-run `scripts/split-html5-lanes.py` on that report — every queue number above is stale
   until this happens.
6. Run `--suite profile`; route every blocker line to a lane; write the ledger.
7. Triage the non-fail outcomes to `harness` / `manual` / `defective` / `engine`.
8. Open the three lane worktrees and hand each agent its §5 brief.
