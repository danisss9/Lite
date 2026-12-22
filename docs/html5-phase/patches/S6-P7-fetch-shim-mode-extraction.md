# S6-P7: JS fetch shim — extract mode/credentials from Request objects

**From:** S6 (Network/fetch/URL)
**To:** S3 (Script engine)
**Date:** 2026-03-15
**Status:** OPEN

## Problem

The JS fetch shim passes `options` directly to `__nativeFetch`, but when `fetch()`
is called with a `Request` object (e.g. `fetch(new Request(url, {mode: 'no-cors'}))`),
the Request's properties (mode, credentials, method, headers) are not extracted and
passed to the native side. The native fetch now reads `mode` from options (S6 batch 6)
but never receives it for Request-object calls.

## Evidence

`fetch/api/cors/cors-basic.any.js` — 11/15 subtests fail:
- "Opaque filter: status is 0 expected 0 but got 200" — no-cors mode not reaching native
- "CORS response's type is cors expected 'cors' but got 'basic'" — crossOrigin detection
  or mode not reaching native

The test calls `fetch(url, {'mode': 'no-cors'})` (options object, not Request), so the
shim's `options || null` pass-through should work. If it doesn't, the issue may be in
the JsValue marshaling of the options object, or in the native crossOrigin detection.

## Native side (S6, landed batch 6)

`JsFetch.Native` now reads `mode` from options:
```csharp
var mo = obj.Get("mode");
if (mo.IsString()) mode = mo.AsString();
```

`JsFetch.Execute` now accepts `mode` and returns an opaque response (status 0, empty
body, filtered headers) for `crossOrigin && mode == "no-cors"`.

## Requested shim changes

1. **Extract mode/credentials/method from Request objects**: When `url` is a Request
   object, read `url.mode`, `url.credentials`, `url.method` and merge them into the
   options passed to `__nativeFetch`.

2. **Verify options marshaling**: Confirm that `fetch(url, {mode: 'no-cors'})` correctly
   marshals the options object to the native `JsValue options` parameter. If the
   marshaling drops properties, fix the bridge.

## Acceptance criteria

- `fetch/api/cors/cors-basic.any.js` no-cors subtests show opaque responses (status 0)
- `fetch/api/basic/mode-no-cors.sub.any.js` improves from 5/4 failures
- No regressions in scheme-data (8/8), scheme-blob (18/18), url-with-fetch (16/16)
