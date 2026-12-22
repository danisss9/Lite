# Batch 14 rulings — S8 batch 3: the GBK / gb18030 encoders

S8 (Media, encoding & canvas), branch `vibe/webvtt-text-track-surface`, from `main` at `290630a5`.
Written before the code, per truth rules §4.6. Scope: the two encoder families still
unimplemented in S8 custody, on the existing `FormEncoding.LabelResolver` seam
(`WhatwgEncoders.ForCanonicalName` / `ForLabel`, module- initializer installed).

## 1. Citation basis

- **The Encoding Standard itself** (encoding.spec.whatwg.org) — fetched live this batch with
  curl after the built-in fetcher truncated the index at ~32 KB. Downloaded:
  `index-gb18030.txt` (identifier `ff1c9a92…`, dated 2024-09-18; 23,940 pointers, the
  two-byte space) and `index-gb18030-ranges.txt` (207 ranges), plus the spec text for the
  gb18030 encoder handler, the GBK encoder («GBK's encoder is gb18030's encoder with its
  is GBK set to true»), and the index infrastructure definitions. The spec section numbers
  cited below are the Encoding Standard's own (§10.2.2 gb18030 encoder, §10.1.2 GBK encoder,
  §6 indexes) — the HTML 5.0 REC's encoding dependency is this standard (the program's
  encoding lane has tracked it current since batch 1: the 228-row label table, the WPT-vendored
  big5/euckr/jis indexes).
- **The WPT vectors** (pinned revision `4fea7806`): `encoding/legacy-mb-schinese/gbk/gbk-encoder.html`
  (36 vectors) and `.../gb18030/gb18030-encoder.html` (36 vectors + a 207-iteration ranges
  loop). Both files encode through `<a href>` query percent-encoding with the document's
  charset — i.e. they exercise the encoder through the URL serialiser, not through a JS
  TextEncoder API.
- **Manifest classifications** (html5-applicability.json): `gbk-encoder.html` and
  `gb18030-encoder.html` are **included** (reviewed 2026-11-05, reviewed-failing);
  `gbk-decoder.any.js` / `gb18030-decoder.any.js` are **post-target** (the TextDecoder JS API
  is not part of the 2014 REC's encoding dependency) — so no decoder work is in scope, and
  none is done.

## 2. Per-family rulings

| Family | Verdict | Basis and disposition |
| --- | --- | --- |
| GBK encoder (canonical name `GBK`; labels `gbk`, `gb2312`, `chinese`, … per the 228-row label table) | **target** | Encoding Standard §10.1.2: gb18030's encoder with `is GBK` — ASCII passthrough, U+20AC → 0x80, the 18-entry asymmetric PUA side table, first-pointer two-byte emission from index gb18030, error (html mode NCR) when unmapped. ASCII-compatible, so it belongs on the resolver seam. Implemented table-driven, inverting the same index the standard pairs it with. |
| gb18030 encoder (canonical name `gb18030`) | **target** | Encoding Standard §10.2.2 handler, extracted verbatim: ASCII → byte; **U+E5E5 → error** (the index maps 0xA3 0xA0 to U+3000, so U+E5E5 cannot roundtrip); isGBK && U+20AC → 0x80; the 18-entry side table; first-pointer two-byte emission (leading = pointer/190 + 0x81, trailing = pointer%190, offset 0x40 if trailing < 0x3F else 0x41); isGBK → error; otherwise the ranges pointer (U+E7C7 → 7457 special case; else last range with code point ≤ cp, pointer = range pointer + cp − range code point) emitted as four bytes (b1 = p/12600 + 0x81, b2 = (p%12600)/1260 + 0x30, b3 = (p%1260)/10 + 0x81, b4 = p%10 + 0x30). |
| The 18 «GB18030-2022 1–18» WPT subtests (U+FE10–U+FE19, U+9FB4–U+9FBB → A6 D9…FE A0) | **target per manifest — era uncertainty flagged** | These vectors assert the **GB18030-2022 revision** of the index (downloaded index dated 2024-09-18 carries it: index[7182] = U+FE10). A 2014-era index mapped those pointers to PUA code points and left U+FE10 etc. unmapped (NCR). The program's encoding lane has tracked the current Encoding Standard since batch 1 (current label table, current WPT-vendored indexes), and the manifest classifies the files included — so the current-revision behavior is implemented, and the 18 era-divergent subtests are **flagged here for integrator adjudication** rather than silently absorbed. The 18 «GB18030-2022 19–36» vectors (U+E78D…U+E864) are era-invariant (side table now, direct index hit then — same bytes). The 207-iteration ranges loop likewise asserts the current ranges table; flagged wholesale with the same note. **→ Adjudicated 2026-12-22: see §6 (era ruling) — this row's "implemented" state is superseded.** |
| `gbk-decoder.any.js` / `gb18030-decoder.any.js` | **post-target (manifest)** | TextDecoder JS API not in the 2014 REC's encoding dependency. No decoder implemented; document decoding for these labels already routes through the AngleSharp layer's code-page path, which is outside this batch. |
| WPT visibility of the two encoder pages | **blocked on other lanes, expected** | Both pages assert through `a.href` query percent-encoding under `<meta charset=gbk/gb18030>` — per the integrator's chain correction these gate on **S2's URLUtils mixin + S6's JsUrl document-charset encoding**, not on this encoder. They stay red on this branch; the unit pins below carry the vectors. `test-timeouts.txt` already carries 900 s budgets for both pages (lane B, 18 Dec 2026). |
| Seam integration | **target** | Adding `"GBK"` and `"gb18030"` to `WhatwgEncoders.ForCanonicalName` makes `ForLabel` resolve them (both are ASCII-compatible, unlike ISO-2022-JP which resolves but is dropped by §4.10.22.5's selection). S5's form-submission path then produces spec bytes for `accept-charset=gbk` documents. |

## 3. Data provenance and verification of the tables (done before coding)

- `index-gb18030.txt`: 23,940 entries, pointers 0–23939, dense; **one duplicate code point:
  U+3000 at pointers 6176 and 6555** (6555 = the 0xA3 0xA0 position) — this is exactly why the
  spec mandates the **first** pointer for the reverse lookup and the U+E5E5 error. Spot checks
  against the WPT vectors: index[0] = U+4E02 (%81@), index[6080] = U+E4C6 (%A1@),
  index[6432] = U+20AC (gb18030 %A2%E3), index[7182] = U+FE10 (2022 revision present),
  index[23775] = U+9FB4 (%FEY), index[23939] = U+E4C5 (%FE%FE).
- `index-gb18030-ranges.txt`: 207 ranges; **zero** range-start code points also present in the
  main index (so the encoder's index-first path order cannot contradict the WPT ranges loop);
  the 18 side-table code points are absent from the main index; U+E5E5/U+E7C7/U+E7C8 absent.
- The ranges-pointer algorithm (U+E7C7 → 7457; else last range with cp ≤ target, pointer =
  range pointer + cp − range cp) reproduces every WPT vector pointer exactly
  (U+1F4A9 → 251633 → bytes 94 39 DA 33 = `%949%DA3`; U+E7C8 → 33470 → `%836%C80`;
  U+E7C7 → 7457 → `%815%F47`) and round-trips all 207 range starts.
- Both index files are committed under `Lite/Encoding/Tables/src/` (with their spec identifiers
  in the file headers) so `scripts/gen-whatwg-encoding-tables.py` reproduces the binary tables
  offline; the script is extended additively (existing four tables unchanged).

## 4. Interop / implementation notes

- The existing `Reverse` helper keeps the **last** pointer (Big5/jis duplicate rule); the
  gb18030 encoder needs the **first** pointer (spec: «The index pointer for codePoint in index
  is the first pointer corresponding to codePoint»), so a separate first-pointer inversion is
  added rather than changing the shared helper's semantics under the five green encoders.
- Error mode is `html` (the URL-encoded serialiser's mode): unrepresentable code points become
  `&#decimal;` — e.g. GBK U+1F4A9 → `&#128169;` (%26%23128169%3B), GBK U+00A5 → `&#165;`
  (the «legacy WebKit case»: WebKit used to map it; the spec index does not).
- The ISO-2022-JP half-width katakana defect (pinned, deferred — U+FF61 at pointer 161 where
  the published vector expects pointer 2) is untouched and stays recorded in rulings-batch-2.md.

## 5. Verification

> Rows below record the batch-3-initial (2022-index) state where marked; the era-aligned
> final state is in §6 and in the updated rows.

| Check | Result |
| --- | --- |
| Table generation (`scripts/gen-whatwg-encoding-tables.py`, extended additively) | batch-3-initial: `gb18030.bin.gz` 23,940 entries / 56,101 bytes (2022 index) — **superseded by §6**: regenerated from the 2014-09-15 snapshot, 56,092 bytes; `gb18030ranges.bin.gz` 207 pairs / 1,033 bytes unchanged (ranges data byte-identical across eras); the four pre-existing tables regenerate **byte-identical** (git shows no modification) |
| Index data spot checks (section 3) | batch-3-initial: all pass, including the U+3000 duplicate (pointers 6176/6555) and the 2022-revision entries — **superseded by §6** (2014-snapshot spot checks: ptr 7182=U+E78D, 7533=U+E7C7, 23775=U+E81E, 23845=U+E864) |
| `dotnet build Lite.sln -c Release` | 0 errors (re-verified after the §6 alignment) |
| `Lite.Tests --filter WhatwgEncoder` (net8.0) | **17 passed, 0 failed** — batch-3-initial asserted every published WPT vector incl. all 36 «GB18030-2022» subtests; **era-aligned final state (§6)**: the 19 reclassified subtests' pins now assert 2005-target behavior with POST-TARGET citations (18 GBK NCR + 18 gb18030 four-byte + U+E7C7→A8BC + 2 U+1E3F pins), vectors 19–36 and all 207 range starts unchanged and green |
| `Lite.Tests --filter Encoding` | 51 passed, 0 failed (no regression; re-verified after §6) |
| `Lite.Tests --filter TextTrack` / `Media` / `Canvas` / `CanvasScript` | 26 / 19 / 24 / 15 passed, 0 failed (no regression; re-verified after §6) |
| Cluster `--baseline C-pass.txt` + canary | **All evidence runs on the final committed state (ebe56b41/df57b04f), clean tree, `completed: True` in every report.** Cluster (`artifacts/s8-b3-run.json`): 44/385 passed; **baseline 42/42 in-scope passing paths held (0 regressed, 0 missing)** — every red entry is an expected cross-lane gate (canvas `toDataURL`/`toBlob` "not a function" + `Image` ReferenceError await S2/S3 applying the s8-b2-* diffs; track 60 s timeouts await the s8-b1-* entry-point diffs; the schinese encoder pages fail on bytes pending S2's URLUtils + S6's JsUrl document-charset chain, as ruled in §2). Canary run 1 (`artifacts/s8-b3-canary.json`): 154/155, **baseline 35/35 held (0 regressed, 0 missing)**; the lone failure `execution-timing/081.html` (script-scheduler ordering) is a load-dependent flake — it passed in the batch-2 canary, passed **3/3 on isolated re-run** (890–948 ms), and this batch's diff touches only gb18030 encode tables. Canary re-run (`artifacts/s8-b3-canary2.json`): **155/155 passed, baseline 35/35 held (0 regressed, 0 missing)** — clean record, zero losses |

## 6. Era ruling (integrator, 2026-12-22) — GB18030-2005 index alignment

**Ruling.** The 2014 REC pins its encoding dependency (REC §8.2.2) to the 2014-era Encoding
Standard snapshot referencing **GB18030-2005**, not the 2022 revision. Sections 1–5 record the
batch-3-initial state (2022 index, current-revision behavior, era uncertainty flagged for
adjudication); this section records the adjudication and the alignment. Where earlier sections
describe 2022-revision behavior as implemented, this section supersedes.

**The 2014-era snapshot.** whatwg/encoding commit `5e841c9349d6` (2014-09-15, the last pre-REC
commit touching the indexes): `index-gb18030.txt` identifier `7cc86532…`, dated 2014-09-15,
23,940 pointers; `index-gb18030-ranges.txt` identifier `f963aaa1…`, 207 ranges. Both are now
committed under `Lite/Encoding/Tables/src/` (replacing the 2024-09-18 copies), and
`gb18030.bin.gz` is regenerated from the 2014 index (56,092 bytes; spot-verified ptr
7182=U+E78D, 7533=U+E7C7, 23775=U+E81E, 23845=U+E864, 2022 values gone; the four pre-existing
tables regenerate byte-identical). `gb18030ranges.bin.gz` is unchanged (1,033 B) — the ranges
data is byte-identical across eras (only the Date header differs).

**Exactly 19 index pointers differ 2014→2022:**

| Pointers | 2014-09-15 (GB18030-2005) | 2022 revision |
| --- | --- | --- |
| 7182–7188, 7201, 7202, 7208 | U+E78D–U+E796 (PUA) | U+FE10–U+FE19 |
| 7533 | U+E7C7 (PUA) | U+1E3F |
| 23775, 23783, 23788, 23789, 23795, 23812, 23829, 23845 | U+E81E, E826, E82B, E82C, E832, E843, E854, E864 (PUA) | U+9FB4–U+9FBB |

**Ranges loop era-invariance (verified, not assumed).** Zero overlap between the 207
range-start code points and the 19 changed mappings → no ranges-loop subtest asserts
era-divergent data; all 207 stay included. (Dry-run instrumentation note: the first dry run
inventoried 253 gb18030 subtests vs the runner's 254 — root cause was one ranges.js entry in
ES6 five-digit form `[189000, "\u{10000}"]`, missed by the count regex; fixed, the dry run now
inventories 254 = 47 vectors + 207 ranges, matching the runner exactly.)

**2014-era algorithm differences** (2014 spec source @5e841c9): no separate GBK encoding
(`gbk`/`gb2312`/`chinese` were labels of gb18030 — one encoding); no isGBK flag; no €→0x80
encoder rule (€ sits at index pointer 6432 → A2E3 in both eras); no U+E5E5 error rule; no
U+E7C7 ranges special case; no asymmetric PUA side table. The 2014 encoder is: ASCII → byte;
first index pointer → two bytes; else ranges pointer → four bytes.

**Changes made (this alignment):**

1. Tables replaced with the 2014-09-15 snapshots; binary regenerated (above).
2. `WhatwgEncoders.cs`: `Gb18030SideTable` (18 entries) removed — verified fully redundant
   under the 2005 index (all 18 PUA code points yield identical bytes via direct index
   lookup); the U+E7C7→7457 special case in `Gb18030RangesPointer` removed — unreachable under
   the 2005 index (U+E7C7 is an ordinary index hit at pointer 7533 → two bytes A8BC, and index
   lookup precedes the ranges path). Doc comments carry era notes referencing this section.
3. `WhatwgEncoderTests.cs`: 39 pins now carry the era split — 18 GBK NCR pins + 18 gb18030
   four-byte pins for U+FE10–FE19 / U+9FB4–9FBB, the U+E7C7→A8BC pin (pointer 7533, 2005
   direction), and two U+1E3F pins (pointer 7533, 2022 direction). Vectors 19–36
   (U+E78D…U+E864) untouched: era-invariant (side table now, direct index hit then — same
   bytes).
4. Reclassification script `scripts/review-s8-b3-gb18030-2022-post-target.py` (review-script
   pattern: dry-run default, `--apply` only with the manifest owner's go-ahead, marker
   `S8-B3-ERA`, formatting-preserving writer, invariants extended for mixed `assertions[]`
   arrays). Dry run: `gbk-encoder.html` 49 subtests / 18 post-target; `gb18030-encoder.html`
   254 subtests / 19 post-target (the 18 «GB18030-2022 1–18» + «Ranges pointer special case»,
   which asserts the 2022-only four-byte form of U+E7C7). Report:
   `docs/html5-phase/patches/s8-b3-gb18030-2022-reclassification-dryrun.txt`. **Manifest
   untouched — awaiting the owner's `--apply` go-ahead** (same cadence as the batch-1 VTTCue
   reclassifications).

**2005-target expectations** (independently computed from the committed 2014 tables by
`scripts/s8-b3-era-check.py`, which also reproduces A8BC / A2E3 / 9439DA33 as sanity): the 18
code points U+FE10–FE19, U+9FB4–9FBB are absent from the 2005 index → GBK: NCR `&#65040;`…
`&#65049;`, `&#40884;`…`&#40891;`; gb18030: four-byte forms FE10→84318236, FE11→84318237,
FE12→84318238, FE13→84318239, FE14→84318330, FE15→84318331, FE16→84318332, FE17→84318333,
FE18→84318334, FE19→84318335, 9FB4→82359037, 9FB5→82359038, 9FB6→82359039, 9FB7→82359130,
9FB8→82359131, 9FB9→82359132, 9FBA→82359133, 9FBB→82359134. U+E7C7 → A8BC both families
(index pointer 7533). U+1E3F → GBK `&#7743;`; gb18030 8135F437 (ordinary ranges algorithm,
pointer 7457). All 39 pins pass against the implementation (17/17 WhatwgEncoder tests).

**Structural questions flagged for integrator adjudication (NOT unilaterally changed).**
Under a literal 2014 reading, more current-WPT vectors are post-target than the 19
reclassified: the 2014 snapshot had no separate GBK encoding, no isGBK flag, no €→0x80 rule,
no U+E5E5 error rule, and the `gbk`→"GBK" canonical-name mapping in
`EncodingLabels.cs`/`EncodingNames.cs` is itself post-2014 structure. Concretely (computed
from the committed 2014 tables): literal-2014 U+00A5 → 81308436, U+22EF → 8136E538,
U+301C → 8139A431, U+10FFFF → E3329A35, U+E5E5 → 8339B136 (all four-byte, where the current
GBK vectors assert NCRs), and € → A2E3 (where gbk-encoder.html asserts %80). The current
implementation keeps the current-spec structure (GBK separate, isGBK, € rule, U+E5E5 rule)
with 2005 index values, per the integrator's literal actions (reclassify the 2022-dependent
subtests; revert differing mappings to 2005 values). Whether to align the structure itself
(merge GBK into gb18030, drop the € / U+E5E5 rules, relabel) needs the integrator's ruling —
it would reclassify further WPT vectors and touches label tables other lanes' seams depend
on.
