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
| The 18 «GB18030-2022 1–18» WPT subtests (U+FE10–U+FE19, U+9FB4–U+9FBB → A6 D9…FE A0) | **target per manifest — era uncertainty flagged** | These vectors assert the **GB18030-2022 revision** of the index (downloaded index dated 2024-09-18 carries it: index[7182] = U+FE10). A 2014-era index mapped those pointers to PUA code points and left U+FE10 etc. unmapped (NCR). The program's encoding lane has tracked the current Encoding Standard since batch 1 (current label table, current WPT-vendored indexes), and the manifest classifies the files included — so the current-revision behavior is implemented, and the 18 era-divergent subtests are **flagged here for integrator adjudication** rather than silently absorbed. The 18 «GB18030-2022 19–36» vectors (U+E78D…U+E864) are era-invariant (side table now, direct index hit then — same bytes). The 207-iteration ranges loop likewise asserts the current ranges table; flagged wholesale with the same note. |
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

| Check | Result |
| --- | --- |
| Table generation (`scripts/gen-whatwg-encoding-tables.py`, extended additively) | `gb18030.bin.gz` 23,940 entries / 56,101 bytes; `gb18030ranges.bin.gz` 207 pairs / 1,033 bytes; the four pre-existing tables regenerate **byte-identical** (git shows no modification) |
| Index data spot checks (section 3) | all pass, including the U+3000 duplicate (pointers 6176/6555) and the 2022-revision entries |
| `dotnet build Lite.sln -c Release` | 0 errors |
| `Lite.Tests --filter WhatwgEncoder` (net8.0) | **17 passed, 0 failed** (13 pre-existing + 4 new: both published-vector tests, the 207-range loop, the seam/first-pointer test) — every published WPT vector passes, including all 36 «GB18030-2022» subtests and all 207 range starts |
| `Lite.Tests --filter Encoding` | 51 passed, 0 failed (no regression) |
| `Lite.Tests --filter TextTrack` / `Media` / `Canvas` / `CanvasScript` | 26 / 19 / 24 / 15 passed, 0 failed (no regression) |
| Cluster `--baseline C-pass.txt` + canary | PENDING — filled after the evidence runs |
