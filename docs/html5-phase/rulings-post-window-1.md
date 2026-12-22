# Post-Integration-Window-1 record — S8 (Media, encoding & canvas)

Branch `vibe/webvtt-text-track-surface`, re-based on new main `7a4d2583` (fast-forward; all S8
commits were already ancestors via the Phase-1 merge). Written per truth rules §4.6 — every
reclassification below traces to an integrator ruling; nothing was absorbed silently.

## 1. Re-base and build state

- `git rebase main` fast-forwarded the branch to `7a4d2583` (S8's batch 1–3 commits merged
  clean in Phase 1; integrator smoke tests confirmed TextTrack 26/26, Encoder 17/17 on new
  main). Full solution build on the re-based tree: 0 errors. Unit filters: WhatwgEncoder
  17/17, Encoding 53/53 (two tests arrived via other lanes' merges), TextTrack 26/26,
  Media 19/19, Canvas 24/24, CanvasScript 15/15.

## 2. Reclassifications applied (all four, integrator go-aheads issued post-window)

Manifest `Lite.Conformance/Wpt/html5-applicability.json` — script-applied only, never
hand-edited; every script dry-run-default, idempotent by marker, formatting-preserving
writer, structural invariants checked before write. All four verified idempotent on re-run.

| Script | Marker | Entries | Result |
| --- | --- | --- | --- |
| `review-s8-b3-gb18030-2022-post-target.py` | S8-B3-ERA | 2 | gbk-encoder.html + gb18030-encoder.html marked **mixed** with complete subtest inventories (49 assertions/18 post-target; 254/19). Ruling: REC §8.2.2 pins the 2014-era Encoding snapshot (GB18030-2005); the reclassified subtests assert the GB18030-2022 index revision. |
| `review-s8-b1-vttcue-post-target.py` | S8-B1 | 28 | track-element/interfaces entries reclassified included → **post-target** with per-entry citations: they construct every cue via `new VTTCue(...)`, the WHATWG living-standard name; the 2014 REC surface is TextTrackCue (§4.7.10.12.5). |
| `review-s8-b4-getcontext-options-post-target.py` | S8-B4-GCO | 1 | `the-canvas-element/2d-getcontext-options.html` → **post-target**. Ruling §6 item 1: "Canvas 2D Context dictionary member postdates the 2014 REC's referenced snapshot." The single subtest asserts the five-member conversion order (alpha, colorSpace, colorSpace toString, desynchronized, willReadFrequently); a 2014-target engine converting only 2014-era options cannot satisfy it. |
| `review-s8-b4-imagedata-ctor-post-target.py` | S8-B4-IDC | 2 | `the-canvas-element/imagedata.html` → **post-target** entry-level (all 7 subtests construct via `new ImageData(...)`, names inventoried in the reason). `the-canvas-element/historical.html` → **mixed** with a 22-subtest inventory: only "ImageData support for resolution" is ruled post-target (§6 item 2: "ImageData constructor postdates the 2014 REC; 2014 creation path is createImageData()"); the other 21 stay included with an explicit pending-adjudication reason. |

Manifest totals after all four: 12,575 entries — included 5,412, post-target 5,714,
mixed 4, regression-only 23, profile-excluded 1,422. None of the reclassified paths are in
`C-pass.txt`, so no baseline path was reclassified out from under the zero-losses gate.

**Deviation from the ruling's letter, flagged for override**: §6 item 2 says "reclassify
manifest-included entries asserting `new ImageData()` as post-target" (entry-level).
`historical.html` asserts the constructor in exactly one of its 22 subtests; wholesale
entry-level reclassification would have dropped 21 historical-absence assertions, some of
which are 2014-target-consistent. The mixed instrument (precedent: Event-defaultPrevented.html,
then S8-B3-ERA) reclassifies exactly the ruled subtest and preserves the rest. If the
integrator prefers entry-level, the override is a one-line change to the script plus a re-run.

## 3. §6 ruling — implementation-side disposition

- **ImageData constructor**: no global registration exists on the re-based tree (S3 had not
  yet applied the batch-2 globals diff). `JsImageData` stays in S8 custody
  (`Lite/Media/Canvas/CanvasScriptTypes.cs`) as the createImageData backing type, per the
  ruling. The pending patch `docs/html5-phase/patches/s8-b2-canvas-globals.diff` is **amended
  in place** to drop the ImageData registration; S3 must apply the amended file only.
- **getContext options members**: the engine converts only `alpha` (`alpha: false` → opaque
  backing store, `Lite/Scripting/Dom/JsCanvasContext2D.cs`, pinned in
  `Lite.Tests/CanvasScriptTests.cs`) — a 2014-era basic option, which the ruling keeps
  target. No modern member (willReadFrequently/colorSpace/desynchronized) is converted, so
  no implementation change was needed.
- **Path2D global**: initially held (no verified 2014-era evidence on my side), then RULED
  2014-TARGET by the integrator (§6.1) — the registration lives in
  `docs/html5-phase/patches/s8-b4-path2d-global.diff` (HOLD lifted), to be applied by S3
  with the next batch together with the S2 typemap branding. `JsPath2D` stays in custody
  regardless — the backing type is not the question; global exposure as 2014-target surface
  was. Until S3 applies it, `the-canvas-element/historical.html` reports 0 subtests (its
  setup() constructs `new Path2D()` and throws).

## 4. Flags for integrator adjudication — RESOLVED 2026-12-22 (see §6)

The three flags raised in §2/§3 were adjudicated by the integrator the same day; §6 records
the rulings and their application. Remaining open engine-work item tracked there:
drawSystemFocusRing/drawCustomFocusRing existence (2014 obligation, not implemented).

## 5. Evidence runs — COMPLETE, zero losses

All runs on the final committed state (2fe59ad2), clean tree, `completed: True` in every
report. First cluster attempt (process-4967a6f8a56f-08e2ceb5fcf4dd784066004d) died mid-run
with exit 127, no report written, no error text in its output, tree clean — consistent with
external interference while 29 foreign dotnet processes were active post-window; the re-run
on the identical committed state completed cleanly, so no runner defect is indicated.

| Run | Report | Result |
| --- | --- | --- |
| Cluster (schinese + media-elements + canvas) | `artifacts/s8-post-window-run.json` | exit 0, **44/355 reviewed passed; baseline 42/42 in-scope passing paths held (0 regressed, 0 missing)**. The 30-test drop from the pre-window 385 is exactly the reclassified entries now skipped by the runner (28 VTTCue + imagedata.html + 2d-getcontext-options.html) — the reclassifications take effect as designed. Remaining reds are the expected cross-lane gates (s8-b1-*/s8-b2-* entry-point diffs not yet applied by S2/S3; schinese encoder bytes pending the S2 URLUtils + S6 JsUrl document-charset chain). |
| Canary | `artifacts/s8-post-window-canary.json` | exit 0, **155/155 passed; baseline 35/35 held (0 regressed, 0 missing)** — no recurrence of the batch-3 execution-timing/081.html load-flake. |

Unit filters on the re-based tree (pre-run): WhatwgEncoder 17/17, Encoding 53/53, TextTrack
26/26, Media 19/19, Canvas 24/24, CanvasScript 15/15; full solution build 0 errors.

## 6. Integrator adjudications (2026-12-22, second ruling message) — applied

1. **Path2D era status: 2014-TARGET.** Ruling basis: Path2D was in the Canvas 2D Context W3C
   Candidate Recommendation of August 2014, the specification REC §4.11.4 references for 2D
   context APIs; the Path2D constructor and the CanvasRenderingContext2D Path methods are
   2014-era surface. Citation recorded as the CR-2014 basis per the integrator's instruction
   (the pinned snapshot is not fetchable from this environment — w3.org blocks automated
   access; no re-route attempted). Applied: `s8-b4-path2d-global-HOLD.diff` renamed to
   `s8-b4-path2d-global.diff` with the HOLD lifted and the citation in its header; the
   amended `s8-b2-canvas-globals.diff` and `s8-b2-webidl-typemap.diff` headers updated to
   match (the typemap body is unchanged — its ImageData branding entry still brands
   createImageData-produced objects, which is 2014-target; only the global constructor was
   ruled out). S3/S2 apply these with the next batch.
2. **historical.html subtests ruled individually** — applied via
   `scripts/review-s8-b4-historical-adjudication.py` (marker S8-B4-HIST, dry-run default,
   idempotent, invariant-checked; the adjudication message is the apply go-ahead):
   - `drawSystemFocusRing` absence → **post-target** (it WAS in the 2014 REC surface; the
     absence assertion tests the post-2014 removal). `drawCustomFocusRing` ruled with it
     (same removal commit ff07c6d per the file's own comment) — flagged in the subtest
     reason so the integrator can split it if intended otherwise.
   - `ImageBitmapRenderingContext support for transferImageBitmap` → **post-target**
     (bitmaprenderer added to the Canvas 2D spec in 2015+).
   - The four Path-related subtests (`Window support for Path`, the three `Path2D support
     for add*`) → **included, 2014-target** (CanvasPath methods in the 2014 CR).
   - The remaining 14 pre-2014-removal absence assertions + the
     CanvasRenderingContext2D-constructors TypeError assertion → **included**
     (2014-target-consistent as written; unopposed by the adjudications).
   - `ImageData support for resolution` remains post-target (S8-B4-IDC).
   Final inventory: 4 post-target of 22 subtests.
3. **Subtest-level mixed instrument: APPROVED** — "more precise than the entry-level
   letter… exists exactly for this case". The §2 deviation note is thereby resolved as an
   approved design choice, not an open deviation; the override reason (wholesale
   entry-level reclassification would have dropped 21 individually-rulable absence
   assertions) is recorded here and in the S8-B4-HIST script docstring.
4. **drawSystemFocusRing engine gap tracked** (per the ruling: the 2014 obligation that it
   EXISTS is engine work, not a reclassification): neither drawSystemFocusRing nor
   drawCustomFocusRing is implemented in `Lite/Scripting/Dom/JsCanvasContext2D.cs`
   (grep-verified 2026-12-22). Added to the S8 engine queue for batch 4+ — note the 2014
   REC §4.11.4 surface includes drawSystemFocusRing(element) with its focus-ring semantics;
   implementation needs an integrator-confirmed scope ruling before coding (the REC text
   ties it to system focus rings, which the Lite paint path may not model).

## 7. Post-merge full-suite failures — root cause and custody split (2026-12-22)

S1's post-window full unit run (and S8's reproduction on main 8a42293a + S8 branch:
1504 passed / 10 failed) showed three S8-custody failures that pass in filtered runs and
fail only in full-suite order — test-ordering state leakage, not broken tests:

- `CanvasScriptTests.ImageData_WidthHeightConstructor` — got "[object Object]"
- `CanvasScriptTests.ImageData_BufferConstructorRejectsNonObjects` — got "[object Object]"
- `TextTrackTests.CueConstructor_RejectsNaNAndInfinities` — got "[object Object]"

**Root cause (three cooperating halves):**
1. **S3 test isolation**: four S3 batch-5 test files assign `JsEngine.Instance` directly
   with no restore (e.g. `Html5BatchS3EventsTests.cs:23-28` `Parsed` helper) — earlier
   tests leave the singleton pointing at a child-page engine.
2. **S2 root cause**: `JsErrors.cs`'s scalar `Dom`/`Native` overloads consult that
   singleton (lines ~27, ~59) — engine-less errors attach to the stale engine and
   `.Message` projects the error object as "[object Object]". The file's own doc comment
   on the engine-parameterized form states the singleton's realm may not be the right one.
3. **S8 audit item**: `JsTextTrackCue`'s public ctor read `JsEngine.Instance` directly.

**S8 half — implemented and committed** (custody files only): the ctor now captures its
engine from its own `JsValue` arguments (approved JsImageData pattern; conversions
replicate the binder exactly — `AsNumber`/`AsString`; arity unchanged so arity-only
binding is unaffected; all test call sites compile via implicit operators); all S8
singleton fallbacks removed (`RawEngine`, `DispatchLocal`, `getCueAsHTML`); S8 error call
sites migrated to engine-parameterized forms via new `NativeError`/`DomError` helpers, so
live-page errors attach to the correct realm engine. `JavaScriptException` is internal, so
engine-less error construction must go through `JsErrors` — S8 cannot bypass half 2.

**Patch requests filed**: `s8-b4-jsErrors-scalar-singleton.diff` → S2 (scalar overloads
must not consult the singleton; 15 literal scalar call sites census'd for migration);
`s8-b4-s3-test-singleton-restore.diff` → S3 (save/restore or drop the singleton
assignments). The three tests above stay order-sensitive until those land — verified
prediction, reported honestly rather than claimed green.

**Other failures in the same run, triaged**: ~6 were S8-worktree provisioning gaps
(test262/acid/html5lib vendor junctions missing — provisioned 2026-12-22, same mklink /J
pattern as wpt; tree stayed clean); `DomTests.Dialog_ShowCloseAndReturnValue` and
`WebIdlInterfaceTests.InterfaceObjects_ConstructibleAndIllegal` (position 2:
`!(ev instanceof EventTarget)`) are outside S8 custody — flagged to the integrator for
S2/S3 triage.

**Verification run (2026-12-22, on f3e13985/359c0990, clean tree):** full suite
**1509 passed / 5 failed** — exactly S1's numbers. The ~5 vendor-junction failures from
the first reproduction are gone (junctions provisioned); the S8 trio persists exactly as
predicted (they await the S2/S3 halves — `JavaScriptException` is internal so S8 cannot
bypass the scalar overloads); `DomTests.Dialog_ShowCloseAndReturnValue` and
`WebIdlInterfaceTests.InterfaceObjects_ConstructibleAndIllegal` remain outside S8
custody. My half changed no other outcome (1509 passed = S1's passing count).

**Cluster re-measure on the same state** (`artifacts/s8-b4-run.json`, completed: True):
**44/355 reviewed passed; baseline 42/42 held (0 regressed, 0 missing)** — zero outcome
diffs vs the post-window run (0 newly failing, 0 newly passing), so the singleton fix is
WPT-neutral in S8 scope. **hidden→display:none re-measure**: S1's UA-sheet fix (5272f9bd)
was already in the post-window run's base (7a4d2583); the only hidden/display path in S8
cluster scope is `media-elements/ready-states/autoplay-hidden.optional.html`, which fails
on an autoplay-policy **timeout** (`.optional`; it toggles `video.hidden` and asserts
`video.paused` — no getComputedStyle usage). No S8-scope case reads computed display ""
for a hidden element, so no S2 JsComputedStyle patch request is filed from this scope;
specific blocked paths can be re-measured on request. Observation for the harness lane:
the mixed-inventory schinese pages still execute post-target subtests (gbk 48/49,
gb18030 253/254 failed counts include them) — if the intent was execution-level skipping,
the runner does not do that yet.
