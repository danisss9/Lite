# Rulings — Batch S5-5: IJsIterable on JsFormData + FormDataEvent/SubmitEvent post-target

Date: 2026-12-22
Agent: S5 (Forms, Editing & Interaction)
Branch: vibe/forms-per-state-depth @ 14b789bd

## 1. IJsIterable implementation on JsFormData (S3 verification follow-up)

**Trigger**: S3 verified the IJsIterable seam is connected on main but JsFormData never
implemented the interface. `[...fd]` threw `TypeError: value is not iterable`.

**Ruling**: `engine` gap, S5 custody (JsFormData.cs). Fixed this batch.

**Change**: `JsFormData` now implements `IJsIterable` with explicit interface implementation:

```csharp
IEnumerable<object?> IJsIterable.GetIteratorEntries() =>
    _entries.Select(p => (object?)new[] { p.Key, p.Value });
```

Each entry arrives script-side as a `[name, value]` JS array via the ordinary host-value
conversion in `Engine.EnsureIterable`. The binder never exposes `GetIteratorEntries`
script-side (explicit implementation per the interface contract).

**Effect**: `[...formData]`, `Array.from(formData)`, and `for…of (formData)` now enumerate
the entry list. This unblocks the newline-normalization subtests that assert
`[...fd]` iteration order.

## 2. FormDataEvent/SubmitEvent globals — `post-target` (integrator era ruling)

**Trigger**: S3 ruled these interfaces postdate the 2014 REC. Integrator confirmed:
"post-target, do not implement."

**Citation**: FormDataEvent/SubmitEvent interfaces postdate the 2014 REC; the REC fires
a plain `submit` Event (which FormSubmitter.cs already does).

**Action**: Reclassified 2 files as post-target:
- `html/semantics/forms/form-submission-0/FormDataEvent.window.js`
- `html/semantics/forms/form-submission-0/SubmitEvent.window.js`

## 3. Focus patch requests (PR-S5-8/9/10)

Filed in `docs/html5-phase/patches/S5-batch-5-requests.md`. S5's Interaction/ side
(`PseudoClassState.cs :focus`) is done; remaining focus cases need S2 (tabIndex IDL,
document.hasFocus/activeElement) and S4 (BrowserWindow focus, testdriver keyboard).
