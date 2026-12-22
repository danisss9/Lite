# Batch 12 rulings — S8 batch 1: the WebVTT text-track capability (patch request P11)

S8 (Media, encoding & canvas), branch `vibe/webvtt-text-track-surface`, from `main` at `290630a5`.
Written before the code, per truth rules §4.6; the code landed as committed below. Scope decision
by the integrator: **option (A)** — the capability is implemented entirely in S8 custody
(`Lite/Media/TextTracks/**`) and the three entry-point edits travel as patch-request diffs to
S2/S3 (`docs/html5-phase/patches/s8-b1-*.diff`); no self-landing in `JsElement.cs`,
`JsEngine.cs` or `WebIdlInterfaces.cs`. The 180 WPT entries therefore stay red this batch; that
is the documented cost of clean custody, and the diffs are verified to apply and compile against
`main` at `290630a5`.

## 1. Citation basis — and its limits, recorded

The primary REC text (w3.org/TR/2014/REC-html5-20141028/) **could not be fetched**: w3.org
refuses automated access and the Wayback Machine timed out. The citations below rest on:

1. **[MS-HTML5] (Microsoft Open Specifications), which quotes [HTML5:2014] section by section**
   ("The specification states: …"). Confirmed quotes used here: §4.7.10 Media elements
   (`readonly attribute TextTrackList textTracks;` and `TextTrack addTextTrack(TextTrackKind
   kind, optional DOMString label = "", optional DOMString language = "")`); §4.7.10.12.3
   Sourcing out-of-band text tracks (the removetrack event "uses the TrackEvent interface, with
   the track attribute initialized to the text track's TextTrack object", fired at the
   textTracks list object, not bubbling, not cancelable); §4.7.10.12.5 Text track API (the
   `TextTrackMode`/`TextTrackKind` enums; TextTrackList's `getter TextTrack (unsigned long
   index)`, `TextTrack? getTrackById(DOMString id)`, `onaddtrack`/`onremovetrack`/`onchange`;
   TextTrack's `kind`/`label`/`language`/`id`/`inBandMetadataTrackDispatchType`, nullable
   `cues`/`activeCues`, `addCue`/`removeCue`; TextTrackCue's `readonly attribute TextTrack?
   track`; TextTrackCueList's `TextTrackCue? getCueById(DOMString id)`); §4.7.10.12.7 Event
   definitions (TextTrackList: change/addtrack/removetrack; TextTrack: cuechange; TextTrackCue:
   enter/exit).
2. **W3C Bug 21851** (May 2013, "revert removal of text and getCueAsHTML members; address
   constructor changes") — REC-process history recording that `text`, `getCueAsHTML` and the
   constructor were retained in TextTrackCue at the REC cut.
3. **The WPT vectors themselves** (the pinned revision `4fea7806`), which encode browser
   behavior and are quoted per family below.

**Numbering note.** Lane C's documents cite §4.8.x for these clauses; that numbering is from a
different snapshot. In the 2014 REC the media clauses are **§4.7.10** (media elements),
**§4.7.10.12.3** (sourcing out-of-band text tracks), **§4.7.10.12.5** (text track API),
**§4.7.10.12.7** (event definitions) — confirmed by the [MS-HTML5] section titles and by the
integrator's own §4.7.10 citation. This sheet uses the 2014 REC numbering.

## 2. Family rulings (the ~180 entries of P11)

| Family | Entries | Verdict | Basis |
| --- | --- | --- | --- |
| `interfaces/HTMLElement/HTMLMediaElement/{addTextTrack,textTracks}.html` | 2 | **target** | §4.7.10 (quoted IDL above). Blocked on the S2 entry-point diff. addTextTrack's bogus-arg TypeError matrix matches the `TextTrackKind` enum parameter. |
| `interfaces/HTMLElement/HTMLTrackElement/*.html` (7 files) | 7 | **target** | §4.7.9 track element IDL; readyState constants NONE=0/LOADING=1/LOADED=2/ERROR=3; kind reflected "limited to only known values" with an **ASCII-only** case fold (the \u0130/\u0131 cases assert metadata — invariant-culture folding would wrongly match dotless ı). Blocked on the S2 diff (+ S3 statics for the constants). |
| `interfaces/TextTrack/{kind,label,language,mode,cues,activeCues,addCue,removeCue,oncuechange,constants}.html` | 10 | **target behaviors, red as written** | §4.7.10.12.5. All ten are written against `new VTTCue(...)` — **VTTCue is post-REC** (the 2014 REC names TextTrackCue; the VTTCue split came later). The asserted behaviors are implemented and unit-pinned; the files stay red until either a VTTCue alias is provided (integrator decision, flagged in §5) or they are reclassified. `constants.html` asserts TextTrack has **no** DISABLED/HIDDEN/SHOWING constants — target, satisfied by not adding any. `cues.html`'s "cues is null when mode is disabled" matches the REC's nullable `cues` IDL. |
| `interfaces/TextTrackCue/constructor.html` | 1 | **post-target** | Asserts `new TextTrackCue(0,0,"")` throws TypeError and TextTrackCue ≠ VTTCue. The 2014 REC gave TextTrackCue a constructor (Bug 21851 history; [MS-HTML5E] treats `text`/`getCueAsHTML` as IE extensions of a base that had the constructor shape). The no-constructor rule is the post-2014 VTTCue split. Per §4.6 no silent absorption: stays post-target with this citation; the constructor is implemented per the REC and pinned in units. |
| `interfaces/TextTrackCue/{id,startTime,endTime,pauseOnExit,track,onenter,onexit}.html` | 7 | **target behaviors, red as written** (VTTCue-written) | Mutable attributes + `track` readonly + enter/exit handlers. Time validation implemented per the WPT vectors (NaN/±Infinity throw TypeError; endTime excepts +Infinity; negatives and end&lt;start accepted — `track-cue-negative-duration.html` constructs `new VTTCue(1,-10,…)`). **Recorded uncertainty** (see §4): attribute mutability in the REC text itself could not be verified against the primary source. |
| `interfaces/TextTrackCueList/*.html` (3) | 3 | **target behaviors, red as written** (VTTCue-written) | §4.7.10.12.5. `getCueById("")` → null even when a cue has no id (empty never matches); object argument coerces via toString. |
| `interfaces/TextTrackList/*.html` (5) | 5 | **target** | §4.7.10.12.5/§4.7.10.12.7. `getTrackById` **is** in the REC (confirmed by [MS-HTML5] V0103's quote). `getTrackById("")` returns the first id-less track. `onaddtrack`/`onremovetrack.html` use plain `new Event(...)` + `dispatchEvent` — no VTTCue — so these can go green once the S2/S3 diffs land. `getter.html`'s strict-mode indexed-set TypeError depends on the interop's indexer proxy (same shape as JsNodeList). |
| `interfaces/TrackEvent/*.html` (2) | 2 | **target with one recorded uncertainty** | The TrackEvent **interface** is in the REC (§4.7.10.12.3 quote above) — my earlier assumption that it was post-2014 was wrong and is corrected here. Whether the REC made it **script-constructible with an init dict** is unverified (primary text unfetchable); implemented constructible per the integrator's named batch scope, flagged in §4. `createEvent.html`: `createEvent('TrackEvent')` must throw NOT_SUPPORTED_ERR (the test cites W3C Bug 17268) and there is no `initTrackEvent`. |
| `track/track-element/track-{api-texttracks,add-track,texttracks,mode*,default-attribute,id,node-add-remove,…}.html` (script-surface tests) | ~25 | **target** | §4.7.10/§4.7.10.12.3/§4.7.10.12.5. Blocked on the S2 diff **plus** two flagged follow-ons: syncing `<track>` children into the parent's list on DOM insertion (track-api-texttracks asserts length 4), and async addtrack dispatch (implemented in `JsTextTrackList.WireEvents`, wired by the diff). |
| `track/track-element/track-webvtt-*.html`, `track-data-url.html`, `track-load-*-readyState.html`, `src-*.html` (WebVTT fetch + parse) | ~40 | **target behaviors; fetch half blocked** | §4.7.10.12.3 (fetching + error/load events + readyState transitions) and the WebVTT format. The **parser half is implemented and pinned** (25 unit tests); the **fetch wiring is not in this batch** — it needs the network stack (S6 custody) and the track processing model (S2's element), and is flagged as a follow-on patch request. `cors/` (46 files) additionally needs cross-origin fetch (S6/harness). |
| `track/track-element/track-cue-rendering-*`, `track-webvtt-*layout*`, `*-ref.html` (rendering reftests) | ~15 | **engine-blocked** | Render comparisons against decoded video frames; `Lite/Media/**` has `SimulatedMediaBackend` only, no video decoder (lane C batch 3 handover item 3: "do not schedule them as lane fixes"). The cue **settings** are parsed and stored on the model; the post-REC VTTCue rendering IDL attributes (line/position/size/align/vertical/snapToLines) are deliberately not exposed — post-target surface. |
| `track/track-element/track-cues-*.html`, `track-cue-*.html` (enter/exit/cuechange lifecycle) | ~15 | **target behaviors, partially blocked** | enter/exit/cuechange and activeCues are §4.7.10.12.5/§4.7.10.12.7 obligations; the model computes the active set and the wrappers carry onenter/onexit/oncuechange. Full lifecycle needs the media timeline to drive recomputation (timeupdate → RecomputeActiveCues) — the `CurrentTime` provider hook is in the S2 diff; the backend-side driving is a follow-on. |
| `track/track-element/crashtests/*` | 1 | **harness** | P8 class: crash obligations expressed as reftests; route to the crashtest kind (integrator custody). |

## 3. What landed (S8 custody only)

| File | Content |
| --- | --- |
| `Lite/Media/TextTracks/WebVttParser.cs` | WebVTT file-format parser: magic header (one BOM stripped), NOTE/STYLE/REGION skipping, cue ids, `[hh:]mm:ss.mmm` timestamps (fraction right-pads), settings, payload, malformed-cue recovery (bad timings and end&lt;start dropped, parsing continues). Pure functions. |
| `Lite/Media/TextTracks/WebVttCueText.cs` | Cue text tokenizer + flattened DOM construction: text runs, start/end tags, timestamp tags (dropped from text), the six WebVTT entities, voice/class/lang annotation mapping, unsupported tags dropped with contents kept. |
| `Lite/Media/TextTracks/TextTrackModel.cs` | `TextTrackCueModel`, `TextTrackCueListModel` (stable live view; getCueById empty-never-matches), `TextTrackModel` (initial mode **hidden** for addTextTrack-created tracks vs **disabled** for track-element-backed tracks — both pinned per the WPT vectors; mode setter ignores invalid values; cues/activeCues null when disabled; addCue move semantics; removeCue miss → false for the wrapper's NotFoundError; active-set recomputation with change notification; **cue order: startTime ascending, endTime descending, insertion sequence** — the descending end time is what WPT track-cue-order's mutation vectors pin), `TextTrackListModel` (getTrackById first-match incl. empty id; add/remove/change notifications). |
| `Lite/Media/TextTracks/TextTrackSurface.cs` | Per-node state in a `ConditionalWeakTable` keyed by `LayoutNode` (no edit to S7's `LayoutNode.cs` needed); element-backed tracks read kind/label/language/id **live** from content attributes; kind parsing (exact for addTextTrack, ASCII-only-insensitive for reflection); readiness state. |
| `Lite/Media/TextTracks/JsTextTracks.cs` | JS wrappers: `JsTextTrackCue` (REC constructor with time validation; id/startTime/endTime/pauseOnExit/text; readonly track; onenter/onexit; getCueAsHTML building a real DocumentFragment through the document facade), `JsTextTrackCueList`, `JsTextTrack`, `JsTextTrackList` (incl. `WireEvents` — async trusted addtrack/removetrack TrackEvents + change), `JsTrackEvent : JsEvent` (readonly track; brands via InterfaceName). Wrapper identity cached per (engine, model) so `t.cues === t.cues` etc. hold. EventTarget base mirrors JsEventTarget's listener list + JsElement's on* semantics. |
| `Lite.Tests/TextTrackTests.cs` | 26 pins: parser (7), cue text (4), cue order incl. the WPT mutation vectors (4), track model (6, incl. the hidden-vs-disabled initial mode split), list model (1), kind parsing (2), constructor validation (2). |
| `docs/html5-phase/patches/s8-b1-*.diff` | The three entry-point patch requests (S2 ×2, S3 ×1), each with a `#` ruling header; `git apply --check` clean and compile-verified against `main` at `290630a5`. |

## 4. Recorded uncertainties (for review — not silently absorbed)

1. **Primary REC text unfetchable** (§1). All REC citations rest on [MS-HTML5]'s quotes + Bug
   21851 + WPT vectors. If the integrator can supply the REC text, re-verify §2's citations.
2. **TextTrackCue attribute mutability + `text`/`getCueAsHTML` in the REC**: [MS-HTML5E] lists
   `text`/`getCueAsHTML` as Microsoft *extensions* (implying a leaner base interface), while Bug
   21851 records their retention during the REC process. Implemented mutable + `text` +
   `getCueAsHTML` (the shape the WPT vectors assume); flagged.
3. **TrackEvent script-constructibility in the REC**: unverified; implemented per the
   integrator's named scope.
4. **Cue time validation rules** (NaN/infinity TypeErrors, +Infinity endTime allowed, negatives
   and end&lt;start accepted): implemented per the modern WPT vectors; the REC constructor steps
   themselves were not verifiable.
5. **Cue order endTime-descending**: implemented per WPT track-cue-order's mutation vectors
   (a cue whose endTime grows moves first among equal start times).
6. **AOT/trimming**: the new host wrapper types may need entries in the trimming descriptor
   (`ILLink.Descriptors.xml` preserves the built-in `Lite.Scripting.Dom` host types; the interop
   warns that external host types must preserve public members). Normal (non-trimmed) builds are
   unaffected — all verification here ran on normal builds. Flagged for the integrator.
7. **VTTCue alias**: ~30 of the interface files are written against `new VTTCue(...)` and stay
   red after the diffs land unless a VTTCue alias is provided. Per §4.6 they are **not**
   reclassified by this batch; providing the alias is an integrator decision (it is post-REC
   surface). Flagged, not done.

## 5. Verification (this tree, `main` at `290630a5` + the S8 commits)

| Check | Result |
| --- | --- |
| `dotnet build Lite.sln -c Release` | 0 errors (631 warnings, none from the new files) |
| `Lite.Tests --filter TextTrack` (net8.0) | **26 passed, 0 failed** |
| `Lite.Tests --filter Encoding` | 51 passed, 0 failed (no regression) |
| `Lite.Tests --filter Media` | 19 passed, 0 failed |
| `Lite.Tests --filter Canvas` | 9 passed, 0 failed |
| Patch diffs `git apply --check` | 3/3 apply clean; content compile-verified against `290630a5` |
| Cluster `--baseline C-pass.txt` (scoped: 42 baseline-protected media/canvas paths + 38 track interface files; `artifacts/s8-run.json` + `s8-run-supplement.json`) | **42/42 baseline paths held — 0 regressed, 0 missing** (39/39 + 3/3 across two runs). 39/77 reviewed passed; every track interface file still red exactly as ruled (entry points not landed): addTextTrack "not a function", track.html "'TextTrack' is not defined", kind/label/srclang/default reflection absent, readyState constants absent. Pre-existing partials unchanged: HTMLTrackElement/src.html 9/11 (the 2 failures are C0-control URL stripping, S6's parser), readyState.html 1/2 (default 0 answers; constants absent). |
| Canary (`canary.txt`, 199 paths; `artifacts/s8-canary.json`) | **155/155 reviewed passed; baseline 35/35 in-scope held — 0 regressed, 0 missing** |
| Scope deviation, recorded | The ~94 `track/track-element` pages were NOT re-measured: they wait on full harness budgets (10–60 s each, ~30+ min) and are unreachable without the entry points, so re-running them adds no information; lane C's batch-3 handover item 1 classifies wave-1 re-measurement as a shard job, and the known cors/042 hang (P12) is excluded. Their state is unchanged by construction (no entry points landed). |

## 6. Follow-on patch requests flagged (not filed as diffs this batch)

1. **Track src loading** (§4.7.10.12.3): fetch + WebVTT parse + load/error events + readyState
   transitions — needs S6's network stack and S2's element wiring. The parser half is ready
   (`WebVttParser.Parse`).
2. **`<track>` child sync on DOM insertion** (track elements joining/leaving a media element's
   textTracks list, with addtrack/removetrack) — needs a DOM-insertion hook in S1/S2 territory.
3. **Media-timeline → active-cues driving** (timeupdate/seeking → `RecomputeActiveCues` +
   enter/exit/cuechange dispatch) — the model hook exists (`CurrentTime`, `ActiveCuesChanged`).
4. **VTTCue alias** — integrator decision (§4.7).
