# Rulings — S3 batch 3: Image named constructor global (HTML §4.8.1)

Date: 22 December 2026. Agent: S3. Base: `290630a5` + S3 batches 1–2.
Evidence: `--suite html5 --filter "^html/semantics/embedded-content/the-img-element/Image-constructor.html"`
— **5/5 subtests pass post-fix (was 0/5)**; file is manifest-`included`
(inventory review 2026-11-05).

## Ruling (before fix)

- **Target.** REC §4.8.1 defines `Image` as a named constructor on
  `HTMLImageElement`: `new Image(width?, height?)` returns a detached `img`
  element with the width/height content attributes set. The WPT file
  (`Image-constructor.html`) is classified `included`; the obligation stands as
  reviewed.
- **Custody split.** The global registration lives in `JsEngine.cs` (S3). The
  element binding (what an img element IS) is S2's custody — this batch added no
  element-side code: the created element goes through the ordinary
  `document.createElement("img")` path and brands via the tag-based projection
  (`img → HTMLImageElement`), which is what the constructor tests observe.
- **TypeMap note (coordination with S2).** The brief mentioned a
  `WebIdlInterfaces.cs` TypeMap row. No row was added: there is no dedicated
  host type to map (the constructor returns an ordinary `JsElement`), and
  `HTMLImageElement` already joins `KnownInterfaces` through `ElementTags`
  (`["img"] = "HTMLImageElement"`), so cross-realm brand-checking already
  answers it. If S2's element binding later introduces a dedicated host type
  (e.g. `JsImage`), the row `[typeof(JsImage)] = "HTMLImageElement"` becomes
  meaningful then — flagged here so it is not forgotten.

## Implementation

`JsEngine.InstallInterfaceObjects`, after the interface bootstrap (the
registration reads `HTMLImageElement.prototype`, which only exists post-
bootstrap): a `__lite_createImage` host function over
`DocumentFacade.createElement("img")`, captured in a closure by the `Image`
function (the host global is deleted immediately), width/height applied as
content attributes when provided, and `Object.defineProperty(Image,
'prototype', { value: HTMLImageElement.prototype, writable: false,
enumerable: false, configurable: false })` — the exact descriptor the WPT
file asserts (a plain function's prototype property is writable, so the
redefinition relies on the JS rule that a non-configurable *writable* data
property may have its value changed and its writable flag cleared).

## Pins (both ways)

`Lite.Tests/Html5BatchS3ImageTests.cs` — 3 tests, all passing:
- `new Image()` → localName `img`, XHTML namespace, detached
  (`parentNode === null`), `instanceof HTMLImageElement`/`Image`/`HTMLElement`,
  `Object.getPrototypeOf(img) === HTMLImageElement.prototype`.
- `Image.prototype === HTMLImageElement.prototype` with descriptor
  `{writable: false, enumerable: false, configurable: false}`;
  `Image.name === "Image"`; `Object.getPrototypeOf(Image) === Function.prototype`;
  `Image !== HTMLImageElement` (negative: it is a named constructor OVER the
  interface, not the interface object itself).
- `new Image(100, 200)` sets the width/height content attributes; `new Image()`
  sets neither (negative: no default attributes appear).

## Verification

- WPT: `Image-constructor.html` 5/5 subtests pass (was 0/5).
- Units: the 3 new pins pass; zero losses in the neighbouring classes
  (`Html5BatchS3EventsTests` 14/14, `EventsTests` 22/22, `QuickJsBridgeTests`
  20/20, `Html5IterableHostObjectTests` 10/10).
- `DomTests.OffsetLeft_MeasuresAgainstTheOffsetParentPaddingEdge` fails on
  this machine — **verified pre-existing**: a separate worktree at the base
  commit `290630a5` (provisioned, built, run) fails identically
  (expected "50,0,d" got "27.490234375,0,d"; 36 passed / 1 failed both ways).
  Layout/font-metric dependent, unrelated to scripting; not a regression from
  any S3 batch. Left for its owning lane.
- Canary: see rulings-batch-s3-2.md (the canary run covers batches 2–3
  together; baseline held, 0 regressed).

## Flips / co-signs

None. No `html5.*` requirement flips (whole-family rule: the img element's
loading/sizing families are lane C's and still red), no manifest edits, no
cross-track edits.
