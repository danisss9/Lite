# HTML 5.0 lane program

Home of the three-lane parallel work on `html5ProfileReady`. The plan that defines the lanes,
the custody table, the truth rules and the waves is
[html5-three-lane-plan.md](../html5-three-lane-plan.md); this directory is the operational
record — what each lane owns, what it is doing now, and the decisions it has taken.

| Lane | Mission | Branch | Owner of |
| --- | --- | --- | --- |
| A — spine | parser, DOM authority, scripting, document metadata | `html5-a-spine` | `Lite/Parser.cs`, the vendored fork, `Lite/Scripting/{JsEngine,*}` and the DOM bindings |
| B — environment | browsing contexts, navigation, forms, editing, dependency suites | `html5-b-environment` | `Lite/BrowserWindow.cs`, `Interaction/`, `Network/`, the window/history/fetch bindings |
| C — paint & media | layout/paint, embedded content, media, encoding decoders, obsolete | `html5-c-paint` | `Lite/Layout/`, `Drawer*`, `Parser.Cascade*`, `Rendering/`, `Media/`, `Encoding*` |

Custody is exclusive: the exact file lists are in the plan's §3.1. Files not listed there are
shared and travel as patch requests (§4.1).

## Relationship to the batch plan

`docs/html5-batch-plan.md` (16 December, on `vibe/html5-hb1-encoding`, not yet merged) defines
the merge windows HB0–HB9 and the protocol each lane follows. It is the batch sequence; this
document is the standing three-lane cut that runs those batches in parallel. Read both: the
batch plan says *what closes when*, this says *who owns which files while it does*.

| Batch | Lane that runs it | Note |
| --- | --- | --- |
| HB0 re-bank and split | integrator (all three contribute) | the router below is its split step |
| HB1 decoder floor and dead cases | C | **the decoders are already landed on `main`** (`Lite/Encoding/WhatwgLegacyDecoders.cs` + `Tables/`, 10 December) — see the measurement note |
| HB2 DOM authority residue | A | |
| HB3 parser, scripting, dynamic markup | A | K1 default-ON |
| HB4 semantics and forms (4 waves) | B (forms, validation), C (embedded content, tabular) | wave 1 embedded → C, wave 2 forms → B |
| HB5 browsing contexts, navigation | B | K3 |
| HB6 editing, selection, dnd | B (transferable to C, plan §3.3) | needs testdriver |
| HB7 rendering and obsolete | C | waits for the CSS rendering batch |
| HB8 dependency floor | B | `vibe/html5-hb1-encoding` already carries URL/URLSearchParams work to review |
| HB9 evidence closure | integrator | `scripts/gen_html5_obligation_status.py` is the only writer of statuses |

Where the two disagree, the batch plan wins on *order* and this document wins on *custody*.

## Wave 0 measurement status (17 December)

Measured today on this checkout (`main` + the in-flight XHR work, Windows x64):

| Gate | Result |
| --- | --- |
| `html5-tokenizer` | 7,052/7,053 decided (+1 pinned runner-excluded U+FFFF sentinel) — unchanged |
| `html5-parse` | 1,891/1,891 decided (+0 runner-excluded scripted cases) — unchanged |
| units | 1,148/1,148 in the 16 December artifact, but that run did not finalise; a full run today **stalls after `Es2020Tests`** and never reaches the remaining fixtures. Isolated tests pass, so this is an ordering/state hang — a P1 under the triage rules |
| full queue | **not run** — 7,743 cases, hours on one machine; the ledger below still comes from the 19 November bank |
| `--suite profile` | **does not finish**: killed after 20+ minutes over the 124 MB `html5-results.json`, and it also stalls (>120 s, no output) with an 88-test evidence file, so the report size is not the cause. The blocker ledger is blocked on this — diagnose before HB9 relies on the flag |

Spot checks that correct the stale bank, and the reason the re-bank is not optional:

- the legacy multibyte decoders **landed on 10 December**, so `encoding/legacy-mb-*` is not the
  921-case wall the 19 November run shows: `big5-decode.html` passes 3,000/3,000 subtests in
  three variants, `big5-decode-errors.html` 8/8.
- `html/rendering/non-replaced-elements/form-controls/select-fixedpos-crash.html` and
  `html/rendering/widgets/the-select-element/select-as-listbox-default-styles.tentative.html`
  now pass; `editing/crashtests/caret-display-list-002.html` is a `test-wait` timeout, not the
  stack-overflow the bank records. Three of the four banked crashes are gone.
- the `fetch/content-length/content-length.html` "crash" is a 500 response, i.e. harness.

`artifacts/lanes/html5/triage.md` groups the 845 non-fail cases of the bank into 333 manual,
238 engine, 149 timeout, 101 harness, 12 print-excluded and 4 crashes — a first pass from the
runner's own detail text, to be replaced by the re-bank.

## Provisioning a lane worktree

A fresh worktree has none of the conformance inputs: `Lite.Conformance/vendor/**`,
`Lite.Conformance/artifacts/**` and `Lite.QuickJs/runtimes/**/*.dll` are all gitignored. Measuring
before provisioning does not fail, it lies -- without `artifacts/wpt-manifest.json` the runner
cannot read a case's kind, so every reftest executes as a testharness page and burns its whole
budget (Lane C measured four `encoding/eof-*.html` "timeouts" that are ~60 ms passes). `--suite
html5` now refuses to start in that state (`29488ecc`).

Cheapest route, from the parent checkout that is already provisioned:

```bash
# corpus and manifest, without re-fetching 621 MB per worktree
cmd //c "mklink /J <worktree>/Lite.Conformance/vendor/wpt C:/Repos/Lite/Lite.Conformance/vendor/wpt"
cp Lite.Conformance/artifacts/wpt-manifest.json{,.meta.json} <worktree>/Lite.Conformance/artifacts/
# native bridge: either gcc (msys64 mingw 16.2.0 is installed) or the local build
cp Lite.QuickJs/runtimes/win-x64/native/litequickjs.dll{,.build.json} <worktree>/Lite.QuickJs/runtimes/win-x64/native/
```

Or the honest full route: `scripts/fetch-tests.ps1` (`-IncludeCss21Official` for the CSS gates)
then `scripts/build-wpt-manifest.ps1 -Python /c/Python315/python.exe`.

The `.meta.json` matters: the manifest's provenance check fails without its companion, and the
failure reads as "could not find file ...meta.json" rather than as a missing input.

## Merged so far

| Merge | What landed | What it does **not** close |
| --- | --- | --- |
| `1bd3de97` lane C batch 1 | the Encoding Standard's 228-row label table, the `replacement` and `x-user-defined` encodings, the sniffer's dead UTF-16 branch, 11 tests | HB1: 814 entries stay red on one out-of-custody mechanism (WHATWG legacy encoder, `URLUtils.search` query encoding, `accept-charset` form-data encoding) per patch request P1 |
| `c666c921` lane B batch 1 | 45 entries reclassified off the applicable queue on clause citations (32 against the 2014 URL/Fetch/CORS/FileAPI snapshots, 13 by the `.tentative` rule, 193 reasons re-cited), `JsBlob` USVString conversion, 6 tests | HB8 engine work: the `url/` element cluster and 584 `accept-charset` entries wait on lane A (no URLUtils mixin on elements) and lane C (no WHATWG encoder) |
| `9dd18aa5` lane B forms | the §4.10.22.6 urlencoded serialiser over the selected encoding, §4.10.22.5 selection, §4.10.22.7 multipart name escaping and newline normalisation, and the `FormEncoding.LabelResolver` seam the legacy encoders plug into, 13 tests | the 584 `accept-charset` entries still need Lane C's encoder behind the seam, and legacy multipart bodies still travel as UTF-8 (`Parser.cs` writes the navigation body) |
| `c987284b` lane B forms (2nd) | §4.10.22.5's real selection algorithm — split on spaces only, drop non-ASCII-compatible candidates, best-fit over the submission, UTF-8 fallback — plus `_charset_`, file-name entries, and `new FormData(form)` reading the entry list instead of a serialised query, 21 tests | the 584 `accept-charset` entries still need the encoder behind `LabelResolver`; `[...formData]` needs iterable host objects in `QuickJsInterop` |
| `b1a1c0ea` lane C batch 2 | the Encoding Standard's legacy encoders on lane B's `LabelResolver` seam (Big5, EUC-KR, Shift_JIS, EUC-JP, ISO-2022-JP, `html` error mode), 13 tests; a media element renders none of its content and a poster sizes the box, embedded-content core 35/121 → 41/121, 7 tests | the `*-encoder*` pages still throw on `HTMLAnchorElement.search` (lane A), so the encoders flip zero WPT entries until URLUtils lands |
| `8bd7d4e4` integrator | the router now retires cases the reviewed manifest no longer calls `included`/`mixed`: 313 on the 19 November report, A 2,214→2,053, B 3,089→2,973, C 2,440→2,404, each retired path in `retired.txt` | — |

## Known harness gaps (integrator custody)

- ~~No WPT template substitution.~~ **Landed** (`24e205c7`), **extended** (`headers-path fix`):
  `WptTemplate` answers `{{host}}`, `{{ports[...]}}`, `{{domains[...]}}`, `{{location[...]}}` and
  `{{GET[...]}}`, leaves every other token exactly as written so a page needing pyscript/TLS/second
  origin still fails, and falls through for any file without a token. `cors/basic.htm` went from
  `empty` to 12 real subtests. The trade to expect in every lane's numbers: `empty` falls and `fail`
  rises, because a harness lie became an honest result.
  - **The `.headers` path used to bypass the pass.** 519 files in the corpus have a `.headers`
    sibling and that handler returned before the substitution, so 50 token-bearing files were served
    raw — including `common/get-host-info.sub.js`, the support file that builds every cross-origin
    URL in WPT. Lane B's evidence was exact: a raw `//www1.{{host}}:{{ports[http][0]}}` out of a
    run that was otherwise substituting. Both paths now share one `TryServeTemplateAsync`.
  - **The pass is byte-level, not text.** A page is served in its own encoding and the corpus holds
    shift_jis/big5/euc-kr bodies; a decode/re-encode round trip would replace their bytes with
    U+FFFD and a BOM would vanish. Tokens and answers are ASCII, so the scan splices ASCII into the
    original bytes.
  - **Deliberately unanswered:** `{{hosts[alt][]}}` and its siblings name a host this build cannot
    resolve, so they stay verbatim. Answering them with the page's own host would turn a cross-site
    test into a same-site one — a false PASS, which is worse than an honest failure.
  - **Known limit of the answer, not of the pass:** `{{ports[http][1]}}` answers the port that
    served the request, so a case that genuinely needs two origins has one here. A PASS on such a
    page is not evidence. Two listeners on one Kestrel would fix it exactly; that is the next
    harness item, not a batch change.
- **A `.py` handler no longer serves its source.** The static middleware answered a handler request
  with the Python file's text under a 200, so a test compared its response body against Python —
  visible once pages started running: `cors/preflight-cache.htm` reported
  `expected "1" but got "def main(request, response):…`. Every handler this harness does not
  emulate now 404s, so a case fails on a missing response instead of a wrong one. This is the
  largest remaining `cors/` blocker (patch request 6, lane B) and it is why substituting tokens was
  necessary but not sufficient there.

Measured on the affected families (`^cors/`, `^fetch/api/redirect/`, `^uievents/textInput/`, 39
cases, same manifest identity `3545ab86…`) with the two harness fixes reverted and restored:

| | before | after |
| --- | --- | --- |
| pass / fail / empty / timeout / unsupported | 1 / 35 / 2 / 0 / 1 | 1 / 35 / 1 / 1 / 1 |
| `fetch/api/redirect/redirect-back-to-original-origin.any.js` | `empty`, `Invalid URL: //www1.{{host}}:{{ports[http][0]}}` | runs: 2 subtests, failing on `host not known (www1.127.0.0.1:… )` |
| `cors/preflight-cache.htm` detail | `expected "1" but got "def main(request, response):…"` | `expected "1" but got ""` |
| `cors/script-304.html` (the family's one pass) | pass | **pass** |

Two movements, both stated rather than smoothed over:

- **`cors/status-async.htm` fail → timeout.** It used to report 17 of 24 subtests failing; it now
  hangs without reporting. That is a loss of information, and the cause is not the pass: the page
  now fetches a host that does not resolve, and the engine's XHR never completes, so the page dies
  on the harness budget. **Handed to lane B (`JsXmlHttpRequest`): a name-resolution or connect
  failure must fire `error` and reject the fetch promise.** Until it does, 27 subtests across
  `cors/` move from a verdict to `status 2`.
- **11 subtests on `cors/credentials-flag.htm` moved from *pass* to *timeout*.** Every one of them
  asserted "…should be disallowed": they passed because the cross-origin request never left the
  page. Those were false passes of exactly the kind this pass exists to expose, and they now fail
  for the same engine reason as above. The page's own consequence is worth writing down: a
  "disallowed" assertion cannot distinguish "the spec blocked it" from "the request never
  happened", so such a pass was never evidence.
- **The legacy-encoder pages need budget to be observable at all.** Nine prefixes in
  `Wpt/test-timeouts.txt` now carry the 900 s ceiling; under the default they end at harness status
  2 with every subtest "did not run", which reads as a timeout and credits nothing.
- **The machine-checked manual route has no input protocol.** `SelfTestOracle.Condition(path)`
  decides a `manual`-kind case by a check over the rendered frame; two of them state their action
  as "click in this box", so the oracle needs an optional action step dispatched through
  `TestDriverBridge` before the check (lane B, 18 Dec). Two cases — queued with the design rather
  than guessed at, because the same oracle decides every CSS approved render.
- **Checkpoints used to kill long runs silently.** Two lane runs stopped at exactly 500 and 100
  outcomes with no trace and no summary — the checkpoint boundary, which was the largest allocation
  in the run. `ExecutionEvidence.WriteCheckpoint` now drops the subtest arrays and logs its size.

## Known tool gaps

- **The WPT sparse checkout omits `media/` and `images/`** (`test-suites.lock.json`
  `suites[0].sparseCheckout`), so any reference graph reaching those directories 404s and the case
  fails falsely (lane C hit it on `object_border_*.xhtml`). Adding `images/` is nearly free;
  `media/` carries the bulk of WPT's media assets and would multiply every CI fetch. Either edit
  moves `suiteLockSha256` and therefore every evidence identity, so it belongs with the re-bank,
  not in a mid-batch commit.

- `scripts/propose-html5-applicability.py --apply` adds an entry but cannot rewrite an existing
  one, so a reclassification has no route through it. The sanctioned path is the review script
  precedent (`review-phase1b-post-target-cleanup.py`): idempotent, one writer per review, a clause
  citation per entry, path-based rules for classes like `.tentative`. Lane B built
  `review-hb8-dependency-floor.py` that way; reuse it rather than writing a second writer.

Verified before merging, on a separate provisioning of the lane commit: 29/29 `--filter Encoding`
and `eucjp-decode-cseucpkdfmtjapanese` chunk 1 at 1,000/1,000 subtests.

## Two identity pins to settle

1. **The native stamp is machine-specific.** `litequickjs.dll` is gitignored and only its
   `*.build.json` stamp is tracked, and a local gcc build is not byte-reproducible: this checkout
   has produced `922A24E6` (committed), `8AF6F1A8` and `7BB1D2BF` across three builds. Since
   `nativeBuildSha256` is part of `ExecutionIdentity`, *"one identity" across machines is not
   currently achievable*. Choose: commit the win-x64 DLL, make the build reproducible, or hash the
   source+compiler instead of the artifact.
2. **`--suite profile` does not finish** (see the table above), so `html5Blockers` cannot be
   recounted and no family can be flipped. This blocks HB9 before any engine work does.

## Working in this repo

- **`git stash` is repository-wide, not worktree-wide.** Every lane shares one stash stack, so a
  bare `git stash pop` in any worktree takes the most recent entry regardless of who made it. Lane
  A popped another lane's parked WIP this way (recovered intact). Rule: read `git stash list`
  first, pop by explicit index, and prefer parking work as a commit on a `wip/` branch — that is
  what `wip/xhr-mime` is.
- **A sampled canary cannot gate a family whose whole surface is one file.** Changing
  `x-user-defined` in the encoding label table is noticed by exactly one case,
  `dom/nodes/Document-characterSet-normalization-2.html`, and a 153-path sample missed it while
  drawing its sibling. `PINNED_CANARY` in `scripts/split-html5-lanes.py` exists for those
  families; add to it with a regression that proves why.

## The queue

`scripts/split-html5-lanes.py` routes the reviewed queue into the three lanes from the newest
full `--suite html5` report and writes, under `Lite.Conformance/artifacts/lanes/html5/`
(untracked, regenerated on demand):

| File | Use |
| --- | --- |
| `A.terms`, `B.terms`, `C.terms` | the lane's filter: `--filter "@Lite.Conformance/artifacts/lanes/html5/A.terms"` |
| `*.txt` | the lane's non-passing paths, one per line |
| `*.tsv` | the same cases with outcome and the runner's detail |
| `*-pass.txt` | the lane's banked passing paths — its own `--baseline` list, so a change cannot regress a neighbour |
| `*-blockers.md` | the profile requirements the lane must close, with status and whether a test is mapped |
| `canary.txt` | the fixed stratified sample every lane re-runs for zero losses |
| `summary.md` | counts per lane and outcome, and the joint families that need a co-signed flip |

The router is a partition, not a suggestion: a path that matches no route is reported as
unrouted and the script exits non-zero, because an unrouted case is a decision nobody has made.
Route prefixes live in the script (one table, reviewed like code), so a new WPT directory is
routed by editing the table — never by widening a lane's filter until something matches.

## Filter grammar

`--filter` accepts, since 17 December:

- `^prefix` — start-anchored. Required for lanes: `dom/` as a substring also matches
  `html/editing/dnd/dom/draggable.html`.
- `@file` — one term per line, `#` comments, blank lines skipped. This is how a lane passes its
  whole directory set without a command line the shell has to quote.
- a plain term — still a substring, so the CI smoke filter and the memory-bounded baseline
  phases behave exactly as before.
- `|` separates terms; the forms mix (`^dom/nodes/|lite/`).

`FilterTermTests.LaneFilters_PartitionTheReviewedQueue` asserts against the tracked manifest
that no included path belongs to two lanes and none belongs to none.

## Lane documents

- [lanes/A.md](lanes/A.md) — spine queue order, ruling log, custody notes
- [lanes/B.md](lanes/B.md) — environment queue order, ruling log, custody notes
- [lanes/C.md](lanes/C.md) — paint and media queue order, ruling log, custody notes
- `rulings-batch-<n>.md` — one file per batch: the family, the clause, the judgement per case,
  the evidence identity, the flips and the co-signs.

## Batch loop

The nine steps are §6 of the plan. The short form: select a capability, reproduce it, rule on
every case before touching code, fix or reclassify with a citation, pin `Lite.Tests`, verify
with `--baseline` plus units and the canary, flip manifests and requirements under the
whole-family rule with a co-sign, commit `fix(html5)` + `docs(html5)`, hand to the integrator.

No batch closes on a filtered run, on `--baseline` alone, or without the canary.
