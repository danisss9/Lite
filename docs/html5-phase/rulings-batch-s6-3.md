# Rulings — S6 Batch 3 (post-Integration Window 1)

Date: 2026-12-22. Agent: S6 (Network, fetch & URL). Parent lane: B (environment).
Branch: `vibe/you-are-s6-network-fetch-url`, re-based on new main @ `7a4d2583`.
Prerequisite: Integration Window 1 merged all 8 branches.

## 0. Post-integration re-measurement

### 0.1 url-with-fetch.any.js — S3's S6-P3 + S6 synchronous resolution

| Stage | Subtests passing | What changed |
| --- | --- | --- |
| Pre-merge (S6 batch 2) | 3/16 | Native blob: resolution only; shim rejected with `Error` |
| Post-merge (S3's `817de74a`) | 13/16 | S6-P3 applied: TypeError rejections + headers shape |
| + S6 synchronous resolution (`110866cf`) | **14/16** | blob: URLs resolved before background thread dispatch |

Remaining 2 failures ("Revoke blob URL after creating Request, will fetch" and
"...then clone Request, will fetch") need the fetch shim to use `JsRequest.BlobRef`
when passed a Request object — patch request **S6-P4** filed to S3.

### 0.2 S1 custody ruling (commit `df9665e0`, NavigationRequest.BodyBytes)

**KEEP** — ruled in batch 2, documented in `rulings-batch-s6-2.md` §0. Additive,
spec-correct, well-tested. Now merged on main via Phase 2.

## 1. new File(fileBits, fileName, options) — File API §5.3

**Custody ruling (integrator, post-window-1): JsFile constructor stays with S6.**
`JsFileList.cs` has always been in S6's custody list; the earlier routing to S2 is
overridden. S5 needs it for form file submission; S6's `url-format.any.js` was
blocked on it.

### 1.1 Case-by-case rulings

| Case | Verdict | Result |
| --- | --- | --- |
| `FileAPI/file/File-constructor-endings.any.js` | **target** (engine, fixed) | **11/11 subtests pass** (up from 0) |
| `FileAPI/file/File-constructor-endings.html` | **target** (engine, fixed) | **34/34 subtests pass** (up from 0) |
| `FileAPI/file/File-constructor.any.js` | **post-target** | SharedArrayBuffer/Atomics postdate 2014 REC (manifest classification, not changed) |
| `FileAPI/url/url-format.any.js` | **target** (engine, partially fixed) | `new File(...)` blocker removed; 5000-URL loop needs performance investigation |

### 1.2 Implementation

`JsFile` restructured (`JsFileList.cs`) to support both construction paths:
- `internal JsFile(SelectedFile)` — file input elements (unchanged)
- `public JsFile(JsValue[] fileBits, string fileName, JsValue? options)` — the
  `new File(...)` constructor

Key behaviors:
- **fileBits** delegated to `JsBlob` — USVString conversion, binary parts
  (Uint8Array/ArrayBuffer), and type normalization are identical to `new Blob(...)`
- **name** USVString-converted via `JsBlob.ToUsvString`
- **endings** validated per WebIDL enum conversion: absent (`undefined`) uses the
  default; present `null` converts to `"null"` and throws TypeError; only
  `"transparent"` and `"native"` accepted. `"native"` normalizes CR/LF/CRLF to
  `Environment.NewLine` in string parts.
- **lastModified** defaults to current time, overridable via options
- **Errors** thrown as `JsErrors.Native("TypeError", ...)` — a plain
  `ArgumentException` surfaces as `InternalError` via `lite_throw_error`, not as a
  catchable TypeError

Supporting changes:
- `JsBlob`: `JsFile` parts now use `file.Bytes` (raw bytes) instead of `file.text()`
  (string round-trip) — binary File parts are not corrupted
- `JsFileReader`: accepts both `JsBlob` and `JsFile` (File extends Blob per File API)
- `JsEngine.cs`: `SetValue("File", typeof(JsFile))`; `__createObjectURL` handles
  `JsFile` by converting to `JsBlob` via `Bytes`/`BlobType`

### 1.3 Unit tests

`FileConstructorTests` — 12/12 pass: global existence, instanceof, required
arguments (TypeError), USVString name, default/custom type, lastModified
default/override, valid/invalid endings, blob part assembly, File-as-blob-part,
native/transparent endings normalization.

## 2. Patch requests outstanding

| ID | To | What | Status |
| --- | --- | --- | --- |
| S6-P1 | S2 | URLUtils mixin on `a`/`area` elements | Open — S2 acknowledged |
| S6-P2 | Integrator | CorsHandlerEmulation middleware registration | Integrator handling at window |
| S6-P3 | S3 | fetch shim TypeError + headers | **Applied** (`817de74a`, merged) |
| S6-P4 | S3 | fetch shim uses `Request.BlobRef` | **Filed this batch** |

## 3. Unit test totals (net8.0, new main)

| Suite | Result |
| --- | --- |
| `FileConstructorTests` (new, 12 tests) | 12/12 |
| `FileReaderSurfaceTests` | 15/15 |
| `FetchSurfaceTests` | 11/11 |
| `FormEncodingTests` | 17/17 |
| `BlobUrlFetchTests` | 7/7 |
| `BlobUsvStringTests` | 6/6 |
| `CookieTests` | 7/7 |
| `NavigatorTests` | 4/4 |
| `FormDataEntryListTests` | 4/4 |
| **Total** | **83/83** |

Zero regressions across all suites on new main.
