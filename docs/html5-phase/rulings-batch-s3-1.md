# Rulings — S3 batch 1: iterable host objects (WebIDL `iterable<>` projection)

Date: 22 December 2026. Agent: S3 (script engine & events). Branch: `vibe/you-are-s3-script-engine-events`
(base `290630a5`). Evidence identity: WPT revision `4fea7806…` (suite lock match verified),
manifest sha256 `3545ab86…`.

## Request

Patch request 4 from lane B (S5): a general "this host object is iterable" registration path in
`Lite/Scripting/QuickJsInterop.cs` so `[...formData]` works **without** giving `FormData` an
indexer — `formData[0]` must stay `undefined` (an indexer would violate the spec). Requested
shape: a member convention the interop recognises, projected onto `Symbol.iterator` of the
class prototype.

## Ruling (before fix)

This batch is a capability, not a case cluster, so the ruling records the judgement behind the
capability and the classification of the cases that consume it:

- **The capability is `target`.** The consuming WPT files are already reviewed `included` in
  `Lite.Conformance/Wpt/html5-applicability.json` (inventory review 2026-11-05, "feeds the
  Milestone 4 engine queue"): `html/semantics/forms/form-submission-0/constructing-form-data-set.html`
  (uses `[...formData][0]` at line 143) and `html/semantics/forms/form-submission-0/newline-normalization.html`
  (`[...formData][0][0]` at lines 65–80). No classification is flipped by this batch; the
  manifest stays the integrator's custody.
- **Honest citation note (no silent absorption).** The `iterable<>` declaration on `FormData`
  itself postdates the 28 Oct 2014 REC snapshot (2014 §4.10.22.4's `FormData` IDL has no
  iterator members); the *entry-list construction* obligations those files assert are 2014
  REC §4.10.22.4. The program has already classified the files `included`, so the engine
  capability is delivered here; any future file whose *only* obligation is the iterator itself
  must be ruled separately, with citation, by the manifest review — not absorbed by this seam.
- **Design ruling.** The seam is a small public interface, `IJsIterable`
  (`IEnumerable<object?> GetIteratorEntries()`), recognised by the interop at exposure time —
  not a `FormData` special case and not an indexer. The projection installs `Symbol.iterator`
  on the interface prototype the wrapper is branded into (the WebIDL "interface prototype
  object" position), or as an own property of the wrapper when the host type has no interface
  name. The shared host-object prototype (Object.prototype — see
  `Lite.QuickJs/native/litequickjs.c`'s `JS_SetClassProto` chaining) must never receive the
  method; the installer guards on a string `Symbol.toStringTag`, which only interface
  prototypes carry. The receiver is unwrapped and checked at call time, so a foreign `this`
  raises a catchable TypeError in the engine's error shape (`e.constructor === TypeError`,
  `e.name === 'TypeError'` — what `assert_throws_js` compares; never `instanceof`).
- **Semantics pinned:** entries are materialised when the iterator is created (snapshot at
  `[Symbol.iterator]()` call time); each entry converts by the ordinary host-value rules, so a
  `[name, value]` pair reaches script as a JS array — exactly the shape
  `constructing-form-data-set.html:143` destructures. Indexed collections keep their proxy's
  index-based iterator; this seam is for host objects *without* an indexer. An
  `IJsIterable` host must not itself be `IEnumerable` (the conversion layer would turn it into
  a plain JS array before branding). `GetIteratorEntries` is never bound as a script member,
  even for an implicit implementation.

## Consumption (out of this batch's custody)

`JsFormData` (lane B / S5 custody) implements `IJsIterable` explicitly, yielding
`[name, value]` pairs from its entry list. That edit is **not** in this commit; this batch
delivers and pins the general mechanism only.

## Pins (both ways)

`Lite.Tests/Html5IterableHostObjectTests.cs` — 10 tests, all passing
(`--filter Html5IterableHostObjectTests`):

- Positive: spread yields entries in insertion order with duplicate keys kept; `for…of` and
  `Array.from` enumerate; iterator protocol shape (`next()`, done flags, self-iterable);
  projection onto `Event.prototype` for a branded host (`Object.getPrototypeOf(host) ===
  Event.prototype`, `hasOwnProperty(Symbol.iterator)` on the prototype, `instanceof` holds).
- Negative (each fails if the projection is a blanket "every host object iterates" or an
  indexer in disguise): `host[0]`/`host['0']` undefined and `'0' in host` false; a non-iterable
  host answers no `Symbol.iterator` and `Object.prototype` stays clean even after an iterable
  sibling was exposed; spread over a non-iterable throws; the iterator called with a foreign
  receiver (plain object, non-iterable host, plain `new Event()` sharing the branded
  prototype) throws a catchable TypeError; `GetIteratorEntries` is not bound by name.

## Verification

- Units: the 10 new tests pass; zero losses in the neighbouring classes —
  `QuickJsBridgeTests` 20/20, `QuickJsVoidReturnTests` 2/2, `EventsTests` 8/8,
  `EventLoopTests` 11/11, `FormDataEntryListTests` 4/4, `Html5Batch2DomAuthorityTests` 12/12,
  `DomAuthorityTests` 37/37, `BlobUsvStringTests` 6/6 (filtered runs; the full suite stalls
  after `Es2020Tests`, known P1).
- Cluster rerun `--suite html5 --filter "^dom/events/" --baseline …/A-pass.txt`
  (report `artifacts/s3-run.json`): 46/138 pass; **baseline 30/30 in-scope passing paths held,
  0 regressed, 0 missing**. This batch changed no event semantics; the run doubles as the
  batch-2 reproduce step (see `rulings-batch-s3-2.md`).
- Canary `--suite html5 --filter "@…/canary.txt" --baseline …/A-pass.txt`
  (report `artifacts/s3-canary.json`): **155/155 passed; baseline 58/58 in-scope held,
  0 regressed, 0 missing**.

## Flips / co-signs

None. No `html5.*` requirement flips (whole-family rule: the consuming files still fail on
entry-list construction, which is S5's custody), no manifest edits, no cross-track edits.
