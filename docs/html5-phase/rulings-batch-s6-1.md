# Rulings — S6 Batch 1 (FileReader surface, JsUrl serialisation, CORS handler emulation)

Date: 2026-12-18. Agent: S6 (Network, fetch & URL). Parent lane: B (environment).
Branch: `vibe/you-are-s6-network-fetch-url`, cut from `main` @ `290630a5`.
Baseline: `Lite.Conformance/artifacts/lanes/html5/B-pass.txt` (417 banked paths).

## 1. FileReader surface (File API §6, pinned 2014 dependency via REC §2.6.2)

### 1.1 Case-by-case rulings (63 included FileAPI entries; FileReader-touching subset)

| Case | Verdict | Clause / rationale |
| --- | --- | --- |
| `FileAPI/fileReader.any.js` | **target** | File API §6.1: interface object, constructor, EMPTY/LOADING/DONE, readyState transitions, abort() semantics. All 2014. |
| `FileAPI/reading-data-section/filereader_readAsText.any.js` | **target** | File API §6.2 readAsText: UTF-8 default, explicit encoding argument. |
| `FileAPI/reading-data-section/filereader_readAsDataURL.any.js` | **target** | File API §6.2 readAsDataURL: `data:` serialisation with base64, `application/octet-stream` default type. |
| `FileAPI/reading-data-section/filereader_readAsArrayBuffer.any.js` | **target** | File API §6.2 readAsArrayBuffer: result is an ArrayBuffer. |
| `FileAPI/reading-data-section/filereader_readAsBinaryString.any.js` | **target** | File API §6.2 readAsBinaryString: each byte → one code unit. |
| `FileAPI/reading-data-section/filereader_result.any.js` | **target** | File API §6.1: result is null before/during read, set at load. |
| `FileAPI/reading-data-section/filereader_readystate.any.js` | **target** | File API §6.1: readyState LOADING during read, DONE at loadend. |
| `FileAPI/reading-data-section/filereader_abort.any.js` | **target** | File API §6.3: abort() no-op when EMPTY; synchronous abort+loadend when LOADING. |
| `FileAPI/reading-data-section/filereader_error.any.js` | **target** | File API §6.1: error attribute null when no error. |
| `FileAPI/reading-data-section/filereader_events.any.js` | **target** | File API §6.4: event order loadstart → progress (non-empty only) → load → loadend. |
| `FileAPI/reading-data-section/FileReader-event-handler-attributes.any.js` | **target** | File API §6.1: event handler IDL attributes initially null. |
| `FileAPI/reading-data-section/FileReader-multiple-reads.any.js` | **target** | File API §6.2: read* while LOADING throws InvalidStateError. |
| `FileAPI/reading-data-section/Determining-Encoding.any.js` | **target** (engine) | File API §6.2 encoding determination: BOM sniff → blob type charset → UTF-8. Needs binary Blob parts (Uint8Array). |
| `FileAPI/reading-data-section/filereader_readAsText_blob_type_charset.any.js` | **target** (engine) | Same encoding determination; charset param from blob type. Needs binary Blob parts. |
| `FileAPI/FileReader/progress_event_bubbles_cancelable.html` | **target** | File API §6.4: progress events are not bubbling, not cancelable. |
| `FileAPI/FileReader/test_errors-manual.html` | **harness** | Manual — user file selection. K4 capture needed. |
| `FileAPI/FileReader/test_notreadableerrors-manual.html` | **harness** | Manual — file permission errors. K4. |
| `FileAPI/FileReader/test_securityerrors-manual.html` | **harness** | Manual — cross-origin file access. K4. |
| `FileAPI/reading-data-section/filereader_file-manual.html` | **harness** | Manual — file input. K4. |
| `FileAPI/reading-data-section/filereader_file_img-manual.html` | **harness** | Manual — file input + image. K4. |
| `FileAPI/progress-manual.html` | **harness** | Manual — progress UI. K4. |
| `FileAPI/FileReader/workers.html` | **post-target** | FileReaderSync in workers; the 2026-10-24 scope decision excludes worker globals. |

### 1.2 Engine gaps found and fixed

1. **No `FileReader` global** — zero coverage. Implemented `JsFileReader` (new file
   `Lite/Scripting/Dom/JsFileReader.cs`): full §6 surface — constants, readyState,
   result, error, six event handler attributes, addEventListener/removeEventListener,
   four read methods, abort(). Async events marshalled via `EnqueueMacrotask`;
   abort() fires synchronously per §6.3.
2. **JsBlob could not hold binary parts** — `new Blob([new Uint8Array(...)])` silently
   dropped the binary part. Extended `JsBlob` with a `_bytes` field, a `Bytes`
   property, and a JS-round-trip helper (`TryExtractBytes`) that detects
   ArrayBuffer/typed-array views among the constructor parts. `size` now reports
   `_bytes.Length`.
3. **No ArrayBuffer creation path from C#** — `readAsArrayBuffer` materialises a real
   ArrayBuffer by evaluating a builder script over the byte array.
4. **Registration** (beyond-custody, named for revert): `JsEngine.cs` gained
   `SetValue("FileReader", typeof(JsFileReader))`, a `FileReader: 'EventTarget'`
   parents row, and a `FileReader: { EMPTY: 0, LOADING: 1, DONE: 2 }` statics row;
   `WebIdlInterfaces.cs` gained `[typeof(JsFileReader)] = "FileReader"`. Same pattern
   as lane B HB9's Fetch surface custody grant.

## 2. JsUrl serialisation (url/ cluster residual)

| Case | Verdict | Clause / rationale |
| --- | --- | --- |
| `url/url-tojson.any.js` (PASSING, in B-pass.txt) | **target** (preserve) | Already passing; must not regress. |
| `url/urlsearchparams-*.any.js` (PASSING, in B-pass.txt) | **target** (preserve) | Already passing; must not regress. |
| `url/a-element*.html` (~34 failing) | **engine** (out of custody) | URLUtils mixin on elements — `JsElement.cs` is Lane A's custody. Patch request S6-P1 filed. |
| `data:`/`mailto:`/`file:` serialisation in `JsUrl` | **engine** (in custody) | WHATWG URL §4.4: `//` only when an authority component exists. Fixed. |

### 2.1 The JsUrl fix

`BuildHref()` unconditionally appended `//` after the scheme, serialising
`data:text/plain` as `data://text/plain`. The root cause was deeper: `System.Uri`
parses `mailto:foo@example.com` with `foo@example.com` as the **host**, where WHATWG
URL §4.2 treats it as an **opaque path** (non-special scheme, no `//` in the input).

The fix rewrote `JsUrl` parsing:
- A `_hasAuthority` field tracks whether the URL has an authority component, set at
  parse time from the input string (special scheme → always; non-special → only when
  `//` follows the scheme colon).
- Non-special schemes without `//` split the remainder into path/query/fragment
  directly, never consulting `System.Uri`.
- `LoadFrom` normalises the path to carry its leading slash (System.Uri on Windows
  returns `C:/path` for `file:///C:/path`).
- `BuildHref` emits `//` only when `_hasAuthority` is set.

## 3. CORS python-handler emulation (patch request S6-P2 to integrator)

| Handler | Verdict | Notes |
| --- | --- | --- |
| `cors/resources/cors-makeheader.py` | **harness** | Emulation authored in `CorsHandlerEmulation.cs`. |
| `cors/resources/cors-cookie.py` | **harness** | Same. |
| `cors/resources/preflight.py` | **harness** | Same; needs server-side stash for token checking. |
| `cors/resources/status.py` | **harness** | Same. |
| `cors/resources/304.py` | **harness** | Same; If-None-Match handling. |
| `fetch/http-cache/resources/securedimage.py` | **harness** | Same; basic auth. |

The emulation logic is a new file `Lite.Conformance/Harness/CorsHandlerEmulation.cs`.
The only edit to an existing shared file is a 3-line middleware registration in
`ConformanceServer.Start`, filed as patch request S6-P2.

## 4. Not taken this batch (with reasons)

- **`new File(...)` constructor** — `JsFileList.cs` is shared with Lane A (B.md §4.4
  handoff). Patch request stands.
- **URLUtils mixin on elements** — `JsElement.cs` is Lane A's custody. Patch request
  S6-P1 filed.
- **Form submission of files** (`send-file-form*`) — needs `FormSubmitter` + Lane C's
  encoding seam.
- **Blob URL lifecycle** (`FileAPI/url/*` cases) — separate batch.
- **Manual FileAPI cases** — K4 tool needed (duty lane).
- **`fetch/api` remainder** (165 fail) — next batch.
- **`cookies/` residuals** (31 fail) — next batch.
- **Pre-existing unit test failure**: `NavigatorTests.Navigator_RegisterProtocolHandlerValidation`
  fails identically on the base tree (stashed and re-run). Not introduced by this batch;
  routed to the Navigator owner.

## 5. Patch requests filed

- **S6-P1** (to Lane A / `JsElement.cs` owner): URLUtils mixin on `a`/`area` elements —
  `protocol`/`host`/`hostname`/`port`/`pathname`/`search`/`hash`/`origin` delegating to
  `new JsUrl(hrefAttribute, documentBaseUrl)`. Unblocks ~34 `url/a-element*` cases.
- **S6-P2** (to integrator / `Lite.Conformance/Harness/ConformanceServer.cs`): register
  the `CorsHandlerEmulation.TryHandle` middleware before the catch-all .py 404.

## 6. Measured results (this batch)

### 6.1 WPT conformance — FileAPI cluster (`^FileAPI/`, 63 included cases)

**15 cases pass** (up from 0 before this batch):

| Case | Subtests |
| --- | --- |
| `FileAPI/fileReader.any.js` | 4/4 |
| `FileAPI/FileReader/progress_event_bubbles_cancelable.html` | 1/1 |
| `FileAPI/reading-data-section/Determining-Encoding.any.js` | 6/6 |
| `FileAPI/reading-data-section/FileReader-event-handler-attributes.any.js` | 6/6 |
| `FileAPI/reading-data-section/FileReader-multiple-reads.any.js` | 6/6 |
| `FileAPI/reading-data-section/filereader_abort.any.js` | 2/2 |
| `FileAPI/reading-data-section/filereader_error.any.js` | 1/1 |
| `FileAPI/reading-data-section/filereader_events.any.js` | 2/2 |
| `FileAPI/reading-data-section/filereader_readAsArrayBuffer.any.js` | 1/1 |
| `FileAPI/reading-data-section/filereader_readAsBinaryString.any.js` | 1/1 |
| `FileAPI/reading-data-section/filereader_readAsDataURL.any.js` | 4/4 |
| `FileAPI/reading-data-section/filereader_readAsText.any.js` | 2/2 |
| `FileAPI/reading-data-section/filereader_readAsText_blob_type_charset.any.js` | 3/3 |
| `FileAPI/reading-data-section/filereader_readystate.any.js` | 1/1 |
| `FileAPI/reading-data-section/filereader_result.any.js` | 12/12 |

### 6.2 No-regression verification

All baseline-passing tests in the S6 cluster re-verified individually:
- `url/url-tojson.any.js`, `url/urlsearchparams-{append,get,getall}.any.js` — PASS
- `cookies/meta-blocked.html` — PASS
- `fetch/api/crashtests/{body-window-destroy,request}.html` — PASS
- `mimesniff/media/media-sniff.window.js` (42 subtests) — PASS
- `uievents/click/click_events_on_input.html`, `uievents/historical.html` — PASS

### 6.3 Unit tests (net8.0)

| Suite | Result |
| --- | --- |
| `FileReaderSurfaceTests` (new, 15 tests) | 15/15 |
| `FetchSurfaceTests` | 11/11 |
| `BlobUsvStringTests` | 6/6 |
| `FormDataEntryListTests` | 4/4 |
| `FormEncodingTests` | 17/17 |
| `CookieTests` | 7/7 |
| **Total** | **60/60** |

Pre-existing failure (not introduced by this batch, confirmed by stash-and-rerun on
the base tree): `NavigatorTests.Navigator_RegisterProtocolHandlerValidation`.

### 6.4 Two bugs found and fixed during verification

1. **`System.Text.Json` serialises `byte[]` as base64 string**, not a number array.
   The ArrayBuffer builder script received `"VEVTVA=="` (8 chars) instead of
   `[84,69,83,84]` (4 numbers), producing an 8-byte ArrayBuffer for a 4-byte blob.
   Fixed by projecting to `int[]` before serialising.
2. **.NET `Encoding.GetString` includes the BOM as U+FEFF** in the output. The File
   API's "read as text" consumes the BOM. Fixed with `StripBomAndDecode` which
   checks `Encoding.GetPreamble()` and strips a matching prefix.
