# Patch request S6-P4: fetch() shim — use Request.BlobRef for blob: URLs

**To:** S3 (owner of `Lite/Scripting/JsEngine.cs`)
**From:** S6 (Network, fetch & URL)
**Date:** 2026-12-22 (post-integration window 1)
**Ruling:** `docs/html5-phase/rulings-batch-s6-3.md` §2
**Builds on:** S6-P3 (applied in `817de74a`)

## Failing assertion

`FileAPI/url/url-with-fetch.any.js` — 2 remaining subtests (14/16 pass on new main):

1. **"Revoke blob URL after creating Request, will fetch"**:
   ```js
   const url = URL.createObjectURL(blob);
   const request = new Request(url);
   URL.revokeObjectURL(url);          // revoke AFTER Request construction
   return fetch_should_succeed(t, request).then(text => {
     assert_equals(text, blob_contents);  // got "" — blob reference lost
   });
   ```

2. **"Revoke blob URL after creating Request, then clone Request, will fetch"**: same
   pattern with `request.clone()` before fetch.

## Root cause

The fetch shim does `String(url)` on its first argument. When passed a `Request`
object, `String(request)` calls `request.toString()` which returns the URL string —
but the blob reference captured in `JsRequest.BlobRef` (added this batch, S6 custody
in `JsFetch.cs`) is lost in the string conversion. The native fetch then looks up
the revoked URL and fails.

`JsRequest` now captures `BlobRef` at construction time (File API §6.6: "Request
should take a reference to the blob as soon as it receives it"). The property is
`internal JsBlob? BlobRef` on `JsRequest`, copied through `clone()`.

## Requested change

In the `globalThis.fetch` shim (~line 1033 of JsEngine.cs), detect Request objects
and pass their blob reference through. The native `__nativeFetch` needs a way to
receive the pre-resolved blob — simplest approach: add an optional fourth parameter
or encode it in the options object.

**Option A (minimal shim change)**: Expose `BlobRef` to JS as a hidden property on
the Request host object, and have the shim pass it:

```javascript
globalThis.fetch = function (url, options) {
  return new Promise(function (resolve, reject) {
    // S6-P4: a Request object carries its own blob reference (File API §6.6).
    // String(request) would lose it — extract the URL and blob separately.
    var urlStr = String(url);
    var blobRef = (url && typeof url === 'object' && url.__blobRef) || null;
    __nativeFetch(urlStr, options || null, function (r) {
      if (r.error) { reject(new TypeError(r.error)); return; }
      resolve({ /* ... existing S6-P3 shape ... */ });
    }, blobRef);
  });
};
```

**Option B (native-side)**: Add a `__nativeFetchWithBlob(url, options, callback, blobRef)`
entry point that S6 implements in `JsFetch.cs` (S6 custody). The shim calls this
when a Request with a BlobRef is passed. This keeps all blob logic in S6's files.

S6 recommends **Option B** — it keeps the blob resolution logic entirely in S6's
custody files and the shim change is a simple branch.

## Native side (S6 will implement on approval)

```csharp
// In JsFetch.cs — new entry point for the shim
internal static void NativeWithBlob(JsEngine engine, string url, JsValue options,
    JsValue callback, JsBlob? blobRef)
{
    // When blobRef is non-null, use it directly instead of looking up the URL.
    // This is the File API §6.6 "Request takes a reference to the blob" path.
}
```

And expose `BlobRef` to JS via a hidden getter on the Request host object, or
through a `__getBlobRef(request)` global that the shim calls.

## Verification

S6 will re-run `^FileAPI/url/url-with-fetch.any.js` against the owner's commit.
Expected: 16/16 subtests pass.
