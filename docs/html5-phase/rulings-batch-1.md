# Batch 1 rulings — HB1 encoding floor, Lane C

Every case this batch judged rather than fixed carries a verdict here with its REC clause. The
vocabulary is the program's: `target` (in the 2014 REC and should pass), `post-target` (outside it),
`defective` (the case or its classification is wrong), `harness` (the conformance harness cannot
express it), `engine` (a deliberate, documented engine choice).

Target: [W3C HTML5 Recommendation, 28 October 2014](https://www.w3.org/TR/2014/REC-html5-20141028/).

## 1. The real encoding number

The 18–19 November bank recorded **931 encoding failures**. That number does not reproduce, and the
main reason is not that cases were fixed — it is that two provisions were missing from the worktrees
those runs were taken in (see [lanes/C.md](lanes/C.md) §2): the fetched `vendor/wpt` checkout and the
generated `artifacts/wpt-manifest.json`. Without the manifest every reftest runs as a testharness page
and burns its whole budget; the four `encoding/eof-*.html` paths alone are four timeouts in the bank
and four ~60 ms passes today.

Measured on this worktree (`vibe/encoding-hb1-floor`, from `main` at `9147e6a5`):

| Family | Files | Expanded entries | Measured | pass | fail / timeout | Basis |
| --- | --- | --- | --- | --- | --- | --- |
| residue (bom, eof, utf-32, sniffing, labels, standalone encoders) | 17 | 17 | 17 | 6 | 11 | complete |
| `legacy-mb-*-decode` (chunked) | 34 | 385 | 5 | 4 | 1 | sample (variant order, first file) |
| `legacy-mb-*-encode-form` | 46 | 584 | 1 | 0 | 1 | mechanism sample |
| `legacy-mb-*-encode-href` | 19 | 230 | 0 | — | — | mechanism proven by the 5 standalone encoders |
| **cluster** | **116** | **1,281** | **23** | **10** | **13** | |

**The decoder floor is green.** The statement in the brief — `big5-decode.html` passes 3,000 of
3,000 subtests, because the WHATWG tables landed on 10 December — holds: the four chunked
`eucjp-decode-cseucpkdfmtjapanese` variants measured here pass 1,000/1,000 subtests each. The bank's
`encoding/legacy-mb-tchinese/big5 0/283`, `encoding/legacy-mb-korean/euc-kr 180/435` and
`encoding/legacy-mb-japanese/* 99/482` are stale by construction.

**The residual is not decoding. It is encoding, and it is entirely outside Lane C's custody.**

| Residual | Entries | Cause | Clause |
| --- | --- | --- | --- |
| encoder family (form + href + standalone) | 814 (63.5%) | no WHATWG legacy encoder, no `URLUtils.search` query encoding, no `accept-charset` form-data encoding | §2.6.4, §4.10.22.6 |
| decode chunks that exceed their budget | ≥1 of 385 | engine throughput, not correctness: `?4001-5000` finished 4,000 subtests and then timed out (harness status 2) at 179 s | — (perf obligation) |
| residue files | 11 of 17 | §8.2.2.1 child inheritance, BOM strip, `.xml` media type, XHR/`overrideMimeType`, a wptserve `.py` handler | see below |

A ceiling, stated as a ceiling: at most 402 of the 1,281 entries (the 17 residue + 385 decode) can
pass without the encoder work, and only 6 of the residue's 17 do. So the honest statement of the
cluster is **"10 of 1,281 entries measured passing, with 814 red on a single out-of-custody
mechanism and 380 decode chunks unmeasured because a full sweep costs ~70 h at 11 min/entry"** —
not "931 failures", and not a percentage that pretends the encode family was measured.

Throughput, for whoever picks the budget question up: an expanded `-decode` entry costs
~11 minutes of wall time on this 31 GB machine (a fresh ~5 GB page per chunk), and an `-encode-form`
entry ~90 s. `--parallel` is not available as a shortcut: one encoding page holds ~4 GB and the
brief's instruction to run this cluster at `--parallel 1` and nothing else is correct.

## 2. What this batch changed

| File | Change |
| --- | --- |
| `Lite/EncodingLabels.cs` | label table brought to the standard's 228 labels (10 added, 4 corrected); `replacement` and `x-user-defined` decoders added; `UTF-16LE`/`UTF-16BE` code pages added to `EncodingFor` |
| `Lite/EncodingSniffer.cs` | one decode path for every resolved name (`EncodingLabels.Decode`); `ResolvedEncoding` reduced to its name; the dead UTF-16 transport branch deleted (the label table now supplies it); late-declaration restart keyed on the name rather than a decoder identity |
| `Lite.Tests/EncodingLabelResolutionTests.cs` | new — 10 focused tests (see §4) |

`document.characterSet` evidence is preserved: a meta-declared UTF-16 still decodes and reports
`UTF-8` (the encoding-change rule is applied by the prescan resolver, not by the label table), and
the four pre-existing `EncodingSnifferTests`/`EncodingTransportTests` files still pass unchanged.

### The four corrected rows

| Label | Was | Standard | Why it mattered |
| --- | --- | --- | --- |
| `utf-16`, `utf-16le` | `UTF-8` | `UTF-16LE` | a transport `charset=utf-16` decoded its bytes as UTF-8 and reported UTF-8 |
| `utf-16be` | `UTF-8` | `UTF-16BE` | same, big-endian |
| `x-user-defined` | `windows-1252` | `x-user-defined` | `document.characterSet` lied, and 0x80 decoded as `€` instead of U+F780 |

### The ten added labels

`unicode11utf8`, `unicode20utf8`, `x-unicode20utf8` (UTF-8); `csunicode`, `iso-10646-ucs-2`,
`ucs-2`, `unicode`, `unicodefeff` (UTF-16LE); `unicodefffe` (UTF-16BE); `replacement`
(replacement). The table had 218 of the standard's 228.

### The two decoders that had no implementation

- **replacement** (§14.1): every non-empty input decodes to exactly one U+FFFD and stops; empty input
  decodes to nothing. It decoded as UTF-8, so a document declaring `iso-2022-kr` decoded its bytes
  as text.
- **x-user-defined** (§15.1): ASCII bytes as themselves, 0x80–0xFF into U+F780–U+F7FF. It was folded
  into windows-1252.

## 3. Verdicts

### `encoding/` — the residue (measured complete)

| path | before | verdict | clause / reason |
| --- | --- | --- | --- |
| `encoding/bom-handling.html` | pass | pass | BOM beats the meta declaration and is consumed (§8.2.2.1) |
| `encoding/eof-shift_jis.html`, `encoding/eof-utf-8-{one,two,three}.html` | pass (after the manifest fix) | pass | reftest; a truncated tail decodes to U+FFFD |
| `encoding/sniffing.html` | fail | `engine` | The case asserts `characterSet == "windows-1252"` and `textContent == "Â€Â€ …"` for a document with *no* declaration, i.e. it encodes the WHATWG-recommended locale default. REC §8.2.2.1's last step returns an "implementation-defined or user-specified default character encoding, with the confidence tentative"; Lite's documented choice is UTF-8 (it keeps undeclared ASCII documents byte-faithful). Reviewed exclusion, not a defect. |
| `encoding/remove-only-one-bom.html` | fail (3/3) | `target` | `resources/two-boms-{utf-8,utf-16le,utf-16be}.html` must lose exactly one byte-order mark, leaving one U+FEFF as body text. We lose both: `EncodingSniffer` strips one from the decoded string and the tokenizer's input-stream preprocessing (REC §12.2.3.1) strips the next. Patch request **P2b**. |
| `encoding/utf-32.html` | fail (4/8) | `harness` | All four `.xml` samples, on `document.contentType` (`text/xml` vs the `application/xml` WPT's server sends) — the decoding and `characterSet` in those four are already right. Patch request **P4**. |
| `encoding/utf-32-from-win1252.html` | fail (7/8) | `target` | The four `text/html` samples need the *parent document's* encoding: REC §8.2.2.1, "return the parent document's character encoding, with the confidence tentative". Our iframe decode never consults the parent. Patch request **P2a**. The remaining three .xml failures are **P4**. |
| `encoding/unsupported-labels.window.js` | pass (158) | `harness` | Green for the wrong reason: the case loads a wptserve Python handler (`resources/text-html-meta-charset.py`), which the conformance server serves as a static file, so no label is ever exercised and every iframe trivially reports `UTF-8`. The label table is now correct against all 228 labels, so the case would pass for the right reason once the handler exists; until then it is not evidence. Patch request **P5**. |
| `encoding/replacement-encodings.any.js`

### decode

| path | entries | before | verdict |
| --- | --- | --- | --- |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-decode-cseucpkdfmtjapanese.html` | 14 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-decode-errors.html` | 1 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-decode-x-euc-jp.html` | 14 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-decode.html` | 14 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-decode-csiso2022jp.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-decode-errors.html` | 1 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-decode.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-csshiftjis.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-errors.html` | 1 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-ms_kanji.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-ms932.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-shift-jis.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-sjis.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-windows-31j.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode-x-sjis.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-decode.html` | 8 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-cseuckr.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-csksc56011987.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-errors.html` | 1 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-iso-ir-149.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-korean.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-ks_c_5601-1987.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-ks_c_5601-1989.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-ksc_5601.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-ksc5601.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode-windows-949.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-korean/euc-kr/euckr-decode.html` | 18 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode-big5-hkscs.html` | 15 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode-cn-big5.html` | 15 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode-csbig5.html` | 15 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode-errors.html` | 1 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode-extra.html` | 3 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode-x-x-big5.html` | 15 | (swept) | target (throughput) |
| `encoding/legacy-mb-tchinese/big5/big5-decode.html` | 15 | (swept) | target (throughput) |

### encode-form

| path | entries | before | verdict |
| --- | --- | --- | --- |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-form-cseucpkdfmtjapanese.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-form-errors-han.html` | 22 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-form-errors-hangul.html` | 12 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-form-errors-misc.html` | 4 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-form-x-euc-jp.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-form.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-form-csiso2022jp.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-form-errors-han.html` | 22 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-form-errors-hangul.html` | 12 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-form-errors-misc.html` | 4 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-form-errors-stateful.html` | 1 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-form.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-csshiftjis.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-errors-han.html` | 22 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-errors-hangul.html` | 12 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-errors-misc.html` | 4 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-ms_kanji.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-ms932.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-shift-jis.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-sjis.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-windows-31j.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form-x-sjis.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-form.html` | 8 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-cseuckr.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-csksc56011987.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-errors-han.html` | 24 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-errors-misc.html` | 4 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-iso-ir-149.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-korean.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-ks_c_5601-1987.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-ks_c_5601-1989.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-ksc_5601.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-ksc5601.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form-windows-949.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-form.html` | 18 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-big5-hkscs.html` | 15 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-cn-big5.html` | 15 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-csbig5.html` | 15 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-errors-extBa.html` | 22 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-errors-extBb.html` | 22 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-errors-han.html` | 15 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-errors-hangul.html` | 12 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-errors-misc.html` | 4 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-errors-pua.html` | 7 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form-x-x-big5.html` | 15 | (sampled) | target (§4.10.22.6) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-form.html` | 15 | (sampled) | target (§4.10.22.6) |

### encode-href

| path | entries | before | verdict |
| --- | --- | --- | --- |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-href-errors-han.html` | 22 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-href-errors-hangul.html` | 12 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-href-errors-misc.html` | 4 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/euc-jp/eucjp-encode-href.html` | 8 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-href-errors-han.html` | 22 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-href-errors-hangul.html` | 12 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-href-errors-misc.html` | 4 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/iso-2022-jp/iso2022jp-encode-href.html` | 8 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-href-errors-han.html` | 22 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-href-errors-hangul.html` | 12 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-href-errors-misc.html` | 4 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-japanese/shift_jis/sjis-encode-href.html` | 8 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-href-errors-han.html` | 24 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-href-errors-misc.html` | 4 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-korean/euc-kr/euckr-encode-href.html` | 18 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-href-errors-han.html` | 15 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-href-errors-hangul.html` | 12 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-href-errors-misc.html` | 4 | (sampled) | target (§2.6.4) |
| `encoding/legacy-mb-tchinese/big5/big5-encode-href.html` | 15 | (sampled) | target (§2.6.4) |

### encoder

| path | entries | before | verdict |
| --- | --- | --- | --- |
| `encoding/big5-encoder.html` | 1 | fail | target (§2.6.4) |
| `encoding/iso-2022-jp-encoder.html` | 1 | fail | target (§2.6.4) |
| `encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html` | 1 | fail | target (§2.6.4) |
| `encoding/legacy-mb-schinese/gbk/gbk-encoder.html` | 1 | fail | target (§2.6.4) |
| `encoding/legacy-mb-tchinese/big5/big5-enc-ascii.html` | 1 | fail | target (§2.6.4) |

### other

| path | entries | before | verdict |
| --- | --- | --- | --- |
| `encoding/bom-handling.html` | 1 | pass | pass |
| `encoding/eof-shift_jis.html` | 1 | pass | pass |
| `encoding/eof-utf-8-one.html` | 1 | pass | pass |
| `encoding/eof-utf-8-three.html` | 1 | pass | pass |
| `encoding/eof-utf-8-two.html` | 1 | pass | pass |
| `encoding/remove-only-one-bom.html` | 1 | fail | target (§12.2.3.1, patch) |
| `encoding/replacement-encodings.any.js` | 1 | fail | post-target + defective classification |
| `encoding/sniffing.html` | 1 | fail | engine (§8.2.2.1 impl-defined default) |
| `encoding/unsupported-encodings.any.js` | 1 | fail | post-target + defective classification |
| `encoding/unsupported-labels.window.js` | 1 | pass | harness (false green) |
| `encoding/utf-32-from-win1252.html` | 1 | fail | target (§8.2.2.1 child inherit, patch) |
| `encoding/utf-32.html` | 1 | fail | harness (.xml media type) |

## 7. HB4 wave 1 — `html/semantics/embedded-content` (started, not closed)

633 reviewed applicable entries. Wave 1's core (the loading/sizing/fallback elements the brief
names) was measured **completely**; the three heavy sub-directories were not.

| Sub-cluster | Entries | pass | Measured |
| --- | --- | --- | --- |
| `the-img-element` | 51 | 7 | complete |
| `the-object-element` | 20 | 9 | complete |
| `the-embed-element` | 22 | 8 | complete |
| `the-video-element` | 14 | 3 | complete |
| `the-audio-element` | 5 | 4 | complete |
| `the-area-element` | 5 | 1 | complete |
| `image-maps` | 3 | 1 | complete |
| `the-frame-element` | 1 | 1 | complete |
| **core** | **121** | **34** | `html5: 34/121 reviewed tests passed` |
| `media-elements` | 314 | — | **not measured** |
| `the-iframe-element` | 123 | — | **not measured** |
| `the-canvas-element` | 69 | — | **not measured** |
| `bfcache` | 6 | — | not measured |
| **cluster** | **633** | **34 measured** | |

Reason for the unmeasured 512: the same harness cost that bounds the encoding cluster. A partial
run of the whole cluster (stopped at 37 entries) cost 55 minutes — 6 `bfcache` entries alone take
~5 minutes each (they load a page per iteration and re-provision the font set on every document
load), and the `media-elements` pages that time out at harness status 2 spend the full 10 s budget
each. That is ~8 h for the remaining 512 in this environment. The 37-entry sample had the same
shape as the complete core run (18 fail / 8 pass / 6 empty / 5 unsupported), so the core number is
representative of the cluster's health but is **not** a cluster count.

### Verdicts from the core run

| Case(s) | Verdict | Clause / reason |
| --- | --- | --- |
| `the-img-element/animated-image-update.tentative.html`, `the-img-element/animated-webp-update.tentative.html`, `media-elements/controlsList.tentative.html` | `defective` | WPT `.tentative` suffixes mark a proposal that is not in any Recommendation. They cannot be obligations of the 2014 REC and should not be in the reviewed applicable queue. **Patch request P6** (shared applicability manifest). |
| `the-video-element/video_content_{image,text}.htm`, `video_dynamic_poster_{absolute,relative}.htm`, `video_initially_paused.html`, `video-poster-clone-template.html`, `the-audio-element/audio_00{1,2}.htm` | `target` | REC §14.4 (replaced elements) + §4.8.10 (media elements): these are render-comparison reftests of a *decoded media frame*. `Lite/Media/**` decodes no video frame, so no reference path can match. Lane C's own work. |
| `the-embed-element/embed-represent-nothing-0{1,2}.html`, `embed-hidden-attribute.html`, `embed-in-object-fallback-image.html` | `target` | REC §4.8.3 (embed) / §14.4: an `embed` with no supported type renders as nothing (or its fallback), and `hidden` must not paint. Lane C's own work (replaced-element paint). |
| `the-img-element/image-compositing-change.html`, `image-compositing-large-scale-change.html`, `svg-img-with-external-stylesheet.html` | `target` | REC §14.4.2 / §4.8.16: image compositing and SVG-as-image paint. Lane C's own work. |
| `the-img-element/naturalWidth-naturalHeight-width-height.html` | `harness` → then `target` | 259 subtests, rejected before any assertion ran: `harness status 1 — 2 duplicate test names: "undefined"`. The testharness duplicate-name gate fires on a dynamic test name the page builds, so the intrinsic-size matrix never executes. Harness-side, then Lane C (intrinsic sizing). |
| `the-img-element/delay-load-event-detached.html`, `the-object-element/usemap-casing.html`, `the-img-element/usemap-casing.html` | `target` — **not Lane C** | `ReferenceError: 'Image' is not defined` / `'onload' is not defined`: the `Image` constructor and a bare `onload` assignment on the global object. DOM/scripting lane. **Patch request P7**. |
| `*-crash.html` (`img-created-in-active-document-crash`, `object-remove-param-crash`, `audio-appendChild-to-inactive-document-crash`, …) | `harness` | Eight paths whose obligation is "the page must not crash", expressed upstream as reftests. The ref runner compares renders, so a correct non-crash still reports "No reference path passed". The catalog has a `crashtest` kind; these are not classified by it. **Patch request P8**. |
| `the-img-element/404-response-with-actual-image-data.html`, `not-rendered-dimension-getter.html`, `image-base-url.html`, `naturalWidth…` (above), `list-of-available-images…sub.tentative.html` | `target` | The image "list of available images" / fetch-cache behaviours of REC §4.8.1. Real obligations, not yet attempted. |

Wave 1 does not close here. Its exit condition (each sub-cluster decided) needs the remaining 512
entries measured, which needs the harness cost addressed first, and needs **P6** (drop
`.tentative`) before the queue's shape is even meaningful.
