# Rulings — batch S3-10 (S6-P7: shim-side mode/credentials/method extraction from Request objects)

Date: 2026-12-22 (program clock). Agent: **S3 Script engine & events**.
Branch: `vibe/you-are-s3-script-engine-events` @ `3105e7a7` (main `21dc87ba`,
post-Window-3.5). Scope: S6-P7 — the fetch shim must extract mode/credentials/method
from Request objects and merge them into the options passed to `__nativeFetch`;
native mode support (S6 batch 6) is **on main as of Window 3.5**.

## 1. Rulings (written before the fix)

### R1 — S6-P7 — ruling: **target** (Fetch §4.3/§6.1, 2014 snapshot), shim-side extraction

S6's patch request (`S6-P7-fetch-shim-mode-extraction.md`, their branch `b6be8616`):
`fetch(new Request(url, {mode:'no-cors'}))` loses the Request's mode because the
shim passes only the caller's `options` to `__nativeFetch`. Native now reads `mode`
from options (`JsFetch.Native`, on main) and returns the opaque response
(status 0, empty body, filtered headers, responseType "opaque") for
`crossOrigin && mode == "no-cors"` (`JsFetch.Execute`, on main). **Ruling: implement
the shim half** — extract `mode`/`credentials`/`method` from the Request wrapper
(projected members, verified present via the batch-8 probe:
`keys=url,method,headers,...,mode,credentials,...`) and merge them into the options
object passed to `__nativeFetch`.

### R2 — merge semantics — ruling: init options win, Request fills the gaps

Per Fetch §4.3, `fetch(request, init)` — the init dictionary overrides the request's
properties. Shim merge: copy the caller's options (if object) into a fresh object,
then fill `mode`/`credentials`/`method` from the Request only where the init left
them undefined. Default-constructed Requests carry mode "cors" /
credentials "same-origin" / method "GET" — identical to the native defaults, so
plain `fetch(request)` behavior is unchanged (preservation-pinned).

### R3 — verification strategy

- **Mock-capture pins** (my custody logic): override `__nativeFetch` with a JS mock
  that records the options object it receives; assert the merged mode/credentials/
  method for `fetch(new Request(url, {mode:'no-cors'}))`, init-override precedence,
  and pass-through of plain options (`fetch(url, {mode:'no-cors'})` — S6-P7 item 2,
  options marshaling at the shim boundary).
- **Real-native acceptance**: the conformance harness has the local WPT server, so
  `fetch/api/cors/cors-basic.any.js` no-cors subtests exercise the full path
  (shim → native mode read → opaque response). Re-run the slice; acceptance per
  S6: no-cors subtests show opaque responses (status 0). Unit-test real-native mode
  verification is not feasible (no server; `HostResolution.CanResolve` passes IP
  literals but the send fails before the opaque return).
- **No-regression gates**: url-with-fetch 16/16, batch-8/9 pins, canary, units.

### R4 — out of scope

- Headers/body extraction from Request objects (not in S6-P7's ask; JsHeaders
  projection round-trip would need its own design).
- The noreferrer-window-name investigation is **closed** (addendum recorded:
  no mode shift exists on main; pre-window control at `f4c48af1` shows the identical
  timeout). S6's era revert is confirmed correct but was not the cause of anything
  on main.

## 2. Implementation

<!-- filled after the edit -->

## 3. Pins — `Html5BatchS3Batch10Tests`

<!-- filled after the pins -->

## 4. Verification

<!-- filled after the runs -->
