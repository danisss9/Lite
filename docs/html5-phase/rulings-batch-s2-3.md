# S2 Batch 3 — Ruling Sheet (post-Integration Window 1)

**Base**: new main `7a4d2583` (all 8 branches merged)
**Branch**: `vibe/s2-batch3-urlutils-domcodes`
**Commits**: `e7f47df0`, `6e6e6918`, `fa47b279`, `402f6a31`, `3ba9eff6`

## Items processed

### 1. S8 entry-point diffs (4 companion diffs) — `target`
Applied all four S8 diffs. Two applied cleanly via `git apply`; two WebIdlInterfaces
diffs required manual merge (batch 1 changes shifted line numbers).

- **s8-b1-jsElement-texttracks.diff**: `textTracks`/`addTextTrack` on media elements,
  `track`/`kind`/`srclang`/`label`/`default` on TRACK, `readyState` tag-split.
  REC §4.7.10/§4.7.9. **Ruling: target.**
- **s8-b1-webidl-typemap.diff**: TextTrack/TextTrackList/TextTrackCue/TextTrackCueList
  TypeMap + KnownInterfaces entries. **Ruling: target.**
- **s8-b2-canvas-element.diff**: `getContext` options conversion, `toDataURL`/`toBlob`,
  `canvasWidth`/`canvasHeight` reflection. REC §4.11.4. **Ruling: target.**
- **s8-b2-webidl-typemap.diff**: ImageData/Path2D TypeMap + KnownInterfaces.
  **Ruling: target with amendment** (see item 5).

### 2. PR-S3-7: DomCodes table incomplete — `target`
`JsErrors.DomCodes` was missing SecurityError (18) and DataCloneError (25), causing
same-realm throws to report `code=0`. Completed the full WebIDL legacy error-code
table (codes 1-25). **Fix**: commit `e7f47df0`.

### 3. PR-S5-5: JsRange.toString() same-text-node offset — `target`
LayoutNode fallback path read `text[..EndOffsetField]` when start == end, ignoring
`StartOffsetField`. Range (text,1)-(text,3) on "hello" returned "hel" instead of "el".
**Fix**: commit `6e6e6918` — reads `text[StartOffsetField..EndOffsetField]` when
start == end. DOM §5.5 stringification.

### 4. S6-P1: URLUtils mixin — `already done` (stale request)
The URLUtils mixin on `a`/`area` (S2 custody, JsElement.cs) was already landed in
commit `15fe7e70`. All 8 members + `href`/`username`/`password` delegate to `JsUrl`.
The ~2,100 url/ subtest figure is stale — the remaining failures are all in
`JsUrl.cs` parsing (S6 custody: tab/newline stripping, non-special scheme origin,
base URL resolution, opaque path normalization, authority validation).
**Action**: filed patch request `s2-b3-s6-jsurl-parsing.md` to S6.

### 5. ImageData constructor ruling — `post-target` (coordinator)
Coordinator ruled the ImageData global constructor post-target. Amended my
WebIdlInterfaces changes:
- **TypeMap row KEPT**: ImageData the interface exists in 2014 REC §4.11.4.2
  (`createImageData()`/`getImageData()` return ImageData objects needing branding)
- **KnownInterfaces entry REMOVED**: cross-realm proxies must not resolve 'ImageData'
  as a constructor
- **Path2D KEPT** in both (ruled 2014-target)
**Fix**: commit `3ba9eff6`.

### 6. S1 attribute-NS mirror casing — `already fixed`
S1's request (`s1-b14-s2-attribute-ns-mirror-casing.md`) was based on stale analysis.
Batch 1 commit `3fa813a7` already fixed this: `setAttributeNS` skips the
`Node.Attributes` mirror when `DomNode is IElement`. Verified: case.html 285/285 PASS.

### 7. PR-S5-7: Selection wrapper identity — `architectural` (design review)
`JsDocument` and `JsElement` are unrelated types with separate wrapper caches.
`JsElement.For` returns `JsElement`; the `document` global returns `JsDocument`.
Fixing wrapper identity for document-node boundary points requires an architectural
decision (4 options documented in `s2-b3-s5-pr-s5-7-response.md`). Same class as S3's
prototype-projection design item. **Action**: filed for integration window design
review. Commit `fa47b279`.

### 8. S7 computed-style: unicodeBidi — `target` (partial)
Added `unicodeBidi` property to `JsComputedStyle` with initial value `normal`
(CSS 2.1 §17.6.1). The UA stylesheet rules for bdo/bdi (`unicode-bidi: bidi-override/
isolate`) remain S1/S7 custody — `unicode-bidi-ua-rules.html` 130/130 failures need
those rules. **Fix**: commit `402f6a31` (S2 half only).

## Verification

- Build: 0 errors (all commits)
- Units: Dom 100 passed / 1 failed (pre-existing `Dialog_ShowCloseAndReturnValue`
  from merge, S3/S4 custody — not caused by S2 changes); Range 25/25
- case.html: 285/285 PASS
- selection/stringifier.tentative.html: PASS
- selection/toString-ff-bug-001.html: PASS
- Canary: not run (machine under heavy load from 7 other agents, 12+ dotnet processes)

## Files changed this batch

| File | Change |
|------|--------|
| `JsElement.cs` | S8 text tracks + canvas entry points |
| `WebIdlInterfaces.cs` | S8 TypeMap + KnownInterfaces (text tracks, canvas); ImageData KnownInterfaces removed |
| `JsErrors.cs` | Complete DomCodes table (codes 1-25) |
| `JsRange.cs` | toString() same-text-node start offset fix |
| `JsComputedStyle.cs` | unicodeBidi property + initial value handling |
| `docs/html5-phase/patches/s2-b3-s6-jsurl-parsing.md` | Patch request to S6 |
| `docs/html5-phase/patches/s2-b3-s5-pr-s5-7-response.md` | PR-S5-7 design review response |
| `docs/html5-phase/rulings-batch-s2-3.md` | This file |
