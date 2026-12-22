# S2 Batch 3 — Patch Request to S6: JsUrl parsing gaps (url/ cluster)

## Context

The URLUtils mixin on `a`/`area` in `JsElement.cs` (S2 custody) was already landed in
commit `15fe7e70` ("the element interface projection and the hyperlink URL mixin").
All eight members (`protocol`/`host`/`hostname`/`port`/`pathname`/`search`/`hash`/`origin`)
plus `href`/`username`/`password` delegate correctly to `JsUrl` via
`HyperlinkComponent`/`HyperlinkRewrite`.

The ~2,100 url/ subtest figure in the program plan is stale — the mixin wiring is
done. The remaining failures are all in `JsUrl.cs` parsing (S6 custody:
`Lite/Scripting/Dom/JsUrl.cs`).

## Measured failures (new main 7a4d2583)

### url/a-element-origin.html — 209/409 subtests failed
- `origin` returns `""` instead of `"http://example.org"` for `<http://example\t.\norg>`
  (tab/newline stripping before parsing)
- `origin` returns `"non-special://test"` instead of `"null"` for non-special schemes
  (origin must be `"null"` for non-special schemes per WHATWG URL §5.4)
- `origin` returns the test server URL (`http://127.0.0.1:60430`) instead of the
  expected origin for relative-URL resolution against `<http:foo.com>`

### url/a-element-xhtml.xhtml?include=file — 104/137 subtests failed
- `file:/example.com/` doesn't parse (expected `file:///example.com/`)
- `file://example:1/` should fail parsing but doesn't (port validation for file:)
- `file://example:test/` should fail parsing but doesn't
- `file://example%/` should fail parsing but doesn't
- `file://[example]/` should fail parsing but doesn't (IPv6 host validation)

### url/a-element-xhtml.xhtml?include=javascript — 5/13 subtests failed
- `javascript:/../` should normalize to `javascript:/` (path dot-segment removal
  for opaque paths)
- `javascript://:443` should fail parsing but doesn't
- `javascript://test:test` should fail parsing but doesn't

### url/a-element-xhtml.xhtml?include=mailto — 9/14 subtests failed
- `<#x>` against `<mailto:x@x.com>` resolves against the test server instead of
  the mailto base (base URL resolution for non-special schemes)
- `mailto:/../` should normalize to `mailto:/`
- `mailto://example.com:8080/pathname?search#hash` gets extra slashes:
  `mailto:////example.com:8080/pathname?search#hash`

## Root cause summary

All failures are in `JsUrl.ParseFromString` / `JsUrl.LoadFrom` / `JsUrl.BuildHref`:
1. **Tab/newline stripping** — WHATWG URL §4.3 requires stripping tab (0x09) and
   newline (0x0A/0x0D) from the input before parsing
2. **Origin for non-special schemes** — must return `"null"`, not `scheme://host`
3. **Base URL resolution** — `Uri.TryCreate(base, relative)` doesn't handle
   non-special scheme bases correctly
4. **Opaque path dot-segment removal** — `/../` should be normalized away
5. **Authority validation** — port/host validation for `file:`, `javascript:`,
   `mailto:` scheme authorities
6. **Extra slash emission** — `BuildHref` adds `//` when `_hasAuthority` is true,
   but the authority parsing for non-special schemes with `//` prefix is wrong

## Requested action

S6 to fix `JsUrl.cs` parsing per WHATWG URL spec. The JsElement.cs mixin side
(S2 custody) needs no changes — it correctly delegates all reads/writes.

## Ruling

`target` — WHATWG URL parsing is a prerequisite for HTML 5.0 §4.6.2 (hyperlink
elements) and the url/ WPT cluster. The 2014 REC normatively references WHATWG URL
for hyperlink URL parsing.
