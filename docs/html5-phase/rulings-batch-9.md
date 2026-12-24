# HB9 rulings — the non-fail triage, the pointer-event floor, and the testdriver scope

Lane B (environment), batch HB9. Branch `html5/hb8-form-encoding` continues as the delivery branch
(it carries the HB8 merge plus this batch's two engine fixes). Everything below is measured on this
tree with the provisioned harness — `Lite.Conformance/vendor/wpt` at the pinned revision plus
`Lite.Conformance/artifacts/wpt-manifest.json` — and start-anchored filters, never substrings.

## 1. What the triage is, and what it is not

The coordinator's brief: the questions `artifacts/lanes/html5/triage.md` asks — which `empty` is a
page that never called `test()`, which `timeout` is a budget and which is a hang, which `unsupported`
is K4 — are answerable per path from the runner's own detail text and the page's source, without a
fresh queue. This section does that for lane B's non-pass cases and nothing else.

**Scope, stated plainly:** the per-path bank the 496-case figure came from does not exist yet (it
needs a re-bank). What is triaged here is the non-pass set of lane B's *measured cluster* — the
dependency floor plus `uievents/**` — which is 47 cases of the 413-case run: 37 `empty`, 10
`timeout`, and the 18 `manual`-kind `unsupported` cases (§4). Nothing outside those buckets is
triaged, and no queue count is claimed from it.

**Evidence run** (`artifacts/lanes/html5/triage-run.json`): the 47 paths re-run on their own,
`--parallel 4`, one build, same tree as the cluster run. Result: **0 of 47 pass**, and the buckets
reproduce exactly — the same 37 `empty` with the same detail text, the same 10 `timeout`. So the
classifications below are properties of the pages and the harness, not of a stale run.

## 2. The 37 `empty` cases: none of them is "a page that never called `test()`"

`empty` means "the page reported nothing". In this cluster that is never the page declining to run
tests; every one has a deterministic cause visible in the detail text. 27 of the 37 are the harness,
9 are engine work in this lane, 1 is Lane A's.

| Class | Count | Paths | Cause (evidence) |
|---|---|---|---|
| **Harness: no WPT template substitution** | 24 | `cors/{304,basic,credentials-flag,late-upload-events,origin,preflight-cache,redirect-origin,redirect-preflight,redirect-preflight-2,redirect-userinfo,remote-origin,request-headers,response-headers,simple-requests,status,status-async,status-preflight}.htm`, `cors/cors-safelisted-request-header.any.js` (18), `uievents/textInput/{backspace,basic,delete,delete-selection,enter-input,enter-textarea-contenteditable}.html` (6) | `SyntaxError: invalid property name`. The script served for `cors/support.js?pipe=sub` contains `PORT = {{ports[http][1]}}` **raw**, and `uievents/textInput/support/basic.sub.js?key=a&…` contains `const selectionStart = {{GET[selectionStart]}};` raw. `ConformanceServer` has no token pass at all (§5), so a `.sub.js`/`pipe=sub` script reaches the engine unsubstituted and dies at parse time. |
| **Harness: same cause, surfacing as a URL error** | 2 | `cookies/domain/domain-attribute-idn-host.sub.https.html`, `fetch/api/redirect/redirect-back-to-original-origin.any.js` | `InternalError: Invalid URI: The hostname could not be parsed.` / `Invalid URL: //www1.{{host}}:{{ports[http][0]}}`. Here the tokens sit inside string literals, so the script parses and the garbage reaches the URL parser. Same missing substitution pass. |
| **Engine (this lane): the fetch surface** | 4 | `fetch/api/headers/headers-structure.any.js`, `fetch/api/request/{request-clone.sub,request-init-003.sub}.html`, `fetch/api/response/response-init-001.any.js` | `ReferenceError: 'Headers' is not defined` / `'Response' is not defined`. `jsFetch`/`JsXmlHttpRequest` expose no `Headers`/`Response` constructors. Engine work, mine. |
| **Engine (this lane): worker documents** | 6 | `FileAPI/url/sandboxed-iframe.html`, `fetch/api/basic/request-referrer-redirected-worker.html`, `fetch/api/policies/referrer-{no-referrer,origin,origin-when-cross-origin,unsafe-url}-worker.html` | `harness status 2` after the page's own 10 s wait: the page never reports because its worker (or its sandboxed frame) never delivers. Hang, not budget — nothing arrives at all. |
| **Lane A: `new File(...)`** | 1 | `FileAPI/url/url-format.any.js` | `TypeError: Illegal constructor: File`. Already routed (`lanes/B.md` §4.4). |

## 3. The 10 `timeout` cases: four were a real engine gap, two are the bridge, four are named

| Path | Kind | Verdict |
|---|---|---|
| `uievents/order-of-events/mouse-events/mouseevents-mousemove.htm` | testharness | **Fixed in this batch** — `PASS` (2.6 s). The page awaits `mousemove` events under `setup({explicit_timeout: true})`; the engine never dispatched one (§4). |
| `uievents/order-of-events/mouse-events/mousemove-across.html` | testharness | **Fixed** — `PASS` (2.5 s). Needed `mouseenter`/`mouseleave` as well as `mousemove`; it waits on `mouseleave` to call `t.done()`. |
| `uievents/order-of-events/mouse-events/mousemove-between.html` | testharness | **Fixed** — `PASS` (2.7 s). |
| `uievents/order-of-events/mouse-events/mouseover-out.html` | testharness | **Fixed** — `PASS` (0.8 s). |
| `uievents/order-of-events/mouse-events/wheel-basic.html` | testharness | **Fixed in this batch** — `PASS` (1.3 s). Two causes, both closed: the bridge had no `wheel` op and the shim ignored `source.type === "wheel"`; and `OnWheel` dispatched the event at the *scroll container* instead of the element under the cursor, so a page listening on the element it scrolled over never received it. |
| `uievents/order-of-events/mouse-events/wheel-scrolling.html` | testharness | **Fixed** — `PASS` (0.6 s), same two causes. |
| `FileAPI/url/url_xmlhttprequest_img.html` | reftest | **Engine, mine** — not a budget: it is a `reftest-wait` page that clears the wait in `img.onload`, after `URL.createObjectURL(xhr.response)` with `responseType = "blob"`. If the blob URL never loads as an image the page never clears, so the kill budget is the symptom. |
| `fetch/http-cache/basic-auth-cache-test.html` | reftest | **Harness + engine** — the page fetches `http://user:pass@host/fetch/http-cache/resources/securedimage.py` twice (with and without userinfo) and clears `reftest-wait` on the second `img` load. Needs the python-handler emulation (§5) *and* userinfo URLs through the network layer. |
| `uievents/mouse/crashtests/retrieve_coords_after_moving_target_outside_subdoc_and_hide_the_subdoc.html` | crashtest | **Undetermined — needs a longer isolated run.** It is a crashtest under the 10 s kill budget; "exceeded the reviewed kill budget (no re-run)" cannot distinguish "the engine hangs" from "the page needs more than 10 s". Not claimed either way; the next step is one `LITE_WPT_ISOLATED=1` run with a raised budget. |
| `FileAPI/url/sandboxed-iframe.html` | testharness | (counted above with the worker hangs: it times out inside a sandboxed frame and reports `harness status 2`.) |

## 4. The engine gap this triage found: the pointer movement sequence was never dispatched

`Lite/BrowserWindow.cs` dispatched `pointerdown/pointerup/pointermove`, `mousedown/mouseup` and
`click`, but **never** `mousemove`, `mouseover`, `mouseout`, `mouseenter` or `mouseleave` — there was
no dispatch site for any of the five anywhere in `Lite/`. `OnMouseMove` updated `:hover` and
returned; the down/up handlers emitted their own down/up/click. That is why six `uievents` pages had
been sitting in the `timeout` bucket: with `setup({explicit_timeout: true})` they wait for an event
that never comes and only the kill budget ends them.

Now (`UI Events §3.5`): on a move, hit-test the topmost non-frame region; if the target changed,
`mouseout` on the old target (bubbling) then `mouseleave` up its chain deepest-first, `mouseover` on
the new target (bubbling) then `mouseenter` down its chain outermost-first; then `mousemove` on the
target. Enter/leave are dispatched to a single node with `bubbles: false`. The pointer counterparts
(`pointerout/pointerleave/pointerover/pointerenter`) fire first, as they do for down/up/move. Hover
state is still updated *before* the events, so a listener reading `:hover` sees the new state.
`OnMouseDown` asks for the same boundary step, so a press enters the element before `mousedown`.

**Measured:** the four pages above turn from 10 s timeouts into 0.7–2.7 s passes; the other three
mouse cases are unchanged (`click-on-body.html` still fails on the hit target, the two `wheel` pages
still time out), and the lane's whole banked list holds: **20/20, 0 regressed, 0 missing** after
promoting the four (`B-pass.txt`, 16 → 20).

**`click-on-body.html`, diagnosed not fixed:** the click lands on `<p id="guineapig">` where the
test wants `<body>`. The vendor shim clicks the centre of `document.body`'s border box; in a browser
that point falls in the paragraph's bottom margin and hit-tests to body, so our region for the
paragraph evidently covers its margin box (or the body box differs). Hit-region geometry, my
custody, separate finding, not claimed here.

## 4a. The Fetch surface: `Headers` and `Response` (custody granted for two files)

`headers-structure.any.js` and `response-init-001.any.js` were blocked on two globals that did not
exist. Both are now implemented in `Lite/Scripting/Dom/JsFetch.cs` and registered: `JsHeaders` (the
2014 snapshot's list — lowercase names, trimmed values, duplicates combined with `", "`, sorted
enumeration, `[SameObject]`) and `JsResponse` (`new Response(body, init)` with §6.2's status range
and ByteString statusText checks, derived `ok`, `clone()` with an independent header list).

**Measured: both pass** — 8 and 9 subtests respectively — which is the first delta in this dependency
area that is attributable to this lane's own code since the serialiser. Banked list 22 → 24.

**Not claimed:** `request-clone.sub.html` and `request-init-003.sub.html` are *not* unblocked. They
now fail later (`'Request' is not defined` instead of `'Headers' is not defined`), and their next
blocker is not a class but the harness: both assert
`referrer: "http://{{host}}:{{ports[http][0]}}/"`, i.e. the template tokens of patch request 5. So
`Request` is not shipped: it would be surface added to chase a delta that cannot be measured yet.
Also absent by design, and stated in the class remarks: there is no `ReadableStream` (so `body` is
null, which is what the reviewed page asserts anyway), `text()`/`json()` answer synchronously instead
of through a promise, `getSetCookie` does not exist (2020), no forbidden-header guard is enforced,
and the static `Response.error()`/`Response.redirect()` are missing because the host bridge projects
instance members only.

## 4b. `Request`, and what the template pass did to this lane's `empty` bucket

**`Request` (Fetch §4.3 of the 2014 snapshot)** — `new Request(input, init)` over the same
`JsHeaders` list, with the field defaults the reviewed page asserts (`method` GET, `referrer`
`about:client`, `referrerPolicy` `""`, `mode` `cors`, `credentials` `same-origin`, `cache` `default`,
`redirect` `follow`, `integrity` `""`), URL resolution against the document base (fragment kept —
§4.3's `url` getter does not exclude it, unlike `Response.url`), the forbidden-method check
(CONNECT/TRACE/TRACK → throw), `Content-Type: text/plain;charset=UTF-8` when a string body arrives
without one, and `clone()` over an independent list.

Before → after on the four Fetch-surface cases, measured on this tree:

| Case | Before `Request` | After |
|---|---|---|
| `fetch/api/headers/headers-structure.any.js` | PASS (8) | PASS (8) |
| `fetch/api/response/response-init-001.any.js` | PASS (9) | PASS (9) |
| `fetch/api/request/request-clone.sub.html` | FAIL — `'Request' is not defined` (2/2) | **PASS (2)** |
| `fetch/api/request/request-init-003.sub.html` | EMPTY — `'Request' is not defined` | **PASS (4)** |

Banked list 24 → 26, gate `26/26 held, 0 regressed, 0 missing`. Registration followed the extended
custody definition in all three places (`SetValue`, `WebIdlInterfaces` row, non-element `protos`
entry) in the same commit.

**The template pass (`24e205c7`) reshaped this lane's `empty` bucket, as the coordinator predicted.**
The 26 paths that were `empty` for that reason were re-run: **23 are now honest `fail`s with real
assertions**, and 3 are still `empty` for three different, named reasons:

- `cors/basic.htm` — 8/12 fail, `Got response expected true got false`: the page's CORS headers come
  from `cors/resources/cors-makeheader.py`, which the harness still cannot run (patch request 6). The
  substitution was necessary, not sufficient.
- `cors/status.htm` — 2/5 fail, "CORS allowed, response status 400" raising the xhr *error* event
  where a response is expected: this lane's `JsXmlHttpRequest`/CORS handling.
- `uievents/textInput/basic.html` — `expected 1 but got 0` on the `textInput`-event count, i.e. the
  legacy `textInput` event (and part of the `beforeinput` sequence) is not dispatched; the
  `contenteditable` third of the page still times out.
- still `empty`: `cors/remote-origin.htm` (harness status 2 — needs `www2.` host mapping),
  `cookies/domain/domain-attribute-idn-host.sub.https.html` (`Invalid URI` — IDN host),
  `fetch/api/redirect/redirect-back-to-original-origin.any.js`, which still shows a **raw
  `//www1.{{host}}:{{ports[http][0]}}`** — i.e. the substitution does not reach this one, and it is
  worth a look at whether `.any.js` wrappers or the `.js` source itself are outside the pass.

None of those 23 is a regression: they were never passing, they were unreachable.

## 4c. A host that does not resolve is a network error, reported promptly

The `.headers` fix (`f441e520`) turned `www1.127.0.0.1` from an unparseable URL into a name that
simply does not resolve here — and that exposed a real defect in this lane's request paths: the
failure was left to the socket handler, whose connect budget outlives a page's whole test budget. A
page with twenty cross-origin subtests therefore reported **nothing** instead of twenty verdicts.

Fixed in three places, all in this lane's custody:

- `Lite/Network/HostResolution.cs` (new): a resolution check in front of both request paths, with an
  in-process cache (positive 5 min, negative 2 s) and a fast path for IP literals — the conformance
  server's own origin never touches the resolver. The cached negative is short on purpose, so a name
  that starts working mid-run is not poisoned.
- `JsXmlHttpRequest.DoHttp`: an unresolvable host returns the request-error result, so XHR reaches
  `readyState 4`, `status 0` and fires `error` (XHR §4.6.6) microseconds after `send()`.
- `JsFetch.Execute`: the same check rejects the promise (Fetch §4.1's network error), named
  `Name resolution failed: <host>` so a reader can tell it from a CORS rejection.
- `BrowserSession.CreateClient`: `SocketsHttpHandler` with `ConnectTimeout = 2 s` instead of the
  default `HttpClientHandler`, which bounds the *other* failure mode (a host that resolves but does
  not accept) for every request the engine makes, not just the two paths above. Cookie and redirect
  behaviour is unchanged — `ConnectTimeout` is the only reason for the switch and the comment says so.

**Measured**, `^cors/|^fetch/api/redirect/|^uievents/textInput/` (39 cases):

| Case | Before this fix | After |
|---|---|---|
| `cors/status-async.htm` | timeout, **no subtests reported** | **fail, 17/24 subtests reporting** (`expected 200 but got 0` — the honest verdict for a request that never got a response) |
| `cors/credentials-flag.htm` | fail, 11 subtests in `status 2` (silence) | fail, **11 subtests green, 3 still `status 2`** |

**The 11 green ones are not credited.** They assert that a credentialed cross-origin request *should
be disallowed*, and they are now green because the name does not resolve — not because a CORS
decision was made. That is the same class of false pass this lane has been refusing to bank: nothing
about `Access-Control-Allow-Credentials: TRUE` was verified. They become meaningful when the `cors/`
python handlers and the `www1.`/`www2.` host mapping exist (patch request 6), and until then they
stay uncredited. The 3 remaining `status 2` subtests ("Don't send cookie by default", "part 2",
"Don't obey Set-Cookie when withCredentials=false") wait on a `load` that cannot happen; they need
cookie semantics on a *resolvable* cross-origin host, so they are the same patch request.

Banked list unchanged at 26 (`26/26 held, 0 regressed, 0 missing`), which is the point: the fix
changed reporting, not verdicts.

## 5. The testdriver input bridge: what exists, what is missing, what it would take

The coordinator asked for this scoped, since `Lite/Network` and `BrowserWindow.cs` are mine. The
good news is that the seam already exists and is not a stub:

- `Lite/TestDriverBridge.cs` registers `__lite_testdriver` on the engine and drives the window's
  **real** input pipeline (`OnMouseMove/OnMouseDown/OnMouseUp/SendKey/OnChar`), with ops
  `refresh`, `click{x,y}`, `pointer{kind,x,y}`, `key{kind,key}`, `char{ch}`.
- `Lite.Conformance/overrides/resources/testdriver-vendor.js` shadows WPT's empty placeholder and
  implements `test_driver_internal.{click,send_keys,action_sequence}` for pointer and key sources.
- `WptRunner.NeedsInputBridge` routes a page to the in-process testdriver path when its catalog entry
  or its source mentions `test_driver`.

So "the harness seam nobody has built" is, precisely, four bounded gaps — not a subsystem:

| Gap | What it needs | Cases it unblocks (this cluster) |
|---|---|---|
| ~~Wheel~~ **(landed this batch)** | `wheel {x,y,delta}` op in `TestDriverBridge` → the existing `BrowserWindow.OnWheel`, a `source.type === "wheel"` branch in the shim, and one engine fix the pages exposed: the event now targets the element under the cursor and bubbles to the scroll container instead of being dispatched at the container. | +2 (`wheel-basic.html` 1.3 s, `wheel-scrolling.html` 0.6 s), promoted; `wheel-multiple-sources-deadlock.html` moved from no-verdict to an honest fail. |
| ~~`relatedTarget`~~ **(landed this batch)** | `JsEvent.relatedTarget` added, set by the boundary dispatch on both the bubbling pair and the non-bubbling enter/leave chain (the element entered for out/leave, the one left for over/enter, null when the pointer enters or leaves the window). Also: a point outside the viewport now has *no* hit target, which is what makes that null correct. | correctness for the events added in the previous batch; pinned by `BoundaryEvents_CarryTheRelatedTarget`. |
| **Timed pointer interpolation** | the shim replays a tick per action step; `mousemove-action-interpolation.html` asserts *more than 10 `mousemove`s over 500 ms*, i.e. a `pointerMove` with a duration must be interpolated over frames rather than as one jump. Needs `duration`/`tickDuration` honoured with `setTimeout` steps. | 1 measured. |
| **Manual tests with a mechanical action** | `uievents/interface/{click,dblclick}-event-manual.htm` state their action as "click in this box" and assert the event afterwards — `test_driver.click` does exactly that. They are `manual` kind, so today they are `unsupported`; the existing `IsMachineCheckedManual` route only knows the scroll protocol. Adding a click/dblclick protocol converts them into real verdicts. | 2 of this cluster's 18 `manual` cases. |

The other 16 `manual` cases genuinely need K4 (a human with a file picker, a real keyboard layout,
or an input method): `FileAPI/{BlobURL/test2,idlharness,progress}-manual.html`,
`FileAPI/FileReader/test_{errors,notreadableerrors,securityerrors}-manual.html`,
`FileAPI/filelist-section/filelist_{multiple_selected_files,selected_file}-manual.html`,
`FileAPI/reading-data-section/filereader_file{,_img}-manual.html`,
`FileAPI/url/url_createobjecturl_file{,_img}-manual.html`,
`uievents/keyboard/key-10{1en-us,2fr-fr}-manual.html`,
`uievents/order-of-events/focus-events/legacy-manual.html`, `uievents/textInput/smiley-manual.html`.
No amount of harness makes those machine-checkable, and none of them may be turned into a pass.

## 6. The harness gaps that hold 26 of the 37 `empty` cases

Recorded here because they are the largest single item in the triage and they are *not* this lane's
files — they are patch requests (§7 of `lanes/B.md`):

1. **Template substitution.** WPT's python server replaces `{{host}}`, `{{ports[http][0]}}`,
   `{{token}}`, `{{location[…]}}` and `{{GET[…]}}` in any resource served with `?pipe=sub`, and in
   files whose name contains `.sub.`. `ConformanceServer` replaces nothing, so:
   - `.sub.html` pages "work" only when the tokens sit in strings (and then feed garbage URLs — that
     is the two `Invalid URI`/`Invalid URL` cases above);
   - `.sub.js` and `?pipe=sub` scripts die at parse time (that is the 24 `invalid property name`
     cases).
   One middleware pass in `ConformanceServer`, keyed on `.sub.` in the path or `pipe=sub` in the
   query, covers all 26.
2. **Python handlers.** 16 of the 18 `cors/*` pages fetch `cors/resources/{cors-makeheader,
   cors-cookie,preflight,status,304}.py`, and `fetch/http-cache/basic-auth-cache-test.html` needs
   `securedimage.py` (with `user:pass@`). Today only `dom/nodes/encoding.py` is emulated, inline in
   the server. These five handlers are small and table-driven (they echo query parameters and set
   CORS headers); emulating them behind a `resources/*.py` route is the second half of the `cors/`
   cluster. Note that `cors/` also needs `www1.`/`www2.` host-only-different origins, which the
   loopback-only server cannot serve without a host-mapping decision — that is the one part I would
   not guess at.

## 7. The `legacy-mb-*-encode-form` family (the "584"): measured; an ignored form target kept it from running

The 584 in `rulings-batch-1.md` is **46 paths × their expanded chunk cases**, not 584 subtests: each
page expands into `?1-1000`, `?1001-2000`, … chunks of 1000 subtests, and the whole family is
thousands of subtests. Two structural facts came out of measuring it, and both change what a
"delta" would even mean:

1. **The family is not in `B.terms`.** `B.terms` is the dependency-suite cluster
   (`^fetch/ ^cors/ ^url/ ^cookies/ ^FileAPI/ ^mimesniff/ ^uievents/`); `encoding/**` is not in it,
   so a cluster run with `@B.terms` cannot measure these pages at all. They need their own filter.
2. **The pages did not complete because the form's target was ignored, not because of the page
   budget.** *(Corrected; this item first blamed the time budget.)* A 5-page sample (one per
   encoding: euc-jp, iso-2022-jp, shift_jis, euc-kr, big5) gave 22 observed chunk-cases, all failing
   with `harness status 2` and subtests at `status 3` (did not run). The shared script
   `encoding/resources/encode-form-common.js` sets `form.target` to an iframe's name, submits, and
   creates its assertions from that iframe's `load` event. Two gaps kept the event from firing:
   `HTMLFormElement` had no `target`/`action`/`method`/`acceptCharset` IDL attributes, so what the
   script set never reached the content attributes, and `form.submit()` ignored `target` and
   navigated the top-level page. Each page then waited out the harness's own 60 s timeout, and a
   larger page budget could not have changed that.

   With the target honoured, the `?1-1000` chunk of each page finishes with `harness status 0`:

   | Page | Before | After |
   |---|---|---|
   | `eucjp-encode-form.html` | 1000 did not run | 991 pass, 9 fail |
   | `iso2022jp-encode-form.html` | 1000 did not run | 0 pass, 1000 fail |
   | `sjis-encode-form.html` | 1000 did not run | 978 pass, 22 fail |
   | `euckr-encode-form.html` | 1000 did not run | 1000 pass |
   | `big5-encode-form.html` | 1000 did not run | 994 pass, 6 fail |

   Only these five chunks were run; the other chunks of the family are not measured here.
3. **What the remaining failures are.** iso-2022-jp is submitted as UTF-8, because
   `FormEncoding.IsAsciiCompatible` excludes it (selection). All 37 euc-jp, shift_jis and big5 failures
   choose a different one of two duplicate index pointers, e.g. euc-jp U+221A expected `%A2%E5`, got
   `%AD%F5` (encoder). In the unmeasured chunks, each subtest's expected/got shows which part is
   responsible:
   - got = the UTF-8 percent-escapes of the character → **selection** (the form submitted as UTF-8);
   - got = `%26%23…%3B` where the character *is* encodable → **encoder** (Lane C);
   - got = the right bytes but the wrong delimiter/`+`/case → **serialisation** (this lane);
   - got = an assertion about `form.action`/`HTMLAnchorElement.search` → **Lane A's URLUtils**, not
     this mechanism at all.

## 8. Measurement, and where it lives

Reports under `Lite.Conformance/artifacts/lanes/html5/` (gitignored, regenerable):

| Report | What it is |
|---|---|
| `triage-run.json` | the 47 non-pass paths re-run alone: 0 pass, 37 `empty`, 10 `timeout` — the buckets reproduce |
| `mouse-after2.json` | the 7 mouse cases after the pointer-event fix: 4 pass, 2 wheel timeouts, 1 hit-target failure |
| `gate-promote.json` | the banked list after promotion: **20/20 held, 0 regressed, 0 missing** |
| `wheel-after.json`, `mouse-after3.json` | the wheel pair and the whole mouse set after the wheel op: 6 pass, 1 hit-target failure |
| `gate-22.json`, `gate-24.json`, `gate-26.json` | the banked list after each promotion: **22/22**, **24/24**, **26/26 held, 0 regressed, 0 missing** |
| `fetchsurface-before-request.json`, `fetchsurface-after-request.json` | the four Fetch-surface cases before and after `Request`: 2 pass → 4 pass |
| `cors-slice-after.json` | the 39-case cors slice after the fail-fast fix: 1 pass, 36 fail, 1 empty, 1 unsupported |
| `template-after.json` | the 26 template-blocked paths re-run after the pass: 23 `empty` → honest `fail`, 3 still empty, each named |
| `encform-sample.json` | the encoder-family sample (incomplete by design — see §7) |

Units: `--filter FormEncodingTests` 17/17, `FormDataEntryListTests` 4/4, `TestDriverSequenceTests`
4/4, `FetchSurfaceTests` 11/11, `NetworkFailureTests` 3/3, `TestDriver` 7/7, `Hover` 4/4, `Click` 5/5, `Focus` 5/5, `Event` 38/38, `Scroll` 18/18, `Form` 120/120.
