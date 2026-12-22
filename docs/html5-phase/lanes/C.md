# Lane C — paint and media

Lane C owns HTML's rendering and media obligations under REC §14 and the replaced-element rules,
the encoding dependency (§8.2.2), obsolete-element processing, and the layout-coupled semantics
residue that no other lane can hold.

## 1. Custody

Exclusive — Lane C may edit only these paths:

| Path | What it holds |
| --- | --- |
| `Lite/Layout/**` | box tree, line breaking, flow, replaced-element sizing |
| `Lite/Drawer*.cs` | paint |
| `Lite/Parser.{Cascade,Fonts,GeneratedContent}.cs` | the parser's style/generated-content halves |
| `Lite/Rendering/**` | render pipeline helpers |
| `Lite/Media/**`, `Lite.Media/**` | media decoding |
| `Lite/Extensions/DrawCommandExtensions.cs` | draw command list |
| `Lite/Encoding/**`, `Lite/EncodingSniffer.cs`, `Lite/EncodingLabels.cs`, `Lite/EncodingNames.cs` | the §8.2.2 encoding dependency |
| `Lite/Models/{LayoutNode,MediaQueryEvaluator,DomAttributeDictionary}.cs` | layout-node and media-query models |
| `Lite/Scripting/Dom/JsCanvasContext2D.cs` | the 2D canvas context |

Everything else — including `Lite/Parser.cs`, `Lite/Interaction/**`,
`Lite/Scripting/Dom/JsXmlHttpRequest.cs`, `Lite/Scripting/JsEngine.cs`,
`Lite.Conformance/**` and `Wpt/html5-applicability.json` — changes only through a **patch
request** recorded in §5 of this file.

## 2. State at batch start (17 December 2026, `vibe/encoding-hb1-floor`, from `main` at `9147e6a5`)

**Documentation gap, recorded before any work.** Four artifacts this lane's brief points at did not
exist anywhere in the repository or on any branch at the start of the batch:

| Artifact | State |
| --- | --- |
| `docs/html5-phase/README.md` (lane program, custody rules, filter grammar) | absent on every branch |
| `docs/html5-three-lane-plan.md` (lanes, custody §3.1, truth rules §4.6, batch protocol §6) | absent on every branch |
| `docs/html5-phase/lanes/C.md` (this file) | absent — created by this batch |
| `Lite.Conformance/artifacts/lanes/html5/C-pass.txt` (this lane's passing list) | absent — created by this batch from its own before-measurement |

`docs/html5-batch-plan.md` exists only on `vibe/html5-hb1-encoding` and is the governing batch
order; the custody table above therefore restates the brief verbatim rather than citing a lane
plan. Whoever owns the program documents should land them, or say that this file is the record.

**Environment gap, recorded because it changed the measurement.** Two provisions were missing in
the worktree and both are load-bearing for the numbers below:

1. `Lite.Conformance/vendor/wpt` was not fetched. Nothing in `encoding/` or `html/` can run
   without it. `scripts/fetch-tests.ps1` restores it (pinned revision
   `4fea7806db1bfd92a8b7c9c63263f98beeffd6be`); on this machine it needs Windows `tar`
   (`C:\Windows\System32`) ahead of Git Bash's `tar` on `PATH`, otherwise the QuickJS source
   unpack fails. The script also aborts after the `test262` checkout step with a spurious
   `checkout failed` message even though the tree checks out; the WPT and test262 trees are
   nevertheless correct.
2. `Lite.Conformance/artifacts/wpt-manifest.json` was not generated. Without it `WptCatalog` has
   no case kinds, so the four `encoding/eof-*.html` reftests were run through the testharness
   route and each burned a full 60 s budget and **timed out**; with it they pass in ~60 ms
   ("Reference graph has a passing path"). `scripts/build-wpt-manifest.ps1` needs a real Python
   (this machine: `/c/Python315/python.exe`) and produces the manifest plus its provenance sidecar.
   **Any HB-number measured in a worktree without this file over-reports timeout in every reftest
   family**, which is a large part of why the November bank's numbers do not reproduce.

## 3. Queue order

1. **`encoding/*`** — measure, then drain the residuals (encoders, `eof-*`, sniffing, unsupported
   labels). HB1's floor.
2. **`html/semantics/embedded-content`** — HB4 wave 1 (img/iframe/object/embed loading, sizing and
   fallback; media elements; canvas).
3. Then, in batch order: `html/rendering` + `html/obsolete` (HB7), the replaced-element and
   obsolete-processing obligations with fixtures authored for the 2014 features upstream removed.

### Shard-scheduled, not lane work (18 December)

The chunked legacy-multibyte decode families are **removed from the lane queue** and are scheduled
as a shard job by the integrator, on the measured cost rather than on judgement:

| Family | Files | Chunks | Measured cost | Total |
| --- | --- | --- | --- | --- |
| `legacy-mb-*/**/*-decode*.html` (big5, euc-kr, shift_jis, euc-jp, iso-2022-jp) | 34 | 279 | **~11 min per chunk** (a chunk is 1,000 subtests over a ~4 GB page; ~60 s when the page fits its budget, 179 s+ when the page itself is the problem) | **~51 h** |

They are **not** a conformance question any more: the decode floor is green (batch 1 §6, re-verified
at 1,000/1,000 subtests for euc-jp chunk 1 and 3,000/3,000 for `big5-decode.html`). Nothing a lane
batch does can improve them; only throughput can. Do not include them in a lane run, a `--baseline`
sweep, or a "re-run my cluster" claim — say **shard-scheduled** and name the file list
(`artifacts/base-decode.txt`, 279 entries).

Everything at ~8 s per plain path (the 338-path rendering baseline) stays ordinary lane work.

## 4. Measurement protocol for the encoding cluster

The cluster is 116 reviewed applicable files / 1,281 expanded harness entries. A single
`--parallel 1` sweep of the whole cluster is not runnable in a session: measured throughput on
this machine is ~11 minutes of wall time per expanded entry for the 385 chunked
`legacy-mb-*-decode` entries (a fresh ~4 GB page per chunk) and ~90 s per `-encode-form` entry,
i.e. ~70 h and ~16 h for those two families alone. The cluster was therefore measured in three
passes, with the split recorded per file in [rulings-batch-1.md](../rulings-batch-1.md):

| Pass | Population | Entries | Coverage |
| --- | --- | --- | --- |
| A — residue | every reviewed applicable file that is neither a `-decode` chunk nor an `-encode-*` harness page | 17 files / 17 entries | complete |
| B — encoder mechanism sample | one `-encode-form` page and one `-encode-href` page per family (iso-2022-jp, euc-jp, shift_jis, euc-kr, big5) | 2 entries of 814 | mechanism proof |
| C — decode floor sample | the chunked decode pages, run in variant order until the sweep was stopped | 5 entries of 385 | first file, first five chunks |

Passes B and C are *mechanism* measurements, not counts: every `-encode-form` entry runs
`resources/encode-form-common.js` (form submission + `location.search`) and every `-encode-href`
entry runs `resources/encode-href-common.js` (`<a>.search`), so a family that fails in one place
fails in all of them for the same missing capability. The per-file verdicts in
rulings-batch-1.md are therefore uniform per family and each names the shared mechanism.

## 5. Ruling log

Batch 1 verdicts and REC citations: [rulings-batch-1.md](../rulings-batch-1.md). Summary:

| Cluster | Files | Verdict | Owner |
| --- | --- | --- | --- |
| `encoding/` decode floor (chunked `legacy-mb-*`) | 34 | `target` — decoder correct, throughput/budget-bound | Lane C (perf), harness budget for the chunks |
| `encoding/` legacy encoders (form + href + standalone) | 69 | `target` — §4.10.22.6 and §2.6.4 encoders absent | **patch request** (P1) |
| `encoding/replacement-encodings.any.js`, `encoding/unsupported-encodings.any.js` | 2 | `post-target` + `defective` classification | **patch request** (P3) |
| `encoding/utf-32.html` | 1 | `harness` — `.xml` served as `text/xml` | **patch request** (P4) |
| `encoding/utf-32-from-win1252.html`, `encoding/remove-only-one-bom.html` | 2 | `target` — §8.2.2.1 child inheritance, single BOM strip | **patch request** (P2) |
| `encoding/sniffing.html` | 1 | `engine` — implementation-defined UTF-8 default (§8.2.2.1) | closes as reviewed exclusion |
| `encoding/unsupported-labels.window.js` | 1 | `harness` — green for the wrong reason | **patch request** (P5) |
| `encoding/bom-handling.html`, `encoding/eof-*.html` | 5 | pass | — |

### Patch requests

**P1 — legacy encoders and their two consumers (blocking 814 entries: 45% of the encoding
cluster).** `Lane C` custody has no encoder and no call site. Needed: (a) WHATWG encoders for
Big5, EUC-KR, Shift_JIS, EUC-JP, ISO-2022-JP, GBK, gb18030 in `Lite/Encoding/` (Lane C can own this
half); (b) `URLUtils.search` on `<a>`/`<area>`/`<link>` percent-encoding the query in the
*document's* encoding (REC §2.6.4) — `Lite/Scripting/Dom/`, DOM-authority lane; (c) form
submission selecting `accept-charset`'s encoding for the form data set (REC §4.10.22.6) —
`Lite/Interaction/FormSubmitter.cs`, forms lane. Until all three land, all 814 entries stay red.

**P2 — two §8.2.2.1 obligations inside `Lite/Parser.cs` (Lane C has no custody there).**
(a) A child document with no encoding information of its own must *inherit the parent document's
encoding* (REC §8.2.2.1, "return the parent document's character encoding, with the confidence
tentative"); today every iframe decode calls `EncodingSniffer.DecodeDocumentWithEncoding` with no
parent argument and falls through to the UTF-8 default, which is why
`encoding/utf-32-from-win1252.html` reports `UTF-8` where the parent is `windows-1252`.
`EncodingSniffer` needs one extra parameter and the two call sites (`Parser.cs:913`,
`Parser.cs:1367`) need to pass the parent's `Charset`.
(b) The byte-order mark must be stripped **once**, by input-stream preprocessing (REC §12.2.3.1).
`EncodingSniffer` strips it from the decoded string and the HTML tokenizer strips the next one, so
`resources/two-boms-utf-8.html` loses both marks and `encoding/remove-only-one-bom.html` reads empty
instead of a single U+FEFF.

**P3 — two reclassifications in the shared applicability manifest (`Wpt/html5-applicability.json`,
not Lane C's file).** `encoding/replacement-encodings.any.js` and
`encoding/unsupported-encodings.any.js` are classified `included`, but both decode through
`XMLHttpRequest`'s `overrideMimeType` + `responseText` on a `data:` URL — the Encoding *API*
surface, not the REC's §8.2.2 document decoding. `encoding/api-basics.any.js` is already
`post-target` for exactly that reason ("the Encoding Standard's TextDecoder/TextEncoder JS API is
not part of the 2014 REC's encoding dependency"). The same review should reclassify these two,
citing §8.2.2. Separately, both currently fail with `TypeError: not a function` before any
assertion, so the classification also hides an XHR capability gap.

**P4 — the conformance server's extension→media-type map.** `resources/*.xml` is served as
`text/xml`; WPT's server sends `application/xml`, and `encoding/utf-32*.html` assert
`document.contentType == "application/xml"`. Four subtests per file fail on the header alone, with
the decoding correct. `Lite.Conformance/Harness/ConformanceServer.cs`.

**P5 — a green path that proves nothing, in the committed baseline.**
`encoding/unsupported-labels.window.js` is recorded as passing in
`Wpt/html5-baseline-passes.txt` (158 subtests). It cannot be: every subtest loads
`resources/text-html-meta-charset.py?label=…` in an iframe, and that file is a **wptserve Python
handler**. The conformance server serves it as a static file, so no `<meta charset>` is ever
produced, the iframe has no declaration, and *every* label — supported or not — reports `UTF-8`,
which is what the assertion asks for. The pass is an artifact of the missing handler. The label
table itself is now correct against all 228 labels of the standard (pinned by
`Lite.Tests/EncodingLabelResolutionTests.cs`), so the case would pass for the right reason once the
handler exists; until then the path should not be counted as evidence.

**P6 — `.tentative` paths in the reviewed applicable queue (`Wpt/html5-applicability.json`).**
`html/semantics/embedded-content/the-img-element/animated-image-update.tentative.html`,
`…/animated-webp-update.tentative.html` and
`…/media-elements/controlsList.tentative.html` are classified `included`. A `.tentative` WPT test
marks a proposal outside every Recommendation, so it cannot carry a 2014 REC obligation; the
review should reclassify them out of the applicable set.

**P7 — `Image` and a bare global `onload` assignment.**
`the-img-element/delay-load-event-detached.html`, `the-img-element/usemap-casing.html` and
`the-object-element/usemap-casing.html` fail with `ReferenceError: 'Image' is not defined` and
`ReferenceError: 'onload' is not defined` before any assertion. REC §4.8.1 names the `Image`
constructor for `HTMLImageElement`. DOM/scripting lane.

**P8 — crash obligations expressed as render comparisons.**
Eight `*-crash.html` paths in the embedded-content core (`img-created-in-active-document-crash`,
`object-remove-param-crash`, `audio-appendChild-to-inactive-document-crash`,
`video-import-to-inactive-document-crash`, …) assert "the page must not crash" but are reftests
upstream, so the reference runner reports "No reference path passed" for a page that loaded
correctly. The catalog already has a `crashtest` kind; these paths should be routed to it (or the
crash obligation recorded as satisfied by a clean load).

## 6. Batch 1 exit

- `encoding/` cluster: measured, and the honest number is **not** the bank's 931 failures. See
  rulings-batch-1.md §1.
- No loss: `html5: baseline 6/6 in-scope passing paths held (0 regressed, 0 missing)` against
  `Lite.Conformance/artifacts/lanes/html5/C-pass.txt`.
- 11 new unit tests in `Lite.Tests/EncodingLabelResolutionTests.cs`; the 18 pre-existing encoding
  unit tests still pass (`--filter Encoding` → 29 passed, 0 failed).
- The CSS canary was **not** run and does not need to be: no file under `Lite/Layout/**`,
  `Lite/Drawer*.cs` or the UA sheet changed, and the encoding change can only alter documents that
  declare the twelve labels it corrects. No CSS 2.1 or Acid fixture does. The two
  `CssWideKeywordTests.StylesheetEncoding_*` tests that touch the `@charset` decode still pass.
- **HB4 wave 1 is started, not closed.** Its core (121 entries: img, object, embed, video, audio,
  area, image-map, frame) is measured at `34/121`; the other 512 entries could not be measured in
  this environment (~8 h) and no wave-1 verdict is claimed for them. See rulings-batch-1.md §7.

## 7. Handover notes

1. Fetch `vendor/wpt` and generate `artifacts/wpt-manifest.json` **before** any measurement in a new
   worktree. Without the second, every reftest is a false timeout.
2. The three quarters of the encoding cluster that stay red are all behind patch requests P1–P3.
   The cheapest single move for the cluster is **P1(b)**: `URLUtils.search` alone unblocks 235
   entries (18%) because the href family's encoder is exercised through it.
3. The decode family's remaining risk is throughput, not correctness: a chunk that passes
   1,000/1,000 subtests in 60 s is fine; the one that took 179 s and blew its budget is a
   1,000-subtest-page performance problem that will recur in every legacy-mb family.


## Integrator verification (17 December)

Checked on a separate provisioning of `c76d9b10`, not on Lane C's own worktree:

- `Lite.Tests.exe --filter Encoding` → **29 passed, 0 failed** (11 new + 18 pre-existing).
- `encoding/legacy-mb-japanese/euc-jp/eucjp-decode-cseucpkdfmtjapanese.html?1-1000` →
  **1,000/1,000 subtests pass**. The decoder floor holds independently of the reporting
  worktree, which confirms the banked 0/283 big5, 180/435 euc-kr and 99/482 japanese numbers
  are stale by construction.
- `encoding/bom-handling.html` passes.
- The provisioning diagnosis reproduces exactly: without `artifacts/wpt-manifest.json` (and its
  `.meta.json` companion) the runner cannot read a case kind, and `--suite html5` in this
  checkout now refuses to start rather than misread reftests (`29488ecc`).

Merge status: **merged as a partial integration, HB1 is not closed.** The label table and the
two decoders are complete and tested; the 814 red entries behind patch request P1 (no WHATWG
legacy encoder, no `URLUtils.search` encoding, no `accept-charset` form encoding) are another
lane's custody and remain open. No `html5.*` family is flipped by this batch, because the flip
rule needs the full single-identity cluster rerun and the re-bank has not run.

A fresh worktree worth knowing about: it needs `vendor/wpt`, `artifacts/wpt-manifest.json` **and**
`artifacts/wpt-manifest.json.meta.json` (the provenance check fails without the second), plus a
native bridge — either gcc, or `-p:LiteQuickJsPrebuilt=true -p:LiteQuickJsPrebuiltSource=<dll>`,
which only verifies against the committed build record, so a locally rebuilt stamp must be
copied in as well.

## 8. Batch 2 exit (18 December 2026)

Verdicts and citations: [rulings-batch-2.md](../rulings-batch-2.md). Batch 2 is two commits, both
in Lane C custody, rebased onto `main` at `3b71c074`:

| Commit | Subject | Surface |
| --- | --- | --- |
| `bd652924` | a media element renders none of its content, and a poster sizes the box | `Lite/Layout/BoxEngine.{Normalize,Block}.cs`, `Lite/Drawer.cs` |
| `b3986c80` | the Encoding Standard's legacy encoders, on lane B's form seam | `Lite/Encoding/WhatwgEncoders.cs` (new), `WhatwgLegacyDecoders.cs` |

**HB4 wave 1 is closed** for its core: 121 entries, `35/121` → `41/121`, **6 gains, 0 losses**
(§3 of the rulings). The wave is not the cluster: `media-elements` (314), `the-iframe-element` (123)
and `the-canvas-element` (69) are still unmeasured — the first on the throughput wall, the other two
scheduled as wave 2.

**HB1's encoder half is closed in custody and flips nothing at WPT level.** The encoder, its `html`
error mode and the form seam are pinned by 13 unit tests; the standalone `*-encoder.html` pages fail
at `a.search.substr(1)` (`HTMLAnchorElement.search` is `undefined`) before any encoder is called, so
they stay red until P1(b). Say this in the report rather than counting the commit as a cluster gain.

Verification on this tree, after the rebase: `WhatwgEncoderTests` 13, `Encoding` 47,
`ReplacedMediaContentTests` 7, `Media` 19, `Form` 120 — all passed. The canary
(`canary.txt`, `--baseline C-pass.txt`) **151/151 passed, 34/34 in-scope paths held**; the cluster
baseline (`artifacts/base-rest.txt`, 338 paths) **323/325 held, 2 stale, 0 missing** — the two are
`html/rendering/replaced-elements/…/object_border_{perc,pixel}.xhtml`, proven stale by rebuilding
the parent commit, and need pruning from `C-pass.txt` by the bank's owner.

The CSS canary was required this batch (both `Lite/Layout/**` and `Lite/Drawer.cs` moved) and was
run: the curated gate `--suite css21` → **52/52 passed, 0 failed**, and the six `css/CSS2` fixtures
that contain a `<video>` (two of them reference pages) → **4/4 candidates passed** via
`--suite css21-full --media screen --catalog wpt --filter "@artifacts/css-canary.paths"`. Note for
the next lane: **`@file` means two different things** — `Wpt.FilterTerms` for `--suite html5`/`wpt`
(one *term* per line, `^` anchors, `#` comments) and an exact path list for `--suite css21-full`,
where an anchored line matches nothing and the run dies with `css21-full: empty selection.`

### Patch request opened this batch

**P9 — `Lite.Conformance/test-suites.lock.json`'s WPT sparse checkout omits `media` and `images`.**
Every reftest whose reference graph reaches `/media/` or `/images/` resolves against a missing file
and reports a false failure; adding them by hand
(`git -C Lite.Conformance/vendor/wpt sparse-checkout add media images`) changes results in the
`html/semantics/embedded-content` cluster. Integrator custody. Second half: document the two `@file`
grammars above in `docs/html5-phase/README.md`, because the failure is silent and immediate.

### Handover for batch 3

1. **The throughput wall is the constraint, not correctness** (rulings §5.2): ~11 min per legacy-mb
   decode chunk (~4 GB page), ~5 min per `bfcache` entry, ~90 s per `*-encode-form*` entry (~10 s
   timeout burned repeatedly). 279 decode chunks ≈ 51 h; the 512 unmeasured embedded-content
   entries ≈ 8 h, three quarters of it `media-elements` pages timing out at harness status 2. These
   want explicit overnight `--shard` slices, not a batch.
2. **`bfcache` is parked wholesale** (6 entries, ~30 min, tests a cache this build does not have).
3. Next substantive work: wave 2 = `the-iframe-element` (123) + `the-canvas-element` (69) — neither
   has the timeout shape — then `the-img-element` intrinsic sizing (blocked first on P7's `Image`
   constructor and the harness duplicate-name gate).
4. `ISO-2022-JP`'s half-width katakana pointer (U+FF61 at 161 where the vector expects 2) is one
   table defect shared by decoder and encoder; pinned in the unit tests, deferred, tracked in
   rulings §4.
5. Do not read the encoder commit as a cluster gain: 814 entries stay red until P1(b)/(c) land, and
   the 19 `*-encode-form*` files need the harness timeout question answered as well.

## 9. Batch 3 exit (18 December 2026)

Verdicts and citations: [rulings-batch-3.md](../rulings-batch-3.md). One code commit, from `main` at
`12226d35`.

**The `x-user-defined` meta rule is fixed** — the only known regression in `main` from this lane's
work. The label table is right (the encoding exists and `characterSet` reports it when a user asks
for it); the *declaration* step is where HTML restricts it, and `<meta charset=x-user-defined>` now
rewrites to windows-1252 and leaves the document there, exactly as the UTF-16 → UTF-8 rule beside it
does in `EncodingSniffer.ResolveMeta`. `Document-characterSet-normalization-1/-2.html` both pass
(315 + 339 subtests), transport still decodes `x-user-defined` to U+F780..U+F7FF, and 4 new tests in
`Lite.Tests/EncodingSnifferMetaTests.cs` hold the two halves apart. Batch 1's own test asserted the
opposite and has been corrected with the reason.

**HB4 wave 1 is measured complete: 627 entries, 112 pass** — core 41/121, canvas 11/69, iframe
27/123, media-elements 33/314. `bfcache` (6) stays parked. The wave's honesty is in the verdicts:
not one of the canvas directory's 58 failures is a rendering rule (the paint path passes everything
the directory compares; the element's *script* surface is what is missing), the iframe directory is
navigation and sandboxing, and 180 of media-elements' 281 failures are one absent capability, the
WebVTT text-track surface.

**The encoders are observable for the first time, and the bytes are not ours yet.** `a.search`
(Lane A) means the pages assert instead of throwing: the standalone encoder pages now fail on bytes,
where the UTF-8 escapes (`expected "%26%2319970%3B", got "%E4%B8%82"` for U+4E02) show the query is
percent-encoded in UTF-8 rather than the document's encoding — selection and byte body, Lane A. The
one standalone pass (`big5-enc-ascii.html`) is a false green: its assertion accepts the raw input as
success. The `*-encode-form*` family is a different wall: with lane B's 900 s ceiling the chunks run
to completion (74 s each) and report **every subtest `status 3`** — the form submission navigation
never settles, so the encoder, the selection and the serialiser are all still unreached; the later
chunks blow even 900 s. Report the split, never a total.

### Patch requests opened this batch

**P10 — the canvas element's script surface** (`Lite/Scripting/Dom/JsElement.cs`): `toDataURL`,
`toBlob`, `width`/`height` reflecting attributes, `getContext` option conversion, `ImageData`
validation, `Path2D`, and `getClientRects()` returning no rect for a non-rendered element. 33
entries in `the-canvas-element` alone; the last item is read by focus tests across the program.

**P11 — the WebVTT text-track surface**: `HTMLTrackElement`, `TextTrack`, `TextTrackCue`,
`TextTrackList`, `TrackEvent`, `addTextTrack`, §4.8.13 cue rendering. 180 entries, the largest single
block left in `html/semantics/embedded-content`.

**P6 extension** — 16 `.tentative` paths in `the-iframe-element` and 6 Permissions-Policy
`autoplay` paths in `media-elements` cannot carry 2014 obligations.

**P12 — a hard per-entry wall-clock kill in the harness.** A page that spins inside a synchronous
loop, or waits on a fetch that never settles, holds a worker forever: the reviewed kill budget is
enforced between subtests, not within one. It cost this batch a full re-shard of the media directory
(`track/track-element/cors/042.html`). Without it a measurement can be silently truncated.

### Handover for batch 4

1. Do not re-measure wave 1. Its reports are complete and the numbers are above; re-running it is a
   shard job, not a batch (`w2-media-*` cost ~35 min wall with three hand shards).
2. The next work with a Lane C shape is **not** in embedded-content: it is `html/rendering` +
   `html/obsolete` (HB7), where the replaced-element and obsolete-processing obligations live and
   the fixtures have to be authored for the 2014 features upstream has since removed.
3. `Lite/Media/**` has no video decoder (`SimulatedMediaBackend` only), so every media *render*
   comparison is blocked on a capability, not a rule. Do not schedule them as lane fixes.
4. `ISO-2022-JP` half-width katakana stays pinned and deferred; GBK/gb18030 are the two encoder
   families still unimplemented in custody, and they cannot show at WPT level until Lane A's byte
   body lands.

## 10. Batch 4 exit (18 December 2026) — patch request 9 closed

Verdicts, measurement and the negative check: [rulings-batch-4.md](../rulings-batch-4.md).

**Patch request 9 is closed.** `Lite/Drawer.Text.cs` registered the hit region of every P, H1–H6 and
LABEL from `box.MarginBox` — the only margin-box registration in the engine. A margin is outside the
element (CSS 2.1 §8.1), so a paragraph with a 100px bottom margin answered for everything in it:
mousedown, mouseup, click, hover and the input-action dispatch all landed on the paragraph. The
registration is now the **border box**: the box the element occupies and paints, padding included,
and wide enough that text still resolves to the block. Not the content box, and an empty block of
zero height stays legitimately unclickable.

**Lane B's consumer-side filter is untouched** (`BrowserWindow.RegionClaimsPoint`, the same filter in
`HitRegion.CursorAt`). It is defence in depth now rather than the mechanism, and the two agree about
which box is clickable — verified, not asserted: the `^uievents/` slice is byte-identical before and
after at path level.

| Gate | Result |
| --- | --- |
| `^uievents/` before (`1e9acc23`) → after | 16/73 → **16/73**, `fail 50 / unsupported 6 / timeout 1` both runs, **0 lost, 0 gained**; `click-on-body`, `click-on-div`, `click-on-html` still green |
| `css21` (mandatory: this file is the paint path) | **52/52**, 0 expected-fail, 0 unexpected-pass |
| `HitRegionTargetTests` / `Cursor` / `HitRegion` | 5 / 10 / 11 passed |
| new `Lite.Tests/HitRegionMarginBoxTests.cs` | 4 passed, and **3 of the 4 fail if the line is put back** (deltas exactly the fixture margins) |

The new tests read the regions the *painter produced* rather than what a click resolves to, because a
click-level assertion cannot tell a correct registration from one the consumer filter is covering
for — that filter is precisely why the slice does not move while the defect is real.

### Handover

1. The next item in this lane's queue is `html/rendering` + `html/obsolete` (HB7). Nothing in
   embedded-content is left that a lane can fix: wave 1 is measured complete (627 entries, 112 pass)
   and its residue is P10 (canvas script surface), P11 (WebVTT), P7 (`Image`), P8 (`*-crash.html`)
   and a media decoder this build does not have.
2. P12 (a hard per-entry wall-clock kill) is still open and still costs measurements: one hanging page
   truncated a 314-entry run and needed a hand re-shard.
3. Encoding: the encoders are observable but the bytes are Lane A's (UTF-8 escapes), and the
   `*-encode-form*` family never settles its submission navigation. GBK/gb18030 remain the two
   encoder families unimplemented in custody; ISO-2022-JP's half-width katakana stays pinned.

## 11. S7 batch 1 exit (22 December 2026) — HB7 rendering & obsolete triage

Verdicts and citations: [rulings-batch-7.md](../rulings-batch-7.md). Branch
`vibe/you-are-s7-layout-rendering`, base `main` at `290630a5` plus the cherry-picked batch-4
commits (`2b75b95c` fix, `1bf82242` docs — P9 was already landed on `vibe/encoding-hb1-floor`
and had never reached `main`; the eight-agent brief predates that landing).

**The cluster is measured, not drained.** 338 manifest paths under `html/rendering/` +
`html/obsolete/` (two hanging pages excluded, see rulings §3): **189/302 pass, baseline
160/160 held, 0 regressed, 0 missing** against `C-pass.txt`. Of the 95 fails, the family
verdicts route roughly 20 to post-target reclassification, ~20 to S1 (UA sheet +
`ApplyPresentationalHints` in `Lite/Parser.cs`), ~6 to S2 (computed-style exposure and the
REC ch. 11 obsolete Document IDL), 18 to harness (manual/print/reviewed timeouts), and the
remaining ~45 to S7-or-joint families that are measured and routed but **not root-caused** —
they are the next batch's fix list (rulings §4.5), fieldset/legend (17 paths, joint with S1)
first.

**Verification on `1bf82242`**: units all green (HitRegion 11, MarginBox 5, Layout 152, Box
127 …); `css21` **52/52**; the six-fixture media canary **4/4**; `^uievents/` before/after the
registration fix **18/73 → 18/73, path-level identical** (S4's `RegionClaimsPoint` guard is
now defence-in-depth and can be re-evaluated at S4's discretion); cluster baseline zero
losses. No `LayoutNode` projection change — S2 has nothing to re-project.

**Five patch requests opened** (rulings §6): S1 UA sheet, S1 presentational hints, S2
computed-style exposure, S2 obsolete Document IDL, integrator `test-timeouts.txt` entries for
the two hanging `lists-styles*.html` pages. The largest single lever on the cluster is the
S1 pair (~20 of the 95 fails in one file).

## 12. S7 batch 2 exit (22 December 2026) — S1 style side verified, inheritance refresh, OffsetLeft ruled

Verdicts and citations: [rulings-batch-7b.md](../rulings-batch-7b.md). Branch
`vibe/you-are-s7-layout-rendering` at `ec0a6d01` + this batch's code edits.

**S1's batch-13 style side cherry-picked (`ec0a6d01`) and re-verified, not trusted**: the exact
5 flips S1 claimed (figure, table-bordercolor-001, hr/size, input-align-right-1/2), 0
regressions, 12/12 pins, baseline 160/160 held. **Override-channel inheritance refresh landed**
(`LayoutNode.InheritedChannelProps` + `StyleResolver` refresh logic — S1's batch-13 §2 handoff):
`<ul type=circle><li>` now inherits the hinted circle instead of keeping the pre-hint UA disc;
flips ol-type-supported ×2 (banked slice) + lists-presentational-hints-ascii-case-insensitive
(lists slice), units green, zero lost passes. **DomTests.OffsetLeft ruled a test
order-dependency** (S3's flag): the test relied on earlier classes' persistent Ahem
registration; it now registers Ahem itself and passes in isolation — the engine geometry was
correct all along (50,0,d with Ahem). Test-only edit in shared custody, flagged.

**Banked 302-path slice: 196 pass** (189 → 194 +S1 → 196 +this batch), baseline 160/160 held
across all chunks, css21 52/52, media canary 4/4, uievents 18/73 path-identical.

**Coverage correction**: the batch-1 slice missed 188 tree pages (mostly testharness kind);
several batch-1 citations came from a killed run's partial output. Addendum added to
rulings-batch-7.md; the complete 519-term tree-derived slice is batch 3's measurement with the
retry-chunk runner (`s7-run-chunks.sh`) — long runs are being killed externally on this machine
(exit 127, no crash record).

**Rendered-legend family root-caused and deferred to joint batch 3** (rulings-batch-7b §6): the
engine has zero rendered-legend code; the 16 target reftests use explicit CSS and test the
algorithm itself; implementing it risks the 26 currently-passing fieldset paths, and S1's UA
half is deferred to the same joint batch. Follow-up patch requests to S1: list-type keyword
coverage (`none`, li both-sets — REC-text verification caveat) and body/iframe margin hints.

## 13. S7 batch 3 exit (21 December 2026) — complete 519-term slice measured on integrated main

Verdicts and citations: [rulings-batch-s7-3.md](../rulings-batch-s7-3.md). Branch
`vibe/you-are-s7-layout-rendering` at main `7a4d2583` (Integration Window 1 complete;
this batch is measurement + routing only, no engine code changed).

**Complete tree-derived slice measured** (`s7-rendering-terms-v2.txt`, 519 terms, 9 chunks
via `s7-run-chunks.sh`, reports in `artifacts/s7-b3-complete/`): **435 tests — 251 pass /
164 fail / 12 unsupported / 7 timeout / 1 empty**. Baseline held in all 9 chunks
(0 regressed, 0 missing). **302-subset stable**: 0 diffs pre/post window and 0 diffs vs
the same paths inside this complete run (299 common; 3 non-common = excluded hangers).
**No new hangers** — all 9 chunks completed first-attempt; the 7 timeouts are the
previously reviewed-budget pages.

**136 newly-covered paths first-measured** (55 pass / 79 fail / 1 timeout / 1 empty).
Highlights: `hidden-elements.html` dropped 11→4 fails (S1's UA `[hidden]` list fixed 7;
remainder is exactly the post-target source/track+embed subtests); `hr.html` down to just
the post-target `overflow` subtest (1/18); `setting-overflow-visible.html` 1/2 (control
subtest only, consistent with the batch-1 ruling); `unicode-bidi-ua-rules.html` 130/130
(post-target isolate + S2 exposure).

**Routing of first-measurement fails**: S1-routable UA/hint families (font size 28/28,
form-in-tables 10/10, tables hidden-attr 10/10, table-attribute 29/58, iframe-frameborder
13/13, align 16/23, ascii-case-insensitive 3/3) → patch request to S1, extends their
batch-15 queue; fieldset/legend CSSOM-geometry family (legend.html 19/56, legend-display
36/80, fieldset-display 10/15, etc.) → **joint batch 16** with S1 (split confirmed:
S1 UA sheet half, S7 BoxEngine.LayoutChildrenImpl + Drawer.DrawBorders; canary = 26
passing fieldset paths); `pixel-length-attributes.html` TypeError (body of null) →
harness/integrator; aspect-ratio family (img 38/41, video harness status 2, canvas 11/13)
→ subtest-level routing before any S7 code, batch-4 candidate.

**Coordination**: S1 confirmed R6 attribute-NS resolved both sides (no S7 change); S1
batch 15 = my follow-up patch requests (li both-sets mapping + `none` keyword +
body/iframe margin hints), commit hash incoming → I re-run the lists slice on landing.
Joint batch 16 evidence window to be proposed by S1 after batch 15 commits.

### 13.1 Addendum — aspect-ratio family subtest-level ruling (same day, read-only)

The §3.5 "batch-4 candidate" routing is **superseded**: subtest-level read of all six
family pages (source + measured subtest status) rules the **entire family post-target**
for the HTML 5.0 REC — all 51 computed-style subtests fail on the CSS `aspect-ratio`
property (Box Sizing L4, ~2020; engine returns `undefined`), the img ratio subtests test
the post-2014 WHATWG "map to the aspect-ratio property" algorithm, picture/lazy pages add
`srcset`/`<source width/height>`/`loading=lazy` (all post-REC), video timeouts wait on
`loadeddata` (media pipeline). Passing subtests (canvas surface-size ×2, content-aspect-
ratio) confirm target-era behavior already holds. **No S7 work, no S1 work, no batch-4
slot; family closed.** Ruling detail in rulings-batch-s7-3.md §3.5. One residue
observation (invalid-dimension-value ignoring, img `width=50%` → `"100px"`) noted for the
integrator's pixel-length-attributes harness work; no clean target-era assertion
extractable from this family.

## 14. S7 batch s7-4 exit (23 December 2026) — P1 hint-key border visibility + P2 headless child-page layout trigger

Verdicts and citations: [rulings-batch-s7-4.md](../rulings-batch-s7-4.md). Both items are
S1 batch-15 patch requests routed by the coordinator. Base: main `f4c48af1`.

**P1 — `GetBorderSideWidth` honours presentational-hint keys for real elements only**
(`Lite/Extensions/DrawCommandExtensions.cs:2545`). Root cause: the `HintAppliedProps`
exclusion blocked hint-written border widths from layout geometry (`Box.Border`), paint,
AND `JsComputedStyle` used reads (`JsComputedStyle.cs:52-55` read `_node.Box.Border.*`),
while border-style reads already saw hints via `TryResolveStyle`. Landed as S1's proposed
narrow variant: hint keys honored for real (non-`#`) elements only, cascade-marked keys
still excluded (Acid2 guard), unmarked inline channel unchanged. Blast radius: hr `size`,
table `border`, replaced `border` hint widths already stamped on main become visible.

**P2 — `EnsureLayout` recurses into ChildPage roots** (`Lite/Scripting/JsEngine.cs:1710`).
Root cause: `getComputedStyle` triggers the static `JsEngine.Instance?.EnsureLayout()`,
which laid out only `_root`; paint lays out child roots via `PaintIframe`→`DrawToBitmap`.
Landed as a paint-mirroring recursion (frame `ContentBox` sizing, `ViewportHeight` sync,
`display:none` subtree skip, nested-frame recursion; does not call the child engine's own
EnsureLayout). **Custody: one-batch §4.1 grant from the coordinator recorded in the
rulings; S3 to review the commit.**

**Verification (all green):** pins 6/6 (`Html5S74HintBorderChildLayoutTests`); filtered
units Acid 9/9, Iframe 26/26, Border 82/82, Layout 158/158, Table 146/146; css21 52/52;
media canary 4/4; complete 519-term slice — 435 paths, **exactly 1 diff:
`the-hr-element-0/size-with-color-or-noshade.html` fail→pass** (P1's intended effect),
0 regressions, baseline held all 9 chunks.

**Program finding — acid2 broken on main since the window merges (NOT this batch):**
`--suite acid` shows acid2 35541 differing pixels (7.404%) and acid2-scrolled 33508
(6.981%); a control run on the clean tree (both engine files reverted) gives **identical
counts**, and re-applying this batch gives identical counts again — pixel-identical,
acid-neutral. Acid2's source has no hint attributes and no iframes. acid1 passes. The
acid2 baselines need a regression bisect of the window merges or visual sign-off +
re-approval — flagged to the coordinator; not adjusted here. (Also fixed this batch's
tooling gap: `vendor/acid` junction added, same pattern as `vendor/wpt`.)

**Out-of-scope observations flagged in rulings §4:** child-window script-visible
innerWidth/innerHeight never synced from the frame box (S2); iframe `display:none` does
not materialize via `<style>` or inline style (pre-existing quirk); script-set inline
styles on child-document elements don't reach layout (pre-existing style-channel gap).
S1's R8 ruling on the img `width=50%` residue accepted (not a defect).

**Next:** cherry-pick S1's batch 15 (`39f637cf`+`d762d9e3`) for joint verification
(coordinator-approved, Window-1 precedent): lists slice, iframe-body-margin-attributes
(child cases should flip with P2), iframe-marginwidth-marginheight (window[0].document
TypeError = S2/S3). Then joint batch-16 window with S1 (fieldset/legend + parked iframe
half riding along; canary = 26 passing fieldset paths + banked slice). Reset at Window 3.

## 15. Post-Window-3 joint verification on integrated main `2bbe6d0f` (23 December 2026)

Re-based losslessly (s7-4 + S1 batch-15 both ancestors). Provisioning re-verified
(vendor/wpt + vendor/acid junctions, manifest, DLL stamp 7bb1d2BF…). Chain: build 0
errors → complete 519-term slice (9/9 chunks first-attempt) → joint slices → css21 52/52
→ canary 4/4. Reports: `artifacts/s7-w3-*.log/json`, slice in `s7-w3-complete/`.

**Verified flips (fail→pass):** li-type-supported(+xhtml), ul-type-supported(+xhtml)
(S1 batch-15 list keywords; ol held pass); **iframe-body-margin-attributes 3/3 PASS
incl. both child cases** — P2 (EnsureLayout ChildPage recursion) + S1's marginwidth
propagation hints confirmed on the integrated identity (child cases previously read 0px
headless). Bonus: iframe-scrolling-attribute(-values) pass.

**REGRESSION (pass→fail, 2 banked paths, S1 custody):** body-margin-3a/3b (C-pass.txt
:418-419). WPT pins `<body rightmargin=100 bottommargin=100>` with all margins at 8px —
rightmargin/bottommargin on body must be IGNORED; S1's R4 hint block mapped them anyway
(got 100px). Baseline system caught it: one chunk reported "31/33 held (2 regressed)".
Ruling flip per §4.6 on WPT evidence: rightmargin/bottommargin hints are NOT target
behavior. Patch request to S1: remove those two mappings, keep leftmargin/topmargin/
marginwidth/marginheight; suggested folding into the batch-16 landing. P1/P2 not
implicated (margin reads, no borders/iframes).

**Unchanged as predicted:** iframe-marginwidth-marginheight fails on "cannot read
property 'document' of undefined" (window[0] projection — S2/S3 custody).
iframe-frameborder before-state recorded for batch 16 (13 subtests, border-style ""
vs expected "inset" — parked UA rule not landed).

Slice totals: 435 paths, 7 diffs vs pre-window (5 flips + 2 regressions), 255 pass /
161 fail / 12 unsupported / 6 timeout / 1 empty.
