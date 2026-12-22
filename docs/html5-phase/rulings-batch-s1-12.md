# S1 batch 12 rulings — navigation byte body + K1 flag-on re-measurement

Agent **S1 (Parser & fork)**, deriving from lane A. Branch `vibe/you-are-s1-parser-fork`, base HEAD
**`290630a5`** (identical to the parent checkout `C:/Repos/Lite` HEAD). Worktree provisioned per
`docs/html5-phase/README.md`: `vendor/wpt` at lock revision `4fea7806…`, `vendor/html5lib-tests`,
`vendor/test262`, `vendor/acid` junctioned from the parent checkout, `artifacts/wpt-manifest.json`
+ `.meta.json` copied (manifest identity `3545ab86…`), `litequickjs.dll` sha256 `7BB1D2BF…`
matching the committed `litequickjs.dll.build.json` stamp. All runs below are on this identity,
`net10.0` (the only installed runtime ≥ net9.0 target; net6/8/10 runtimes present).

Written **before** any code change, per truth rule §4.6 (ruling before fix). After-measurements
are appended under §5 once the fix lands.

## 1. Batch S1-1 — navigation byte body

### 1.1 The clause

REC §4.10.22.5 (submission-encoding selection), §4.10.22.6 (urlencoded serialiser), §4.10.22.7
(multipart serialiser): the bytes that reach the wire are the bytes of the *selected* submission
encoding. A request that already carries pre-encoded bytes must send them verbatim; UTF-8
encoding is correct only for the string case.

### 1.2 Case A — `Parser.TraversePage` hard-codes UTF-8 — **engine**, S1 custody

Observed at `Lite/Parser.cs:900-906`: any non-null `request.Body` is sent as
`Encoding.UTF8.GetBytes(request.Body)`. `NavigationRequest` (`Lite/Network/NavigationRequest.cs`)
currently carries only `string? Body`, so a byte-producing writer (S5's multipart writer over a
legacy encoding behind `FormEncoding.LabelResolver`) has no lossless channel to the wire — the
README merge table records exactly this residue ("legacy multipart bodies still travel as UTF-8
(`Parser.cs` writes the navigation body)"), and `lanes/A.md` standing order #1 queues it here.

**Ruling: `engine`.** Fix shape: the request gains a byte-body slot; `TraversePage` sends those
bytes verbatim when present and falls back to UTF-8 only for the string case. Custody question on
the record file itself is §4 below.

### 1.3 Case B — `encoding/*-encoder*` pages — **engine**, but NOT in `Parser.cs` (routing correction)

Before-measurement on this HEAD (`Lite.Conformance/artifacts/s1-encoders-before.json`, filter
`^encoding/big5-encoder.html|^encoding/iso-2022-jp-encoder.html|^encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html|^encoding/legacy-mb-schinese/gbk/gbk-encoder.html`):

| path | subtests pass/total | signature |
|---|---|---|
| `encoding/big5-encoder.html` | 1/13 | expected `X%A3%E1X` (Euro), got `X%E2%82%ACX` |
| `encoding/iso-2022-jp-encoder.html` | 1/12 | expected `%1B(J\~s…`, got UTF-8 percent-encoding |
| `encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html` | 1/254 | expected `%A2%E3`, got `%E2%82%AC` |
| `encoding/legacy-mb-schinese/gbk/gbk-encoder.html` | 1/49 | expected `%80`, got `%E2%82%AC` |
| **total** | **4/328, 0/4 pages** | matches the HB2 §8 measurement exactly |

**Mechanism (direct code reading, confirmed by the failure signatures):** these pages assert
`a.search` after setting `a.href` — no form submission, no POST, no navigation body. The path is
`JsElement.HyperlinkUrl()` → `new JsUrl(href, base)` → `System.Uri.TryCreate` → .NET percent-encodes
non-ASCII query characters as **UTF-8**. The document's charset (`Current.Charset`, set by
`EncodingSniffer` from `<meta charset=gbk>`) is never consulted on this path. This is HTML §2.5.1
*encoding-parsing a URL* (the query is percent-encoded with the document's character encoding).

**Ruling: `engine` — owner S6 (`JsUrl.cs`) + S2 (the `JsElement.cs` hyperlink mixin) + S8 (the
encoders behind `FormEncoding.LabelResolver`), NOT S1.** The HB2 §8 hypothesis ("becomes testable
in my `Parser.cs` change") is corrected by this measurement: the defect class is the same
(string → UTF-8 on the wire, encoder tables bypassed) but the downstream component is the URL
query serializer, not the navigation-body writer. S1's `Parser.cs` change cannot flip these 324
subtests; an after-measurement under §5 proves the non-movement. Note for the integrator: S6 is
currently editing `JsUrl.cs` in its own first batch (url/ element cluster), so the correction
lands while that file is open.

### 1.4 Case C — form `accept-charset` submissions — **engine**, joint S1+S5+S8

The ~584 `accept-charset` entries (README merge table) need three pieces: S8's legacy encoders
behind `FormEncoding.LabelResolver` (landed `b1a1c0ea`), S5's byte-producing urlencoded/multipart
writers (in flight in `forms-per-state-depth`), and S1's `Parser.cs` byte-body send (this batch,
Case A). Each piece is ruled `engine` in its owner's custody; no reclassification.

## 2. Batch S1-2 — the K1 flag-on seven, re-measured on this HEAD

Flag state on `290630a5`: `ParseState.LiveParserScripts` **defaults ON**
(`Lite/Parser.cs:791`, disabled only by `LITE_LIVE_SCRIPTS=0`); `ParseChildPage`'s `liveScripts`
parameter also defaults `true` (`Lite/Parser.cs:1320`). So the flag-on configuration is the
default configuration and the full suite measures it directly.

**Full unit suite, flag ON, this HEAD: 1,292 passed / 5 failed** (`/tmp/s1-units-full.log`). All
5 failures are fresh-worktree provisioning gaps, not engine behavior:

| failing test | cause |
|---|---|
| `Es2020Tests.AsyncTests_RejectDuplicateAndLateCompletionFailures` | `vendor/test262/harness/assert.js` missing |
| `Es2020Tests.HostAdapter_InstallsNestedRealmsAndDetachesBuffers` | same |
| `Es2020Tests.NegativeTests_RequireExactPhaseAndErrorType` | same |
| `Es2020Tests.Worker_RecoversAfterHardTimeout` | same |
| `Es2020Tests.ProfileReadiness_KeepsOtherStandardsOutOfEs2020Blockers` + the `css21.acid2` / `es2020.*` / `test262:` evidence lines | `vendor/test262` + `vendor/acid` checkouts missing |

After junctioning `vendor/test262` and `vendor/acid` from the parent checkout, `Es2020Tests`
re-runs green filtered; the full re-run is recorded under §5. (The known post-`Es2020Tests` stall
did **not** reproduce on this run — the suite ran to completion; recorded as an observation for
the P1 ledger, not a claim that the P1 is fixed.)

**Per-item rulings for the 19 November list** (conformance-plan "Flip status (corrected 19
November 2026)") — each judged against this HEAD, flag ON:

| 19 Nov item | Ruling on `290630a5` | Evidence |
|---|---|---|
| 2 head-write `document.body` mid-callback reads | **no longer failing** (stale bank) | `DocumentWriteTests` 14/14 filtered incl. `TopLevelWrite_InHeadScript_InsertsAtTheScriptPosition`; full run green |
| 1 details notification-queue separation | **no longer failing** | `DomTests.Details_ParsedDocumentsKeepSeparateNotificationQueues` + 4 sibling details tests pass filtered; full run green |
| 1 order-dependent fragment-script case (leaked static state) | **no longer failing** | full run green (the order-dependent shape only shows in a full run; none failed) |
| 1 `parent.frames[name]` named-access shape | **no longer failing** | `IframeTests.ScriptInsertedIframe_ExposesWindowNameAndNamedParentFrame` passes filtered (22/22) and in the full run |
| 2 media event-order tests | **no longer failing** | `MediaTests` 7/7 filtered incl. `Media_PlayFiresEventsInOrderThroughEnded`; full run green |

**Ruling: the 19 Nov flip queue is stale** (program blocker 4 — re-measure before sequencing).
No code change is taken for batch S1-2; the flag-on baseline is re-established by measurement.
The K1 flip itself (default change, profile statuses) is an integration act, not taken here.

Incidentally observed, **not S1 custody, not touched**: `DomTests.OffsetLeft_MeasuresAgainstTheOffsetParentPaddingEdge`
failed in a *filtered* run (expected `50,0,d`, got `27.490234375,0,d` — font-metric-dependent
geometry) but passed in the full run. Layout geometry is S7's custody; recorded here so the
integrator can route the flake.

## 3. Verification plan (per batch protocol §6 step 6)

After the Case A fix lands: focused `Lite.Tests` pins (new file, both-ways fixture), full units,
`html5-parse` gate (must stay 1,891/1,891), `html5-tokenizer` gate (must stay 7,052/7,053),
lane cluster rerun with `--baseline` against `artifacts/lanes/html5/A-pass.txt`, canary
(`artifacts/lanes/html5/canary.txt`) with zero losses, and the §1.3 encoder after-measurement
proving the routing correction.

## 4. Custody decision record (NavigationRequest.cs)

`Lite/Network/NavigationRequest.cs` sits in `Lite/Network/**` (S6 custody per the eight-agent
plan's custody table), but the same plan's first-batch table assigns S1 "Navigation byte body
(`NavigationRequest` bytes in `Parser.cs`)", and the tasking reads "send `NavigationRequest`'s
bytes **when the request carries them**" — which presupposes a bytes slot no agent had added yet
(verified at batch start: S6's and S5's worktrees both still carry the string-only record, and
S6 has no in-flight edit to the file).

**Decision: option (a) — S1 adds the slot additively inside this batch.** Rationale: the
specific first-batch assignment governs over the general custody table for this work item; the
change is five lines, additive (`byte[]? BodyBytes = null`), source- and behavior-identical for
every existing caller; the integration merge order is S1-first, so S6 rebases onto this change
rather than conflicting with it; and S5's byte-producing multipart writer (the pairing this
batch exists for) is blocked until the slot exists. The touch is documented in the file's own
remark, in this sheet, in the commit message, and flagged for S6 review at integration. If the
integrator rules otherwise, the revert is the five-line record change plus the `Parser.cs`
hunk, and the unit tests pin the intended contract either way.

## 5. Measurement log

| run | identity | result |
|---|---|---|
| encoder before (`s1-encoders-before.json`) | `290630a5`, manifest `3545ab86…` | 0/4 pages, 4/328 subtests (§1.3) |
| units full, flag ON, pre-junction | `290630a5` net10.0 | 1,292 passed / 5 failed, all provisioning (§2) |
| units full, flag ON, post-junction, pre-fix | `290630a5` net10.0 | **1,297 passed / 0 failed** — the flag-on baseline; none of the 19 Nov seven reproduce |
| new pins `NavigationByteBodyTests` (5) | post-fix | **5/5 pass** |
| both-ways proof: committed (pre-fix) `Parser.cs` sender + slot + tests | `290630a5` Parser.cs, slot kept | **3 fail / 2 pass, exactly as ruled**: byte fixtures get `` (sender ignores the slot) or the string bytes `69676E6F7265642D737472696E67`; the string-fallback and GET preservation pins still pass |
| encoder after (routing proof, `s1-encoders-after.json`) | post-fix | **identical to before: 0/4 pages, 4/328 subtests, same signatures** — the `Parser.cs` change does not move the `*-encoder*` pages, proving the §1.3 routing correction empirically |
| `html5-parse` gate | post-fix | **1,891/1,891 decided (+0 runner-excluded)** — unchanged |
| `html5-tokenizer` gate | post-fix | **7,052/7,053 decided (+1 pinned runner-excluded U+FFFF sentinel)** — unchanged |
| canary (199 paths, `s1-canary.json`) | post-fix | **155/155 in-scope pass; baseline 155/155 held, 0 regressed, 0 missing** |
| affected-surface baseline (26 form/encoding/charset paths from `A-pass.txt`, `s1-affected.json`) | post-fix | **21/21 in-scope held, 0 regressed, 0 missing** |
| units full, flag ON, post-fix | post-fix | **1,302 passed / 0 failed** (1,297 baseline + 5 new pins) |
| lane cluster `--filter @A.terms --baseline A-pass.txt` (`s1-run.json`) | post-fix | **incomplete run** (`completed: false`, 400 of ~2,053 cases; stopped at `dom/ranges` after a worker recycle — the same harness stability stop HB2 recorded, not a finding about this change). Of the 154 banked `A-pass.txt` paths it covered: **154 held, 0 regressed**. Outcome mix of the 400: 186 pass / 155 fail / 40 empty / 19 timeout — the non-pass share is the pre-existing lane queue (incl. the 41 `non-cancelable-when-passive` cases ruled `harness` in HB2), not regressions |
