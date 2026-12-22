# Rulings — Batch 18 (S4): dynamic document base URL from <base> (PR s2-b4-s4-base-url-dynamic)

Date: 2026-12-22
Agent: S4 (Window, navigation & history)
Request: `docs/html5-phase/patches/s2-b4-s4-base-url-dynamic.md` (S2, batch 4, ruled `target`)
Scope: `DocumentState.BaseUrl` never updated by `<base>` elements after construction;
blocks ~698 url/a-element subtests in the S6-P5 href work. Ruling written BEFORE the fix,
per §4.6. Tree state: batch-17 build (keyboard/focus changes only).

---

## Ruling

**Concur with S2's `target` ruling — this is an `engine` gap in S4 custody, accepted for
this batch.** HTML 5.0 REC §4.2.3 (the base element) makes the first `<base href>` in tree
order the document base URL; a base URL fixed at construction contradicts the spec for any
document that sets, changes, inserts or removes a `<base>` after parse.

## Findings (verified on the batch-17 tree)

1. **Parse-time `<base>` is already handled** — `Parser.ParseOpenedDocument`
   (Parser.cs:993-997) and the live-parser path (Parser.cs:348) resolve
   `document.QuerySelector("base[href]")` into `_documentBaseUrl`, which flows into
   `DocumentState`'s construction-time `baseUrl` (Parser.cs:1140, JsEngine.cs:331). The gap
   is purely **dynamic** changes after construction — exactly S2's `setBase()` scenario.
2. **The propagation path already exists**: `JsEngine.DocumentBaseUrl` (JsEngine.cs:63)
   reads `DocumentState.BaseUrl`, and `JsElement.HyperlinkBaseUrl` (JsElement.cs:258) reads
   `DocumentBaseUrl` — so making `DocumentState.BaseUrl` dynamic unblocks `<a>` href
   resolution (S6-P5) with **no edits outside `DocumentState.cs`**.
3. Other `DocumentState.BaseUrl` consumers become spec-correct as a side effect: resource
   fetching (Drawer.Backgrounds.cs:169/173, Drawer.cs:1976, Drawer.Text.cs:152,
   DrawCommandExtensions.cs:1131) — CSS `url()` and image/poster resolution follow the
   dynamic base, as browsers do.

## Design (all inside S4 custody)

**Lazy computed property, no mutation hooks.** A push mechanism (hooking attribute
set/insert/remove) would require edits in `JsElement.setAttribute` / Parser — S2/S1
custody — and three separate hook sites to keep in sync. A computed property reflects all
mutation kinds on next read and keeps the change in one file:

- keep the construction-time value as the **fallback base URL** (private field);
- `BaseUrl` => href of the first `base[href]` in tree order (`Document.QuerySelector`,
  the pattern Parser.cs already uses), resolved against the fallback with
  `UrlUtils.Resolve(href, fallback)`; on null href or resolution failure → the fallback.
- Spec semantics matched: first in tree order only; parse against the fallback base URL;
  parse failure → fallback base URL; empty/missing href → fallback. For deterministic
  parsing this equals the spec's "frozen base URL" behavior.

## Limitations (ruled, accepted)

- `DocumentState.Document` staleness after a `document.write` re-parse follows the
  pre-existing identity model (design-review territory); the construction-time value had
  the same exposure.
- Per-read tree walk: acceptable for conformance-size documents; revisit only if
  profiling shows otherwise.
- `document.baseURI` IDL binding is absent in JsDocument (S2 custody) — the state is
  ready; the binding is S2's to file.
- S2's side note for S6 (empty string against `about:blank` should fail parsing) is
  JsUrl custody, not actioned here.

## Verification plan (batch protocol §6)

- Before-state: `^url/` cluster run on the batch-17 binaries (no BaseUrl fix) —
  `s4-b18-before-url.json`; canary before-state = `s4-b17-after-canary.json`.
- After-state: same `^url/` filter + canary + units on the batch-18 build; enumerate
  every flip; zero losses.
- Unit pin: dynamic `<base href>` set/change/removal moves `JsEngine.DocumentBaseUrl`;
  second `<base>` ignored; parse-time `<base>` still honored.

---

## Verification results (2026-12-22, batch-18 build)

**Units:** TestDriverTests 9/9 (new pin `DocumentBaseUrl_FollowsDynamicBaseHref`:
dynamic insert takes effect, relative href resolves against the document address,
removal restores the construction value), WindowOpen 26/26, DomTests 37/37.
Build 0 errors.

**WPT after-runs vs before-state:**

| Cluster | Before | After | Flips |
|---|---|---|---|
| `^url/` (38 entries) | 4/38 pass | 4/38 pass | 0 (0 regressions) |
| canary (155) | 155/155 | 155/155 | 0 |
| `^html/browsers/the-window-object/open-close/` | 9/33 | 9/33 | 0 |
| `^html/browsers/windows/` | 3/58 | 3/58 | 0 |

**The zero url flips are expected and precisely attributed** (response:
`patches/s4-b18-s2-base-url-response.md`): the a-element tests drive the base through
`document.getElementById("base").href = base` (`url/resources/a-element.js:6-8`), and on
main the JsElement `href` setter is gated on `IsHyperlink` (A/AREA only,
JsElement.cs:288-296) — `<base>.href = …` is a silent no-op on this tree. That is the
half S2 already fixed on `vibe/s2-batch4-s6p5`. Both halves compose trivially (setter
lands the attribute change; this change makes BaseUrl follow it); the unit pin proves
the DocumentState half via `setAttribute` directly. S2 re-measures `^url/` after their
branch merges — the file/exclude/mailto families they measured should flip then.
