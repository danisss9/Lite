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
| — | — | — | — | — |
