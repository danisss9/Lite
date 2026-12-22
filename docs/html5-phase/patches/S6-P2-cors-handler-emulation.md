# Patch request S6-P2: CORS python-handler emulation middleware

**To:** Integrator (owner of `Lite.Conformance/**` shared files)
**From:** S6 (Network, fetch & URL)
**Date:** 2026-12-18
**Ruling:** `docs/html5-phase/rulings-batch-s6-1.md` §3
**Extends:** Lane B patch request 6 (B.md §7)

## Failing assertion

18 `cors/` pages report `empty` because the CORS harness cannot initialise: every
`cors/resources/*.py` handler 404s under the .NET harness. Lane B's template
substitution pass landed, so the pages now parse — but the python handlers they fetch
are still missing. Example: `cors/preflight-cache.htm` reports
`expected "1" but got "def main(request, response):..."` before the .py 404
middleware was added; now it reports a 404.

## The emulation logic (already authored)

New file: `Lite.Conformance/Harness/CorsHandlerEmulation.cs` (in this branch).
Contains faithful C# translations of:

- `cors/resources/cors-makeheader.py` — ACAO from query/header, preflight code
  override, token stash, location redirect
- `cors/resources/cors-cookie.py` — ACAO + credentials, cookie set/read via `ident`
- `cors/resources/preflight.py` — OPTIONS handling, ACR-Method echo, token stash,
  `x-print` body echo
- `cors/resources/status.py` — ACAO from Origin header, X-Request-Method echo,
  code/text query params
- `cors/resources/304.py` — If-None-Match with static ETag, content-language
  req_num validation
- `fetch/http-cache/resources/securedimage.py` — basic auth protected image

A `ConcurrentDictionary<string, object?>` replaces wptserve's `request.server.stash`
for the token-based preflight recording.

## Requested change (3 lines in ConformanceServer.Start)

Insert this middleware **before** the existing catch-all .py 404 middleware
(currently at ~line 233 of ConformanceServer.cs):

```csharp
// S6-P2: emulated WPT python handlers (cors/*, fetch/http-cache/securedimage).
// Handlers not emulated here still fall through to the .py 404 below.
app.Use(async (ctx, next) =>
{
    if (CorsHandlerEmulation.TryHandle(ctx)) return;
    await next();
});
```

## What this does NOT decide

`cors/` additionally needs `www1.`/`www2.` host-only-different origins, which a
loopback-only server cannot serve without a host-mapping decision. That part is
.deliberately not guessed_ — it needs an integrator decision (lane B patch request 6
says the same). The emulation above works for same-host CORS paths; the
`www1.`/`www2.` cases will still fail until the host-mapping decision lands.

## Verification

S6 will re-run `^cors/` against the integrator's commit before closing the next batch.
