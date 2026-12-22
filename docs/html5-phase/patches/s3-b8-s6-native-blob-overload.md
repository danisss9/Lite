# Patch request S3-B8-1 → S6: JsFetch.Native blob overload (drop the S3 bridge)

**Filed by:** S3 batch 8 (rulings-batch-s3-8.md R1). **Owner custody:** `Lite/Scripting/Dom/JsFetch.cs` (S6).
**Status:** open — bridge live in S3's `JsEngine.cs` until this lands.

## Ask

Add an overload (or extended optional parameter) so the native fetch entry can receive
the captured blob directly instead of a URL string:

```csharp
internal static void Native(JsEngine engine, string url, JsValue options, JsValue callback, JsBlob? blobRef)
```

When `blobRef` is non-null, skip the registry lookup entirely and build the result from
the blob itself — the same shape `FromBlobUrl` builds today, minus the
`BlobUrlRegistry.TryResolve` step:

- non-GET method → `{ ok = false, status = 0, error = "Method {method} not allowed for blob: URL" }` (unchanged)
- otherwise → `{ ok = true, status = 200, statusText = "OK", body = blobRef.text(), contentType = string.IsNullOrEmpty(blobRef.type) ? "application/octet-stream" : blobRef.type }`

Keep the existing synchronous pre-resolve semantics (resolve before the background
thread is dispatched) so the revoke-after-fetch-call case keeps working.

## Why

File API §6.6: a Request takes a reference to the blob when it receives a blob: URL;
`fetch(request)` must succeed after `URL.revokeObjectURL(url)`. S6's native half
(landed in Window 2) captures `JsRequest.BlobRef` at construction and carries it
through `clone()` — but no JS-visible route existed. S3 batch 8 closed the gap from
the shim side (`__getBlobRef` registration + 4th `__nativeFetch` argument), using a
**temporary bridge**: the blob is re-registered under a fresh unguessable URL
(`BlobUrlRegistry.Create`) and fetched through the existing URL path. Observable
behavior is identical (url-with-fetch.any.js now 16/16), but the bridge (a) mutates
registry state per fetch (one unrevoked entry per call), and (b) duplicates the
"hold a reference" semantics indirectly instead of directly.

## Drop condition

Once this overload lands, S3 removes the bridge from the `__nativeFetch` binding
(one-line change: forward `blobRef` instead of re-registering) and re-runs
url-with-fetch + the batch-8 pins. No shim change needed — the shim already passes
the blob as the 4th argument.

## Evidence

- Pre-fix (merged main `f4c48af1`): url-with-fetch 14/16 — the two Request-BlobRef
  subtests red ("Revoke blob URL after creating Request, will fetch" and "...then
  clone Request, will fetch").
- Post-fix (S3 batch 8, bridge live): 16/16 (`artifacts/s3-urlwithfetch-b8.json`),
  pins `Html5BatchS3Batch8Tests` 6/6, canary 155/155, dom/events cluster per-path
  identical.
