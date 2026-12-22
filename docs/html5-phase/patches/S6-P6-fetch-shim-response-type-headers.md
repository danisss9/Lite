# S6-P6: JS fetch shim — expose Response.type, full Headers, body mixin methods

**From:** S6 (Network/fetch/URL)
**To:** S3 (Script engine)
**Date:** 2026-03-15
**Status:** OPEN

## Problem

The JS-side fetch shim in `JsEngine.cs` (line ~1164, `globalThis.fetch = function...`)
creates a plain JS object as the resolved response. It is missing critical Fetch
spec surface that causes ~80+ WPT fetch/api subtest failures.

## Evidence (post-Window-2 measurement)

| Test | Failures | Missing surface |
|------|----------|-----------------|
| `fetch/api/basic/mode-no-cors.sub.any.js` | 5/4 | `response.type` (expects "basic"/"opaque") |
| `fetch/api/basic/mode-same-origin.any.js` | 6/8 | `response.type` (expects "basic") |
| `fetch/api/basic/scheme-blob.sub.any.js` | 10/18 | `response.type`, full `headers` |
| `fetch/api/basic/scheme-data.any.js` | 7/8 | `response.type` (expects "basic") |
| `fetch/api/cors/cors-basic.any.js` | 11/15 | `response.type` (expects "cors") |
| `fetch/api/basic/response-url.sub.any.js` | 3/4 | `response.url` includes fragment (should strip) |
| `fetch/api/basic/header-value-combining.any.js` | 6/6 | `headers` is plain object, not real Headers |
| `fetch/api/basic/text-utf8.any.js` | 30/30 | `text()` on `new Response()` — fixed in S6 C# |

## What S6 has landed (native side, commit pending)

`FetchResult` now carries these fields for the shim to consume:
- `responseType` — "basic" / "cors" / "opaque" per Fetch §6.1
- `responseUrl` — final URL after redirects (fragment included; shim must strip)
- `redirected` — whether redirects occurred
- `headers` — `string[][]` of all response header name/value pairs

## Requested shim changes

In `JsEngine.cs` `globalThis.fetch` shim's `settle()` function:

1. **Add `type: r.responseType || 'basic'`** to the resolved object.
2. **Add `redirected: r.redirected || false`**.
3. **Strip fragment from `url`**: `url: String(url).split('#')[0]` or use `r.responseUrl`.
4. **Build a real Headers object** from `r.headers` (the `string[][]` array) instead
   of the current plain `{get, has}` object. The Headers constructor is already
   registered as a global.
5. **Add `clone()`** — returns a new object with the same properties.
6. **Add `arrayBuffer()` and `blob()`** — return Promises like the existing `text()`.
7. **Add `bodyUsed: false`**.

## Acceptance criteria

- `fetch/api/basic/mode-same-origin.any.js` drops from 6 failures to <2
- `fetch/api/basic/scheme-data.any.js` drops from 7 to 0
- `fetch/api/basic/response-url.sub.any.js` drops from 3 to 0
- `fetch/api/basic/scheme-blob.sub.any.js` drops from 10 to <5
- No regressions in existing fetch tests (url-with-fetch, scheme-about, scheme-others)
