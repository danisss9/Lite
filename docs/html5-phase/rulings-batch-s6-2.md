# Rulings — S6 Batch 2 (Blob URL fetch/XHR, Navigator fix, fetch shim patch)

Date: 2026-12-22. Agent: S6 (Network, fetch & URL). Parent lane: B (environment).
Branch: `vibe/you-are-s6-network-fetch-url`.
Prerequisite: S6 batch 1 (`eb3d55e2`, `f8361740`, `2afb9ffe`, `fa7cfe6d`).

## 0. Cross-custody ruling: S1's NavigationRequest.BodyBytes (commit `df9665e0`)

**Ruling: KEEP.** Reviewed as custody owner of `Lite/Network/**`.

- Additive: `byte[]? BodyBytes = null` at the end of the positional record — every
  existing caller is source- and behavior-identical.
- Spec-correct: REC §4.10.22.5–7 puts the selected submission encoding's bytes on
  the wire verbatim; the previous UTF-8-always send site was the documented residue.
- Well-tested: 5 tests in `NavigationByteBodyTests.cs` with a loopback HttpListener
  capturing raw wire bytes; invalid-UTF-8 fixtures (0x80, 0xC3 0x28, 0xFF) fail on
  any string round-trip by construction. Both-ways proof documented.
- Custody note follows the established pattern (lane B HB9, S6 FileReader).
- Merge order S1-first: S6 rebases onto this cleanly (additive, no conflict).

## 1. Navigator registerProtocolHandler fix (pre-existing failure)

**Verdict: engine** (in custody — `JsNavigator.cs`).

`NavigatorTests.Navigator_RegisterProtocolHandlerValidation` failed on the base tree
(confirmed via stash-and-rerun before any batch-1 changes). Root cause:
`registerProtocolHandler` read `JsEngine.Instance?.Origin` — the process-wide static
singleton pointing at whichever engine was created last. In a multi-engine test
process this is the wrong engine: its origin is either `"null"` (opaque), making
`new Uri("null")` throw `UriFormatException` (surfaced as `InternalError` instead of
`SyntaxError`), or a different origin entirely, accepting cross-origin URLs.

Fix: resolve the owning engine via `JsEngine.For(pageEngine)` and use the document's
URL (`_currentUrl`) as the resolution base instead of the origin string. All 4
NavigatorTests now pass.

## 2. Blob URL fetch/XHR support (File API §6.6)

### 2.1 Case-by-case rulings (FileAPI/url/ included entries)

| Case | Verdict | Rationale |
| --- | --- | --- |
| `FileAPI/url/url-with-xhr.any.js` | **target** (engine, fixed) | File API §6.6: blob: URLs resolve from the registry for XHR. 14/14 subtests pass. |
| `FileAPI/url/url-with-fetch.any.js` | **target** (engine, partially fixed) | Same for fetch(). Native side done; JS shim needs TypeError + headers (patch S6-P3). |
| `FileAPI/url/url-format.any.js` | **target** (engine, partially fixed) | URL uniqueness + `blob:` prefix pass; `new File(...)` blocked on custody ruling. |
| `FileAPI/url/url-charset.window.js` | **target** (engine) | `window.open(blobUrl)` with charset from blob type. Needs navigation to blob: URLs. |
| `FileAPI/url/url-in-tags.window.js` | **target** (engine) | Blob URLs in `<img>`/`<script>` tags. Needs resource loader blob: support. |
| `FileAPI/url/url-reload.window.js` | **target** (engine) | Blob URL reload semantics. |
| `FileAPI/url/url_xmlhttprequest_img.html` | **target** (engine) | Blob URL image loading via XHR. |
| `FileAPI/url/sandboxed-iframe.html` | **target** (engine) | Blob URL in sandboxed iframe — opaque origin serialization. |
| `FileAPI/url/cross-global-revoke.sub.html` | **target** (engine) | Revoke across globals — needs multi-engine registry semantics. |
| `FileAPI/url/multi-global-origin-serialization.sub.html` | **target** (engine) | Blob URL origin serialization across globals. |
| `FileAPI/url/unicode-origin.sub.html` | **target** (engine) | Unicode origin in blob URL serialization. |
| `FileAPI/url/url_createobjecturl_file-manual.html` | **harness** | Manual — file input. K4. |
| `FileAPI/url/url_createobjecturl_file_img-manual.html` | **harness** | Manual — file input + image. K4. |

### 2.2 What was implemented

**`JsFetch.cs`** (custody): `blob:` URL branch in `Execute` — strips fragment before
registry lookup, rejects non-GET methods, returns blob content with `contentType`
field on `FetchResult` (new additive field). Query strings and extra path segments
fail naturally because the registry key is the exact serialized URL.

**`JsXmlHttpRequest.cs`** (custody): `blob:` URL branch in `DoHttp` — same resolution
logic. Additionally:
- `onloadstart` and `onloadend` event handler properties added (were missing — the
  WPT test assigns `xhr.onloadend` and it was never fired).
- Blob URL resolution captured at `open()` time (`_pendingBlobResult`), not `send()`
  time — per File API §6.6: "XHR should take a reference to the blob as soon as it
  receives it in open()." url-with-xhr.any.js revokes between open() and send().
- `Deliver` now fires `loadstart` before the request and `loadend` after both
  success and error paths.

**Measured**: `FileAPI/url/url-with-xhr.any.js` — **14/14 subtests pass** (up from 0).
`FileAPI/url/url-with-fetch.any.js` — 3/16 subtests pass; the 13 failures are all
`Error` vs `TypeError` in the JS shim (patch S6-P3). `url-in-tags.window.js` — 1/3
(window.open returns null for blob: URLs — navigation-level, not S6 custody).
`url-format.any.js` — blocked on `new File(...)` (custody ruling pending).
Window/navigation-based tests (`url-charset`, `url-reload`, `unicode-origin`) need
`window.open(blobUrl)` — Parser.cs/BrowserWindow.cs territory. Cross-global tests
need multi-engine registry semantics.

### 2.3 Patch request S6-P3 (to S1, JsEngine.cs)

The fetch JS shim (~line 1033) needs two changes:
1. Reject with `TypeError` instead of `Error` for network errors (Fetch §4.5;
   `promise_rejects_js(test, TypeError, ...)` checks the error type).
2. Expose `r.contentType` through a minimal `headers` object on the resolved
   Response (`response.headers.get('Content-Type')`).

Both changes are additive and safe (TypeError extends Error; headers is a new
property). Full diff in `patches/S6-P3-fetch-shim-typederror-headers.md`.

## 3. Cookies cluster (measured, not taken)

The `cookies/` residuals (31 fail) are dominated by harness gaps, not engine bugs:
- `attributes-ctl.sub.html` (429 subtests): needs `test_driver` HTTP cookie
  automation + `echo-cookie.html` iframe with `getCookies()`/`expireCookies()`
- `domain.sub.html`: needs iframe `postMessage` cross-frame communication

These are testdriver/iframe-harness dependencies. Routed to the harness workstream;
not engine work in S6's custody. The cookies package itself (longest-path-first,
max-age precedence, HttpOnly screening) landed 9 November and its unit tests
(CookieTests 7/7) pass.

## 4. Unit test results (net8.0)

| Suite | Result |
| --- | --- |
| `BlobUrlFetchTests` (new, 7 tests) | 7/7 |
| `NavigatorTests` (fixed) | 4/4 |
| `FileReaderSurfaceTests` | 15/15 |
| `FetchSurfaceTests` | 11/11 |
| `BlobUsvStringTests` | 6/6 |
| `FormDataEntryListTests` | 4/4 |
| `FormEncodingTests` | 17/17 |
| `CookieTests` | 7/7 |
| **Total** | **71/71** |

Zero regressions across all suites.
