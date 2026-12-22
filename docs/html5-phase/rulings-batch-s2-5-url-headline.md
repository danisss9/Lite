# S2 Batch 5 — Post-Window-3 Headline Measurement: ^url/ composition

**Date**: Post-Integration Window 3 (main @ 2bbe6d0f)
**Composition**: S4's dynamic BaseUrl (`22204ed4`) + S2's href/protocol/BASE fixes (`12b12937`)

## Headline Result: ~179 subtests flipped in url/a-element family

| Test | Pre-Window-3 | Post-Window-3 | Delta |
|------|-------------|---------------|-------|
| url/a-element.html?include=javascript | 1/14 fail | **PASS (14/14)** | -1 ✅ |
| url/a-element.html?include=mailto | 2/15 fail | **PASS (15/15)** | -2 ✅ |
| url/a-element.html?include=file | 88/138 fail | 57/138 fail | -31 |
| url/a-element.html?exclude=(file\|javascript\|mailto) | 410/889 fail | 319/889 fail | -91 |
| url/a-element-xhtml.xhtml?include=javascript | 1/13 fail | **PASS (13/13)** | -1 ✅ |
| url/a-element-xhtml.xhtml?include=mailto | 2/14 fail | **PASS (14/14)** | -2 ✅ |
| url/a-element-xhtml.xhtml?include=file | 88/137 fail | 57/137 fail | -31 |
| url/a-element-origin.html | ~200/409 fail | 146/409 fail | -54 |
| url/a-element-origin-xhtml.xhtml | ~209/409 fail | 146/409 fail | -63 |

The javascript and mailto families now **fully pass** — the S4 BaseUrl dynamic
update composed correctly with the S2 href getter/protocol fixes.

## Remaining failures — all in JsUrl.cs parsing (S6 custody)

### file: family (57 remaining)
- `file://localhost` → should normalize to `file:///` (localhost is the empty host for file:)
- `file:test` against `file:///tmp/mock/path` → should resolve to `file:///tmp/mock/test`
- `file:///w|m` → protocol returns ":" instead of "file:" (parse failure not detected)

### exclude: family (319 remaining)
- `http:foo.com` against `http://example.org/foo/bar` → should resolve to
  `http://example.org/foo/foo.com` (special scheme relative resolution)
- `lolscheme:x x#x x` → spaces in opaque path/query not percent-encoded
- `:#` and `#` and `?` → empty fragment/query markers not preserved in serialization

### origin: family (146 remaining)
- Non-special scheme origin → should be "null", returns "non-special://test"
- IDN/punycode: `http://é@é` → host should be "xn--9ca", returns "é"
- `\\x\hello` → backslash handling for special schemes (should be treated as /)
- `http:foo.com` origin → should inherit base origin, returns ""

## Action

Updated patch request to S6 for the remaining JsUrl parsing gaps. The element-
wrapper half (S2 custody) is complete — all remaining failures are in the URL
parser itself.
