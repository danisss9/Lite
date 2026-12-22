# Batch 15 rulings — S8 batch 4: minimal drawSystemFocusRing + encoding residuals + media remainder

S8 (Media, encoding & canvas), branch `vibe/webvtt-text-track-surface`, on integrated main
`8a42293a` (+ S8 post-window commits). Written before the code, per truth rules §4.6.

## 1. drawSystemFocusRing — integrator scope ruling (2026-12-22), recorded before coding

**Ruling (integrator, 2026-12-22):** drawSystemFocusRing **is** a 2014 REC obligation
(§4.11.4, via the Canvas 2D Context W3C CR of August 2014 that the REC references).
Scope: (a) the API surface — method exists, accepts args, doesn't throw — is 2014-target,
implement it; (b) the system focus ring's color/appearance is OS-chrome and
**profile-excluded**. "Implement minimal version with default color."

**Citation basis:** REC §4.11.4 → Canvas 2D Context CR Aug 2014 (same CR-2014 basis as the
Path2D adjudication; the pinned snapshot is not fetchable from this environment — w3.org
blocks automated access — so the CR-2014 basis is recorded as the citation per the
integrator's standing instruction). The 2014-era signature is
`void drawSystemFocusRing(Element element)` — one required Element argument.

**WPT visibility survey (before coding):** the only vendored WPT page mentioning
drawSystemFocusRing/drawCustomFocusRing is
`html/semantics/embedded-content/the-canvas-element/historical.html`, which asserts their
*absence* — those two subtests are ruled post-target (S8-B4-HIST: the absence tests the
post-2014 removal). **No WPT page asserts the method's presence**, so this implementation
is obligation-driven engine work pinned by unit tests, not WPT-driven; no manifest entry
goes green from it directly.

**Design decisions (S8, within the ruled scope):**
1. Method placement: `JsCanvasContext2D.drawSystemFocusRing(JsValue element)` — my custody
   file; one parameter matches the 2014-era arity, so the host binder's arity-only
   selection binds `ctx.drawSystemFocusRing(el)` and rejects zero-arg calls.
2. Scope (a) implemented literally: the method exists, accepts the argument, and does not
   throw — including for null/undefined (the ruling's scope text is "accepts args, doesn't
   throw"; no validation-throwing behavior was ruled, so none is added).
3. Scope (b): the paint uses a **default color constant** (documented in code) instead of
   OS system colors, which are profile-excluded. The ring geometry is best-effort around
   the argument element's layout bounds when they are trivially unwrappable from the
   JsValue; otherwise the paint is a documented no-op. Appearance is profile-excluded, so
   no pin asserts pixels — pins assert the API surface only.
4. **drawCustomFocusRing existence is UNRULED** — the adjudication ruled only its absence
   assertion post-target (grouped with drawSystemFocusRing's removal commit) and named
   only drawSystemFocusRing as the obligation to implement. Not implemented; flagged for
   the integrator. If ruled a 2014 obligation too, it is the same minimal pattern with its
   2014-era two-argument shape.
5. Pins (unit, my custody test file): method exists on the context; accepts an object
   argument without throwing; accepts null/undefined without throwing (per scope (a));
   arity-1 binding shape preserved. Live-engine verification waits for the S2 getContext
   wiring (same cadence as batch 2: "verified by the WPT entries once the patch requests
   land").

## 2. Encoding residuals — survey pending

Scope per the program plan: `encoding/` residuals in S8 custody, excluding the
shard-scheduled chunked legacy-mb decode families (integrator-scheduled, NOT lane work)
and the pinned-deferred ISO-2022-JP half-width katakana table defect (rulings-batch-2.md —
stays deferred). The decode floor is green (big5 3,000/3,000, euc-jp 1,000/1,000). The
`*-encoder*` WPT pages gate on S2's URLUtils mixin + S6's JsUrl document-charset encoding
(cross-lane, not S8 code). The residual survey (what included encoding/ entries still fail
on S8-custody behavior vs cross-lane gates) runs before any encoding fix; this section
will be filled with the per-family rulings before that code is written.

## 3. Media remainder — survey pending

Scope: `html/semantics/embedded-content/media-elements` failures beyond the WebVTT
text-track surface (batch 1) that trace to S8-custody capability (SimulatedMediaBackend
only — no video decoder) vs cross-lane gates (autoplay policy / permissionsPolicy /
simulateGesture / controlsList read as other lanes' surface in the post-window cluster
run). The per-page custody survey runs before any media fix; this section will be filled
with the per-family rulings before that code is written. Known standing constraint:
`SimulatedMediaBackend` only, no video decoder — rendering-rule obligations that need real
decode stay tracked as engine gaps, not silently absorbed.
