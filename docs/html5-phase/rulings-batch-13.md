# Batch 13 rulings — S8 batch 2: the canvas script surface (patch request P10, S8 custody half)

S8 (Media, encoding & canvas), branch `vibe/webvtt-text-track-surface`, from `main` at `290630a5`.
Per truth rules §4.6 the per-family verdicts below were fixed from the WPT vectors and the
citation basis before the code was written; the code then landed as committed below. Scope
decision (integrator, batch-1 option (A) pattern, extended to P10): the capability is
implemented entirely in S8 custody (`Lite/Media/Canvas/**` + `JsCanvasContext2D.cs`) and the
three entry-point edits travel as patch-request diffs (`docs/html5-phase/patches/s8-b2-*.diff`);
no self-landing in `JsElement.cs`, `JsEngine.cs` or `WebIdlInterfaces.cs`. The canvas WPT
entries therefore stay red on this branch; they go green when S2/S3 apply the diffs.

## 1. Citation basis — verified this batch against the [MS-HTML5] section map

The primary REC text remains unfetchable (w3.org refuses automated access). This batch fetched
the **[MS-HTML5] table of contents** (learn.microsoft.com/en-us/openspecs/ie_standards/
ms-html5/toc.json), which titles every documented section as `[HTML5:2014] Section X.Y.Z`,
giving an authoritative [HTML5:2014] numbering map. Confirmed against it:

- **§4.11.4 The canvas element** and **§4.11.4.2 Serializing bitmaps to a file** (toDataURL /
  toBlob). Primary quotes captured from the MS-HTML5 pages that cite [HTML5:2014]:
  - §4.11.4: `void toBlob(FileCallback? _callback, optional DOMString type, any... arguments);`
    — **toBlob is in the 2014 REC**; "Whenever the width and height content attributes are set,
    removed, changed, or redundantly set … if the canvas context mode is 2d, the user agent must
    set bitmap dimensions to the numeric values of the width and height content attributes";
    "The width and height IDL attributes must reflect the respective content attributes of the
    same name, with the same defaults"; `getContext(contextId, arguments...)` is variadic.
  - §4.11.4.2: "The second argument, if it is a number in the range 0.0 to 1.0 inclusive, must
    be treated as the desired quality level. If it is not a number or is outside that range, the
    user agent must use its default value, as if the argument had been omitted."
- The batch-1 citations were **re-verified correct** against the same map: §4.7.9 (track
  element), §4.7.10 (media elements), §4.7.10.12.3/.12.5/.12.7 (text tracks). Lane C's §4.8.x
  numbering is a different snapshot, as recorded in batch 12.
- **Correction applied this batch**: the first draft of the S8-custody canvas files cited
  "§4.12.5"/"§4.12.4.2" (a different snapshot's numbering); the committed files now cite
  §4.11.4 / §4.11.4.2.
- MS-HTML5 documents **no** page for ImageData, Path2D or the 2D context — but MS-HTML5 only
  covers sections where IE/Edge deviate, so absence there is not evidence of absence from the
  REC. Their REC membership is ruled via the manifest (below) and flagged for adjudication.

## 2. Per-family rulings (WPT `html/semantics/embedded-content/the-canvas-element/`)

Manifest classifications are the program's governing instrument (html5-applicability.json,
reviewed 2026-11-05); verdicts below cite them and flag every residual uncertainty rather than
absorbing it silently (§4.6).

| Family | Verdict | Basis and disposition |
| --- | --- | --- |
| `toDataURL.*` (default, png, bogustype, unrecognised, lowercase.asci/unicode, zerosize, zerowidth, zeroheight, nocontext, arguments.1–3, jpeg.quality.basic/notnumber/outsiderange, jpeg.alpha, png/jpg primarycolours/complexcolours) | **target** | §4.11.4.2 (type fallback + quality rule quoted above; zero-dimension → `"data:,"` per the WPT vectors). Implemented in `Media.CanvasSerialization` (pure serializer, unit-pinned); element entry points in `s8-b2-canvas-element.diff`. **6 files additionally call `new Image(` — P7-blocked** (the `Image` constructor global is S2/S3's patch request, not this batch). |
| `toBlob.png` / `toBlob.jpeg` / `toBlob.null` | **target** | §4.11.4 IDL quote above (toBlob in the REC); async callback (toBlob.null asserts the callback is **not** called synchronously), zero-dimension → null blob, asserts only `blob.type`. Implemented: encode now, deliver via `EnqueueMacrotask`; null path and Latin-1 string-backed Blob (known limit: byte-exact `.size` needs a binary-backed Blob — File API owner follow-on). |
| `toBlob-cross-realm-callback-report-exception` | **target assertion, harness-blocked** | Manifest: included. The test needs a second realm (iframe) and exception reporting in the callback's global; the single-identity harness runs one realm per page. Left red; flagged for the multi-realm work item, not absorbed. |
| `2d-getcontext-options` | **target per manifest — with a recorded era uncertainty** | Manifest: included (failing assertion: the member read order `alpha, colorSpace, colorSpace toString, desynchronized, willReadFrequently` on creation **and** on cache hit). Implemented exactly (dictionary conversion on every call, lexicographical order, `colorSpace` converted via toString immediately). **Uncertainty flagged for integrator adjudication**: `colorSpace`/`desynchronized`/`willReadFrequently` are post-2014 dictionary members (the 2014 REC's settings dictionary carried `alpha`); a strict-2014 engine would read only `alpha` and fail this order assertion. The manifest's included classification governs this batch; if adjudicated post-target, the conversion simplifies to the 2014 member set and the entry is reclassified via the review-script pattern. |
| `imagedata.html` | **target per manifest — with a recorded era uncertainty** | Manifest: included (7/7 fail today: `'ImageData' is not defined`). Implemented per the WPT vectors: (w,h) zero → IndexSizeError; buffer length %4 ≠ 0 → InvalidStateError; length ≠ 4·w·h → IndexSizeError; derived height for (buffer, w); `data instanceof Uint8ClampedArray`. **Uncertainty**: the 2014 REC text reachable via MS-HTML5 quotes does not show the ImageData constructor IDL (constructibility may be post-2014); the manifest's included classification (2026-11-05 review) governs; flagged for adjudication, not silently absorbed. |
| `historical.html` | **target per manifest** | Manifest: included (0 subtests reported today — the page errors in setup). Requires `new Path2D()` to exist, `String(path2d)` == `"[object Path2D]"` (branding), `new CanvasRenderingContext2D()` → TypeError (already an illegal-constructor global), and a list of absence assertions (`width`/`height` on the context, `Path` on window, `resolution` on ImageData, `addPath*` on Path2D, HD variants on canvas/context). All verified live with the diffs applied (section 5). Path2D's full method surface and its 2014 REC membership are recorded as follow-on/uncertain; the minimal SKPath-backed type satisfies this file. |
| `size.attributes.style` | **target** | §4.11.4 reflection quote above; `canvas.width === 50` as a **number**, independent of CSS. Implemented as CANVAS-gated `canvasWidth`/`canvasHeight` host properties + the S3 prototype shim (distinct host names so the C# wrapper never shadows the marquee/frameset width shims). Setter reflects to the content attribute (needed by toBlob.null's mid-test `c.width = 0`). |
| `context.arguments.missing` | **target — already passing, must stay passing** | Zero-argument `getContext()` raises TypeError (WebIDL required-argument rule). The diff keeps the first parameter required; verified live that the TypeError survives the added optional `options` parameter. |
| `type.exists`, `context.emptystring`, `context.casesensitive`, `context.unrecognised.*`, `context.arguments.missing`, `fallback.*` | already passing per manifest (some closed 2026-11-19 on merge build e803607e) | Untouched by this batch; the cluster run re-checks them for regressions. |
| `canvas-descendants-focusability-002` (included) and the `.tentative` siblings | **blocked — routed, not implemented** | P10's `getClientRects()`-returns-no-rect-for-non-rendered item. A live probe this batch showed the engine does **not** map the `hidden` attribute to `display:none` (computed display of `<canvas hidden>` reads `""`; inline `style='display:none'` does read `none`). The item is therefore blocked on a style-engine presentational mapping (UA-sheet `[hidden] → display:none`), which is not S8 custody and not a JsElement-only change. Recorded here with probe evidence for the integrator to route; deliberately NOT half-implemented in the S2 diff (a display:none-only predicate would leave the target test red while risking currently-passing geometry reads). |
| `security.*` (drawImage/pattern/reset/dataURI, cross/redirect/timing variants) | **engine gap — out of this batch** | Origin-clean flag / image-loading territory (S7 paint path + network stack); the script-surface work here does not address them. Not re-measured beyond the cluster run's regression check. |
| `canvas-descendants-focusability-004.tentative` | **post-target** (manifest) | Shadow trees postdate the 2014 REC; manifest already classifies it post-target. |

## 3. Host-interop constraints discovered this batch (recorded for all agents)

Verified against `Lite/Scripting/QuickJsInterop.cs` and the `Lite.QuickJs` boundary, with live
engine tests as proof — these constrain any future host-type work program-wide:

1. **Host constructors are selected by arity only.** Candidates are ordered by parameter count
   (ascending) and the first whose arity matches wins; argument conversion never falls through
   for constructors. The WebIDL `ImageData(w, h)` / `ImageData(buffer, w)` overload pair (both
   two arguments) therefore cannot coexist as C# constructors — `JsImageData` uses a single
   constructor that discriminates manually on the first argument's type.
2. **Object → numeric parameter conversion yields a silent sentinel, not a failure** (NaN cast
   to int.MinValue), so overloads cannot discriminate on numeric types either.
3. **A thrown error keeps its `.name` only when it carries an engine-attached error object.**
   `JavaScriptException : QuickJsException` passes `error.Native` as the boundary's
   `ErrorValue`; a scalar error degrades to `InternalError` at the `Lite.QuickJs` host
   boundary. Host types must throw via the engine-parameterized `JsErrors.Dom(eng, …)` /
   `JsErrors.Native(eng, …)` forms with the engine captured from their own `JsValue` arguments
   (`JsValue.Engine`) — **not** the `JsEngine.Instance` singleton, which child-page parses save
   and restore (it is null after `Parser.ParseChildPage` in a test).
4. **Methods** (unlike constructors) do fall through on conversion failure and ignore extra
   arguments past the declared parameters; C# optional parameters are honored (missing args
   fill defaults) — `setTimeout(fn)` and `fillText(text, x, y)` rely on this today.
5. `ConvertToNative` materializes a C# `IEnumerable` (e.g. `double[]`) as a **real JS array**,
   which `new Uint8ClampedArray(jsArray)` accepts — the basis of `JsImageData.data`.

## 4. In-custody deliverable (this branch)

- `Lite/Media/Canvas/CanvasSerialization.cs` — pure bitmap serializer: transparent-canvas
  creation, mime fallback (null/empty/png/bogus/unrecognised → PNG; jpeg → JPEG), Skia quality
  mapping (script 0..1 → 0..100, default 0.92), `Encode` (null on zero dimension),
  `ToDataUrl` (`"data:,"` on zero dimension).
- `Lite/Media/Canvas/CanvasScriptTypes.cs` — `CanvasContextSettings` + `ReadContextOptions`
  (dictionary conversion, lexicographical member order, every call), `QualityFromJsValue`
  (WebIDL `any`: number in [0,1] else default), `JsImageData` (single manually-discriminating
  constructor, engine-captured errors, lazy real `Uint8ClampedArray` data), `JsPath2D`
  (minimal SKPath-backed: ctor, moveTo/lineTo/closePath/rect/arc).
- `Lite/Scripting/Dom/JsCanvasContext2D.cs` (S8 custody) — optional `CanvasContextSettings`
  ctor parameter (`alpha:false` → opaque backing store), `Settings` property, internal
  `Bitmap` accessor for the element-side serialization wiring, `globalCompositeOperation`
  stored/reflected (compositing itself not applied — engine gap, S7 paint path).
- `Lite.Tests/CanvasScriptTests.cs` — 15 pins: 10 engine-free (serialization vectors, quality
  coercion, option defaults, ImageData validation, Path2D) + 5 live-engine (constructor
  binding incl. buffer-overload discrimination, validation error **names**, real
  `Uint8ClampedArray` data, live getter read-order, Path2D construction). The live pins
  register the globals exactly as the S3 diff will, so they verify the S8-custody types
  independently of the patches landing.

## 5. Patch requests (apply order matters)

1. **S8 branch merges first** (the diffs reference `Media.CanvasSerialization`,
   `Media.CanvasScriptTypes`, `Media.JsImageData`, `Media.JsPath2D` and
   `JsCanvasContext2D`'s new members — merge dependencies, as the integrator acknowledged for
   batch 1).
2. `docs/html5-phase/patches/s8-b2-canvas-element.diff` → **S2** (`JsElement.cs`):
   `getContext(contextType, options)` with per-call dictionary conversion, `toDataURL`,
   `toBlob` (macrotask delivery), `canvasWidth`/`canvasHeight` reflection hosts.
3. `docs/html5-phase/patches/s8-b2-webidl-typemap.diff` → **S2** (`WebIdlInterfaces.cs`):
   ImageData/Path2D branding (TypeMap + KnownInterfaces).
4. `docs/html5-phase/patches/s8-b2-canvas-globals.diff` → **S3** (`JsEngine.cs`): ImageData/
   Path2D `SetValue` registrations + parents-map entries + the HTMLCanvasElement width/height
   prototype shim (forwards to S2's `canvasWidth`/`canvasHeight`).

All three `git apply --check` clean against the post-revert tree (which equals `main` at
`290630a5` for these files — no S8 commit touches them). **Verified before generating**: with
all three diffs' edits applied to the working tree, the full solution built and 10 live-engine
wired tests passed, covering: toDataURL PNG prefix / zero-size `"data:,"` / bogus-type
fallback / string-quality default / ignored extra args; toBlob not-synchronous + null on
zero-dimension + `blob.type` + width/height setter between calls changing the result;
width/height reading 50/30 as numbers with the setter reflecting to the content attribute;
getContext options read-order on creation AND cache hit plus cache identity; zero-arg
getContext still TypeError; `new ImageData(2,3)` → `2,3,24,u8c,inst,[object ImageData]`;
validation error names `IndexSizeError|InvalidStateError|IndexSizeError` + derived height 3;
`new Path2D()` → `[object Path2D]|inst` plus every historical.html absence assertion;
`new CanvasRenderingContext2D()` → TypeError. (The scratch test file was deleted before the
diffs were generated; the diffs were then reverted out of the out-of-custody files.)

## 6. Verification

| Check | Result |
| --- | --- |
| `dotnet build Lite.sln -c Release` | 0 errors (warning count unchanged from the 626–631 baseline band) |
| `Lite.Tests --filter CanvasScript` (net8.0) | **15 passed, 0 failed** (10 engine-free + 5 live-engine) |
| `Lite.Tests --filter TextTrack` | 26 passed, 0 failed (no regression) |
| `Lite.Tests --filter Encoding` | 51 passed, 0 failed (no regression) |
| `Lite.Tests --filter Media` | 19 passed, 0 failed (no regression) |
| `Lite.Tests --filter Canvas` | 24 passed, 0 failed (9 prior + 15 CanvasScript; substring filter) |
| Live wired verification (diffs applied, since reverted) | **10/10 passed** — see section 5 |
| `git apply --check` on all three s8-b2 diffs | clean against the reverted tree |
| Cluster `--baseline C-pass.txt` (`^html/semantics/embedded-content/media-elements/|^html/semantics/embedded-content/the-canvas-element/`; `artifacts/s8-b2-run.json`) | **completed: True; baseline 42/42 in-scope held — 0 regressed, 0 missing**. 383 paths measured (a superset of batch 1's 80-path @file scope); 44/383 reviewed passed — the canvas entries are red exactly as ruled (entry points not landed on this branch; they go green when S2/S3 apply the diffs). **0 regressions vs batch 1's measured set** (no previously-passing path fails now). 12 timeouts, all on newly-measured paths outside batch 1's scope (track/track-element cue-rendering/cues/mode/webvtt-markup, seeking/seek-to-currentTime): 60 s budget expiry on pages waiting for track-src loading (no network stack) or media-time advance (SimulatedMediaBackend only) — pre-existing engine gaps, none baseline paths, none touchable by this batch's canvas-only changes. |
| Canary (`canary.txt`, 199 paths; `artifacts/s8-b2-canary.json`) | **completed: True; 155/155 reviewed passed; baseline 35/35 in-scope held — 0 regressed, 0 missing** (identical to batch 1's canary) |

## 7. Deferred / flagged for the integrator

1. **Adjudication**: `2d-getcontext-options` post-2014 dictionary members and the ImageData
   constructor's 2014 REC membership (section 2) — manifest-included now; reclassify via the
   review-script pattern if ruled post-target.
2. **Routing**: the `hidden` → `display:none` presentational mapping + `getClientRects()`
   no-rect-for-non-rendered (P10's last item) — probe evidence in section 2; needs a style
   owner, not S8.
3. **Follow-ons**: bitmap reset on width/height attribute change (attribute-change hook);
   binary-backed Blob for byte-exact `.size` (File API owner); `globalCompositeOperation`
   compositing (S7 paint path); Path2D's full method surface; the multi-realm toBlob test.
4. **P7 reminder**: 6 toDataURL/toBlob files also call `new Image(` — they stay red until the
   `Image` constructor global lands (S2/S3 patch request P7).
