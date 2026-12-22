# S6 Rulings — Batch 4 (post-Integration Window 1)

**Date:** 2026-03-15
**Agent:** S6 (Network, fetch & URL)
**Branch:** `vibe/you-are-s6-network-fetch-url` @ `979b7e4a`
**Base:** main @ `7a4d2583`

---

## 1. JsUrl.cs WHATWG parsing fixes — `engine` (committed `979b7e4a`)

**Ruling:** `engine` — these are genuine engine bugs in S6 custody.

Fixes landed:
- Tab/newline/CR stripping (WHATWG URL §4.3 step 1)
- Dot-segment normalization for opaque AND non-special authority paths
- Non-special authority parsing (`mailto://host:port/path`)
- Fragment-only/query-only base resolution against non-special bases
- `file:` single-slash normalization
- Invalid port/host/IPv6 detection

**Verification:** 19/19 unit tests pass (`JsUrlParsingTests`). Full regression: 102/102
across 10 suites, zero losses.

## 2. WPT url/a-element* residuals — `harness` (S2 custody, not S6)

**Ruling:** `harness` — the a-element tests exercise S2's `JsElement.cs` URLUtils
mixin, not S6's `JsUrl`. S2's `HyperlinkUrl()` catches all exceptions and returns
null; the `href` setter does raw `setAttribute` without parsing.

**Action:** Patch request S6-P5 filed to S2
(`docs/html5-phase/patches/S6-P5-jselement-href-parse-throw.md`).

Measured residuals (post-JsUrl-fix):
| Test | Failures | Root cause |
|------|----------|------------|
| `url/a-element.html?include=file` | 98/138 | S2 setter doesn't throw on invalid; no base resolution |
| `url/a-element.html?include=javascript` | 4/14 | S2 setter accepts `javascript://:443`, empty string |
| `url/a-element.html?include=mailto` | 5/15 | S2 getter doesn't resolve `#x` against `mailto:` base |
| `url/a-element.html?exclude=(file\|javascript\|mailto)` | 603/889 | S2 no tab/space stripping, no base resolution |
| `url/a-element-origin.html` | 200/409 | S2 origin computation wrong for non-special schemes |

## 3. url-with-fetch.any.js — 14/16 (2 blocked on S6-P4)

**Ruling:** `engine` (S3 custody for shim, S6 for BlobRef capture — already landed).

The 2 remaining failures ("Revoke blob URL after creating Request, will fetch" and
"...then clone Request, will fetch") need S3's fetch shim to read `Request.BlobRef`
when the URL is revoked after Request construction. Patch request S6-P4 already filed.

## 4. FormDataEvent / SubmitEvent — `post-target`

**Ruling:** `post-target` — both interfaces postdate the 2014 W3C HTML 5.0 REC.

- **SubmitEvent**: Added to WHATWG HTML Living Standard in 2019
  (whatwg/html#4740). Not in W3C HTML 5.0 (28 Oct 2014) §6.1.4 or anywhere else.
- **FormDataEvent** / `formdata` event: Added to WHATWG HTML Living Standard in 2020
  (whatwg/html#5257). Not in W3C HTML 5.0.

Tests: `html/semantics/forms/form-submission-0/FormDataEvent.window.html`,
`html/semantics/forms/form-submission-0/SubmitEvent.window.html`.

**Action:** Reclassify as `post-target` with citation. No engine work required.

## 5. Kill-history confirmation

**Confirmed CLEAN.** No broad/unfiltered `Stop-Process dotnet` or `taskkill` ever run
in this session. All process stops targeted by explicit PID only.

## 6. JsFile constructor — already landed

**Status:** Committed `6cee68b4` (pre-window). File-constructor-endings.any.js 11/11,
.html 34/34. Custody ruling (S6) confirmed. S5 unblocked.
