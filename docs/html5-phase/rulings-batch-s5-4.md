# Rulings — Batch S5-4: hidden-attribute re-measurement + accept-charset

Date: 2026-12-22
Agent: S5 (Forms, Editing & Interaction)
Branch: vibe/forms-per-state-depth @ d1fad4fa (rebased on main @ 7a4d2583)

## 1. Hidden-attribute cluster re-measurement (post-Integration Window 1)

Trigger: S1 reported `hidden`→display:none UA mapping landed (S1 batch 13, merged).
S7 verified hidden-elements 11→4. Asked S5 to re-measure the 20 hidden-attribute cases.

### Measured results

| Test | Result | Detail |
|------|--------|--------|
| hidden-1a.html | **PASS** | reftest — `[hidden]` → display:none in UA sheet |
| hidden-1b.html | **PASS** | reftest |
| hidden-1c.html | **FAIL** | reftest — uses `el.hidden = false/true` IDL setter |
| hidden-1d.html | **PASS** | reftest |
| hidden-1e.html | **PASS** | reftest |
| hidden-1f.html | **PASS** | reftest |
| hidden-1g.html | **PASS** | reftest |
| hidden-2.svg | **PASS** | SVG reftest — `hidden=""` on `<rect>` |
| hidden-idl.html | **FAIL** | 16/17 subtests — `hidden` IDL returns string, not boolean |
| hidden-ua-stylesheet.html | **FAIL** | 7/8 subtests — see ruling 1.3 |

### Ruling 1.1: hidden-1c + hidden-idl — `engine` gap, S2 custody (patch request filed)

**Root cause**: The `hidden` IDL attribute (HTMLElement, 2014 REC §7.1) is not implemented
as a boolean-reflecting IDL attribute. The generic attribute-reflection fallback returns
the raw content attribute string instead of a boolean.

Evidence from hidden-idl.html subtest failures:
- `div.hidden = true` → sets attribute to `"true"` (string), should set to `""`
- `div.hidden = "foo"` → returns `"foo"` (string), should return `true` (boolean)
- `div.hidden = ""` → returns `""` (string), should return `false` (boolean)
- `div.setAttribute('hidden', 'false')` → `div.hidden` returns `""`, should return `true`
  (boolean attribute: presence = true regardless of value)

**2014 REC §7.1**: `hidden` is a boolean attribute. The IDL attribute must reflect as
a boolean: getter returns `true` iff the content attribute is present (any value);
setter `true` adds `hidden=""`, setter `false` removes the attribute.

**Custody**: `JsElement.cs` global HTMLElement IDL surface — S2's region (not input-specific,
not contenteditable-region). Patch request PR-S5-12 filed to S2.

### Ruling 1.2: hidden-1a/1b/1d/1e/1f/1g/2.svg — S1's UA mapping confirmed working

These are pure CSS reftests: `[hidden]` in the UA stylesheet maps to `display:none`.
S1's batch 13 landing is confirmed. No action needed.

### Ruling 1.3: hidden-ua-stylesheet.html — `post-target`

This test file was added to WPT as part of whatwg/html PR #7475 (2022). It tests:
- `content-visibility` CSS property — CSS Containment Level 3 (W3C WD 2020), post-2014
- `hidden="until-found"` keyword — whatwg/html PR #7475 (2022), post-2014
- `div.hidden` returning `"until-found"` string — 2022 IDL change, post-2014

The 2014 REC behavior is simply: `hidden` attribute (any value) → `display:none`.
None of `content-visibility`, `until-found`, or the string-returning `hidden` IDL
exist in the 2014 REC. **Reclassified as post-target.**

### Ruling 1.4: beforematch-*.html (7 files) — `post-target`

The `beforematch` event is part of the scroll-to-text-fragment specification
(WICG, 2020+). Not in the 2014 REC. **Reclassified as post-target.**

Files: beforematch-attribute-removal-001/002, beforematch-element-fragment-navigation,
beforematch-element-removal-001/002, beforematch-infinite-loop,
beforematch-scroll-to-text-fragment

### Ruling 1.5: hidden-until-found-*.html (8 files) — `post-target`

`hidden="until-found"` is from whatwg/html PR #7475 (2022). Not in the 2014 REC.
**Reclassified as post-target.**

Files: hidden-until-found-001/002/004/005/007, hidden-until-found-and-details,
hidden-until-found-idl, hidden-until-found-text-fragment

### Summary: hidden-attribute cluster

| Category | Count | Action |
|----------|-------|--------|
| 2014 target, passing | 7 | None (hidden-1a/1b/1d/1e/1f/1g, hidden-2.svg) |
| 2014 target, failing — S2 patch request | 2 | hidden-1c, hidden-idl (PR-S5-12) |
| Post-target, reclassified | 16 | beforematch×7, until-found×8, ua-stylesheet×1 |

---

## 2. Accept-charset re-measurement (S8 encoders landed on main @ a94a03d3)

### Ruling 2.1: LabelResolver seam — verify S8's encoders resolve

S8's WHATWG encoders (GBK, gb18030) landed on main. The `FormEncoding.LabelResolver`
seam should now resolve legacy encoding labels. Re-measuring the 584 accept-charset
entries to confirm no second rewrite needed.

(Result pending — see batch record for measurements.)

---

## Patch requests filed this batch

| ID | Target | Summary |
|----|--------|---------|
| PR-S5-12 | S2 (JsElement.cs) | `hidden` IDL boolean reflector — getter returns bool, setter adds/removes attribute |
