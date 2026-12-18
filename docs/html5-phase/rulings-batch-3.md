# Batch 3 rulings — the `x-user-defined` declaration rule, the encoders' first real reading, and HB4 wave 1 measured complete, Lane C

Branch `vibe/encoding-hb1-floor`, from `main` at `12226d35`. One code commit and this document:

| Commit | Subject | Files |
| --- | --- | --- |
| `fix(html5)` | a meta declaration may not turn on `x-user-defined` | `Lite/EncodingSniffer.cs`, `Lite.Tests/EncodingSnifferMetaTests.cs` (new), `Lite.Tests/EncodingLabelResolutionTests.cs` (one assertion corrected) |

Nothing outside Lane C custody was edited; no `html5.*` status, no applicability manifest, no CSS
suite, no expected-failure list.

## 1. The `x-user-defined` meta rule — decision and citation

**The regression.** Among windows-1252's `<meta>` labels,
`dom/nodes/Document-characterSet-normalization-2.html` lists `x-user-defined`, with the comment
"As we use `<meta>`, x-user-defined will map to windows-1252 per …#documentEncoding". After batch
1's label table, `<meta charset=x-user-defined>` selected the `x-user-defined` encoding itself, so
`document.characterSet`, `inputEncoding` and `charset` answered `x-user-defined` for three
subtests of 339. Batch 1's unit test had asserted exactly the wrong thing, which is why the batch
shipped it.

**The decision: option 1 — the declaration step remaps.** Two clauses sit behind it and neither of
them is the label table:

1. `x-user-defined` is the standard's **user-override** encoding. Its purpose is that a *person*
   can force a byte-preserving 0x80..0xFF mapping from a browser menu; it exists so that
   `document.characterSet` reports it when a user asks for it, not so that content can ask for it.
   Nothing in-band may turn an override on, which is why both the prescan and the "change the
   encoding" step rewrite the name to the fallback encoding.
2. That is the same shape as the rule already implemented beside it: a `<meta>`-declared UTF-16
   decodes as UTF-8 (§8.2.2.1). Both are restrictions HTML puts on top of "get an encoding from
   the Encoding Standard", and both live in `EncodingSniffer.ResolveMeta`, which is the single
   place both meta paths (the 1024-byte prescan and the full-document restart) go through.

Option 2 — reclassify the pinned assertion as post-target — was rejected: the assertion is not
about a new feature, it is about *which encoding a declaration may select*, and window's
`x-user-defined` mapping is in the same table as the UTF-16 entry this build already remaps. If the
UTF-16 remap is an obligation, so is this one.

**What did not change, and must not.** The transport path still resolves `x-user-defined` to
itself, and the decoder still maps the high half to U+F780..U+F7FF. Batch 1's real bug was folding
the label back to windows-1252 *globally*; this fix is declaration-only, and the test file states
both halves next to each other so a future reader cannot collapse them again.

Evidence:

| Check | Result |
| --- | --- |
| `dom/nodes/Document-characterSet-normalization-2.html` | **pass**, 339 subtests (was 3 subtests failing) |
| `dom/nodes/Document-characterSet-normalization-1.html` | **pass**, 315 subtests (unchanged) |
| `Lite.Tests --filter EncodingSnifferMetaTests` | 4 passed (new file) |
| `Lite.Tests --filter Encoding` | **51 passed, 0 failed** |
| `Lite.Tests --filter CssWideKeyword` | 8 passed (the two `StylesheetEncoding_*` `@charset` tests included) |

## 2. The encoders are observable — and where the bytes actually go wrong

Lane A's `HTMLHyperlinkElementUtils` (`36629263`) made `a.search` exist, so the encoder pages reach
an assertion for the first time. This is the first measurement of the encoding cluster that is not
"the page threw before testing anything".

### `*-encoder*` — 5 standalone entries, 1 pass, and that pass proves nothing

| Path | Result |
| --- | --- |
| `encoding/legacy-mb-tchinese/big5/big5-enc-ascii.html` | **pass**, 123 subtests |
| `encoding/big5-encoder.html` | fail, 12/13 subtests: `expected "%26%2340614%3B" but got "%E9%BA%A6"` |
| `encoding/iso-2022-jp-encoder.html` | fail, 11/12: Roman-state vectors (`expected "%1B(J\~s%1B(B…"`) |
| `encoding/legacy-mb-schinese/gbk/gbk-encoder.html` | fail, 48/49: `Euro: expected "%80"` |
| `encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html` | fail, 253/254 |

**The one pass is a false green and must not be counted.** `big5-enc-ascii.html` asserts
`a.search.substr(1) == "x" + output + "x" || a.search.substr(1) == "x" + input + "x"` — it accepts
the *raw input* as success, so it passes whether or not any encoder ran. It flipped because the page
stopped throwing `TypeError`, not because Big5 produced a byte.

### `*-encode-href*` — the split is selection, not bytes

Measured `encoding/legacy-mb-japanese/shift_jis/sjis-encode-href*` (4 entries, 4,000+ subtests):
**every subtest fails, and every failure is a UTF-8 escape**. The exact pair from
`sjis-encode-href-errors-han.html?1-1000`:

```
cjk U+4E02 丂   expected "%26%2319970%3B"   got "%E4%B8%82"
```

`%E4%B8%82` is UTF-8 for U+4E02. If this lane's encoder were being asked, the answer would be the
ASCII numeric reference `&#19970;` percent-encoded as `%26%2319970%3B` — which is what the unit
tests prove it emits. So the string is reaching the URL with the query percent-encoded in **UTF-8**,
not in the document's encoding: the **selection/byte-body** side, Lane A's navigation path
(`Lite/Parser.cs`), exactly as lane B diagnosed. My tables are not on the wire yet.

### `*-encode-form*` — 46 entries, still unreached, and the budget proved it

Lane B's 900 s ceiling (`7a3707a1`) does what it was meant to: `eucjp-encode-form-cseucpkdfmtjapanese.html`
chunks now *run* to completion (74 s and 70 s per 1,000-subtest chunk, where before the page died at
the 10 s wall with nothing measured). They then report:

```
1001/1000 subtests failed: harness status 2; U+A5 ¥ %5C: status 3; U+A7 § %A1%F8: status 3; …
```

**Every subtest is `status 3` — "did not run".** Each subtest submits a form into an iframe and
waits for the navigation; the navigation never settles, so no assertion is reached. The encoder, the
selection and the serialiser are all still unvisited, and the cause is not the budget: the budget
fix is what proved the cause is the iframe submission.

### The split, as asked

| Symptom in the failure text | Where it is | Owner |
| --- | --- | --- |
| `%E4%B8%82`-shaped UTF-8 escapes for a non-ASCII character | the query is percent-encoded in UTF-8 instead of the document's encoding — **selection / byte body** | Lane A (`Parser.cs` navigation body) |
| `%26%23…%3B` where the character *is* encodable, or a wrong code page's bytes | **encoder** | Lane C (2 families still unimplemented: GBK, gb18030) |
| delimiter or case differences (`+` vs `%20`, lowercase hex) | **serialisation** | Lane B |
| `form.action`/`search` assertions failing on the URL itself | **URL** | Lane A |
| every subtest `status 3` | the submission navigation never settles | Lane A + harness |
| every subtest `status 2`/kill budget | page budget | harness (fixed by `7a3707a1`) |

## 3. HB4 wave 1 — measured complete

121 of the cluster's 627 non-`bfcache` entries were measured in batch 2. The other 506 are now
measured too, so every entry in wave 1 has a number:

| Sub-cluster | Entries | pass | Verdict of the residue |
| --- | --- | --- | --- |
| core (img/object/embed/area/frame/video/audio/image-maps) | 121 | **41** | batch 2 §3 |
| `the-canvas-element` | 69 | **11** | §4.1 |
| `the-iframe-element` | 123 | **27** | §4.2 |
| `media-elements` | 314 | **33** | §4.3 |
| **wave 1 measured** | **627** | **112** | |
| `bfcache` | 6 | — | parked (batch 2 §5.1) |

Reports: `artifacts/w2-canvas-before.json`, `w2-iframe-before.json`, `w2-media-before.json` plus the
seven `w2-media-*` shard logs that complete it (see §5), all `--suite html5 --parallel 2–3`.

## 4. Verdicts

### 4.1 `the-canvas-element` — 69 entries, 11 pass, 58 judged

| Group | Entries | Verdict | Clause / owner |
| --- | --- | --- | --- |
| `toDataURL`/`toBlob` absent (`toDataURL*` 21, `toBlob*` 4) | 24 | `target` — **P10** | REC §4.12.5.3 (`toDataURL`), §4.12.5.4 (`toBlob`). The element's script surface lives in `Lite/Scripting/Dom/JsElement.cs` (not Lane C); the *serialiser* belongs in this lane's `JsCanvasContext2D.cs`. |
| `ReferenceError: 'Image' is not defined` (`security.*` 23, `toDataURL.png.complexcolours`) | 24 | `target` — **P7** (already filed) | REC §4.8.1's `Image` constructor. DOM/scripting lane. |
| `getClientRects().length` is 1 for a `hidden` canvas | 2 | `target` — **P10** | `JsElement.getClientRects()` returns one rect unconditionally; a non-rendered element must return none. This is what `canvas-descendants-focusability-002` asserts. |
| `Path2D` absent (`historical.html`) | 1 | `target` | REC §4.12.5.1's `Path2D`; part of the same script surface as P10. |
| `2d-getcontext-options`, `ImageData` validation, `size.attributes.style`, `toBlob` cross-realm | 6 | `target` — **P10** | Canvas script surface: option conversion, `ImageData` argument validation, `width`/`height` reflecting the *attribute* not the CSS box. |
| `canvas-descendants-focusability-006` | 1 | `harness` | `status 2`, no subtests reported. |

Note the shape of this directory: **not one of its 58 failures is a rendering rule.** The canvas
*paint* path (`CanvasRenderer`, `Lite/Drawer.cs`, the replaced-box decorations) already passes every
render comparison the directory contains. What is missing is the element's JavaScript surface, which
is one file outside this lane's custody — hence P10 rather than a batch of fixes.

### 4.2 `the-iframe-element` — 123 entries, 27 pass, 96 judged

| Group | Entries | Verdict | Clause / owner |
| --- | --- | --- | --- |
| navigation / multi-document timeout (`status 2`, kill budget) | 37 | `target` | Multi-document navigation, `location`, history. Not a rendering capability; the same wall as §2's `-encode-form` pages. |
| behavioural assertion (parentage, `sandbox` effects, `javascript:` URLs, `iframe-src-encoding`) | 26 | `target` — split | `iframe-src-encoding.html` is §2.6.4 URL parsing in the document encoding → Lane A (P1(b)); the `sandbox_*` behavioural ones are §4.8.15 sandboxing → navigation lane; `iframe-loading-eager` is §4.8.13 `loading` → not implemented. |
| `.tentative` paths (`sandbox-top-navigation-*`, `*-download*.tentative`) | 16 | `defective` | A `.tentative` WPT test is a proposal outside every Recommendation and cannot carry a 2014 obligation. Extension of **P6** to this directory; also `allow-downloads` post-dates the REC. |
| `sandbox_0*-manual.htm` | 8 | `harness` | `Execution support required: manual/window` — these are manual tests; the runner reports them correctly as unsupported. They should leave the applicable queue. |
| `sandbox_012/015/017/018/019` | 5 | `target` | §4.8.15: `sandbox` is an *unordered set of unique space-separated tokens*; the reflection/validation is missing. DOM lane. |
| `cross-origin-to-whom*`, `sandbox_028` | 3 | `target` | Origin partition of nested browsing contexts; origin capability, not rendering. |
| `iframe_sandbox_iframe_pdf_viewer.html` | 1 | `harness` | "No reference path passed" for a page that loads — the P8 crash/reftest routing class. |

### 4.3 `media-elements` — 314 entries, 33 pass, 281 judged

| Group | Entries | Verdict | Clause / owner |
| --- | --- | --- | --- |
| `track/` + `interfaces/{TextTrack,TextTrackCue,TextTrackList,TrackEvent,HTMLTrackElement}` | **180** | `target` — **P11** | REC §4.8.11–§4.8.13 (`track`, `TextTrack`, `TextTrackCue`, WebVTT). None of this surface exists: every failure is `not a function` / `'TextTrackCue' is not defined`. One capability, 180 entries, and it is not in this lane's custody (script surface). |
| media rendering (`video_*`, `audio_*`, poster, `controls`) | 17 | `target` — Lane C, **blocked** | REC §14.4/§4.8.9. These are render comparisons against a **decoded media frame**; `Lite/Media/**` has no video decoder (only `SimulatedMediaBackend`), so no reference path can match. Batch 2 fixed the rules that do not need a decoder (fallback content, poster sizing); the rest needs a media pipeline. |
| media element API (`event_*`, `volume`, `loop`, `crossOrigin`, `error`, `interfaces/HTMLMediaElement`) | 111 | `target` — engine | §4.8.5–§4.8.10: the resource-selection and event sequence (`loadstart` → `progress` → `loadedmetadata` → `canplay`) does not run for our simulated backend. Real work, not a table. |
| Permissions-Policy `autoplay` (`*permissions-policy*`) | 6 | `post-target` | Permissions Policy post-dates the 2014 REC (it replaced Feature Policy, itself post-REC). Should be reclassified out of `included`; same review as **P6**. |
| `historical.html`, `interfaces/*` constructor oddities | rest | `target` | Script surface, engine lane. |

## 5. Findings

### 5.1 A page can hang the runner, and the kill budget does not catch it

`media-elements/track/track-element/cors/042.html` (and the tail of `media-elements`) stopped the
first 314-entry run dead: no output for eight minutes, process alive, memory flat, no timeout
verdict. The reviewed kill budget is enforced **between** subtests, so a page that spins inside a
synchronous loop, or waits on a fetch that never settles, holds the worker forever. I finished the
measurement by splitting the remaining 95 entries into four hand-made shards and then bisecting the
one that hung, which is not something a lane should have to do.

**Recommendation (harness):** a hard wall-clock kill per entry, independent of the per-subtest
budget, with the entry reported as `timeout` — otherwise one hanging page can cost a whole batch and
the total is silently wrong.

### 5.2 The cost table grew a third shape

Batch 2 reported ~11 min/chunk (decode) and ~8 s/plain path. Two more:
`*-encode-form*` is ~75 s per 1,000-subtest chunk *now that it runs to completion* (it produces
nothing usable — §2.3), and the `track/` pages run ~10–20 s each because each waits on a media
element that never loads. 180 entries at that rate is an hour before any of them can pass.

## 6. Verification

| Check | Result |
| --- | --- |
| `Lite.Tests --filter Encoding` | **51 passed, 0 failed** |
| `Lite.Tests --filter EncodingSnifferMetaTests` | 4 passed |
| `Lite.Tests --filter WhatwgEncoderTests` | 13 passed |
| `Lite.Tests --filter CssWideKeyword` | 8 passed (`StylesheetEncoding_*` intact) |
| `dom/nodes/Document-characterSet-normalization-{1,2}.html` | **2/2 pass** (315 + 339 subtests) |
| wave-1 measurements | §3, all reports kept under `artifacts/` |

No CSS canary this batch: `Lite/Layout/**`, `Lite/Drawer*.cs` and the UA sheet are untouched (the
only product file changed is `Lite/EncodingSniffer.cs`, whose input is a byte stream). The CSS 2.1
gate the integrator ran on the merge result of batch 2 stands.

## 7. Patch requests opened by this batch

**P10 — the canvas element's script surface, in `Lite/Scripting/Dom/JsElement.cs`.** 33 entries.
Needs: `toDataURL(type, quality)` and `toBlob(callback, type, quality)` on the canvas element
(the PNG/JPEG serialisation can live in Lane C's `JsCanvasContext2D.cs`, which is custody this lane
already has, if the element delegates); `width`/`height` reflecting the *attributes* rather than the
layout box; option conversion for `getContext("2d", …)`; `ImageData` argument validation; `Path2D`;
and `getClientRects()` returning **no** rect for a non-rendered element (that one is worth more than
the canvas directory — it is the same call `canvas-descendants-focusability` and several focus tests
read). Suggested hook: `JsElement.getContext` already constructs `JsCanvasContext2D` directly; a
`JsCanvas` wrapper with these members and a one-line delegation would put them together.

**P11 — the WebVTT text-track surface.** 180 entries, the largest single block left in
`html/semantics/embedded-content`: `HTMLTrackElement` (`src`, `kind`, `srclang`, `label`, `default`,
`readyState`), `TextTrack`, `TextTrackCue`, `TextTrackList`, `TrackEvent`, `addTextTrack`, and the
cue-rendering rules of §4.8.13. Script-surface custody, not Lane C's.

**P6 extension — `.tentative` and Permissions-Policy paths.** 16 in `the-iframe-element`
(`sandbox-top-navigation-*`, `*-download*.tentative`) and 6 in `media-elements`
(`*permissions-policy*`). Same review as P6: a `.tentative` proposal and a post-REC policy header
cannot carry 2014 obligations.

**P12 — a hard per-entry wall-clock kill in the harness** (§5.1), so a hanging page cannot silently
truncate a measurement.
