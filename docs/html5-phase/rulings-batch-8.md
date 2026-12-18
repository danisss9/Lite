# HB8 rulings — the dependency floor, classification before code

Lane B (environment). Branch `vibe/dependency-floor-hb8-review`. Written 17 December 2026.

The batch's first step is review, not implementation: the dependency specifications (`fetch`,
`cors`, `url`, `cookies`, `FileAPI`, `mimesniff`, `uievents`) moved far past the snapshots HTML
5.0 pinned, so a case that binds a later feature is not a 2014 obligation — it is a `post-target`
entry, and reclassifying it is a ledger reduction while implementing the later behaviour is not.

## 1. Measurement

### 1.1 What was measured, and against what

The cluster is the seven roots' manifest entries: `^fetch/|^cors/|^url/|^cookies/|^FileAPI/|^mimesniff/|^uievents/`,
**769 entries**. Before this batch: 437 `included`, 327 `post-target`, 5 `profile-excluded`.
Only `included`/`mixed` entries execute, so the runnable queue was 437 paths expanding to the
case sets the harness enumerates (`.any.js` variants, `.sub.` markup substitution, `-manual.`
routing).

Environment (this worktree was not prepared for the batch):

- `Lite.Conformance/vendor/wpt` was absent. The pinned revision from
  `test-suites.lock.json` is `4fea7806db1bfd92a8b7c9c63263f98beeffd6be`; the cluster directories
  (`FileAPI cookies cors fetch mimesniff uievents url common resources`) were copied from the
  sibling worktree `b9-row1d`, which is checked out at exactly that revision. `vendor/*` is
  gitignored, so nothing about the corpus enters the diff.
- No MinGW-w64 gcc on this machine, so the QuickJS bridge must come from
  `-p:LiteQuickJsPrebuilt=true`. Only `b9-row1d`'s `litequickjs.dll` hashes to this branch's
  committed build record (`922A24E6…`); `vibe/html5-hb1-encoding`'s does not (`F93F1252…`), and
  the build refuses a mismatch by design.

### 1.2 Cluster counts, before → after

Manifest entries and executed cases, before this batch's classification pass (anchored prefix
filter; the 55 `html/` paths the substring `--filter` also matched are excluded, see §6):

| root | manifest entries | executed cases | pass | fail | empty | timeout |
| --- | --- | --- | --- | --- | --- | --- |
| `fetch/` | 526 | 225 | 2 | 208 | 11 | 4 |
| `uievents/` | 70 | 77 | 7 | 53 | 7 | 10 |
| `FileAPI/` | 67 | 67 | 0 | 53 | 5 | 9 |
| `url/` | 25 | 46 | 5 | 40 | 0 | 1 |
| `cookies/` | 70 | 33 | 1 | 30 | 1 | 1 |
| `cors/` | 27 | 24 | 1 | 4 | 19 | 0 |
| `mimesniff/` | 6 | 6 | 1 | 5 | 0 | 0 |
| **total** | **769** | **478** | **17** | **393** | **43** | **25** |

Read that table honestly: **3.2% of the dependency floor passes.** The floor is not a floor yet —
`fetch()` has no `Request`/`Response`/`Headers` constructor at all (`'Request' is not defined`,
208 `fetch/` failures), `FileReader` does not exist, `new File(…)` is an illegal constructor,
nineteen `cors/` pages report `empty` because the CORS harness cannot initialise, and the bulk of
`uievents/`' 10 timeouts are testdriver procedures the harness cannot drive. Nothing in the batch
below was chosen to move that number; the number is what the classification pass had to be made
against.

After the classification pass the runnable queue shrinks from 437 to 405 entries (32 entries moved
out of the 2014 gate). The no-regression gate for this lane is
`Lite.Conformance/artifacts/lanes/html5/B-pass.txt`: the 15 pre-change passing paths that survive
the reclassification. Two of the 17 pre-change passes are deliberately **not** banked
(`url/urlsearchparams-size.any.js`, `fetch/api/request/request-keepalive-quota.html`) because this
batch reclassified them out of the 2014 queue — the engine implements both, but a 2023 `size`
getter and a 2016 keepalive queue are extensions, not evidence for the pinned REC.

### 1.3 The gate run (after)

Same command, same build plus the `JsBlob` fix, `--baseline` against that list, identity
`completed: true` (revision `f17a3e43`, source `f759e22a`, engine `af6306b8`, harness `8ef3b0ac`,
suite inputs `c189bf3d`, native build `fcccda0f`):

```
html5: 15/498 reviewed tests passed; this is not a profile-readiness claim.
html5: baseline 15/15 in-scope passing paths held (0 regressed, 0 missing).
exit 0
```

498 outcomes less the 55 leaked `html/` paths = **443 in-cluster cases: 15 pass / 363 fail /
42 empty / 23 timeout**. Against the before run: 478 → 443 cases (−35, the 32 reclassified entries'
expanded cases), passes 17 → 15 (−2: the two reclassified passes), and **0 losses** on the banked
list — which is the batch's exit condition.

| root | before: cases / pass | after: cases / pass | delta |
| --- | --- | --- | --- |
| `fetch/` | 225 / 2 | 203 / 1 | −19 entries reclassified, −1 pass (keepalive quota) |
| `uievents/` | 77 / 7 | 77 / 7 | none (D3E is the pinned snapshot) |
| `FileAPI/` | 67 / 0 | 63 / 0 | −4 entries; one Blob subtest flips to pass (§4.1) |
| `url/` | 46 / 5 | 38 / 4 | −8 entries, −1 pass (`size`) |
| `cookies/` | 33 / 1 | 33 / 1 | none |
| `cors/` | 24 / 1 | 23 / 1 | −1 entry |
| `mimesniff/` | 6 / 1 | 6 / 1 | none |
| **total** | **478 / 17** | **443 / 15** | **−35 cases, −2 passes, 0 regressions** |


## 2. Classification rulings

Full ruling text is the lane doc's §2 (`docs/html5-phase/lanes/B.md`). The applied artifact is
`scripts/review-hb8-dependency-floor.py`, the only writer:

```
32 entries reclassified post-target
193 letter-keyed post-target reasons re-cited
405 applicable entries confirmed in place
manifest total unchanged: 12,575 entries
```

No entry was reclassified on a hunch. Each of the 32 was read in `vendor/wpt` first, and the
citation names both sides: the REC clause that references the dependency, and the feature that
postdates the pinned snapshot. Cases where a later member sits next to 2014-target assertions in
the same file were left `included` on purpose — reclassifying `fetch/api/basic/referrer.any.js`
or `cookies/name/name.html` wholesale would have deleted a real obligation to win a number.

The three findings worth carrying out of this pass:

1. **Two `fetch/api/request/destination` entries contradicted their own directory.** Four siblings
   were reclassified `post-target` on 2026-11-05 for `Request.destination`; two were re-included by
   a later inventory batch that recorded only that they failed (`service_worker_test` undefined,
   30/30 subtests). Same directory, same feature, opposite verdicts — the sort of drift a
   classification-first batch exists to remove.
2. **193 `post-target` verdicts had no citation at all.** The 2026-11-05 sweep wrote reasons keyed
   on the file-name initial letter. A verdict with an empty citation is indistinguishable from an
   unreviewed one at the next audit, so those directories now carry the dependency clause
   (`fetch/metadata` 70, `fetch/fetch-later` 36, `fetch/corb` 22, `fetch/orb` 13,
   `fetch/compression-dictionary` 11, `cookies/samesite` 20, `cookies/prefix` 11,
   `cookies/partitioned-cookies` 6, `cookies/schemeful-same-site` 4).
3. **`propose-html5-applicability.py --apply` cannot express a reclassification.** It appends only
   paths the manifest does not hold, so it can add a `post-target` batch but never move an existing
   `included` entry. The named tool for this work in the batch plan is therefore followed by
   precedent (`review-phase1b-post-target-cleanup.py`) rather than by call; the tooling gap is a
   patch request in the lane doc §7.

## 3. HB1 review — `vibe/html5-hb1-encoding`

**Verdict: sound in direction and in code; land it, with one open classification question and one
merge-order note.** Not merged here, by instruction.

What the branch does, read from the diff (`38 files, +3,236/−194`):

- Replaces the System.Uri-backed `JsUrl` with a WHATWG URL record (`Lite/Network/WhatwgUrl`) and
  its own parser/serializer. The comment on the class says why, and the measurement backs it:
  System.Uri disagrees with the URL Standard exactly where the `url/` corpus looks.
- Maps an unparseable input to a real `TypeError` through `JsErrors.Native("TypeError", …)` —
  `url/failure.html` asserts `instanceof TypeError`, which a generic `InternalError` fails even
  when it throws.
- Encodes userinfo through the standard's percent-encode set, implements the setter state-override
  behaviour, and routes `window.location = …` through the *target* window's own setter (a
  `JsWindowProxy` fix), which is what the remaining `Location.href` subtests of `failure.html`
  needed.
- Adds `URLSearchParams` as the form-urlencoded-shaped interface.

Two things a reviewer must not wave through:

1. **Merge order.** HB1 rewrites `JsUrl`, `JsUrlSearchParams`, `JsLocation`, `JsNavigator`,
   `JsXmlHttpRequest` and `JsWindowProxy` — every one of them in this lane's custody. Any HB8
   engine work touching those files must land *after* HB1 merges, or the two branches conflict in
   the exact files both lanes need. This batch therefore stayed out of them (its engine work is in
   `JsBlob`).
2. **`url/url-setters-stripping.any.js` (open question, not a blocker).** The branch's own lane
   record says the setters "encode and normalize like the standard", and `url-setters-stripping`
   reads a set U+0000 back as `%00`. The TAB/LF/CR handling that file asserts was already in the
   2014 parser ("remove all ASCII tab or newline from input"), but stripping *leading and trailing
   C0 control or space* from a setter's value is a 2015+ refinement of the setter algorithm. If
   that is what the implementation does to pass this file, the file is `post-target` and the
   behaviour is later-than-target. I did **not** reclassify it: settling it needs the exact
   2014 URL snapshot text, which this lane does not have offline, and a wrong citation is worse
   than an open question. Action: HB1's owner states which step it implemented; if it is the 2015
   stripping step, `url/url-setters-stripping.any.js` joins this batch's §2.1 table and the setter
   code is trimmed back to the 2014 behaviour.

## 4. Engine work

### 4.1 Blob constructor: convert to a USVString (File API §5.1 step 2)

`Lite/Scripting/Dom/JsBlob.cs` now converts every DOMString part to a USVString before freezing the
byte sequence: a lone surrogate becomes U+FFFD, a surrogate pair is preserved, and nothing is
normalised (the File API keeps the caller's code points; NFC would be a bug). This is the Blob that
REC §2.6 fetches, so the rule is target behaviour, not a later nicety.

Pinned by `Lite.Tests/BlobUsvStringTests.cs` (6 tests): the conversion directly on the four
interesting inputs (lone low, lone high, a pair, a non-NFC code point, and every-lone-surrogate), and
two end-to-end cases that build the string *inside* the page so the code unit crosses the JS
boundary — `new Blob(['abc\uDC00def\uD800ghi']).text()` and `size` (15 bytes: the two surrogate code
units replaced by U+FFFD, not encoded), plus an astral code point that must stay four UTF-8 bytes.

Measured, not asserted: the two end-to-end tests build the string inside the page, so the code unit
crosses the JS boundary before it reaches the constructor.
`new Blob(['abc\uDC00def\uD800ghi']).text()` reads back `abc\uFFFDdef\uFFFDghi` and `size` is 15
(three ASCII bytes, three for U+FFFD, three ASCII, three for U+FFFD, three ASCII) — the two
surrogate code units are replaced, not encoded. An astral code point (`a` + U+1F600 + `b`) stays six
UTF-8 bytes, so pairs are not split. `--filter BlobUsvStringTests`: 6 passed, 0 failed. Adjacent
suites re-run on the same build: `--filter CookieTests` 7/7, `--filter Blob` 8/8,
`--filter FormData` 1/1 — no regression in the surfaces the change touches.

And the WPT observer moved: in the gate run, `FileAPI/unicode.any.js`'s "Test that unpaired
surrogates are replaced by Blob constructor" flips from status 1 (assert_equals failed) to status
0. The file as a whole still fails because three of its four subtests need `new File(...)`, which is
`JsFile`.

### 4.2 What this does not claim

`FileAPI/unicode.any.js` has four subtests; three need `new File(...)`, which lives in
`JsFile`/`JsFileList.cs` — *not* this lane's file — and currently throws `Illegal constructor:
File`. The Blob half is what §4.1 fixes. The File half is recorded as an item for the forms/FileAPI
package, not claimed here.

## 5. Parked, with reasons

| Item | Why parked | Next action |
| --- | --- | --- |
| `FileReader` / `FileReaderSync` (17 entries: `FileAPI/reading-data-section/*`, `FileAPI/FileReader/*`, `FileAPI/fileReader.any.js`, the two `-manual` reader files) | Measured: `FileReader` is not defined at all. The interface is File API §6, which the 2014 REC references only through §4.10.5.1.14's FileList and §2.6's Blob; implementing the full reader state machine + events + encodings is a package, not a fix. Kept `included` (a 2014-era dependency feature the REC does reference), so it stays in the blocker ledger honestly instead of being excluded on a scope argument this lane is not authorised to make. | Propose to the batch owner: either author the FileReader package (K4-adjacent), or a scope ruling that File API §6 is outside `[FILEAPI]`'s referenced surface. |
| `new File(…)` (`FileAPI/file/*`, `FileAPI/unicode.any.js` File half, `FileAPI/historical.https.html` File half) | `JsFile`/`JsFileList.cs` is not in this lane's custody list. | Hand to the forms/FileAPI owner with the measured message (`Illegal constructor: File`). |
| `fetch/api/basic/mediasource.window.js` | Uses Media Source Extensions, a specification the 2014 REC never references. Neither `post-target` (MSE's first draft predates the REC) nor `included` (no REC clause references it) is honest without a scope call. | Ask for a `profile-excluded` scope ruling; until then it stays `included` and fails. |
| `uievents/**` (70 entries) | The pinned snapshot is DOM Level 3 Events and the cases are target; the blockers are harness (testdriver input automation, multi-frame procedures) and engine gaps. Nothing to reclassify. | HB5's interaction lane, after testdriver coverage. |
| This lane's **496 non-fail cases** (283 manual, 109 engine, 68 timeout, 23 harness, 8 test-wait, 3 print-excluded, 2 crashes) | The triage needs the per-path outcome bank those counts come from, and no such artifact exists in this tree (`Lite.Conformance/artifacts/` is gitignored and was empty in this worktree). Reconstructing it from the stale 18–19 November bank is a different — and by now wrong — measurement. | First task of the HB8 measurement split, on the fresh single-identity bank this batch's run produces. |
| **K4 manual-evidence capture tool** | The manual bucket is upstream of it: the tool's shape depends on which of the 283 manual cases are procedure-blocked versus statically absent, which is the triage above. | After the triage, in the same batch. |

## 6. Exact commands

```bash
# environment (no gcc: the prebuilt bridge, verified against the committed build record)
cp <sibling-worktree>/b9-row1d/Lite.QuickJs/runtimes/win-x64/native/litequickjs.dll ./litequickjs-prebuilt.dll
dotnet build Lite.Conformance/Lite.Conformance.csproj -c Release \
  -p:LiteQuickJsPrebuilt=true -p:LiteQuickJsPrebuiltSource="$(pwd)/litequickjs-prebuilt.dll"

# the cluster, before (queue = the 437 included entries)
dotnet run --project Lite.Conformance/Lite.Conformance.csproj -c Release --no-build --framework net8.0 -- \
  --suite html5 --filter 'fetch/|cors/|url/|cookies/|FileAPI/|mimesniff/|uievents/' \
  --parallel 4 --report Lite.Conformance/artifacts/lanes/html5/before.json

# classification (the only writer of the manifest)
python scripts/review-hb8-dependency-floor.py

# units, only this lane's file (the FULL suite stalls after Es2020Tests on this machine — known P1)
dotnet build Lite.Tests/Lite.Tests.csproj -c Release -p:LiteQuickJsPrebuilt=true \
  -p:LiteQuickJsPrebuiltSource="$(pwd)/litequickjs-prebuilt.dll"
dotnet run --project Lite.Tests/Lite.Tests.csproj -c Release --no-build --framework net8.0 -- \
  --filter BlobUsvStringTests

# the cluster, after, against this lane's own passing list
dotnet run --project Lite.Conformance/Lite.Conformance.csproj -c Release --no-build --framework net8.0 -- \
  --suite html5 --filter 'fetch/|cors/|url/|cookies/|FileAPI/|mimesniff/|uievents/' --parallel 4 \
  --baseline Lite.Conformance/artifacts/lanes/html5/B-pass.txt \
  --report Lite.Conformance/artifacts/lanes/html5/after.json
```

## 7. Verdicts, case by case

Every judged case in the cluster now carries one of three verdicts with its clause: `post-target`
(359 entries, feature named + REC clause), `included` confirmed (405 entries, REC clause named),
`profile-excluded` (5 entries, the 2026-10-24 worker scope decision). Nothing in this cluster is
`unreviewed`.
