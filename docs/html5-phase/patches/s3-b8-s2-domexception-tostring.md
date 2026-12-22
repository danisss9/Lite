# Patch request S3-B8-2 → S2: DOMException-shaped errors need a working toString

**Filed by:** S3 batch 8 (rulings-batch-s3-8.md R2). **Owner custody:** `Lite/Scripting/Dom/JsErrors.cs` and/or the DOMException prototype (S2 — you landed the chain fix `df95f7cd` in Window 2; this is the residual half).
**Status:** open — CLR side fixed by S3 in batch 8 (QuickJsInterop.cs); JS side remains.

## Ask

Give DOMException-shaped errors a working `toString` so `String(e)` reads
`"Name: message"` instead of `"[object DOMException]"`. Two acceptable shapes:

1. **Preferred:** add `toString` to `DOMException.prototype` (wherever that prototype
   is built — InterfaceBootstrap/WebIdlInterfaces territory) returning
   `this.name + ': ' + this.message`, mirroring `Error.prototype.toString`; or
2. Set an own `toString` on the shape object in `JsErrors.Dom` (next to the existing
   `Set(err, "name"/"message"/"code"/"constructor")` calls in `df95f7cd`).

## Measured residual (probe, merged main `f4c48af1` + S3 batch 8)

| surface | JsErrors.Native shape | JsErrors.Dom shape |
|---|---|---|
| JS `String(e)` | "TypeError: boom2" (your chain fix works — Error.prototype.toString) | "[object DOMException]" (toStringTag present, no working toString on the chain) |
| CLR `JavaScriptException.Message` | "TypeError: boom2" | fixed by S3 batch 8 (reads own name/message when the stringification is a bracket form) |

Repro: `try { atob('!!!'); } catch (e) { String(e); }` with `JsEngine.Instance` set →
"[object DOMException]". (With Instance unset, `JsErrors.Dom` falls back to the string
form and the binder marshals it as a JS "InternalError" — separate runtime-library
marshalling question, noted in rulings-batch-s3-8.md R2, not part of this request.)

## Why it matters

WPT `assert_throws_dom` and page scripts that log/stringify caught DOMExceptions read
the bracket form today; testharness's own error reporting (`String(e)` in failure
messages) inherits it. Your `df95f7cd` commit message already identified this class
("String(err) reads 'Name: message'... instead of '[object Object]'") — the Native
half of that fix works; the Dom half needs the toString itself.

## Evidence

- Probe measurements recorded in rulings-batch-s3-8.md R2 (table above).
- S3's CLR-side fix pinned by `Html5BatchS3Batch8Tests.JsErrors_DomShapeMessageProjectsNameAndMessage`
  (pre-fix "[object DOMException]", post-fix "InvalidCharacterError: boom").
