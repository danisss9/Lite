# Lane B — environment: browsing contexts, navigation, forms, editing/selection, dependency floor

Batch: **HB8 (dependency floor)** — classification before code.
Branch: `vibe/dependency-floor-hb8-review`, cut from `main` at `9147e6a5`.

## 0. Custody and queue order

Exclusive edits: `Lite/BrowserWindow.cs`, `Lite/Interaction/**`, `Lite/Network/**`,
`Lite/Models/{DocumentState,Page,HitRegion}.cs`, and in `Lite/Scripting/Dom/`: `JsWindow`,
`JsWindowProxy`, `JsHistory`, `SessionHistory`, `JsLocation`, `JsNavigator`, `JsWorker`,
`JsXmlHttpRequest`, `JsFetch`, `JsUrl`, `JsUrlSearchParams`, `JsStorage`, `JsMessageChannel`,
`JsPluginArray`, `JsBlob`, `JsFormData`, `JsFileList`, `JsSelection`, `EditingCommands`,
`JsStyle`, `JsStyleSheet`. Shared files change only through a patch request recorded here (§7).

Queue order for this lane, per the batch plan's HB8 row (a batch that depends on nothing and runs
from HB0 in parallel):

1. **HB8 classification** — `^fetch/|^cors/|^url/|^cookies/|^FileAPI/|^mimesniff/|^uievents/`
   (769 manifest entries). Review each against the 2014 dependency snapshot; confirm it or
   reclassify it `post-target`. **Done in this batch (§2).**
2. HB8 engine work on what remains (K3 `window.open`, joint session history, frame document
   identity, form submission and constraint validation, fetch/CORS/cookies/File API, focus and hit
   testing) — §4 for what this batch took, §5 for what it parked.
3. Then this lane's HB5/HB6 material (browsing contexts, interaction, editing) once HB8's floor is
   measured.

### Documentation gap found at kickoff (recorded, not silently worked around)

Three of the four kickoff documents do not exist in the repository on any branch:
`docs/html5-phase/README.md`, `docs/html5-three-lane-plan.md` and `docs/html5-phase/lanes/B.md`.
Only `docs/html5-batch-plan.md` exists, and only on `vibe/html5-hb1-encoding` (read via
`git show`; it governs batch order). This file is the lane doc that was missing. The lane plan's
custody table and truth rules are therefore taken from this batch's own task statement and from
the batch plan's §3 and §6 until the plan document lands.

## 1. Measurement

The cluster is **769 manifest entries**: 437 `included`, 327 `post-target`, 5 `profile-excluded`
before this batch, and 405 / 359 / 5 after it (manifest total unchanged at 12,575).

Measured on this worktree (Release, net8.0, four workers, one build), **478 in-cluster cases** from
the 437 applicable entries: **17 pass / 393 fail / 43 empty / 25 timeout**.

| root | pass | fail | empty | timeout | cases |
| --- | --- | --- | --- | --- | --- |
| `fetch/` | 2 | 208 | 11 | 4 | 225 |
| `uievents/` | 7 | 53 | 7 | 10 | 77 |
| `FileAPI/` | 0 | 53 | 5 | 9 | 67 |
| `url/` | 5 | 40 | 0 | 1 | 46 |
| `cookies/` | 1 | 30 | 1 | 1 | 33 |
| `cors/` | 1 | 4 | 19 | 0 | 24 |
| `mimesniff/` | 1 | 5 | 0 | 0 | 6 |
| **total** | **17** | **393** | **43** | **25** | **478** |

Anchored prefix filter only: the raw report holds 533 outcomes, 55 of which are `html/` paths that

**After** the batch (405 applicable entries, 443 in-cluster cases, identity completed, same build
plus the `JsBlob` fix): **15 pass / 363 fail / 42 empty / 23 timeout**, and the no-regression gate
holds — `html5: baseline 15/15 in-scope passing paths held (0 regressed, 0 missing)`, exit 0. The
pass count is 15 rather than 17 because two of the pre-change passes were reclassified out of the
2014 queue on purpose (§2.1).

| root | before (cases / pass) | after (cases / pass) | what moved |
| --- | --- | --- | --- |
| `fetch/` | 225 / 2 | 203 / 1 | 19 entries reclassified; the keepalive-quota pass left with them |
| `uievents/` | 77 / 7 | 77 / 7 | nothing reclassified (D3E is the pinned snapshot) |
| `FileAPI/` | 67 / 0 | 63 / 0 | 4 entries reclassified; one Blob subtest now passes (§4) |
| `url/` | 46 / 5 | 38 / 4 | 8 entries reclassified; the `size` pass left with them |
| `cookies/` | 33 / 1 | 33 / 1 | nothing reclassified (per-file reasoning, §2.1) |
| `cors/` | 24 / 1 | 23 / 1 | 1 entry reclassified |
| `mimesniff/` | 6 / 1 | 6 / 1 | nothing reclassified |
| **total** | **478 / 17** | **443 / 15** | 32 entries, 35 cases out of the 2014 gate |

Evidence identity of the gate run: revision `f17a3e43`, source `f759e22a`, engine `af6306b8`,
harness `8ef3b0ac`, suite inputs `c189bf3d`, native build `fcccda0f`, `completed: true`.
the substring `--filter` also matched (§7.2). Those 55 are absent 404 page loads, not this cluster.

The dependency floor is therefore **not** measured-green: it is 3.2% green, over a mostly absent
engine (`Request`/`Response`/`Headers` undefined, `FileReader` undefined, `new File` an illegal
constructor, nineteen `cors/` pages `empty`). That is the honest shape of the floor, and it is what
the 35 reclassifications and the 402 confirmations were made against.

## 2. Classification rulings (applied by script, never by hand)

Only writer: **`scripts/review-hb8-dependency-floor.py`** — dated, idempotent by an `HB8` marker,
structural invariants checked before it writes, and byte-shape preserving (a no-op round trip of
the manifest is byte-identical, verified before the first real run).

`scripts/propose-html5-applicability.py --apply` **cannot perform this pass**: it only *appends*
paths the manifest does not already hold ("Existing entries always win") and it refuses to write
`included`, so a reclassification of an existing entry has no route through it. That is a tooling
gap, recorded as a patch request in §7.1; the precedent the batch plan cites for this exact work
(`scripts/review-phase1b-post-target-cleanup.py`) is the pattern followed instead.

Totals: **32 entries reclassified `post-target`**, **193 letter-keyed `post-target` reasons
re-cited**, **405 applicable entries confirmed in place**. Manifest effects: `included` 5,500 →
5,468; `post-target` 5,629 → 5,661.

### 2.1 The 32 reclassifications, by feature (each a ledger reduction)

| # | N | Path(s) | Why it is not a 2014 obligation (REC clause → pinned dependency snapshot) |
| --- | --- | --- | --- |
| 1 | 1 | `url/urlsearchparams-size.any.js` | `URLSearchParams.size` added to the URL Standard in 2023 (whatwg/url#734). 2014 IDL: append/delete(name)/get/getAll/has(name)/set/stringifier. REC §2.5.2. |
| 2 | 1 | `url/urlsearchparams-sort.any.js` | `sort()` added 2018; no ordering step in the 2014 interface. REC §2.5.2. |
| 3 | 1 | `url/urlsearchparams-foreach.any.js` | iterable declarations (forEach/entries/keys/values) added 2016; the 2014 interface is a plain stringifier. REC §2.5.2. |
| 4 | 1 | `url/urlsearchparams-delete.any.js` | two-argument `delete(name, value)` is post-2014 (`params.delete('a','c')`, line 70). REC §2.5.2. |
| 5 | 1 | `url/urlsearchparams-has.any.js` | two-argument `has(name, value)` is post-2014 (`params.has('a','b')`). REC §2.5.2. |
| 6 | 1 | `url/url-statics-parse.any.js` | static `URL.parse()` added 2023 with `canParse()`; the 2014 IDL has neither. REC §2.5.2. |
| 7 | 2 | `url/IdnaTestV2.any.js`, `url/IdnaTestV2-removed.any.js` | `IdnaTestV2.txt` is the Unicode IDNA corpus first published with Unicode 10.0 (2017); drives UTS46 transitional/non-transitional processing the 2014 [URL] snapshot predates. REC §2.5.2. |
| 8 | 2 | `fetch/api/request/destination/fetch-destination.https.html`, `…-prefetch.https.html` | `Request.destination` (2016) **and** a Service Worker harness (`service_worker_test()` at initialisation, 2015+). The four sibling files of the same directory were already `post-target` from the 2026-11-05 review; these two were left `included` by an inventory batch that recorded only that they failed. REC §2.6.2. |
| 9 | 1 | `fetch/api/request/request-reset-attributes.https.html` | Runs only inside a service worker global (2015+); no worker-registration step in REC §2.6.2's fetch. |
| 10 | 1 | `fetch/api/request/request-init-priority.any.js` | `RequestInit.priority` post-2014 (reworked 2023). REC §2.6.2. |
| 11 | 1 | `fetch/api/headers/header-setcookie.any.js` | `Set-Cookie` visibility and `getSetCookie()` postdate 2014, when Set-Cookie was a forbidden response-header name with no `Headers` entry. REC §2.6.2. |
| 12 | 4 | `fetch/api/request/request-keepalive-quota.html`, `fetch/api/redirect/redirect-keepalive.any.js`, `…redirect-keepalive.https.any.js`, `fetch/api/cors/cors-keepalive.any.js` | `Request.keepalive` (2016); the 2014 fetch has no outliving-request queue. REC §2.6.2. |
| 13 | 1 | `fetch/api/request/request-structure.any.js` | Asserts the Request attribute inventory itself: `destination` (2016), `duplex` (2019), `priority`. REC §2.6.2. |
| 14 | 5 | `fetch/api/basic/stream-safe-creation.any.js`, `…/stream-response.any.js`, `…/error-after-response.any.js`, `fetch/api/crashtests/huge-fetch.any.js`, `fetch/api/response/response-cancel-stream.any.js` | ReadableStream bodies (2015); the 2014 Body mixin is arrayBuffer/blob/formData/json/text over a byte sequence. REC §2.6.2. |
| 15 | 3 | `fetch/api/cors/cors-preflight-referrer.any.js`, `fetch/api/redirect/redirect-referrer.any.js`, `…-referrer-override.any.js` | `RequestInit.referrerPolicy` and the per-response referrer policy were split into the Referrer Policy specification (2015+); the 2014 RequestInit carries `referrer` (a URL) only, and REC §2.6.2 fixes the referrer from the referring document. These three files assert nothing else. |
| 16 | 1 | `fetch/connection-pool/network-partition-key.html` | Network partition keys (2022; the file links `fetch.spec.whatwg.org#network-partition-keys`). REC §2.6.2 has one connection pool. |
| 17 | 1 | `cors/preflight-cache-partitioning.sub.window.js` | Preflight-cache partitioning by top-level site (2020+); the 2014 CORS protocol keys the cache by URL and credentials mode only. REC §2.6.7. Also needs `{{hosts[alt][]}}`. |
| 18 | 2 | `FileAPI/BlobURL/cross-partition-navigation.https.html`, `…-self-fetch.https.html` | Storage partitioning of Blob URL navigation; the files drive `cross-origin-embedder-policy/credentialless` and `anonymous-iframe` dispatchers (2020+). 2014 [FILEAPI] `createObjectURL` has a single URL store. REC §2.6.2, §4.10.5.1.14. |
| 19 | 1 | `FileAPI/url/url-lifetime.html` | Worker-termination Blob URL revocation and a per-environment Blob URL store are post-2014 (2014 revokes on document unload); its execution surface is a worker global, which the 2026-10-24 scope decision excludes. |
| 20 | 1 | `FileAPI/historical.https.html` | Service Worker harness (2015+) plus an assertion that `File.lastModifiedDate` is *absent* — a File API member removal after the 2014 snapshot, which still defines it. REC §4.10.5.1.14. |

Two of these (row 1 and row 12's `request-keepalive-quota.html`) were **passing** before the
reclassification. They were reclassified anyway: a 2023 `size` getter or a 2016 keepalive queue is
not 2014 evidence, and counting a green that binds later-than-pinned behaviour is the mirror image
of implementing later behaviour to earn one. Both were therefore dropped from this lane's passing
list (`artifacts/lanes/html5/B-pass.txt` names them explicitly).

Deliberately **not** reclassified, because the file mixes a later member with 2014-target
assertions and a whole-file reclassification would delete a real obligation:

- `fetch/api/basic/referrer.any.js` — four `referrerPolicy` subtests beside two `Request.referrer`
  subtests that assert REC §2.6.2's referrer determination.
- `cookies/name/name.html` — one cookie-prefix subtest (2015+) among 26 RFC 6265 name tests.
- `cookies/attributes/attributes-ctl.sub.html` — SameSite is the vehicle for RFC 6265 §5.2
  control-character parsing; the assertions are about the CTLs.
- `fetch/origin/assorted.window.js` — `Origin`-header behaviour (REC §2.6.2, §5.3) with
  referrer-policy as fixture.
- `uievents/**` — DOM Level 3 Events is the pinned snapshot; the blockers are harness (testdriver
  input automation, multi-frame procedures) and engine gaps, not classification.
- `fetch/api/request/request-init-001.sub.html`, `…-init-003.sub.html`, `…-clone.sub.html` — each
  asserts the whole `RequestInit` member set (method, referrer, mode, credentials, cache, redirect,
  integrity, headers, body — all 2014) *through* one table entry that reads `referrerPolicy`, and
  003 additionally expects `referrerPolicy: ""` in `expectedDefault`. They are de facto `mixed`:
  the 2014 obligation is real, and the file cannot go green without the 2015 member. Deleting the
  obligation to make the number move would be the wrong trade, and implementing the 2015 member to
  make it move would be later-than-target behaviour. Recorded here as the candidate set for the
  manifest's `mixed` + assertion-inventory instrument (which today has exactly one entry in the
  whole manifest), not reclassified. `fetch/api/basic/referrer.any.js` is in the same position and
  can be split the same way.

### 2.2 The 193 re-cited reasons

A 2026-11-05 static sweep classified 193 of this cluster's entries `post-target` with reasons keyed
on the file-name initial letter ("F — the directory's own feature postdates the 2014 REC"). The
verdict is right; the citation was empty. Each directory now carries its dependency clause:
`fetch/metadata` 70 (Fetch Metadata headers, 2017+), `fetch/fetch-later` 36 (fetchLater, 2023+),
`fetch/corb` 22 (CORB, 2018+), `fetch/orb` 13 (ORB, 2019+), `fetch/compression-dictionary` 11
(2023+), `cookies/samesite` 20 (RFC 6265bis, 2016+), `cookies/prefix` 11 (`__Host-`/`__Secure-`,
2015+), `cookies/partitioned-cookies` 6 (CHIPS, 2020+), `cookies/schemeful-same-site` 4 (2020+).
Entries that already carried a specific dated citation were left alone (30 of them).

## 3. HB1 review (`vibe/html5-hb1-encoding`) — sound, with one open question

Read, not merged. Verdict and reservation in `docs/html5-phase/rulings-batch-8.md §3`.

## 4. Engine work taken in this batch

`Lite/Scripting/Dom/JsBlob.cs`: Web IDL's **convert to a USVString** for the Blob constructor's
DOMString parts (File API §5.1 step 2 — the Blob that REC §2.6 fetches). Lone surrogates become
U+FFFD; surrogate pairs and non-NFC code points pass through unchanged; `size` counts the converted
bytes.

Pinned by `Lite.Tests/BlobUsvStringTests.cs`, 6/6 green: the conversion directly on five inputs
(lone low, lone high, high followed by non-low, a pair, a non-NFC code point), and two end-to-end
cases where the page builds the string itself so the code unit crosses the JS boundary —
`new Blob(['abc\uDC00def\uD800ghi']).text()` reads back the two-replacement form and `size` is 15,
and an astral code point stays four UTF-8 bytes.

Measured at WPT subtest level on the gate run: `FileAPI/unicode.any.js` "Test that unpaired
surrogates are replaced by Blob constructor" flips from status 1 to status 0. The file stays red
because three of its four subtests need `new File(...)`, which is `JsFile`, not this file.

Custody was held to `JsBlob` deliberately: every other file this cluster needs (`JsUrl`,
`JsUrlSearchParams`, `JsLocation`, `JsNavigator`, `JsXmlHttpRequest`, `JsWindowProxy`) is exactly
the set `vibe/html5-hb1-encoding` rewrites unmerged.

## 5. Parked, with reasons

`docs/html5-phase/rulings-batch-8.md §5` — the FileReader surface, `new File`, MSE, the uievents
blockers, and the non-fail triage of this lane's 496 cases with the K4 tool that depends on it.

## 6. Exact commands

`docs/html5-phase/rulings-batch-8.md §6`.

## 7. Patch requests for shared files

1. **`scripts/propose-html5-applicability.py`** — add a reclassification mode
   (`--reclassify <file> --batch <id> --clause "…"`) that rewrites existing entries under the same
   sanity gates and the same structural validation as `--apply`. Today the only script that can
   *rewrite* a classification is a bespoke one-shot per batch
   (`review-phase1b-post-target-cleanup.py`, `review-hb8-dependency-floor.py`), which is how a
   manifest accumulates N near-identical scripts.
2. **`Lite.Conformance/Wpt/WptRunner.RunHtml`** — `--filter` splits on `|` and matches
   *substrings*, while the lane program's filter grammar is anchored
   (`^fetch/|^cors/|…`). A lane that passes its cluster's grammar therefore also selects every path
   that merely *contains* the root: `cors/` selects
   `html/semantics/embedded-content/media-elements/track/track-element/cors/003.html`, and `url/`
   selects `html/infrastructure/urls/base-url/…`. With the `html` suite directory absent on this
   worktree that produced **55 phantom `crash` outcomes** (404 page loads) among 533, which reads
   as a crash-ridden cluster when the cluster has no crashes at all. Either support a leading `^`
   anchor, or document that a lane must post-filter by anchored prefix; this batch did the latter
   and reports anchored counts only (§1).
3. **`docs/html5-three-lane-plan.md` / `docs/html5-phase/README.md`** — missing from every branch
   (§0). The custody table and the Wave 0 triage numbers this batch was briefed with are not in the
   repository in any reviewable form.

## 8. Batch handoff

- **Branch:** `vibe/dependency-floor-hb8-review`, five commits, not merged. Handed back for the
  HB8 merge window.
- **Merge order:** land `vibe/html5-hb1-encoding` first if it is accepted. Both branches touch
  `Lite/Scripting/Dom/` heavily; HB1 rewrites `JsUrl`, `JsUrlSearchParams`, `JsLocation`,
  `JsNavigator`, `JsXmlHttpRequest` and `JsWindowProxy`, and this branch deliberately does not.
  `Lite/Scripting/Dom/JsBlob.cs`, `Lite.Tests/BlobUsvStringTests.cs`, the review script, the
  manifest and `docs/html5-phase/` are disjoint from HB1's file set, so a conflict there would be
  a real surprise.
- **Integration record:** the batch plan asks a closing batch to write one into
  `docs/html5-batch-plan.md`, which exists only on `vibe/html5-hb1-encoding`. This branch does not
  create a second copy of that file; the record is owed by whoever lands the batch plan on `main`.
- **Not done by this batch, and deliberately:** the triage of the lane's 496 non-fail cases and the
  K4 manual-evidence capture tool (§5 of the rulings file says why), the FileReader/File packages
  and MSE scope ruling, and any engine work in the six files HB1 rewrites.
