# Patch Requests — S5 Batch 4

Date: 2026-12-22
From: S5 (Forms, Editing & Interaction)

---

## PR-S5-12: `hidden` IDL boolean reflector (JsElement.cs — S2 custody)

**File**: `Lite/Scripting/Dom/JsElement.cs`
**Region**: Global HTMLElement IDL surface (not input-specific, not contenteditable-region)

### Problem

The `hidden` IDL attribute is not implemented as a boolean-reflecting IDL attribute.
The generic attribute-reflection fallback returns the raw content attribute string
instead of a boolean. This causes 16/17 subtest failures in `hidden-idl.html` and
1 reftest failure in `hidden-1c.html`.

### Evidence (from hidden-idl.html subtest failures)

| Operation | Current behavior | Expected (2014 REC §7.1) |
|-----------|-----------------|--------------------------|
| `div.hidden = true` | sets attribute to `"true"` | sets attribute to `""` |
| `div.hidden = "foo"` | returns `"foo"` (string) | returns `true` (boolean) |
| `div.hidden = ""` | returns `""` (string) | returns `false` (boolean) |
| `div.setAttribute('hidden','false')` then `div.hidden` | returns `""` | returns `true` (presence = true) |
| `div.hidden = false` | (likely sets attribute to `"false"`) | removes the attribute |

### Expected behavior (2014 REC §7.1, boolean attribute reflection)

```csharp
// Getter: returns true iff the content attribute is present (any value, including "")
bool get_hidden() => HasAttribute("hidden");

// Setter: true adds hidden="", false removes the attribute
void set_hidden(bool value) {
    if (value) SetAttribute("hidden", "");
    else RemoveAttribute("hidden");
}
```

### Affected tests

- `html/editing/the-hidden-attribute/hidden-idl.html` (16/17 subtests failing)
- `html/editing/the-hidden-attribute/hidden-1c.html` (reftest — uses `el.hidden = false/true`)

### Note

The `hidden` content attribute → `display:none` UA stylesheet mapping is already
landed (S1 batch 13). This request is only for the IDL boolean reflector on the
JS-facing side.
