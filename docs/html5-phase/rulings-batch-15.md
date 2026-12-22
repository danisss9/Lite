# Batch 15 rulings — S8 batch 4: minimal drawSystemFocusRing + encoding residuals + media remainder

S8 (Media, encoding & canvas), branch `vibe/webvtt-text-track-surface`, on integrated main
`8a42293a` (+ S8 post-window commits). Written before the code, per truth rules §4.6.

## 1. drawSystemFocusRing — integrator scope ruling (2026-12-22), recorded before coding

**Ruling (integrator, 2026-12-22):** drawSystemFocusRing **is** a 2014 REC obligation
(§4.11.4, via the Canvas 2D Context W3C CR of August 2014 that the REC references).
Scope: (a) the API surface — method exists, accepts args, doesn't throw — is 2014-target,
implement it; (b) the system focus ring's color/appearance is OS-chrome and
**profile-excluded**. "Implement minimal version with default color."

**Citation basis:** REC §4.11.4 → Canvas 2D Context CR Aug 2014 (same CR-2014 basis as the
Path2D adjudication; the pinned snapshot is not fetchable from this environment — w3.org
blocks automated access — so the CR-2014 basis is recorded as the citation per the
integrator's standing instruction). The 2014-era signature is
`void drawSystemFocusRing(Element element)` — one required Element argument.

**WPT visibility survey (before coding):** the only vendored WPT page mentioning
drawSystemFocusRing/drawCustomFocusRing is
`html/semantics/embedded-content/the-canvas-element/historical.html`, which asserts their
*absence* — those two subtests are ruled post-target (S8-B4-HIST: the absence tests the
post-2014 removal). **No WPT page asserts the method's presence**, so this implementation
is obligation-driven engine work pinned by unit tests, not WPT-driven; no manifest entry
goes green from it directly.

**Design decisions (S8, within the ruled scope):**
1. Method placement: `JsCanvasContext2D.drawSystemFocusRing(JsValue element)` — my custody
   file; one parameter matches the 2014-era arity, so the host binder's arity-only
   selection binds `ctx.drawSystemFocusRing(el)` and rejects zero-arg calls.
2. Scope (a) implemented literally: the method exists, accepts the argument, and does not
   throw — including for null/undefined (the ruling's scope text is "accepts args, doesn't
   throw"; no validation-throwing behavior was ruled, so none is added).
3. Scope (b): the paint uses a **default color constant** (documented in code) instead of
   OS system colors, which are profile-excluded. The ring geometry is best-effort around
   the argument element's layout bounds when they are trivially unwrappable from the
   JsValue; otherwise the paint is a documented no-op. Appearance is profile-excluded, so
   no pin asserts pixels — pins assert the API surface only.
4. **drawCustomFocusRing existence is UNRULED** — the adjudication ruled only its absence
   assertion post-target (grouped with drawSystemFocusRing's removal commit) and named
   only drawSystemFocusRing as the obligation to implement. Not implemented; flagged for
   the integrator. If ruled a 2014 obligation too, it is the same minimal pattern with its
   2014-era two-argument shape.
5. Pins (unit, my custody test file): method exists on the context; accepts an object
   argument without throwing; accepts null/undefined without throwing (per scope (a));
   arity-1 binding shape preserved. Live-engine verification waits for the S2 getContext
   wiring (same cadence as batch 2: "verified by the WPT entries once the patch requests
   land").

## 2. Encoding residuals — survey census (run pending, rulings to follow)

Manifest census (2026-12-22, post-window manifest): 116 included/mixed `encoding/`
paths. **34 legacy-mb `-decode` pages are the shard-scheduled chunked decode families —
excluded from all S8 runs per the program rule** (the decode floor is green; only
throughput remains, integrator-scheduled). **82 paths are S8 survey scope:**

- **68 legacy-mb `-encode` pages** (euc-jp 10, iso-2022-jp 10, shift_jis 15, euc-kr 15,
  big5 16, schinese 2): `-encode-form-*` exercise form submission through S5's
  `FormEncoding.LabelResolver` seam — where S8's encoders (Big5, EUC-KR, Shift_JIS,
  EUC-JP, ISO-2022-JP, GBK, gb18030 — all implemented and unit-pinned) plug in;
  `-encode-href-*` exercise the URL serializer — the S2 URLUtils + S6 JsUrl
  document-charset chain (cross-lane gate, as ruled for the schinese encoder pages).
- **14 single pages**: `bom-handling.html`, `eof-shift_jis.html`, `eof-utf-8-one/two/
  three.html`, `remove-only-one-bom.html`, `utf-32.html`, `utf-32-from-win1252.html`
  (decoder BOM/EOF handling — S8 custody: `WhatwgLegacyDecoders.cs`),
  `sniffing.html` (S8 custody: `EncodingSniffer.cs`), `replacement-encodings.any.js`,
  `unsupported-encodings.any.js`, `unsupported-labels.window.js` (label resolution —
  S8 custody: `EncodingLabels.cs` + decoders), `big5-encoder.html`,
  `iso-2022-jp-encoder.html` (encoder pages — href-chain-gated, S8 encoders underneath).

Survey method: `@file` list of the 82 paths, `--baseline C-pass.txt`, report
`artifacts/s8-b4-encoding-survey.json`; per-family rulings (target / post-target /
harness / engine / cross-lane gate) are filled from the run results **before** any
encoding code is written. The pinned-deferred ISO-2022-JP half-width katakana table
defect (rulings-batch-2.md) stays deferred and out of scope.

## 3. Media remainder — family census from the post-fix cluster run (311 failures)

Census of `artifacts/s8-b4-run.json` failures by custody (verified against the code:
the HTMLMediaElement wrapper lives in **S2's** `Lite/Scripting/Dom/JsElement.cs`;
S8 custody is the backend layer `Lite/Media/**` behind it — `IMediaBackend`:
Duration/CurrentTime/Volume/Muted/Paused/Ended/ReadyState/CurrentFrame/Load/Play/Pause):

- **Entry-point gates (cross-lane, S2/S3 apply the s8-b1-* diffs):** 128
  `track/track-element`, 10 `interfaces/HTMLElement` (addTextTrack "not a function"),
  6 `interfaces/TextTrack`, 5 `interfaces/TextTrackList`, 2 `interfaces/TrackEvent`,
  and media-elements `historical.html`'s TextTrackCue-constructor subtest.
- **S2 canvas-element diff gate (cross-lane):** 56 `the-canvas-element` failures
  (toDataURL/toBlob "not a function", width/height reflection).
- **S2/S6 URL-charset chain (cross-lane):** 2 schinese encoder pages.
- **Permissions-policy surface (outside S8 custody):** all `autoplay-*` families
  (`simulateGesture` undefined, `document.permissionsPolicy` undefined).
- **Harness manual requirement (harness lane):** all `*-manual.html` (UNSUPPORTED
  manual/window).
- **S2 wrapper side (`JsElement.cs`, verified by grep):** `networkState_*`
  (constants/values), `mime-types`/`canPlayType`, `error-codes/error.html` (`error`
  property), `location-of-the-media-resource` (`currentSrc`), `audio_volume_check`
  (volume setter validation), `controlsList.tentative`, event-order assertions.
- **S8 backend side (`Lite/Media/**`, IMediaBackend semantics):** Load/Play/Pause
  simulation — readyState progression, loadedmetadata/canplay firing from `Load`,
  CurrentTime/seek semantics (`media_fragment_seek.html` expected 4 got 0),
  Ended/loop behavior (`played-loop.html`, `audio_loop_base.html`), duration hint.
  Several `event_*` timeouts may be wrapper orchestration rather than backend —
  each family needs a joint wrapper+backend trace before any fix; no media code is
  written until those traces rule per family.
- **New reclassification candidate (flagged, not filed):** media-elements
  `historical.html`'s "TextTrackCue constructor should not be supported" subtest
  contradicts the 2014 REC, which HAS the constructor (§4.7.10.12.5, retained per W3C
  Bug 21851) — a post-2014 VTTCue-era assertion. Candidate for the review-script
  pattern with the integrator's go-ahead (manifest is shared custody); not filed yet.
