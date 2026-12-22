# Patch request: S1 → S2 (primary) / S7 (DomAttributeDictionary) — setAttributeNS null-namespace mirror creates a duplicate lowercased attribute

**Date**: 2026-12-22
**From**: S1 (Parser & fork)
**To**: S2 (DOM bindings — `JsElement.cs` primary), cc S7 (`Lite/Models/DomAttributeDictionary.cs`)
**Batch**: S1 batch 14 — ruling R6 in `docs/html5-phase/rulings-batch-14.md`

## Measured failure

`dom/nodes/case.html` subtests `getAttributeNS Abc`, `getAttributeNS ABC` (2 of 285) — failing
identically in `s1-b14-before2.json` and `s1-b14-after2.json` (not fixed by fork patch 022
because no fork step is wrong):

```js
var node = document.createElement("div");
node.setAttributeNS(null, "Abc", "test");
node.getAttributeNS(null, "abc");   // WPT expects null, engine returns "test"
```

## Root cause (traced through all three layers)

1. `JsElement.setAttributeNS` (`Lite/Scripting/Dom/JsElement.cs:1750`, S2) correctly calls the
   fork's `element.SetAttribute(ns, qualifiedName, val)` — the fork stores the Attr **verbatim**
   (`Element.SetAttribute(ns,name,value)` → `new Attr(prefix, localName, …)`, no lowercasing) —
   but then also mirrors null-namespace writes into the projection cache:
   `if (ns is null) Node.Attributes[qualifiedName] = val;`
2. `DomAttributeDictionary`'s setter (`Lite/Models/DomAttributeDictionary.cs:9`, S7) answers that
   mirror write by calling the **non-namespace** `element.SetAttribute(name, value)`, which
   HTML-lowercases the name for HTML-namespace elements (`Element.cs:476`, `name.HtmlLower()`) —
   correct behavior for a genuine non-NS `setAttribute`, wrong vehicle for an NS-aware write.
3. Result: the authority holds TWO attributes — `Abc` (verbatim, step 1) and `abc` (lowercased
   duplicate, step 2). `getAttributeNS(null, "abc")` then legitimately finds the duplicate and
   returns "test". The fork's lookup itself is exact (`NamedNodeMap.GetNamedItem` uses
   `StringExtensions.Is` = `Ordinal`) — **no fork change is needed or wanted**; this is why the
   request comes to S2/S7, not a fork patch.

## Requested fix

S2 primary: stop mirroring NS-aware writes through the non-NS projection path — either skip the
`Node.Attributes[qualifiedName] = val` mirror for writes that came through `setAttributeNS`, or
(giving `DomAttributeDictionary` an NS-aware setter that calls
`element.SetAttribute(ns, qualifiedName, value)` — S7 file, needs S7's agreement per three-lane
plan §4.1).

**Both-ways oracle** (the case.html pair above): after one `setAttributeNS(null, "Abc", "test")`,
`getAttributeNS(null, "Abc")` returns "test", `getAttributeNS(null, "abc")` returns null, and
`node.attributes.length` stays 1. A fix that only hides the duplicate from the lookup while
leaving it in the authority fails the `attributes.length` leg.

## Evidence

- Ruling: `docs/html5-phase/rulings-batch-14.md` R6 (on `vibe/you-are-s1-parser-fork`).
- Reports: `Lite.Conformance/artifacts/s1-b14-before2.json` → `s1-b14-after2.json`
  (2 subtests failing identically before and after fork patch 022; gitignored, regenerate with
  the batch-14 filter if needed).
