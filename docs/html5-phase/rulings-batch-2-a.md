# Rulings — batch HB2 (DOM authority residue)

Lane A (spine). Target: the [W3C HTML 5.0 REC of 28 October
2014](https://www.w3.org/TR/2014/REC-html5-20141028/), read with the 2014 dependency snapshot for
`dom/*` (DOM4) and `html/dom` (§2.5, §3.2, §4.2, §4.9, §10).

Measurement base: `cafd5011` (lane docs + anchored lane filters), Windows x64, single identity.
Queue: every `html5-applicability.json` entry classified `included`/`mixed` under
`^dom/|^html/dom/` — **666 entries expanding to 672 cases** (the 6 extra are `.window.js` →
`.window.html` variants; 2 of the 666 have no manifest entry at all, see §5).

Evidence identity of the gate run (`A-gate.json`): source revision
`ce90cb5783792f9f1bcc3e4e0e389dead8bcb4a0`, source sha256 `5ca448786ef74bc3…`, `completed: true`.
Before-run identity: `cafd5011`, `completed: true`.

Before/after and the no-regression proof are in §6. Nothing here is inherited from the 19
November bank: that bank predates Phase 0 and several of its recorded `dom/nodes` failures already
pass, so every number below was measured for this batch.

## 0. Provisioning note (a number is only as good as the corpus behind it)

`Lite.Conformance/vendor/**` and `Lite.Conformance/artifacts/**` are gitignored, so a fresh
worktree measures an empty corpus. This lane provisioned by **junction to the parent checkout's
revision-pinned trees** rather than `scripts/fetch-tests.ps1`:

- `vendor/wpt` → parent checkout, verified `git rev-parse HEAD` == `4fea7806db1bfd92a8b7c9c63263f98beeffd6be`
  == `test-suites.lock.json`'s pin;
- `artifacts/wpt-manifest.json` + `wpt-manifest.json.meta.json` copied (revision `4fea7806`, same lock);
- `Lite.QuickJs/runtimes/win-x64/native/litequickjs.dll` matching this commit's committed
  `litequickjs.dll.build.json` record (`922A24E6…`), taken from a worktree at the same base.

Kinds are therefore resolved, which is the thing that matters: the 666 cluster entries split
**562 testharness / 85 reftest / 16 crashtest / 1 manual / 2 no-manifest-entry**. A run without
the manifest would have executed those 85 reftests as testharness pages and burned their budgets,
manufacturing timeouts.

## 1. Judged `target` and fixed in this batch — §4.2 element interface table

| Case | Assertion | Clause | Verdict |
| --- | --- | --- | --- |
| `dom/nodes/Node-cloneNode.html` `createElement(span)` | `span instanceof HTMLSpanElement`; `HTMLSpanElement in window` | §4.2 table; §4.6.25 defines `span` | `target` → fixed |
| `…` `createElement(unknown)`, "Node with custom prototype" (`createElement("hi")`) | `instanceof HTMLUnknownElement` | §4.2: a name the REC does not define is `HTMLUnknownElement` | `target` → fixed |
| `…` `createElement(abbr/section/article/spacer/acronym/strike/tt/xmp/…)` | `instanceof HTMLElement` **and** not `HTMLUnknownElement` | §4.2 plain-interface rows + §10.2 obsolete features | `target` → fixed |
| fixtures referencing `CDATASection`, `ProcessingInstruction`, `HTMLMediaElement`, `HTMLUnknownElement` | constructor exists as a global | §4.2/§4.8.11 interfaces; DOM4 `CDATASection` | `target` → fixed |

The `spacer`/`unknown` pair is the discriminator that keeps this honest: §10.2 lists `spacer` as an
obsolete *feature*, i.e. still a defined element, so a projection that merely swapped the
`HTMLElement` fallback for `HTMLUnknownElement` would pass `unknown` and fail `spacer`. Both
directions are pinned.

**Not claimed:** namespace-driven interface selection. The projection carries the local name only,
so `createElementNS(svgNS, "span")` reports `HTMLSpanElement`, and MathML has no interface. MathML
local names are kept at the pre-existing `HTMLElement` answer so the fallback change does not
newly report foreign content as "unknown". See §4.

## 2. Judged `target` and fixed in this batch — §2.5.2 HTMLHyperlinkElementUtils

Lane B's dependency-floor batch (merged `c666c921`) reported `href`/`search` undefined on `a` and
`area`: no URLUtils mixin existed on elements at all. Implemented as a delegation layer over the
existing `JsUrl` parser (one mechanism, not a second parser).

| Assertion | Clause | Verdict |
| --- | --- | --- |
| `a.href` / `a.search` / `a.hash` / `a.origin` / `protocol` / `host` / `hostname` / `port` / `pathname` / `username` / `password` exist on `a`, `area` | §2.5.2 | `target` → fixed |
| getters reflect the attribute resolved against the document base URL | §2.5.2 | `target` → fixed |
| `href` is `""` when the attribute is absent, but an *empty* attribute resolves to the base URL | §2.5.2 | `target` → fixed |
| a component setter re-serialises the whole URL into `href`, so the change is visible through `getAttribute("href")` | §2.5.2 | `target` → fixed |
| setting `search` does not clear `hash` | §2.5.2 (one component changes) | `target` — pinned; a wrong engine would fail it |
| no hyperlink members on `div`/`img` | §2.5.2 applies to `a`, `area` | `target` → fixed |

## 3. Judged `harness` — not engine work, with the evidence

| Family | Cases | Verdict | Basis |
| --- | --- | --- | --- |
| `dom/events/non-cancelable-when-passive/*` | 41 (40 `empty`, 1 `fail`) | `harness` | every file loads `resources/testdriver.js` + `testdriver-actions.js` + `resources/touching.js` and drives synthesised touch/mouse gestures; the harness has no touch-source synthesis, so the page never completes and reports 0 subtests at ~10 s. Declared clause: pointer events §"cancelability" (a 2014-era touch-events dependency). |
| `dom/collections/HTMLCollection-live-mutations.window.html`, `dom/traversal/TreeWalker-nextNode-detached-currentNode.window.html` | 2 | `harness` | the `.html` variant is generated from `.window.js` by WPT tooling and is absent from the vendored tree; no manifest entry, so the runner has no case to execute. |

Across the whole 666-entry cluster, **62 paths reference `testdriver`**; the 41 above are the ones
where synthesis, not the DOM, is the blocker.

## 4. Judged `engine` — real bugs, ruled but parked out of this batch

Listed so the next batch starts from a decision instead of a re-measurement. None of these is
absorbed as passing.

| Family | Cases | Clause | Why parked |
| --- | --- | --- | --- |
| `dom/nodes/Node-cloneNode.html` `createAttribute`, `createAttributeNS` | 2 subtests | DOM4 §4.5 `Document.createAttribute(NS)` | `createAttribute` **is** declared public on `JsDocument` (`JsDocument.cs:523`) yet script sees `document.createAttribute` as `undefined`. The reflective member projection is not reaching it — a projection defect, not a missing method. `engine`. |
| `dom/nodes/Node-cloneNode.html` `createProcessingInstruction` | 1 subtest | DOM4 §4.5, §4.8 `ProcessingInstruction.data` | the PI reports `data === ""` while its clone carries `"data"`; the fork's `CreateProcessingInstruction` does set `Data` (`Document.cs:1180`), so the wrapper's `data` getter is reading the empty `LayoutNode` projection for a detached PI. `engine`. |
| `dom/ranges/Range-insertNode`, `Range-mutations-{insertBefore,insertData,deleteData,replaceChild,appendData,…}` | 10 `timeout` (600 s) + 11 `fail` | DOM4 §5.4–§5.5 "Range" mutation algorithms (the boundary-point adjustment matrix) | the whole live-range adjustment matrix is one implementation; the 10 timeouts are the same defect presenting as non-termination, not a harness gap. Family-sized, next batch. |
| `dom/nodes/Node-textContent.html` | 20 of 81 subtests | DOM4 §4.4 `textContent`: `[LegacyNullToEmptyString]` on set (null → `""`), `null` on get for `Document`/`DocumentType` | needs `textContent` to move from `string` to a null-aware member; touches ~6 internal readers in `JsElement`, so it is a small refactor rather than a patch. Judged `target`. |
| `dom/nodes/Node-normalize.html` | 4 of 4 subtests | DOM4 §4.4 `Node.normalize()` | text-node merging/emptying not implemented; whole-file defect. `target`. |
| `dom/nodes/*-svg.svg`, `Document-constructor-svg.svg` | ~13 `timeout` | §4.8.15/§10 SVG-in-HTML; DOM4 §4.5 construction | `.svg` documents do not finish loading in the harness; the MIME path is correct, so this reads as an engine parse/load stall. `engine`. |
| `dom/nodes/Node-nodeName-xhtml.xhtml`, `Node-isEqualNode-xhtml.xhtml` | 2 files | §3.2.1 XML documents preserve local-name case; DOM4 §4.5 | the `.xhtml` MIME is served correctly as `application/xhtml+xml` (verified in `Harness/ConformanceServer.cs:96`), so the case folding happens downstream of the content type. `engine`. |
| `dom/events/scrolling/*` | 19 | §"scrolling" / testdriver scroll | scroll completion needs a real scroll animation; `engine` vs `harness` not yet separated — recorded as undecided rather than guessed. |
| `html/dom/elements/*` | 72 of 136 | §2.5 reflection, §4.9 per-element reflection | individual missing reflected IDL attributes; needs per-family work. `target`. |
| `html/dom/documents/*` | 26 of 55 | §3.2 document metadata, DOM4 §4.5 | mixed; several are `document.contentType`/`createDocument` families. `target`. |
| `html/dom/{reflection-*,self-origin,*}` | 4 `fail` + 10 `timeout` | §2.5.7 reflection | `reflection-*.html` exceed the 30 s reviewed kill budget; a reflection subsystem gap. `target`. |

## 5. No later-spec assertion was absorbed

Checked explicitly, because `dom/*` and `html/dom` WPT files are current upstream tests:

- `HTMLUnknownElement` is in the 2014 REC (§4.2), not only in later HTML — so it is a target
  requirement here, not a post-target one.
- §10.2's obsolete set is the REC's own list; the names taken from it (`spacer`, `acronym`,
  `strike`, `tt`, `xmp`, `basefont`, `bgsound`, `blink`, `isindex`, `menuitem`, `multicol`,
  `nextid`, `nobr`, `noembed`, `noframes`, `rb`, `rtc`) are all 2014 features.
- Custom elements (`foo-bar` autonomous names → `HTMLElement`) are **not** in the 2014 REC. No
  custom-element branch was added; such names fall to `HTMLUnknownElement`, which is what the REC
  says, and any WPT case wanting the later behaviour stays `post-target`.

No `html5.*` profile status, `css21.*`/`es2020-*` requirement, CSS suite or expected-failure list
was touched. No expected-failure list was edited. `scripts/gen_html5_obligation_status.py` remains
the only writer of statuses, and it was not run (see §7 — `--suite profile` does not finish).

## 5b. Whole-family flips

**None claimed.** No `html5.*` family flips from this batch: the `dom/*`/`html/dom` families are
not green, and the program's rule is that a family flips only when every mapped test in it passes.
This batch reduces the residue; it does not close a family. Any flip needs a co-sign and a
`--suite profile` run, which is blocked (§7).

## 6. Before / after

### 6.1 Before — `cafd5011`, complete single-identity run

`--suite html5 --filter "^dom/|^html/dom/" --parallel 6 --report A-before.json`, 666 entries
expanded to 672 cases, `completed: true`, **307 passing**.

| cluster | pass | fail | empty | timeout | unsup | total |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `dom/nodes` | 129 | 102 | 1 | 19 | 0 | 251 |
| `dom/events` | 45 | 53 | 40 | 0 | 0 | 138 |
| `dom/ranges` | 15 | 11 | 0 | 10 | 0 | 36 |
| `dom/traversal` | 7 | 6 | 0 | 2 | 0 | 15 |
| `dom/collections` | 10 | 1 | 0 | 0 | 0 | 11 |
| `dom/lists` | 2 | 0 | 0 | 0 | 0 | 2 |
| `dom/*` singles | 3 | 4 | 0 | 0 | 0 | 7 |
| `html/dom/elements` | 63 | 72 | 0 | 0 | 1 | 136 |
| `html/dom/documents` | 29 | 26 | 0 | 0 | 0 | 55 |
| `html/dom/*` singles | 0 | 4 | 0 | 10 | 0 | 14 |
| `html/dom/partial-updates` | 4 | 2 | 0 | 0 | 0 | 6 |
| `html/dom/directionality` | 0 | 1 | 0 | 0 | 0 | 1 |
| **total** | **307** | **282** | **41** | **41** | **1** | **672** |

`A-pass.txt` (307 paths) is the no-regression list derived from this run.

### 6.2 After — the gate, and what it does and does not cover

Full-cluster after-runs would not complete on this machine today: `A-after.json` stopped at 500 of
672 cases (`completed: false`, exit 1, no summary) and `A-after2.json` at 100. No OOM or exception
text; workers were recycled and the parent died mid-queue. The 600 s `dom/ranges` timeouts appear
to be what destabilises it, which is itself consistent with the Range verdict in §4.

So the gate was made **decisive instead of exhaustive**: run exactly the 307 baseline paths
(`@A-pass.terms`, anchored `^path` terms) under `--baseline A-pass.txt`. That excludes the
non-baseline 600 s timeouts, so it completes:

```
html5: 304/305 reviewed tests passed
html5: baseline 304/305 in-scope passing paths held (1 regressed, 0 missing)   EXIT=1
completed: true
```

**The single regression is not this lane's, and that was proved rather than assumed.** It is
`dom/nodes/Document-characterSet-normalization-2.html` (3/339 subtests: the `x-user-defined` label
must normalise to `windows-1252`). `Lite/EncodingLabels.cs` is lane C's file, last changed by
`c76d9b10` on the base this lane rebased onto. Checking out the merged base `8bd7d4e4` **without**
this batch's commit and running that one path reproduces the identical failure: `0/1 reviewed tests
passed`, same three subtests. It arrived with the base move, not with `15fe7e70`.

So: **0 losses attributable to this batch**, 0 missing baseline paths. One base-move loss is
recorded here for lane C and is not absorbed as passing.

Coverage caveat, stated plainly: this gate proves *no regression on the paths that were already
passing*. It does not prove the whole residue, because the full-cluster run did not finish.

### 6.3 Verified gains are subtest-level, so no path flips

A path-level WPT pass requires *every* subtest to pass, so narrowing a file does not move the
cluster's pass count. That is why "0 newly passing paths" is the honest headline:

- `dom/nodes/Node-cloneNode.html`: **7 → 4 failing subtests of 135.** The subtests this batch
  targets now pass: `createElement(span)`, `createElement(unknown)`, and the "Node with custom
  prototype" `HTMLUnknownElement` pair. Remaining: `createElementNS` HTML interface identity,
  `createProcessingInstruction` data, `createAttribute`/`createAttributeNS` "not a function"
  (§4).

The mixin's effect is outside this cluster: `url/a-element*`, lane B's query encoding and lane C's
`*-encoder*` pages are where `href`/`search` move a path, and those belong to the batches that
routed them here.



## 7. Blocked / not verified in this batch

- **`--suite profile` does not finish on this checkout** (the lane program's own 17 December pin:
  killed after 20+ minutes, and it also stalls with an 88-test evidence file). No requirement
  ledger row could be advanced, and the batch cannot close on `--suite profile`.
- **The canary was not run**: `canary.txt` is produced by `scripts/split-html5-lanes.py` from the
  newest *full* `--suite html5` report, and this machine has no full re-bank. The batch therefore
  rests on a completed `--baseline` gate over the 307 baseline paths plus the units, which the lane
  program says is not sufficient on its own ("no batch closes on a filtered run, on `--baseline`
  alone, or without the canary"). Treat HB2 as **reduced, not closed**. The gate itself is green
  for this lane: 0 losses attributable to `15fe7e70`.
- **The full-cluster after-run would not complete** (500, then 100 of 672 cases, `completed:
  false`) — a harness stability problem on this machine, not a finding about the cluster. Worth
  triaging separately: it reproduced twice at `--parallel 4` and `6` with no exception text.
- **`html5-parse` / `html5-tokenizer`** were not re-run in this batch; no parser, fork or
  tokenizer file was touched (`Lite/Parser.cs` and `Lite.AngleSharp/native/src/**` are untouched
  by these commits), so the 1,891/1,891 and 7,052/7,053 gates are not implicated.
- **Units**: the full suite stalls after `Es2020Tests` (known P1, not this lane's). Verification
  was a `--filter` run over this batch's own fixtures: 12/12.

## 8. Post-merge measurement: did the mixin make the dependent work observable?

Asked by the integrator after the merge, because four mechanisms were queued behind the missing
mixin and nobody had confirmed the mixin actually unblocked them. Measured immediately after
`36629263`, on the merged head (`306ffc21`), same corpus.

**Yes — and it moved ~822 subtests.** Before/after is the same filter on two commits that differ by
this batch's mixin: pre-mixin `8bd7d4e4` vs merged head. (`A-encoders-before.json`,
`A-encoders-after.json`.)

### `url/a-element*` — the mechanism is now reached

| path | before (pass/total) | after (pass/total) | delta |
| --- | ---: | ---: | ---: |
| `url/a-element-origin.html` | 1/409 | 198/409 | **+197** |
| `url/a-element-origin-xhtml.xhtml` | 1/409 | 198/409 | **+197** |
| `url/a-element.html?exclude=(file\|javascript\|mailto)` | 1/889 | 189/889 | **+188** |
| `url/a-element-xhtml.xhtml?exclude=(file\|javascript\|mailto)` | 1/888 | 189/888 | **+188** |
| `url/a-element.html?include=file` | 1/138 | 24/138 | +23 |
| `url/a-element-xhtml.xhtml?include=file` | 1/137 | 24/137 | +23 |
| `url/a-element.html?include=javascript` | 1/14 | 4/14 | +3 |
| `url/a-element-xhtml.xhtml?include=javascript` | 1/13 | 4/13 | +3 |
| `url/a-element.html?include=mailto` | 1/15 | 1/15 | 0 |
| `url/a-element-xhtml.xhtml?include=mailto` | 1/14 | 1/14 | 0 |
| **family** | **10/2,926** | **832/2,926** | **+822** |

The shape of the failure changed, which is the actual proof: before, every subtest reported
`href` as undefined (`expected (string) "file:…" but got …`/absent); now they are real value
comparisons (`expected "file:///example.com/" but got ""`). The remaining ~2,100 are genuine
URL-parser gaps — scheme-relative resolution, `data:`/`mailto:`/`javascript:` serialisation
(`data://text/plain` for `data:text/plain`), and `file:` handling. **Verdict: `engine`** (the URL
parser behind `JsUrl`), not the mixin.

`mailto:` gains nothing — it is a non-special scheme whose serialisation the parser gets wrong
before and after, so the mixin is not what limits it.

### `encoding/*-encoder*` — the mixin was never the limiter

| path | after (pass/total) |
| --- | ---: |
| `encoding/big5-encoder.html` | 1/13 |
| `encoding/iso-2022-jp-encoder.html` | 1/12 |
| `encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html` | 1/254 |
| `encoding/legacy-mb-schinese/gbk/gbk-encoder.html` | 1/49 |
| **total** | **4/328** |

**They fail on bytes, not on reachability, and the pattern is one defect.** Every encoder returns
UTF-8 percent-encoded bytes where the REC's table says otherwise:

- `gbk` `Euro`: expected `%80`, got `%E2%82%AC` (percent-encoded UTF-8 for U+20AC).
- `gb18030` `Euro`: expected `%A2%E3`, got `%E2%82%AC`.
- `iso-2022-jp` `basics`: expected `%1B(J\~s%1B(B\%1B$B%_PP%1B(B`, got UTF-8.
- `big5` highest-pointer BMP: expected `X%26%2340614%3BX` (a numeric character reference), got
  `X%E9%BA%A6X` (UTF-8 for 麦).

So the encoders are being bypassed: the string reaches the wire as UTF-8. That is the same class as
the queued **`Parser.cs` navigation byte body** item — `Parser.cs` writes the body as UTF-8
regardless of the request's encoding. **Handing this to lane C as: your 328 subtest deficit is
probably not in your encoder tables at all, it is downstream of them, and it becomes testable in my
`Parser.cs` change.** I did not touch the encoders or `EncodingLabels` (lane C's).

### What this changes in my queue

The navigation byte body moves from "small, do it when convenient" to **the item that makes 324
lane C subtests observable**, so it goes ahead of `JsFile`/`DataTransfer` in my chain unless the
integrator says otherwise.
