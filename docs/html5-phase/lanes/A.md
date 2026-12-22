# Lane A — spine

Parser, DOM authority and scripting against the 2014 REC. K1's residual (style-sheet-blocked
scripts, `async`/`defer` ordering, nested `document.write`, speculative parsing) and K2's
completion (one authoritative DOM, no projection divergence).

## Custody

`Lite/Parser.cs`, `Lite.AngleSharp/native/src/**` (the vendored fork — numbered patches, evidence
in its README table), `Lite/Scripting/{JsEngine,QuickJsInterop,EventDispatcher,HttpModuleLoader,BrowserModuleFetcher,ModuleFetchOptions}.cs`,
and in `Lite/Scripting/Dom/`: `JsElement`, `JsDocument`, `JsRange`, `JsTreeWalker`, `SelectorEngine`,
`JsEvent`, `JsEventTarget`, `JsMutationObserver`, `WebIdlInterfaces`, `JsDomImplementation`,
`JsNamedNodeMap`, `JsCollections`, `JsHtmlAllCollection`, `JsDomParser`, `JsComputedStyle`,
`JsConsole`, `JsErrors`, `JsBase64`, `StructuredClone`, `ObserverRegistry`, `JsResizeObserver`,
`JsIntersectionObserver`.

**Granted exception (18 Dec, one batch only):** lane B may add *registration lines only* to
`Lite/Scripting/JsEngine.cs` (an `_engine.SetValue` registration and an entry in the
`InterfaceBootstrap` `parents` table) and one row to `WebIdlInterfaces`'s `TypeMap`, to expose the
`Headers`/`Response` globals. It must land in the same commit as the class so `instanceof` and
brand-checking work, and anything beyond a registration row comes back to this lane.

Two constraints on that edit, both silent-or-confusing failures rather than compile errors:

- The `parents` table in `InterfaceBootstrap` is consumed in **insertion order**
  (`for (const name of Object.keys(parents))` → `Object.create(parent ? protos[parent] : hostProto)`),
  so a declared parent must appear **before** its child. A forward reference makes `protos[parent]`
  `undefined` and `Object.create` throws inside the `[protos]` phase — which breaks the bootstrap for
  *every* page, not just the new interface. `Headers`/`Response` with `null` parents are unaffected.
- A `TypeMap` row also joins `KnownInterfaces` (it is built from `TypeMap.Values`), which is what
  gives the cross-realm window proxy its brand-checking constructor. That is the desired behaviour
  here, but it means the row is not purely local.


## Queue

`artifacts/lanes/html5/A.terms` / `A.txt` / `A-pass.txt`. Order:

1. `dom/**` re-banked to its post-Phase-0 state (the 19 November queue predates Phase 0)
2. K1 residuals behind `html/semantics/scripting-1`, in families
3. `html/syntax/speculative-parsing`, then `html/webappapis/dynamic-markup-insertion`
4. `html/dom/**` reflection and `html/semantics/document-metadata`
5. `dom/events`, `dom/ranges`, `dom/traversal` residuals
6. `html/infrastructure/urls`, then `html/the-xhtml-syntax`
7. `html/semantics/{links,selectors,text-level-semantics}` and `lite/**` fixtures

## Rules this lane carries

- The fork is patched by number, never rebased inside a batch; the evidence for each deviation
  goes in `Lite.AngleSharp/README.md`.
- A DOM change that alters paint or geometry is reported to C before the batch closes.
- `dom/nodes` and `createElementNS` residuals are K2's core: one authority, projection derived.

## Ruling log

Append one entry per batch: family, clause, judgement per case (`target` / `post-target` /
`defective` / `harness` / `engine`), evidence identity, flips, co-signs.

| Date | Batch | Family | Judgement | Result |
| --- | --- | --- | --- | --- |
| 18 Dec 2026 | HB2 | `dom/**` + `html/dom/**`, 666 entries / 672 cases re-banked on `cafd5011` (the 19 November bank is stale) | `target` for the element interface table and the hyperlink URL mixin (both fixed); `harness` for 41 `non-cancelable-when-passive` + 2 absent `.window.html`; `engine` for the Range adjustment matrix, `textContent`/`normalize`, `createAttribute`'s projection defect, `.svg` load stalls, `.xhtml` case folding, reflection | before **307/672 pass**; gate **304/305 baseline paths held, 1 regressed and proved to be lane C's `x-user-defined` label arriving with the base move (not `15fe7e70`), 0 missing**; **no `html5.*` family flipped**; batch reduced, not closed (no canary, `--suite profile` blocked, full-cluster rerun would not complete) |
| 22 Dec 2026 | S1 batch 12 | navigation byte body (`NavigationRequest` bytes) + K1 flag-on re-measurement | `engine` for the `Parser.cs` UTF-8 hard-code (fixed, §4.10.22.5–§4.10.22.7); `engine` but **re-routed** for `encoding/*-encoder*` (the defect is the `JsUrl`/`System.Uri` query serializer, S6+S2+S8 — see rulings-batch-12.md §1.3); the 19 Nov K1 seven ruled **stale** (full suite flag-on 1,297/1,297 on `290630a5`) | fix + 5 pins landed; both-ways proof 3-fail/2-pass on the old sender; gates/canary/cluster recorded in rulings-batch-12.md §5; **cross-custody touch**: additive `BodyBytes` slot in `Lite/Network/NavigationRequest.cs` (S6 file), documented in rulings-batch-12.md §4, flagged for S6 review |
| 22 Dec 2026 | S1 batch 13 | S7 patch requests 1+2 — UA sheet + `ApplyPresentationalHints` (REC §14.3/§14.4 rendering) | per-family rulings in rulings-batch-13.md §1: figure/hidden-list/`[hidden]`/hr/list-type/dir/br-clear/table-hints/replaced-hints all **target/engine**; hr `overflow` + hidden-elements source/track + embed subtests **post-target** (2014 REC text verified); fieldset border/padding **deferred** to the joint S7 batch | 1/32 → **6/32** target paths + major subtest gains (hidden-elements 11→4 = exactly the post-target four; hr.html 2→1 = the post-target one); root-caused and fixed the `Hint()` ContainsKey guard letting UA stamps block hints (§2.3); 12 pins; parse 1,891/1,891, tokenizer 7,052/7,053, canary 155/155, units 1,314/1,314, affected-surface 90/90 held; deferrals with mechanisms in §2 (incl. **S2 patch request**: getComputedStyle override-channel exposure) |
| 22 Dec 2026 | S1 batch 14 | S2 patch request TAGNAME_CASE — ruled **half post-target**: fork patch 022 lands SVG/MathML factory caller-spelling preservation; the HTML-namespace half stays as-is per the 2014-window DOM4 createElementNS lowercasing step | R1/R1b/R5 HTML-ns verbatim assertions **post-target** (DOM4 WD 2014-07-10 / REC 2015-11-19 lowercasing step; WPT has asserted the later living standard since 2014-07-30 — no silent absorption, same precedent as S2's INVALID_NAME); R2/R3 SVG+MathML factory spelling loss **target/engine** (casing rules are HTML-ns-only in both eras) → patch 022 (README row 022); R4 verbatim getElementsByTagName matching fixed as consequence; R6 case.html getAttributeNS pair root-caused to the S2/S7 projection mirror (duplicate lowercased attribute) → patch request `patches/s1-b14-s2-attribute-ns-mirror-casing.md` filed, not S1 custody | 2 fail→pass flips (Element-tagName SVG, Node-nodeName), 0 regressions, 0 changed messages across both before/after report pairs; case matrix 285 subtests identical; parse 1,891/1,891, tokenizer 7,052/7,053, canary 155/155 + baseline 58/58 held, units 1,320/1,320, css21 52/52; 6 pins; lane cluster rerun partial (400/~2,053, 154 banked held / 0 regressed — same accepted pattern as batch 12) |
| 22 Dec 2026 | post-Integration-Window-1 re-baseline (main `7a4d2583`) | branch fully merged via `59622689`; reset to new main lossless; doc rename noted (my sheets now `rulings-batch-s1-12/13/14.md`) | build 0 errors; 18/18 pins pass (incl. `[hidden]`→display:none UA mapping + R1 lowercasing pin); batch-14 page re-runs: 202 integration gains / 0 regressions, R1 stands, case.html 285/285 (R6 resolved by S2's merged mirror fix); canary 155/155 + baseline 58/58 held; parse 1,891/1,891; tokenizer 7,052/7,053; css21 52/52; units full 1,509 pass / 5 fail — all 5 in other custodies (CanvasScriptTests ×2 + TextTrackTests ×1 → S8; WebIdlInterfaceTests → S2/S3; DomTests.Dialog close-event → S2/S3 projection), 3 sharing an "[object Object]" error-message shape (JsErrors projection suspect) | P1 stall root-caused: Es2020Tests.ProfileReadiness invokes ProfileRunner.Run (es2020 stage ~49s profile time; completes given wall time — load-sensitive, not a deadlock; LITE_PROFILE_TRACE=1 is the diagnostic). Queue: batch 15 = S7 follow-ups + iframe frameborder; batch 16 = joint fieldset/legend with S7; batch 17 = rendering-hints round 2 (S7 batch-3 items + batch-13 deferrals); then scripting-1 |

### HB2 detail (18 December)

Measured before, then fixed, then re-measured with `--baseline` against this lane's own pass list
(`artifacts/lanes/html5/A-pass.txt`). Landed on `fix(html5)` `15fe7e70`:

- §4.2 element interface table + §10 obsolete names: `span` → `HTMLSpanElement`; a name the REC
  does not define → `HTMLUnknownElement` while §4.2/§10 names stay `HTMLElement`; the leaf
  constructors (`HTMLUnknownElement`, `CDATASection`, `ProcessingInstruction`,
  `HTMLMediaElement`) exist as globals. `WebIdlInterfaces.cs`, `JsEngine.cs`.
- §2.5.2 `HTMLHyperlinkElementUtils` on `a`/`area` as a delegation layer over `JsUrl` — this is the
  package the integrator raised as blocking lane B's query-encoding work. `JsElement.cs`.
- Pinned by `Lite.Tests/Html5Batch2DomAuthorityTests.cs` (12 tests, all passing under
  `--filter Html5Batch2`).

### Hazards found while working this lane

- **`git stash` is repository-wide, not worktree-wide.** A bare `git stash pop` in this worktree
  popped *another lane's* `wip: xhr mime …` entry (it sits at `stash@{0}` and was restored intact
  — its entry was never dropped because the pop conflicted). Always stash and pop **by explicit
  index** (`git stash pop stash@{1}`) and check `git stash list` first: the stack carries entries
  from `main`, `html5-hb1-encoding` and the css21 lanes side by side, and one earlier entry is
  literally labelled "restored after a concurrent html5 lane popped it from the shared stack".
- **A fresh worktree has no corpus.** `Lite.Conformance/vendor/**` and `artifacts/**` are
  gitignored, and `WptRunner.RunHtml` now refuses to run without them (good). Junction the parent
  checkout's revision-pinned `vendor/wpt` + copy `artifacts/wpt-manifest.json{,.meta.json}` instead
  of re-downloading 621 MB; verify `git rev-parse HEAD` == the suite lock. Without the manifest the
  85 reftests in this cluster alone would run as testharness pages and manufacture timeouts.
- **`Lite.QuickJs` needs a DLL matching this commit's build record**, not the parent checkout's
  working copy (which has an uncommitted newer record). Take it from a worktree at the same base.

### Queued, not taken in HB2 (the integrator's standing order for this lane)

Re-ordered 18 December after the post-merge measurement in
[rulings-batch-2-a.md](../rulings-batch-2-a.md) §8: the navigation byte body moved to the front
because it turns out to gate **324 lane C encoder subtests** (`encoding/*-encoder*` currently 4/328
and failing on bytes — `gbk` expects `%80` but gets `%E2%82%AC`, i.e. the string reaches the wire as
percent-encoded UTF-8 and the encoder tables are bypassed).

**Taken 22 December (S1 batch 12, rulings-batch-12.md):** item 1 landed — `NavigationRequest`
carries `BodyBytes` and `Parser.TraversePage` sends them verbatim (UTF-8 fallback for the string
case). **Routing correction from that batch:** the `*-encoder*` deficit is NOT downstream of the
navigation body — those pages assert `a.search`, whose query percent-encoding runs through
`JsUrl`/`System.Uri` (UTF-8, document charset never consulted). The 324 subtests belong to S6
(`JsUrl.cs`) + S2 (the `JsElement.cs` mixin) + S8 (encoders), per rulings-batch-12.md §1.3.

Still queued:

1. ~~**Navigation byte body**~~ — **landed** (see above).
2. `JsFile` / `new File(...)` — delegate to `JsBlob.ToUsvString`, do not write a second USVString
   routine. *(Custody note: `JsFile` is not in §3.1's lane A list; `JsFileList` is lane B's. Treated
   as A because the integrator routed it here — needs a custody ruling if it recurs.)*
3. **Iterable host objects in `QuickJsInterop.cs`** — a general "this host object is iterable"
   registration path so `[...formData]` works without giving `FormData` an indexer (which would
   violate the spec). Not a `FormData` special case.
4. **P2** — `EncodingSniffer`'s parent-encoding call sites in `Lite/Parser.cs` (lane C owns the
   signature). Small; take with (1) if they touch the same method.

Not mine: the `url/a-element*` residual (~2,100 subtests after the mixin's +822) is the URL
parser's serialisation (`data://text/plain` for `data:text/plain`, `file:`, `mailto:`), judged
`engine`; and `EncodingLabels`' `x-user-defined` → `windows-1252` is lane C's.

