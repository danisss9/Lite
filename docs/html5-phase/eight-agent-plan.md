# HTML 5.0 to 100%: eight-agent parallel plan

Prepared 2026-12-21. Supplements [html5-three-lane-plan.md](../html5-three-lane-plan.md) by
subdividing its three lanes (A/B/C) into eight custody-exclusive agents (S1–S8). The three-lane
plan's truth rules (§4.6), batch protocol (§6), wave gates (§7) and definition of done (§8) are
unchanged and binding on every agent. This document only answers: who owns which files, and what
is each agent's first batch.

## The eight agents

Each agent works in its own worktree on its own long-lived branch from `main`. File custody is
exclusive: a file with one owner is edited by that owner only; everyone else files a patch
request (three-lane plan §4.1).

| Agent | Derives from | Mission | Custody |
| --- | --- | --- | --- |
| **S1 Parser & fork** | Lane A | K1 residuals, tree construction, dynamic markup, navigation byte body | `Lite/Parser.cs`, `Lite.AngleSharp/**` |
| **S2 DOM bindings** | Lane A | K2 completion, dom/nodes, dom/ranges, dom/traversal, html/dom reflection | `Lite/Scripting/Dom/{JsElement,JsDocument,JsRange,JsTreeWalker,SelectorEngine,JsMutationObserver,WebIdlInterfaces,JsDomImplementation,JsNamedNodeMap,JsCollections,JsHtmlAllCollection,JsDomParser,JsComputedStyle,JsConsole,JsErrors,JsBase64,StructuredClone,ObserverRegistry,JsResizeObserver,JsIntersectionObserver}.cs` |
| **S3 Script engine & events** | Lane A | Iterable host objects, dom/events cluster, module loading, event dispatch | `Lite/Scripting/{JsEngine,QuickJsInterop,EventDispatcher,HttpModuleLoader,BrowserModuleFetcher,ModuleFetchOptions}.cs`, `Lite/Scripting/Dom/{JsEvent,JsEventTarget}.cs` |
| **S4 Window & navigation** | Lane B | K3 (window.open, joint session history), html/browsers/**, hit-testing | `Lite/BrowserWindow.cs`, `Lite/TestDriverBridge.cs`, `Lite/Models/{DocumentState,Page,HitRegion}.cs`, `Lite/Scripting/Dom/{JsWindow,JsWindowProxy,JsHistory,SessionHistory,JsLocation}.cs` |
| **S5 Forms & editing** | Lane B | Forms per-state depth, constraint validation, editing/selection, dnd, focus | `Lite/Interaction/**`, `Lite/Scripting/Dom/{JsSelection,EditingCommands,JsFormData,JsFileList,JsStyle,JsStyleSheet}.cs` |
| **S6 Network & fetch** | Lane B | fetch/CORS/cookies/URL/FileAPI dependency floor | `Lite/Network/**`, `Lite/Scripting/Dom/{JsFetch,JsXmlHttpRequest,JsUrl,JsUrlSearchParams,JsStorage,JsMessageChannel,JsNavigator,JsWorker,JsPluginArray,JsBlob}.cs` |
| **S7 Layout & rendering** | Lane C | html/rendering/**, html/obsolete/**, UA-stylesheet families | `Lite/Layout/**`, `Lite/Drawer*.cs`, `Lite/Parser.{Cascade,Fonts,GeneratedContent}.cs`, `Lite/Rendering/**`, `Lite/Extensions/DrawCommandExtensions.cs`, `Lite/Models/{LayoutNode,MediaQueryEvaluator,DomAttributeDictionary}.cs` |
| **S8 Media, encoding & canvas** | Lane C | WebVTT text tracks, canvas script surface, legacy encoders, embedded content | `Lite/Media/**`, `Lite.Media/**`, `Lite/Encoding/**`, `Lite/EncodingSniffer.cs`, `Lite/EncodingLabels.cs`, `Lite/EncodingNames.cs`, `Lite/Scripting/Dom/JsCanvasContext2D.cs` |

Shared, nobody owns alone (patch request required): `Lite.Conformance/**`, `Lite.Tests/**`
(each agent adds its own test files only), `Wpt/html5-applicability.json`,
`Wpt/html5-baseline-passes.txt`, `Lite.Conformance/Profile/lite-html5-css21-es2020-profile.json`,
`scripts/**`, `.github/workflows/**`, `docs/html5-conformance.md`, `docs/html5-section-backlog.md`.

## Queue allocation (from the 19 November bank, stale — re-bank before sequencing)

| Agent | Primary queue areas | Approx. non-pass |
| --- | --- | ---: |
| S1 | `html/semantics/scripting-1`, `html/syntax/parsing`, `html/syntax/speculative-parsing`, `html/webappapis/dynamic-markup-insertion` | ~700 |
| S2 | `dom/nodes`, `dom/ranges`, `dom/traversal`, `dom/collections`, `html/dom/**`, `html/semantics/document-metadata` | ~500 |
| S3 | `dom/events/**`, `html/webappapis/scripting`, iterable-host-object dependents | ~200 |
| S4 | `html/browsers/**` (browsing-the-web, history, windows, the-window-object, sandboxing, offline), `html/interaction/focus` (hit-test half) | ~500 |
| S5 | `html/semantics/forms`, `editing/**`, `selection/**`, `html/interaction/focus` (focus half) | ~900 |
| S6 | `fetch/**`, `cors/**`, `cookies/**`, `url/**`, `FileAPI/**`, `mimesniff/**`, `uievents/**` | ~600 |
| S7 | `html/rendering/**`, `html/obsolete/**`, `html/semantics/{tabular-data,grouping-content}` (layout-coupled) | ~300 |
| S8 | `encoding/**` (residuals), `html/semantics/embedded-content` (media/canvas/track), WebVTT | ~800 |

## First batch per agent

| Agent | First batch | Why first |
| --- | --- | --- |
| S1 | Navigation byte body (`NavigationRequest` bytes in `Parser.cs`) + K1 flag-on unit fixes (7 remaining) | Unblocks S8's encoder WPT entries (324 subtests); K1 flip gates scripting-1 |
| S2 | `dom/nodes` createElementNS XML-document matrix + compareDocumentPosition residuals | Largest measured dom/ cluster; K2 core |
| S3 | Iterable host objects in `QuickJsInterop.cs` (patch request 4) + dom/events dispatch cluster | Unblocks `[...formData]` (S5) and the 108-file dom/events area |
| S4 | K3: `window.open` + joint session history for frames | Cheapest large cluster; gates all of `html/browsers` |
| S5 | Forms per-state depth: `valueAsDate`, email/IDN validity, color/number formatting | Forms is the largest single area (501); value sanitization already done |
| S6 | FileReader surface + `url/` element cluster + CORS python-handler emulation | Dependency floor is 3.9% green; FileReader has zero coverage |
| S7 | `Drawer.Text.cs` MarginBox→BorderBox registration fix (patch request P9) + `html/rendering/non-replaced-elements` | One-line fix with cross-lane impact; rendering is the largest C area |
| S8 | WebVTT text-track surface (`HTMLTrackElement`, `TextTrack`, `TextTrackCue`, `TextTrackList`) | 180 entries — largest single block in embedded-content |

## Cross-agent dependencies (patch requests already open)

- **S1 → S8**: navigation byte body unblocks 324 encoder subtests (S8's `*-encoder*` pages)
- **S1 → S6**: `URLUtils` mixin on `a`/`area` (in `JsElement.cs`, S2 custody) unblocks ~2,100 url/ subtests (S6)
- **S3 → S5**: iterable host objects unblock `[...formData]` (S5's form-submission tests)
- **S3 → S8**: `Image` constructor global (S3 registers, S8 consumes for img tests)
- **S7 → S4**: `Drawer.Text.cs` hit-region registration (S7) affects S4's `BrowserWindow.RegionClaimsPoint` consumer
- **S5 ↔ S8**: form submission encodings need S8's WHATWG encoders behind S5's `FormEncoding.LabelResolver` seam

## Known program-level blockers (all agents inherit these)

1. **Unit suite stalls after `Es2020Tests`** — a full run never reaches the CSS/HTML fixtures.
   P1. Isolated tests pass; this is an ordering/state hang. Fix before relying on full-suite
   evidence.
2. **`--suite profile` does not finish** — killed after 20+ min over the 124 MB
   `html5-results.json`; also stalls with an 88-test evidence file. Blocks all family flips
   (HB9) until diagnosed.
3. **Native QuickJS stamp is machine-specific** — `litequickjs.dll.build.json` differs across
   local builds, so `nativeBuildSha256` differs and evidence identity is not reproducible across
   machines. Each agent must copy the DLL + stamp from the parent checkout.
4. **The 19 November bank is stale** — Phase 0 (10 December) and the encoding decoders
   (10 December) landed after it. Re-bank before trusting any queue number.
5. **Fresh worktrees are unprovisioned** — `vendor/wpt`, `artifacts/wpt-manifest.json{,.meta.json}`
   and the QuickJS DLL are gitignored. Junction/copy from the parent checkout before measuring
   (see `docs/html5-phase/README.md` "Provisioning a lane worktree").

## Integration cadence

Merge order: **S1 → S2 → S3 → S7 → S8 → S4 → S5 → S6** (parser first, then DOM, then scripting,
then paint, then media, then environment — widest surface last). After every landed batch pair,
one identity runs: units, `html5-parse`, `html5-tokenizer`, the sharded `html5` queue with
`--baseline`, `aggregate-html5-baseline.py --gate`, `--suite profile`, and the CSS/ES canaries.
A cross-agent regression goes to its owning agent and is fixed before any new feature work.

## Worktree provisioning (each agent, first step)

```bash
# From the parent checkout C:/Repos/Lite (already provisioned):
cmd //c "mklink /J <worktree>/Lite.Conformance/vendor/wpt C:/Repos/Lite/Lite.Conformance/vendor/wpt"
cp C:/Repos/Lite/Lite.Conformance/artifacts/wpt-manifest.json{,.meta.json} <worktree>/Lite.Conformance/artifacts/
cp C:/Repos/Lite/Lite.QuickJs/runtimes/win-x64/native/litequickjs.dll{,.build.json} <worktree>/Lite.QuickJs/runtimes/win-x64/native/
```

Verify `git rev-parse HEAD` matches the suite lock revision before measuring.
