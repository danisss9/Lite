# Patch requests from S5 batch 1 (forms per-state depth + constraint validation)

## PR-S5-1: `Option` constructor global (JsEngine.cs — Lane A / S2)

**Claim**: `html/semantics/forms/constraints/*` — 6 files blocked.

**Failing assertion**: `ReferenceError: 'Option' is not defined` in
`validator.js:470` (`ele.add(new Option('test1', ''))`). The WPT constraints
harness uses `new Option(text, value)` to build SELECT test fixtures.

**Requested change**: Register the `Option` constructor global
(`HTMLOptionElement` constructor: `new Option(text?, value?, defaultSelected?, selected?)`)
in the `InterfaceBootstrap` global registration, with the corresponding
`WebIdlInterfaces` TypeMap entry for the option wrapper type.

**Why not in S5 custody**: The `Option` constructor serves `<option>`/`<select>`
elements, not `<input>`. Outside the S5 one-batch grant scope.

**Impact if landed**: Unblocks form-validation-checkValidity.html (122 subtests),
form-validation-reportValidity.html (122), form-validation-validity-valid.html (33),
form-validation-validity-valueMissing.html (71), form-validation-willValidate.html (67),
form-validation-validity-customError.html (4), form-validation-validate.html.

## PR-S5-2: `ValidityState` interface branding (WebIdlInterfaces.cs — Lane A / S2)

**Claim**: `html/semantics/forms/constraints/radio-valueMissing.html` — 6/6 subtests.

**Failing assertion**: `assert_class_string: HTMLInputElement.validity must be a
ValidityState instance expected "[object ValidityState]" but got "[object Object]"`.

**Requested change**: Add `[typeof(ValidityState)] = "ValidityState"` to the
`TypeMap` in `Lite/Scripting/Dom/WebIdlInterfaces.cs` (one line, after the
`JsSelection` entry). `ValidityState` lives in `Lite/Interaction/FormValidation.cs`
(S5 custody); the type map entry is the Lane A side of the branding.

**Why not in S5 custody**: `WebIdlInterfaces.cs` is Lane A custody per plan §3.1.
The grant covers "input-element regions of the element interface bootstrap" — the
TypeMap is a shared registry, not an input-element region.

**Impact if landed**: Unblocks radio-valueMissing.html (6 subtests) and any other
test asserting `validity`'s class string.

## PR-S5-3: JS `Date` interop for `valueAsDate` (QuickJsInterop.cs — S3)

**Claim**: `html/semantics/forms/the-input-element/*` — valueAsDate subtests.

**Failing assertion**: `valueAsDate` must return a JS `Date` object (not a C#
DateTime proxy). The C# side is implemented in S5's grant region
(`JsElement.valueAsDate`); the getter currently materializes `new Date(ms)` via
`_engine.Evaluate`, which works but is slow (parses JS per access).

**Requested change**: A cached `(ms) => new Date(ms)` function in the Engine, or a
native `DateTimeOffset` → JS `Date` conversion in `ConvertToNative`, so
`valueAsDate` can return a proper JS Date without per-access eval.

**Why not in S5 custody**: `QuickJsInterop.cs` is S3's scripting runtime territory.
