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
- **Path2D global**: UNRULED. Split out of the amended globals diff into
  `docs/html5-phase/patches/s8-b4-path2d-global-HOLD.diff` — **DO NOT APPLY** until the
  integrator rules on Path2D's era status. S8 has no verified 2014-era evidence either way
  (MS-HTML5 carries no Path2D page; absence of a documentation page is not absence from the
  REC; w3.org blocks automated access from this environment). `JsPath2D` stays in custody
  regardless — the backing type is not the question; global exposure as 2014-target surface
  is. Consequence while held: `the-canvas-element/historical.html` reports 0 subtests
  (its setup() constructs `new Path2D()` and throws).

## 4. Flags for integrator adjudication (no unilateral action taken)

1. **Path2D era status** — rules the HOLD diff above and historical.html's three
   Path2D-dependent absence subtests (addPathByStrokingPath/addText/addPathByStrokingText).
2. **historical.html's unruled subtests** (carried included-pending-adjudication in the
   S8-B4-IDC inventory): (a) `drawSystemFocusRing`/`drawCustomFocusRing` absence assertions —
   drawSystemFocusRing was in the 2014 REC canvas surface, so asserting its absence binds a
   post-2014 removal (S8 analysis, needs ruling); (b) `Window support for Path` — the
   Path→Path2D rename commit is post-2014 WHATWG history; (c) `ImageBitmapRenderingContext
   support for transferImageBitmap` — bitmaprenderer is post-2014 surface (passes vacuously
   on a 2014 engine via its `if (context)` guard); (d) the pre-2014-removal absence
   assertions (probablySupportsContext, setContext, transferControlToProxy, CanvasProxy,
   commit, context width/height, *HD variants) are 2014-target-consistent as written.
3. **Entry-level vs subtest-level for historical.html** — see §2 deviation note.

## 5. Evidence runs

Post-window cluster baseline + canary are run on the final committed state of this record
(results filled in the commit that follows the runs; see the batch record commit).
