# Rulings — batch S3-6 (post-Integration-Window-1: merged-tree baseline + S8 entry-point diffs)

Date: 2026-12-22 (program clock). Agent: **S3 Script engine & events**.
Branch: `vibe/you-are-s3-script-engine-events`, fast-forwarded to new main `7a4d2583`
(Integration Window 1 merged all 8 branches; my branch was fully contained — 0 commits
ahead — so the re-base was a fast-forward, no conflicts).
Scope: (1) merged-tree baseline verification; (2) application of S8's entry-point
diffs `s8-b1-jsEngine-constructors.diff` and `s8-b2-canvas-globals.diff` (JsEngine.cs,
S3 custody) now that S8's branch has merged and the referenced types exist on main.

## 1. Rulings

### R1 — Merged-tree baseline (before any new edit)

- Build `dotnet build Lite.sln -c Release -m:2`: **0 errors** (2m36s).
- My custody files untouched by the merge: `git diff 89bb5d14..HEAD` empty for
  QuickJsInterop.cs, EventDispatcher.cs, JsEvent.cs, JsEventTarget.cs. JsEngine.cs
  changed only via S6's FileReader work (4 small hunks: SetValue, a JsBlob ctor call,
  one parents row, one statics row) — none near my regions.
- Regression check: `Html5BatchS3Batch5Tests` **8/8 pass** on the merged tree
  (S5's JsSelection rewrite, S4's JsWindow machinery, S6's JsFetch changes all
  absorbed without disturbing the batch-5 pins).
- S6's native `contentType` field is now on main (`JsFetch.cs:23`, set for blob:
  URLs at :142) — the S6-P3 headers half can light up for blob: fetches; the
  data:-URL pin still reads null (contentType set only on the blob path).

### R2 — s8-b1-jsEngine-constructors.diff (WebVTT globals) — ruling: apply, with citations

S8's types verified on main: `Lite.Media.JsTextTrackCue` (public ctor
`(double startTime, double endTime, string text)` with REC time validation),
`JsTrackEvent : JsEvent` (public ctors `(string type)` / `(string type, JsValue
options)`, `InterfaceName = "TrackEvent"`), `JsTextTrack`, `JsTextTrackList`,
`JsTextTrackCueList`. Namespace `Lite.Media` resolves as `Media.*` from
`Lite.Scripting`.

- **TextTrackCue constructor — target** (carrying S8's rulings-batch-12 citation):
  the 2014 REC gave TextTrackCue `[Constructor(double, double, DOMString)]`
  (W3C Bug 21851 history). Modern WPT `interfaces/TextTrackCue/constructor.html`
  subtest 2 asserts `new TextTrackCue(0,0,"")` THROWS — that is the post-2014
  VTTCue split, ruled **post-target** by S8; it stays red after this application
  (a working REC constructor makes the throws-assertion fail). No silent
  absorption: the post-target red is accepted and cited, not chased.
- **TrackEvent interface — target; script-constructibility — recorded uncertainty**
  (carried from S8's rulings-batch-12 §4): the interface is in the REC
  (§4.7.10.12.3, addtrack/removetrack "use the TrackEvent interface"); whether
  the REC made it script-constructible with an init dict could not be verified
  against the primary text (S8: unfetchable; S3 re-attempted via web search
  2026-12-22 — search snippets conflict and cite post-2014 sources, unresolved).
  Applied constructible per the integrator's named batch scope and S8's
  implemented+pinned behavior. **Revert path if the primary text contradicts:**
  drop the single `SetValue("TrackEvent", …)` line; the parents-table entry
  keeps the interface global (illegal constructor) and engine-fired
  addtrack/removetrack branding is unaffected (JsTrackEvent brands via
  InterfaceName). Modern `interfaces/TrackEvent/constructor.html` stays
  reclassification-pending either way.
- **Parents chain — target**: REC WebIDL parents — TextTrack/TextTrackList/
  TextTrackCue : EventTarget, TrackEvent : Event, TextTrackCueList plain
  (null parent). Insertion splits the `HTMLTrackElement/HTMLParamElement` line;
  null-parent entries carry no ordering constraint; `TrackEvent: 'Event'`
  appears after `Event` in the table (Event is declared first) ✓.
- **HTMLTrackElement statics — target** (§4.7.9 readyState constants
  NONE/LOADING/LOADED/ERROR on both interface object and prototype per the
  bootstrap's statics mechanism).

### R3 — s8-b2 canvas diffs — CORRECTION RECORD (amended application)

**Correction history (transparent record).** S3 initially applied the UNAMENDED
`s8-b2-canvas-globals.diff` (the version merged to main at Window 1), which registered
`ImageData` + `Path2D` globals; the measured `imagedata.html` 7/7 green was reported.
The integrator then ruled ( §6, 2026-12-22) that the **ImageData constructor is
post-target** (2014 creation path is `createImageData()`) and that S8 had amended the
diff. S3 pulled the amended diff from `vibe/webvtt-text-track-surface`, reverted the
ImageData registration, and re-measured. The integrator then REFINED the ruling per
S2's analysis (rulings-batch-s2-3.md item 5): the ImageData **interface** (prototype,
TypeMap branding) is **2014-target** (§4.11.4.2 — `createImageData()`/`getImageData()`
return ImageData instances needing branding); only the **constructor** is post-target;
the KnownInterfaces entry is removed (cross-realm proxies must not resolve it as a
constructor); Path2D is 2014-target in both (Canvas 2D Context CR Aug 2014, cited by
REC §4.11.4) and lives in the split-out `s8-b4-path2d-global.diff`.

**Retraction.** The `imagedata.html` 7/7 green measured with the unamended diff was
**false evidence** — post-2014 surface exposed as 2014-target, exactly the silent
absorption §4.6 prohibits. It is retracted; the file is back to red (0/7) in the
amended state, ruled post-target (marker S8-B4-IDC per the amended diff).

**Final applied state (JsEngine.cs):**
- `SetValue("Path2D", typeof(Media.JsPath2D))` — kept, re-cited to s8-b4-path2d-global.
- `SetValue("ImageData", …)` — **absent** (post-target constructor).
- Parents rows `ImageData: null, Path2D: null` — **both present**: the interface row
  gives the prototype + illegal-constructor global, which is the correct 2014 shape
  for a non-constructible interface (`new ImageData(...)` throws TypeError
  "Illegal constructor", NOT ReferenceError).
- `HTMLCanvasElement: { width: 'canvasWidth', height: 'canvasHeight' }` forwarder —
  kept (amended comment); answers undefined until S2's `s8-b2-canvas-element`
  companion adds the host properties.
- **New gap flagged (PR-S3-8)**: `createImageData`/`getImageData`/`putImageData` do not
  exist anywhere on main (grep-verified) — the 2014-target creation path is unimplemented
  although S8's `JsImageData` backing type exists. Custody: S8 (context surface) / S2
  (element entry points). Filed in the patches doc.

**Both-ways re-measurement (amended binaries):** pins 9/9 — including
`ImageData_InterfacePresentConstructorAbsent` (`typeof ImageData === 'function'`,
`new ImageData(1,1)` → TypeError illegal-constructor, prototype toStringTag
`[object ImageData]`) and the retracted-construction pin replaced by absence-of-
constructor assertions. WPT slice (40 files): `imagedata.html` **fail 0/7** (retracted
green gone), `historical.html` **21/22 subtests** (only the ruled post-target
"ImageData support for resolution" subtest red — exactly the amended diff's mixed
ruling), `HTMLTrackElement/readyState.html` pass 2/2, `TrackEvent/createEvent.html`
pass 1/1, `TrackEvent/constructor.html` 1/2 (red subtest fails on
`video.addTextTrack` not a function — S2's pending jsElement-texttracks companion).
Canary on amended binaries: 155/155, baseline 58/58 held, 0 regressed.

### R4 — S6-P4: fetch shim Request.BlobRef routing (shim half applied defensively)

S6's `url-with-fetch.any.js` re-run stands at 14/16 on their tree; the remaining
subtests need the shim to route a Request object's blob reference (File API §6.6:
a Request takes a reference to the blob when it receives a blob: URL, so
`fetch(request)` succeeds after `revokeObjectURL`). **Ruling: target** — reviewed-queue
File API behavior (S6's rulings-batch-s6-3.md §2); the shim half is S3 custody.

**Dependency:** S6's native half (JsRequest.BlobRef capture + blob-aware entry point +
JS exposure hook) is uncommitted on their worktree — verified absent on main
(`JsRequest` there exposes only ctors + `clone()`; no `url`, no `toString`, no
`BlobRef`). The shim half was therefore applied **defensively**: it supports both
exposure hooks S6 proposed (`__blobRef` hidden property or `__getBlobRef(request)`
global) and both native entry shapes (4th `__nativeFetch` argument — extra args are
ignored by the current 3-parameter binding — or a `__nativeFetchWithBlob` entry
point), extracts the URL from `request.url`/`request.Url` when `String(request)`
yields "[object Object]", and degrades to the exact pre-S6-P4 string path when no
native hook exists.

**Measured on main + shim half** (`s3-urlwithfetch-s6p4.json`): url-with-fetch.any.js
**13/16** — the 3 reds are all native-side: the 2 Request-BlobRef subtests (S6-P4) plus
"Revoke blob URL after calling fetch" (fetch-call-time blob capture, also in S6's
batch-4 native work). Pin `Fetch_RequestInputDegradesToTypeErrorRejection` holds the
degraded contract (Request input → TypeError rejection, never a synchronous throw);
batch-5 fetch pins 8/8 confirm the S6-P3 behavior is preserved through the rewrite.
**S6 action:** land the native half (any of the supported hooks) and re-run
`^FileAPI/url/url-with-fetch.any.js` — expected 16/16 then.

## 2. Application (edits, all in JsEngine.cs unless noted)

1. b1 SetValue: `TextTrackCue`/`TrackEvent` after the TextEvent registration.
2. b1 parents: five text-track rows splitting the HTMLTrackElement line.
3. b1 statics: `HTMLTrackElement` readyState constants after MediaError.
4. b4 SetValue: `Path2D` only after IntersectionObserver (ImageData constructor
   absent per the §6 ruling — see R3 correction record).
5. parents: `ImageData: null, Path2D: null` at the table end (ImageData row kept
   per the refined interface/constructor split — R3).
6. b2 obsoleteProps: `HTMLCanvasElement` width/height forwarder as first entry.
7. S6-P4: fetch shim rewritten with a `settle` helper + defensive Request/blob-ref
   routing (R4).

## 3. Verification (final, amended binaries + S6-P4 shim half)

- Build `dotnet build Lite.sln -c Release -m:2`: 0 errors.
- Pins `Html5BatchS3Batch6Tests`: **10/10** (incl. the S6-P4 degraded-path pin;
  pre-fix 0/8 measured on the merged tree by reverting JsEngine.cs only —
  ReferenceError on every global; the ImageData pin was re-shaped twice by the
  ruling corrections above).
- Regression: `Html5BatchS3Batch5Tests` 8/8 on merged tree and on amended binaries.
- Units: EventLoop 11, Events 22, QuickJsBridge 20, S3Events 14, InteropPatch 8,
  DomAuthority 37, Iterable 10, Image 3, FormDataEntryList 4, FetchSurface 11 — all
  green; newly merged classes WindowOpen 18/18, SelectionApiDepth 13/13, TextTrack
  26/26, CanvasScript 15/15, BlobUrlFetch 7/7, Sandbox 8/8.
- Canary (`s3-canary-amended.json`): **155/155, baseline 58/58 held, 0 regressed**.
- S8 WPT slice both-ways: pre-application 0/40 → unamended 4 flips (incl. the retracted
  imagedata 7/7) → **amended final: imagedata.html fail 0/7 (post-target, cited),
  historical.html 21/22 subtests, readyState.html pass, createEvent.html pass**.
- S6-P3 headers half end-to-end: blob: fetch returns `text/plain|true|null` through
  the shim headers (S6's native contentType merged in Window 1) — pin
  `Fetch_BlobUrlExposesContentTypeThroughShimHeaders`.
- url-with-fetch.any.js on main + S6-P4 shim half: **13/16**
  (`s3-urlwithfetch-s6p4.json`); the 3 reds are native-side (S6 batch-4) — see R4.
- dom/events cluster rerun on final binaries: see §6.
- ES2020 supervisor: re-run on the quiet committed tree after commit; result in the
  batch report to the coordinator.

## 4. Flips / co-signs

No manifest edits by S3. The integrator's §6 rulings reclassified
`the-canvas-element/imagedata.html` post-target (S8-B4-IDC) and historical.html's
ImageData-resolution subtest post-target; S3's application follows those rulings and
cites them rather than absorbing them. New globals added: TextTrackCue, TrackEvent,
TextTrack, TextTrackList, TextTrackCueList, Path2D, ImageData (interface-only).

## 5. P1 investigation — merge-introduced dialog regression (routed to S4)

**Symptom (S2's flag, confirmed):** `DomTests.Dialog_ShowCloseAndReturnValue` fails on
merged main `7a4d2583` — assertion "close() fires a close event" (`closed == 1` reads
0). All other assertions in the test pass (show/close/returnValue work).

**Bisect (control worktrees, single-test runs):**
- pre-window `89bb5d14`: **PASS**;
- merge probes `d301bafe` (S7+S8+S2), `a4d0d7c0` (+S5+S6), `35f5cf5a` (+S1+S3): all
  **PASS**;
- pure merged main `7a4d2583` (+S4): **FAIL**.
→ Merge-introduced by **S4's branch** (the final merge commit). S4's delta touches only
`JsWindow.cs` (+371), `JsWindowProxy.cs` (+123), tests and docs — zero on S3 custody
files, JsElement.cs, or Parser.cs.

**Root cause (probe-verified on pure merged main):** S4's batch-14 `window.closed`
implementation registers an **own getter-only accessor on globalThis**
(`Object.defineProperty(globalThis, 'closed', { configurable: true, get: __closedGetter })`).
The dialog test declares a top-level `var closed = 0` (which becomes a global property)
and its listener increments it; with an own getter-only accessor present, the sloppy-mode
assignment is silently ignored and reads return S4's getter value (`false` — no auxiliary
record). Probe evidence on merged main: the close macrotask lands (`HasPendingTasks`
true), a direct `dispatchEvent(new Event('close'))` fires the listener (count 1), and
draining fires the queued close (count 2) — **the event machinery is intact; only the
global `closed` name collides**.

**Custody / recommended fix (S4, JsWindow.cs):** define `closed` on `Window.prototype`
(WebIDL places the attribute on the Window interface; a global `var closed` then shadows
it exactly as in real browsers) instead of as an own globalThis accessor. Alternative:
any placement that lets top-level `var closed` create a normal global data property.
Test-side renaming would mask the engine-semantics issue (real pages hit the same
collision). Related architectural class: design-prototype-projection.md agenda 3.

**S3 action:** none in custody (S3 files untouched by S4's delta; the failure reproduces
on pure merged main without any S3 edit). Reported to the integrator for S4 routing.

## 6. dom/events cluster (final binaries)

`s3-run-final.json` on the amended committed-candidate binaries: **50 pass / 48 fail /
40 empty of 138 — per-path outcomes IDENTICAL to the pre-window report
(`s3-run-b5.json`), zero transitions; baseline 30/30 in-scope held, 0 regressed,
0 missing.** The Window-1 merge plus the amended S8 application caused no dom/events
regression. (An earlier cluster run was stopped mid-flight to free DLL locks for the
ImageData correction; dom/events was grep-verified canvas-free, and the final run above
is on the final binaries.)
