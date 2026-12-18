# Batch 2 rulings — HB4 wave 1 and the Encoding Standard's encoders, Lane C

Branch `vibe/encoding-hb1-floor`, worktree `encoding-hb1-floor`, from `main` at `fb8d3a0b`
(rebase target; the batch-1 commits `1bd3de97` and the lane docs `dd42c5f0`/`9dd18aa5` are
ancestors). Two commits:

| Commit | Subject | Files |
| --- | --- | --- |
| `bd652924` | `fix(html5): a media element renders none of its content, and a poster sizes the box` | `Lite/Layout/BoxEngine.Normalize.cs`, `Lite/Layout/BoxEngine.Block.cs`, `Lite/Drawer.cs`, `Lite.Tests/ReplacedMediaContentTests.cs` (new) |
| `680767ff` | `feat(html5): the Encoding Standard's legacy encoders, on lane B's form seam` | `Lite/Encoding/WhatwgEncoders.cs` (new), `Lite/Encoding/WhatwgLegacyDecoders.cs`, `Lite.Tests/WhatwgEncoderTests.cs` (new) |

Nothing outside Lane C custody was edited. The two `Lite.Tests` files are new files; no existing
test was touched. `html5.*` profile statuses, `Wpt/html5-applicability.json`, the CSS 2.1
requirements and every expected-failure list are untouched.

Evidence identity: every number below comes from a `--suite html5` run of this worktree with
`vendor/wpt` at `4fea7806db1b` and `artifacts/wpt-manifest.json` present, `--parallel 1` for
anything that touches `encoding/`, and the reports named in each section (kept under `artifacts/`,
untracked).

## 1. The real encoding number, corrected again

Batch 1 (§1 of [rulings-batch-1.md](rulings-batch-1.md)) reported 116 files / 1,281 entries, of
which 23 were measured. That count was right about the queue and wrong about the bank's shape, and
the shape is what the "931 failures" is.

**The bank's 931 is a count of runner *entries*, not of files.** Parsing
`Lite.Conformance/artifacts/lanes/html5/C.tsv` by record (the detail column contains raw newlines,
so a line-oriented `grep` overstates it) gives:

| | Records starting `encoding/` | Outcome |
| --- | --- | --- |
| bank, 19 November | **931** | `fail`, all of them |

Of those 931 records, the distinct paths number **116** — the difference is sharding: the large
decode pages are handed to the runner as ranges (`…/euckr-decode.html?1-1000`,
`…/big5-decode.html?2001-3000`, …). So 931 entries is consistent with the queue's 116 files and
1,281 subtests; it was never 931 broken files.

**Why all 931 failed, and why that number cannot be reproduced.** The bank predates every part of
the decoding floor: `Lite/Encoding/WhatwgLegacyDecoders.cs` and `Lite/Encoding/Tables/` landed on
10 December, and batch 1 added the 228-label table with the `replacement` and `x-user-defined`
decoders. The bank therefore records "no decoder, no label resolution" 931 times. Measured today:

| Family | Files | Entries | State |
| --- | --- | --- | --- |
| legacy multibyte **decode** (chunked) | 34 | 279 chunks | green — `eucjp-decode-cseucpkdfmtjapanese` chunks 1–4 at 1,000/1,000 subtests each, `big5-decode.html` 3,000/3,000 |
| legacy multibyte **encode** (form + href + standalone) | 69 | 814 | see §4 — encoder landed, consumers absent |
| residue (`sniffing`, `eof-*`, BOM, `utf-32*`, encodings API) | 13 | 188 | see §4 |

Post-encoder residue run (`artifacts/enc-residue-postenc.json`, 17 paths, `--parallel 1`):
**6 pass / 11 fail** — identical, path for path and detail for detail, to the pre-encoder run
(`artifacts/enc-residue-after.json`). **The encoder commit flips zero WPT entries on its own**, and
§4 explains why that is the correct outcome rather than a shortfall. The 279 decode chunks stay
parked on throughput (§5).

## 2. What this batch changed

### `bd652924` — a media element renders none of its content, and a poster sizes the box

Three behaviour changes, one clause each:

1. **`Lite/Layout/BoxEngine.Normalize.cs`** — a `video`/`audio` element's children are hidden by
   the UA sheet (`SetHiddenByUa`, the mechanism already used for `head`/`template` content) instead
   of being laid out. REC §14.4 + §4.8.10: a media element is a replaced element, so its fallback
   content is not rendered once the element is a replaced element ("the element's descendants are
   not rendered"; the REC's own rendering section, §14.4 table).
2. **`Lite/Drawer.cs`** — `PresentsMediaResource(node)` and `Poster(node)`; the letterbox
   (the placeholder frame) is painted **only** when a resource or poster is actually present, and
   `poster` is fetched lazily at paint time rather than at parse time (REC §4.8.9: the poster is a
   *poster frame* resource, and the attribute can change after load).
3. **`Lite/Layout/BoxEngine.Block.cs`** — `TryResolveReplacedSize` sizes a `video` that has a
   `poster` and no `width`/`height` attribute to the poster's intrinsic size, as §4.8.9 requires
   ("the poster frame's intrinsic dimensions are used as the replacement dimensions").

### `680767ff` — the Encoding Standard's legacy encoders

`Lite/Encoding/WhatwgEncoders.cs` implements `encode` for Big5, EUC-KR, Shift_JIS, EUC-JP,
ISO-2022-JP and windows-1252 against the tables already in `Lite/Encoding/Tables/`, in the
Standard's **`html` error mode** (an unrepresentable code point becomes ASCII `&#` + decimal code
point + `;`). It also supplies the `IFormEncoding` adapter lane B's seam asks for
(`Lite/Interaction/FormEncoding.cs`):

- `CanonicalName` is the Standard's name-column spelling (`windows-1252`, `Shift_JIS`, …), not a
  label spelling;
- `GetBytes` is `encode` in `html` error mode;
- `FormEncoding.LabelResolver` is installed from a `[ModuleInitializer]`, so registration is
  additive: `utf-8` keeps resolving through the built-in resolver even if this plug-in is present.
- The resolver answers `null` for `utf-16`, `utf-16le`, `utf-16be`, `replacement` and
  `x-user-defined`. **This is defence in depth, not the mechanism.** The mechanism is lane B's:
  `FormEncoding.PickEncoding` runs REC §4.10.22.5's step 5 (drop every candidate that is not ASCII
  compatible) and step 6 (fall back to UTF-8) before any byte is produced, and §4.10.22.6/§4.10.22.7
  reuse the same filter for a document's own encoding. Two of the five refusals are a *submission
  rule* (a form may not submit as UTF-16 or `replacement`), one is a *build limitation*
  (`x-user-defined` — which the Standard counts as ASCII compatible — has no encoder here), and
  `ISO-2022-JP` deliberately still resolves: it is stateful, so dropping it is the selection's job,
  and a canonical-name caller still gets the encoder. Pinned by
  `WhatwgEncoderTests.Seam_RefusesNonAsciiCompatibleEncodings`, which asserts the selection's
  answer for each case rather than only the resolver's.
- The encoder feeds **submission**, never the form's entry-list construction. That distinction is
  the bug lane B found in its own seeder (`new FormData(form)` running the submission serialiser
  and decoding the result back, so values arrived percent-encoded with `_charset_` substituted);
  nothing here calls back into entry construction, and `GetBytes` is the only place bytes are made.

`Lite/Encoding/WhatwgLegacyDecoders.cs` gained internal table accessors (`Big5`, `EucKr`,
`Jis0208`, `Jis0212`) so the encoders read the *same* index the decoders do — a round-trip test
(§6) would otherwise be able to pass against two disagreeing tables.

Tests: `Lite.Tests/WhatwgEncoderTests.cs` (13) and `Lite.Tests/ReplacedMediaContentTests.cs` (7).

## 3. HB4 wave 1 — `html/semantics/embedded-content` core

The core is the eight sub-directories the brief names (img, object, embed, area, frame, video,
audio, image-maps): **121 reviewed entries, measured completely, before and after.**

| Sub-cluster | Entries | before | after |
| --- | --- | --- | --- |
| `the-img-element` | 51 | 8 | 8 |
| `the-object-element` | 20 | 9 | 9 |
| `the-embed-element` | 22 | 8 | **9** |
| `the-video-element` | 14 | 3 | **8** |
| `the-audio-element` | 5 | 4 | 4 |
| `the-area-element` | 5 | 1 | 1 |
| `image-maps` | 3 | 1 | 1 |
| `the-frame-element` | 1 | 1 | 1 |
| **core** | **121** | **35** | **41** |

`artifacts/w1-before.json` → `artifacts/w1-after.json`, both `--parallel 1`; the outcome vector is
`fail 77 / pass 35 / timeout 4 / empty 4 / unsupported 1` before and `fail 71 / pass 41` for the
rest after. **6 gains, 0 losses.** (Batch 1's §7 table said 34 before; the per-element row for
`the-img-element` was off by one. 35 is the runner's number and the per-element rows now sum to it.)

The six gains, and the clause each one turns on:

| Path | Clause |
| --- | --- |
| `the-video-element/video_content_text.htm` | §14.4 — fallback content of a media element is not rendered |
| `the-video-element/video_content_image.htm` | §14.4 — same |
| `the-video-element/video_dynamic_poster_absolute.htm` | §4.8.9 — poster frame painted |
| `the-video-element/video_dynamic_poster_relative.htm` | §4.8.9 — same |
| `the-video-element/video-poster-clone-template.htm`… (`video-poster-clone-template.html`) | §4.8.9 — poster attribute cloned into a `template` content document |
| `the-embed-element/embed-represent-nothing-03.html` | §4.8.3 — an `embed` with no supported type contributes no box and no paint |

### Verdicts across the core (all `target` unless stated)

| Case(s) | Verdict | Clause / reason |
| --- | --- | --- |
| `the-video-element/video_initially_paused.html`, `the-audio-element/audio_00{1,2}.htm`, the remaining `video_*` render comparisons | `target` | §14.4 + §4.8.10: these compare against a **decoded media frame**. `Lite/Media/**` decodes no video frame, so no reference path can match. Lane C's own, and it needs a decoder, not a layout fix. |
| `the-img-element/animated-image-update.tentative.html`, `animated-webp-update.tentative.html`, `media-elements/controlsList.tentative.html` | `defective` | A `.tentative` WPT test marks a proposal outside every Recommendation, so it cannot carry a 2014 REC obligation. **P6** (shared manifest, integrator). |
| `the-img-element/naturalWidth-naturalHeight-width-height.html` | `harness`, then `target` | 259 subtests rejected before any assertion: `harness status 1 — 2 duplicate test names: "undefined"`. The duplicate-name gate fires on a name the page builds dynamically. Harness-side first, then intrinsic sizing (Lane C). |
| `the-img-element/delay-load-event-detached.html`, `the-img-element/usemap-casing.html`, `the-object-element/usemap-casing.html` | `target`, **not Lane C** | `ReferenceError: 'Image' is not defined` / `'onload' is not defined`: the `Image` constructor and a bare global `onload` assignment (REC §4.8.1 names `Image`). **P7** (DOM/scripting lane). |
| the eight `*-crash.html` paths | `harness` | They assert "the page must not crash" but are reftests upstream, so the reference runner reports "No reference path passed" for a page that loaded correctly. **P8** (catalog routing to the existing `crashtest` kind). |
| `media-elements/` (314), `the-iframe-element/` (123), `the-canvas-element/` (69), `bfcache/` (6) | **not measured** | `bfcache` is parked (§5.1); the other two are the next wave (§7). |

### Two baseline paths that are stale bank entries, not regressions

`html/rendering/replaced-elements/attributes-for-embedded-content-and-images/object_border_perc.xhtml`
and `…/object_border_pixel.xhtml` are recorded as passing in
`Lite.Conformance/artifacts/lanes/html5/C-pass.txt` and fail today. They were **not** caused by this
batch: rebuilt the parent commit's three changed files in isolation and both still fail, and both
fail for a reason that has nothing to do with replaced content (`No reference path passed` for a
border-colour comparison). Verdict: `harness` — the baseline list carries a stale pass. They need
pruning from `C-pass.txt` by whoever regenerates the bank, not a code change, and the `--baseline`
report below is read with that in mind (`325` in-scope, `323` held, `2` stale).

## 4. Verdicts — the encoding cluster

The residue measured post-encoder (`artifacts/enc-residue-postenc.json`): 6 pass, 11 fail. Every
one of the eleven has a verdict, and **none of them is a Lane C encoder defect** — which is the
finding, not an excuse:

| Case(s) | Verdict | Clause / mechanism |
| --- | --- | --- |
| `big5-encoder.html`, `iso-2022-jp-encoder.html`, `legacy-mb-schinese/gb18030/gb18030-encoder.html`, `gbk-encoder.html`, `legacy-mb-tchinese/big5/big5-enc-ascii.html`, and all 45 `*-encode-href*` files | `target` — **consumer**, P1(b) | The page's only assertion is `a.search.substr(1)`. `HTMLAnchorElement.search` is `undefined` in this build, so the test throws `TypeError` at `status 1` **before any encoder is called**. REC §2.6.4 makes the query's percent-encoding a property of the *URL serialiser*, not the encoder. Lane B (`Lite/Scripting/Dom/JsUrl.cs`). |
| all 19 `*-encode-form*` files | `harness` → then `target` | `harness status 2 — Test timed out`: the form submission navigates and the iframe's `location.search` never completes. Re-measured `sjis-encode-form-ms_kanji.html?1-1000` after the encoder landed: unchanged. Lane B's `accept-charset` selection (§4.10.22.6) is necessary but the timeout is a harness/engine obstacle on top. |
| `utf-32-from-win1252.html`, `remove-only-one-bom.html` | `target` — P2 | §8.2.2.1 child-document inheritance and §12.2.3.1 single BOM strip, both inside `Lite/Parser.cs` + `EncodingSniffer` call sites. Lane A's custody; routed. |
| `replacement-encodings.any.js`, `unsupported-encodings.any.js` | `post-target` + `defective` classification — P3 | They exercise `TextDecoder`/XHR `overrideMimeType`, the Encoding *API*, not the REC's §8.2.2 document decode. |
| `utf-32.html` | `harness` — P4 | `resources/*.xml` served as `text/xml` where WPT sends `application/xml`; the decoding is correct. |
| `sniffing.html` | `engine` | The implementation-defined default of §8.2.2.1; a reviewed exclusion, not a defect. |
| `unsupported-labels.window.js` | `harness` (false green) | P5: the page needs a wptserve Python handler that the conformance server serves statically, so every label reports `UTF-8`. |

**Encoder verdicts against the Standard, independent of WPT reachability.** The encoder is pinned
by unit tests because the WPT pages cannot reach it yet:

| Obligation | Verdict | Where |
| --- | --- | --- |
| Encoding Standard §5–§13 `encode` for Big5 / EUC-KR / Shift_JIS / EUC-JP / ISO-2022-JP / windows-1252 | `target`, **closed in custody** | `Lite/Encoding/WhatwgEncoders.cs`; `WhatwgEncoderTests.Big5_MatchesThePublishedEncoderVectors`, `Iso2022Jp_MatchesThePublishedEncoderVectors`, `Windows1252_EncodesItsIndexAndErrorsOnTheFiveHoles` |
| **`html` error mode** — an unrepresentable code point is `&#` + decimal + `;` | `target`, closed | `UnrepresentableCodePoints_TakeTheHtmlErrorMode`; this is the `%26%2338%3B` shape the form serialiser asserts |
| Round-trip against the *same* index the decoders use | `target`, closed | `Big5_/EucKr_/ShiftJis_/EucJp_RoundTripsEveryPointerItCanEncode`, `Iso2022Jp_RoundTripsAWholeIndexOfCodePoints` |
| Seam: label → encoder, plug-in consulted before UTF-8, `utf-8` cannot become unsupported | `target`, closed | `Seam_IsInstalledAndAnswersForTheLegacyFamilies`, `Seam_Utf8StaysSupportedUnderThePlugIn` |
| Form submission must not use a non-ASCII-compatible encoding (§4.10.22.5 steps 5–6, fall back to UTF-8) | **`target`, closed outside this lane** | The mechanism is lane B's `PickEncoding` + `IsAsciiCompatible` (covers `utf-16*`, `replacement`, `iso-2022-jp`). This lane's resolver `null` is the second line; `Seam_RefusesNonAsciiCompatibleEncodings` pins both: `PickEncoding("iso-2022-jp", …)` and `PickEncoding(null, "ISO-2022-JP")` both answer UTF-8 **although this lane can encode ISO-2022-JP**, which is exactly where a defence-in-depth refusal would have been wrong. |
| GBK, gb18030 encoders | `target`, **open** | Not in this commit; they need the gb18030 range algorithm, not a table walk. They are 2 of the 69 encode files and are blocked on the same consumer. |

### Open item — ISO-2022-JP and half-width katakana

`encoding/iso-2022-jp-encoder.html`'s vector for U+FF61 expects the JIS X 0201 katakana escape
(`0x21 0x23`, pointer 2 in the katakana index). The index this build carries holds U+FF61 at
pointer 161, so `encode` reports it as unrepresentable and emits `&#65377;` in `html` error mode.
The decoder agrees with the encoder here (both read pointer 161), so this is **one table defect,
not two**, and it is visible only through the encoder because the decoder's WPT vectors do not
exercise that pointer. Pinned as a known deviation in `WhatwgEncoderTests`
(`UnrepresentableCodePoints_TakeTheHtmlErrorMode`) and commented at the table accessor; fixing it
means correcting the katakana half of the ISO-2022-JP index, which moves 1 subtest. Verdict:
`target`, deferred inside custody, tracked here so it is not rediscovered.

## 5. Parked, with reasons

### 5.1 `bfcache/` — parked wholesale (6 entries)

Parked, no verdict claimed. Each entry loads a page per iteration and re-provisions the font set on
every document load; the measured cost is **~5 minutes per entry**, so the directory alone is half
an hour of a batch for 6 entries that test the back/forward cache, which this build does not
implement. Verdict once measured: `target`, and it belongs to the history/navigation capability,
not to embedded content.

### 5.2 The throughput wall — a shard-size finding for the integrator

This is the real constraint on the remaining 512 embedded-content entries and on 279 encoding
chunks, and it is a scheduling problem rather than a correctness one:

| Family | Cost per entry | Evidence |
| --- | --- | --- |
| legacy-mb decode chunk | **~11 min** | 1,000 subtests over a ~4 GB page; 279 chunks ≈ 51 h |
| `bfcache` | ~5 min | §5.1 |
| `*-encode-form*` | ~90 s | `harness status 2` burns the full 10 s budget several times per file |
| non-decode HTML rendering path (the 338-path baseline) | ~8 s | 338 paths ≈ 45 min |

The 512 unmeasured embedded-content entries are ~8 h at this rate, and three quarters of that is
`media-elements` pages timing out at harness status 2. **Recommendation:** schedule the heavy
families as explicit overnight shards with `--shard` slices rather than folding them into a batch,
and fix the timeout accounting for `*-encode-form*` before scheduling them at all. Lane C will take
`the-iframe-element/` (123) and `the-canvas-element/` (69) — neither has the timeout shape — as
HB4 wave 2 and leave `media-elements/` to the shard schedule.

## 6. Verification

Units, `--filter` per cluster (the full suite stalls after `Es2020Tests`, known P1, not this
batch). The numbers are from the rebased tree — lane B's form-encoding merge (`c987284b`) brings its
own tests into `Encoding` and `Form`, so those two counts are larger than the same filters gave
before the rebase (43 and 112):

| Filter | Result |
| --- | --- |
| `WhatwgEncoderTests` | 13 passed |
| `Encoding` | 47 passed (13 new + 11 batch-1 + 23 pre-existing/merged) |
| `ReplacedMediaContentTests` | 7 passed |
| `Media` | 19 passed |
| `Form` | 120 passed — lane B's serialiser suite still green with the plug-in installed |

WPT, this worktree, on the rebased tree (`3b71c074` + the two commits):

| Run | Command shape | Result |
| --- | --- | --- |
| encoding residue | `--suite html5 --filter "<17 paths>" --parallel 1` | 6/17, identical to pre-encoder |
| cluster baseline | `--suite html5 --filter "@artifacts/base-rest.txt" --baseline …/C-pass.txt --parallel 1` | **323/325 in-scope passing paths held (2 regressed = the stale pair of §3, 0 missing)** |
| the canary | `--suite html5 --filter "@…/canary.txt" --baseline …/C-pass.txt --parallel 2` | **151/151 passed; baseline 34/34 held (0 regressed, 0 missing)** |

All three were run twice — once on the batch as first committed, once after the rebase onto
`c987284b`/`3b71c074` — and gave the same numbers both times, so lane B's selection change is
behaviour-neutral for this lane's evidence.

One trap in the seam's shape, worth knowing before anyone writes a test against it: `PickEncoding`
has both a `(string?, string?, IReadOnlyList<FormEntry>?)` and a `(LayoutNode, IReadOnlyList<FormEntry>)`
overload, so a literal `PickEncoding(null, null)` binds to the second and dereferences a null form.
`WhatwgEncoderTests` casts to `(string?)` and says why.


### The CSS canary

This batch changed `Lite/Layout/**` and `Lite/Drawer.cs`, so the cross-track canary is mandatory.
It was run, and the route needed care:

1. `--suite css21` (the curated gate) → **52/52 candidates passed, 0 failed**. The curated gate is
   the whole of `Lite.Conformance/Css21/css21-manifest.txt` (52 entries), so `0 failed` is an
   absolute statement: no CSS 2.1 case in the gate regressed.
2. The curated gate contains **no media fixtures**, so it cannot see this batch's surface. The six
   `css/CSS2` fixtures that contain a `<video>` element were run explicitly:
   `css/CSS2/floats/crashtests/firefox-bug-1904419.html`, `css/CSS2/linebox/video-needs-layout-crash.html`,
   `css/CSS2/normal-flow/video-{controls-hit-test-order,controls-paint-order,paint-order,paint-order-ref}.html`.
   Command: `--suite css21-full --media screen --catalog wpt --filter "@artifacts/css-canary.paths"`
   → **4/4 candidates passed** (two of the six are reference pages, not entries).
3. Trap worth recording: **`@file` means two different things.** `--suite html5`/`--suite wpt` read
   it through `Wpt.FilterTerms` — one *term* per line, `^` anchors, comments. `--suite css21-full`
   reads it as an exact path list (`Css21FullRunner`), where a `^`-anchored line matches nothing and
   the run dies with `css21-full: empty selection.` Both spellings look identical on a command line.
   Filed as **P9** below.

Both were run on the batch as first committed and again after the rebase, with identical results.
The shared UA sheet was not touched (no `Lite/Resources/**` edit), so the CSS 2.1 track's stylesheet
expectations are unperturbed; the two runs above are the evidence, not the reasoning.

## 7. Patch requests opened by this batch

**P9 — `Lite.Conformance/test-suites.lock.json` sparse checkout omits `media` and `images`.**
The WPT sparse checkout in the lock lists `css html dom encoding …` but not `media` or `images`, so
every reftest whose reference graph reaches `/media/` or `/images/` resolves to a missing file and
reports a false failure. Adding them by hand
(`git -C Lite.Conformance/vendor/wpt sparse-checkout add media images`) changes results in the
`html/semantics/embedded-content` cluster. This is `Lite.Conformance/**` (integrator custody).
Second half: document the two `@file` grammars of §6.3 in `docs/html5-phase/README.md`, because the
"empty selection" failure is silent and immediate.

Already routed before this batch and unchanged by it: **P1(b)/(c)** (Lane B: `URLUtils.search`,
`accept-charset`), **P2** (Lane A: `Parser.cs` inheritance + single BOM), **P3–P5** (integrator:
manifest classification, server media types, the false-green baseline path), **P6** (`.tentative`),
**P7** (`Image`/`onload`), **P8** (`*-crash.html` routing).
