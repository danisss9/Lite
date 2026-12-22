# Rulings — Batch S5-7: Post-Window 3 verification + draggable follow-up

Date: 2026-12-22
Agent: S5 (Forms, Editing & Interaction)
Branch: vibe/forms-per-state-depth @ 2bbe6d0f (post-Integration Window 3)

## 1. Post-Window 3 baseline

| Cluster | Result | Regressions |
|---------|--------|-------------|
| constraints | 17/42 | 0 (baseline 3/3 held) |
| Form units | 177/177 | 0 |
| Build | 0 errors | — |

## 2. S2's PR-S5-13 (draggable IDL) — verification results

S2 landed the `draggable` IDL attribute and drag event handler IDL attributes in their
batch 4. Verification against the 6 target dnd tests:

| Test | Result | Notes |
|------|--------|-------|
| `dom/events.html` | **PASS** (7/7) | Drag event handlers on HTMLElement work |
| `dom/draggable.html` | 23/27 | 4 failures: `auto` state on `<a>`/`<img>` |
| `dom/specials.html` | 14/21 | 7 failures: drag handlers on `window` missing |
| `the-draggable-attribute/draggable_attribute.html` | 151/302 | `auto`→true for `<a>`, plus `title` attribute undefined |
| `the-draggable-attribute/draggable-enumerated-ascii-case-insensitive.html` | 0/1 | `auto`→true for `<img>` (same root cause) |
| `historical.html` | **PASS** (1/1) | Absence of non-standard APIs confirmed |

### Ruling 2.1: `auto` state on `<a>` and `<img>` — S2 follow-up needed (PR-S5-15)

Per 2014 REC §7.7.2: the `draggable` content attribute is an enumerated attribute with
three states (true/false/auto). The IDL attribute returns `true` for the `true` state,
`false` for the `false` state. For the `auto` state (default + invalid value default),
the IDL attribute returns **`true` on elements that are draggable by default** —
specifically `<a>` with `href` and `<img>`. All other elements return `false` for `auto`.

S2's implementation returns `false` for all `auto` cases. The 4 failing subtests in
`dom/draggable.html` and the failure in `draggable-enumerated-ascii-case-insensitive.html`
all share this root cause.

**Fix needed**: In the `draggable` IDL getter, when the content attribute is absent or
has an invalid value (auto state), check if the element is `<a>` with `href` or `<img>`
and return `true` for those, `false` otherwise.

### Ruling 2.2: Drag event handlers on `window` — S2 follow-up needed (PR-S5-15)

`dom/specials.html` asserts `ondragstart`…`ondragend` exist on `window`, `document`,
and `HTMLElement`. S2 implemented them on HTMLElement and Document but not on Window.
7 subtests fail (all window-level assertions).

**Fix needed**: Add the 7 drag event handler IDL attributes to the Window interface
projection (JsEngine.cs or equivalent window binding).

### Ruling 2.3: `title` attribute undefined on many elements — separate issue

`draggable_attribute.html` reports `title` attribute as `undefined` on many elements
(`<abbr>`, `<acronym>`, `<address>`, `<applet>`, etc.). This is a separate IDL gap
in the `title` global attribute reflection. Not drag-specific — filing as a separate
observation for S2.

## 3. Patch requests filed this batch

| ID | Target | Summary |
|----|--------|---------|
| PR-S5-15 | S2 (JsElement.cs + Window binding) | (a) `draggable` auto-state → true for `<a href>`/`<img>`; (b) drag event handlers on Window; (c) `title` IDL reflection gap |

## 4. Next queue

- PR-S5-14 (synthetic drag, S4) — still pending. ~44 dnd target tests blocked on this.
- Form-submission encodings — S6's JsUrl + S8's encoders settled on main. Ready to re-measure.
- PR-S5-8/9/10 (focus) — S2's tabIndex/hasFocus halves still pending.
