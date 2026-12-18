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

### 1.2 Cluster counts

The measurement below is the **provisioned** one (see 1.4). Case counts are anchored-prefix
filtered: the raw report holds 468 outcomes, 55 of which are `html/` paths that the substring
`--filter` also matched (§6, patch request 2), and those are absent 404 loads, not this cluster.

| root | manifest entries | executed cases | pass | fail | empty | timeout | unsupported |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `fetch/` | 526 | 180 | 3 | 165 | 10 | 2 | 0 |
| `uievents/` | 70 | 73 | 6 | 48 | 6 | 7 | 6 |
| `FileAPI/` | 67 | 63 | 0 | 48 | 2 | 1 | 12 |
| `url/` | 25 | 38 | 4 | 34 | 0 | 0 | 0 |
| `cookies/` | 70 | 33 | 1 | 31 | 1 | 0 | 0 |
| `cors/` | 27 | 22 | 1 | 3 | 18 | 0 | 0 |
| `mimesniff/` | 6 | 4 | 1 | 3 | 0 | 0 | 0 |
| **total** | **769** | **413** | **16** | **332** | **37** | **10** | **18** |

Read that honestly: **3.9% of the dependency floor passes.** There is no `Request`/`Response`/
`Headers` constructor at all (`'Request' is not defined`, 165 `fetch/` failures), no `FileReader`,
`new File(…)` is an illegal constructor, eighteen `cors/` pages are `empty` because the CORS
harness cannot initialise, the 18 `unsupported` are the manual-kind cases the catalog now routes
correctly, and most of `uievents/`' 7 timeouts are testdriver procedures the harness cannot drive.
Nothing in the batch below was chosen to move that number; the number is what the classification
pass had to be made against.

After the classification pass the runnable queue is 392 entries (45 entries moved out of the 2014
gate, §2.3). The no-regression gate is `Lite.Conformance/artifacts/lanes/html5/B-pass.txt`: the 16
passing paths of the provisioned run. Five pre-change passes are **not** banked — three because this
batch reclassified them out of the 2014 queue (`url/urlsearchparams-size.any.js`,
`fetch/api/request/request-keepalive-quota.html`,
`uievents/mouse/offset_and_page_after_dispatch.tentative.html`) and two because they never existed
once the harness was provisioned. The engine implements `URLSearchParams.size` and keepalive, but a
2023 `size` getter, a 2016 keepalive queue and a `.tentative` proposal are extensions, not evidence
for the pinned REC.

### 1.3 The gate run

`--baseline` against that list, on the finished tree, one build, four workers, identity
`completed: true` (revision `711d3841`, source `3a2261f2`, engine `af6306b8`, harness `8ef3b0ac`,
suite inputs `f77e9ff1`, native build `fcccda0f`):

```
html5: 16/468 reviewed tests passed; this is not a profile-readiness claim.
html5: baseline 16/16 in-scope passing paths held (0 regressed, 0 missing).
exit 0
```

**0 losses** on the banked list — the batch's exit condition.

### 1.4 The harness was not provisioned, and the first numbers were wrong

`Lite.Conformance/vendor/**` and `Lite.Conformance/artifacts/**` are gitignored, so this worktree
began with no vendored tests and no case-kind manifest. I copied `vendor/wpt` at the pinned
revision `4fea7806` from the sibling worktree `b9-row1d`, but the first two cluster runs still had
no `artifacts/wpt-manifest.json` — and `WptCatalog.ManifestPath` is exactly that path, so
`CatalogCase()` returned null and **every page ran as a testharness page**.

What that cost, measured on this cluster: the 18 manual-kind cases burned their budget and reported
`timeout`, the 2 reftest pages ran through the testharness route, the 3 crashtests ran as ordinary
pages, and the totals read 478 cases / 17 pass / 393 fail / 43 empty / 25 timeout. Provisioned, the
same cluster reads 413 cases / 16 pass / 332 fail / 37 empty / 10 timeout / 18 unsupported. The
manifest in place is verified, not trusted: its `sha256` equals its `meta.json` `manifestSha256`
(`3545ab86…`), its `suiteLockSha256` equals this worktree's lock, and its `revision` equals the pin.

Two verdicts written before provisioning had observed outcomes of `timeout`/`empty`
(`fetch/connection-pool/network-partition-key.html`, `url/IdnaTestV2.any.js`,
`fetch/api/request/request-structure.any.js`). They were re-checked against the files themselves
after provisioning and stand — each rests on the file's own `<meta name=help>`/content (network
partition keys, the UTS46 `IdnaTestV2` corpus, the `Request` member inventory), not on the outcome.

## 2. Classification rulings

Full ruling text is the lane doc's §2 (`docs/html5-phase/lanes/B.md`). The applied artifact is
`scripts/review-hb8-dependency-floor.py`, the only writer:

```
45 entries reclassified post-target
193 letter-keyed post-target reasons re-cited
392 applicable entries confirmed in place
manifest total unchanged: 12,575 entries
```

No entry was reclassified on a hunch. Each of the 32 snapshot reclassifications was read in
`vendor/wpt` first, and the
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

### 2.3 The 13 `.tentative` reclassifications

WPT's `.tentative` suffix means the assertions do not match any agreed specification: the behaviour
is a proposal. No clause of the 2014 REC or of its 2014 dependency snapshots can require an
unspecified proposal, and implementing one would not be conformance work, so all 13 applicable
tentative entries in this cluster are now `post-target` with that citation (they are listed in the
lane doc §2.3). One of them — `uievents/mouse/offset_and_page_after_dispatch.tentative.html` — was
passing; it left the queue and the passing list with the rest.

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

## 5a. Follow-up landed after the merge: the form-data serialiser (partial)

Landed on `html5/hb8-form-encoding` from `main` (`bf2bd6c5`), on the coordinator's instruction to
take the serializer half of `accept-charset` now rather than wait for the encoder.

**What changed**

- `Lite/Interaction/FormEncoding.cs` (new): `IFormEncoding` (a byte encoder whose `GetBytes`
  contract is the Encoding Standard's `html` error mode — an unencodable code point becomes the
  ASCII `&#NNN;` sequence), a UTF-8 implementation, and `FormEncoding` with
  - `Select(form)` / `Select(acceptCharset, documentCharset)` — §4.10.22.5: no or empty
    `accept-charset` takes the document's charset; otherwise the first token whose encoding this
    build can encode with wins; all-unsupported falls back to UTF-8. **This selection rule was
    wrong and §5b below replaces it** (it is a best-fit choice over the data, and it refuses
    non-ASCII-compatible encodings); the serialisers around it stand as written here;
  - `SerializeUrlEncoded(value, encoding)` — §4.10.22.6: the text becomes bytes in the selected
    encoding, U+0020 becomes `+`, and every byte outside ASCII alphanumeric + `*` `-` `.` `_` is
    percent-encoded with uppercase hex. That fixes the two things `Uri.EscapeDataString` got wrong
    for forms: `*` was being written `%2A` and `~` was left raw instead of `%7E`;
  - `EscapeMultipartName` / `NormalizeMultipartValue` — §4.10.22.7: CR/LF/`"` in a part name become
    `%0D`/`%0A`/`%22`, and a value's line breaks normalise to CRLF (neither was done before).
- `Lite/Interaction/FormSubmitter.cs`: `BuildQuery` resolves the encoding once per submission and
  serialises through it; the generic URI escaper is gone; multipart parts use the escaping and
  normalisation above.
- **The seam** is `FormEncoding.LabelResolver` (`Func<string, IFormEncoding?>`, taking an Encoding
  Standard *label*). Today's default answers for UTF-8's labels — exactly what this build can
  encode. Lane C's encoder replaces that one function; a replacement is additive (a plugged-in
  resolver is consulted first, the built-in UTF-8 labels after it, so no resolver can accidentally
  make `utf-8` unsupported). Nothing else in `FormSubmitter` needs to change for the 584 entries.

**Evidence**: `--filter FormEncodingTests` 13/13; adjacent `FormTests` 19/19, `Multipart` 5/5,
`Submit` 4/4, `FormData` 1/1. The seam is tested with a stand-in windows-1252 encoder:
`café` serialises `q=caf%E9` under `accept-charset="windows-1252"` and `q=caf%C3%A9` without it —
the same form, two encodings, one code path.

**Sanity run on the family it serves** (`--filter 'form-submission-0'`, provisioned harness, one
build): 30 cases, 29 fail + 1 timeout, **no before-measurement on that filter so no delta is
claimed**. What the failure details say is useful anyway:
`newline-normalization.html` now passes four of its five subtests ("Constructing the entry list
shouldn't perform newline normalization") and fails only on `new FormData(form)` iteration
(`value is not iterable`), and `urlencoded2.window.js` fails on
`TypeError: no setter for property` when the test sets `form.action`/`form.method` — the missing
element setters, i.e. Lane A's URLUtils item, not the serialiser. So the serialiser is in place
behind two other gaps, and `new FormData(form)` iteration (`JsFormData.cs`, this lane) is the next
one to take.

**Not claimed**: the urlencoded body is pure ASCII after percent-encoding, so it travels unchanged;
multipart part *content* still goes out as UTF-8 because `Parser.cs:900` writes the navigation body
with `Encoding.UTF8.GetBytes`. Carrying legacy-encoded multipart bytes needs a byte body on
`NavigationRequest` (this lane's file) consumed by `Parser.cs` (not this lane's), so it is a
separate patch request, and `§4.10.22.6` — where the 584 entries are — does not need it.

## 5b. The encoding *selection* was wrong: §4.10.22.5 is a best-fit rule that refuses UTF-16

Rule 5a's selection was "the first `accept-charset` token this build can encode with". That is not
what the REC says, and the difference is observable — with Lane C's 228-row label table in the
resolver, `accept-charset="utf-16"` would have resolved and a form would have submitted as UTF-16.

**Is the REC silent? No.** Read against the 28 Oct 2014 REC
(<https://www.w3.org/TR/2014/REC-html5-20141028/forms.html>), §4.10.22.5 "pick an encoding for a
form, optionally with an *allow non-ASCII-compatible encodings* flag set" is explicit:

- step 2 — "Split input on spaces." **A comma is not a separator**, so `utf-8,windows-1252` is one
  token, fails to resolve, and the form falls through to UTF-8.
- step 5 — "If the *allow non-ASCII-compatible encodings* flag is not set, remove any encodings
  that are not ASCII-compatible character encodings."
- step 6 — nothing left → UTF-8.
- steps 7–10 — best fit: count the characters of *this submission's* names and values that each
  candidate can represent, take the candidate with the highest count, first one on a tie.

Form submission never sets that flag (`§4.10.22.6`/`§4.10.22.7` call the algorithm with it unset),
so the refusal of UTF-16 is specified behaviour, not a judgement call. §4.10.22.6/§4.10.22.7 repeat
the filter for the other branch: with no `accept-charset`, the document's encoding is used only if
it is ASCII-compatible, otherwise UTF-8.

**Where the refusal lives: `FormEncoding.PickEncoding`, this lane.** The clause is in the selection
algorithm that `FormSubmitter` runs, so it is engine work even in a build whose only encoder is
UTF-8; deferring it to Lane C's resolver would put a REC obligation in a dependency that does not
own it and would make the refusal disappear the day somebody plugs in a permissive table. Lane C's
resolver returning null for a non-ASCII-compatible name (the coordinator's instruction to C) is
kept as **defence in depth** — two independent guards, either of which alone would satisfy the
clause — and `IsAsciiCompatible` matches on the canonical name by `utf-16` *prefix*, because
`utf-16` is a label for UTF-16LE and a resolver may hand the label back.

**Two more rules from the same clauses, added because the only correct place for them is here**

- §4.10.22.6/§4.10.22.7: a file control contributes the file's **name only** as its value. It was
  previously skipped outright, so a `<input type=file>` never submitted at all.
- §4.10.22.6/§4.10.22.7: a hidden control named `_charset_` submits the selected encoding's name as
  its value.

**Tests** — `Lite.Tests/FormEncodingTests.cs`, 17/17 (`--filter FormEncodingTests`), `--filter Form`
116/116: `Pick_RefusesANonAsciiCompatibleEncoding` (`utf-16`, `utf-16le utf-16be`, `iso-2022-jp`,
a `utf-16` document charset, and a later compatible token still winning),
`Pick_SplitsOnSpacesOnly`, `Pick_BestFitBeatsAttributeOrder` (windows-1252 first, data outside it →
UTF-8; tie → first), `Pick_DefaultsToTheDocumentEncoding`,
`BuildQuery_SubmitsAFileControlsNameOnly`, `BuildQuery_SubstitutesTheCharsetHiddenControl`, plus
the §4.10.22.6 byte rules and the §4.10.22.7 multipart rules.

**Not done, deliberately**: no legacy encoder is added here. The seam still resolves UTF-8 only
until Lane C lands, so this batch's form claims remain "the serialiser and the selection are
correct", with no delta claimed on the 584 `accept-charset` entries.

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
(372 entries, feature named + REC clause), `included` confirmed (392 entries, REC clause named),
`profile-excluded` (5 entries, the 2026-10-24 worker scope decision). Nothing in this cluster is
`unreviewed`.
