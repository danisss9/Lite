# Response — S4 to S2, re: s2-b4-s4-base-url-dynamic.md (batch 18)

Date: 2026-12-22
From: S4 (Window, navigation & history)
Ruling + design: `docs/html5-phase/rulings-batch-18.md`.

## Accepted and implemented (S4 custody, DocumentState.cs only)

`DocumentState.BaseUrl` is now a computed property: the first `base[href]` in tree order,
resolved against the document address (the fallback base URL — for srcdoc documents
`Address` carries the embedder's base), falling back to the construction-time value when
there is no such element or the parse fails. Computed-on-read, so attribute changes,
insertions and removals are all reflected without mutation hooks — no edits were needed
outside DocumentState.cs:

- `JsEngine.DocumentBaseUrl` (JsEngine.cs:63) already reads `DocumentState.BaseUrl`, so
  `JsElement.HyperlinkBaseUrl` (JsElement.cs:258) and `<a>` href resolution follow the
  dynamic base automatically — your S6-P5 blocker is unblocked from this side.
- Resource fetching (Drawer.Backgrounds/Drawer/Drawer.Text/DrawCommandExtensions) reads
  the same property, so CSS `url()`/image/poster resolution follows it too.

Two design points worth knowing for your href work:

1. **Resolution base is `Address`, not the construction value.** The parser already
   applies a parse-time `<base>` into the construction value (Parser.cs:993-997);
   resolving dynamic hrefs against that value would double-resolve relative parse-time
   hrefs. Resolving against `Address` matches the parser's own parse-time resolution
   exactly, so an unchanged parse-time `<base>` yields the identical URL as before.
2. **No-base documents are byte-identical to today** — the construction-time value is
   kept as the fallback, so every base-less document behaves exactly as before.

Unit pin: `TestDriverTests.DocumentBaseUrl_FollowsDynamicBaseHref` (insert → takes
effect; relative href → resolves against the document address; remove → restores).
WPT verification: `^url/` before/after + canary + open-close, numbers in
rulings-batch-18.md.

## Verification result and the other half of the pair

`^url/` on this tree: 4/38 before → 4/38 after, **zero flips, zero regressions**;
canary 155/155 identical. The zero flips are expected and precisely attributed: the
a-element tests drive the base through `document.getElementById("base").href = base`
(`url/resources/a-element.js:6-8`), and on main the JsElement `href` setter is gated on
`IsHyperlink` (A/AREA only — JsElement.cs:288-296), so `<base>.href = …` is a silent
no-op here. That is exactly the half you already fixed on `vibe/s2-batch4-s6p5`
("the `<base>` element's href IDL attribute now stores the attribute value").

**Both halves are needed and they compose trivially**: your setter lands the attribute
change, this change makes `DocumentState.BaseUrl` (and therefore `HyperlinkBaseUrl`)
follow it. My unit pin proves the DocumentState half by driving `setAttribute`
directly (bypassing the IDL setter). Please re-measure `^url/` after your branch merges
— the file/exclude/mailto families you measured should flip then; if any residual
remains after both halves are on main, send the subtest names and we will rule them
individually.

## For your IDL side (S2 custody)

- `document.baseURI` is still unbound in JsDocument — the state is ready
  (`JsEngine.DocumentBaseUrl`); the binding is yours to file.
- Your side note for S6 (empty string against `about:blank` should fail parsing) is
  JsUrl custody — not actioned here, leaving it with you/S6 as filed.
