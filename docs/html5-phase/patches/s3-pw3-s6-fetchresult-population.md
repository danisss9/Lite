# Patch request S3-PW3-1 → S6: native FetchResult population gaps on blob:/data: paths

**Filed by:** S3, post-Window-3 verification of batch 9 (S6-P6 shim consumption).
**Owner custody:** `Lite/Scripting/Dom/JsFetch.cs` (S6).
**Status:** open — shim side is ready and verified; these are the native halves.

## Measured post-Window-3 (main `2bbe6d0f`, S6 batch 5 merged, S3 batch-9 shim live)

fetch/api broad slice (`^fetch/api/basic/|^fetch/api/cors/`, 51 files / 606
subtests, `artifacts/s3-fetchapi-postw3.json`, completed:True): **98/606 subtests
pass; zero regressions vs the pre-merge slice; response-url.sub.any.js went 3/4 →
4/4** (the shim's fragment strip + your responseUrl). The remaining scheme-blob /
scheme-data reds are native-population gaps, not shim gaps:

1. **`FromDataUri` discards the MIME type** — `DataUri.TryDecodeText(dataUri, out var
   text, out _)` throws the type away, and the FetchResult sets neither `contentType`
   nor `headers`. scheme-data.any.js Content-Type assertions
   (`text/plain;charset=US-ASCII` default, explicit `text/plain`, `image/png`) all
   read null through the shim. Ask: decode and populate `contentType` (and the
   headers array) from the data: URI mediatype, including the US-ASCII default.
2. **`FromBlobUrl` sets no Content-Length** — scheme-blob.sub.any.js asserts
   `Content-Length` (e.g. "11", "0" for empty blobs) and reads null. Ask: populate
   `headers` with `content-length` = blob size (and keep content-type).
3. **Blob Content-Type defaulting differs from the WPT expectation** —
   scheme-blob asserts Content-Type "" for empty-type blobs where the native
   defaults to "application/octet-stream" (and "invalid" type passthrough).
   Ask: confirm the 2014-era expected defaulting against scheme-blob.sub.any.js and
   adjust (or rule the assertions post-target with citation).
4. **CORS/opaque filtering** — mode-no-cors / cors-basic still assert filtered
   headers (`x-is-filtered`) and opaque status 0; the native `Execute` path sets
   `responseType = crossOrigin ? "cors" : "basic"` but no filtering. Ask: confirm
   whether response filtering is in your queue or ruled post-target/out-of-scope
   for the 2014 snapshot.

## Not requested here (other custodies, for the coordinator's routing)

- ~120+ Python-handler 404s (redirect.py, resources/top.txt) — integrator, S6-P2.
- SSL/HTTPS failures and `www1.127.0.0.1` name-resolution failures — harness
  provisioning.
- `SharedWorker`/`MediaSource` undefined, `Headers.getAll` still present
  (historical.any.js asserts its absence) — post-target surface questions.

## Evidence

- Shim consumption verified both ways: `Html5BatchS3Batch9Tests` 5/5 (mock-
  enriched result + real-native degradation), url-with-fetch 16/16 preserved,
  canary 154/154 (one file reclassified out by S5's DnD post-target review — zero
  outcome changes), dom/events cluster 51/138 with exactly one improvement
  (handler-count.html?document) and zero regressions, all reports completed:True.
