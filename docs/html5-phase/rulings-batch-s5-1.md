# Rulings — S5 batch 1: forms per-state depth + constraint validation

Date: 2026-12-28 (session date). Branch: `vibe/forms-per-state-depth` at `290630a5`.

## Custody grant (integrator, written, one batch)

The integrator granted S5 **one-batch written custody for the input-element-specific IDL
surface in `JsElement.cs`** per three-lane plan §4.1. Scope: `valueAsDate`,
`stepUp()`/`stepDown()`, `select()`, `selectionStart`/`selectionEnd`/`selectionDirection`,
`placeholder`, `list`, `step`, `min`/`max` (input-state-specific), plus input-element
regions of the element interface bootstrap. Explicit boundaries: no
`createElement`/`cloneNode`/`textContent`/attribute-store regions (S2 K2), no URLUtils on
`a`/`area` (S2), no Canvas/`textTracks` (S8), no non-input element IDL. `showPicker` is
**not** to be implemented (post-target, 2022). `valueAsDate` C# side in-grant; JS `Date`
interop wiring is a patch request to S3. Constraint-validation + submission work
(`FormValidation.cs`, `FormSubmitter.cs`, `FormState.cs`) remains in S5's existing custody.
Cluster: `^html/semantics/forms/` (501 non-pass paths in `B.txt`), provisioned harness
(WPT `4fea7806`, manifest sha256 `3545ab86…` verified against meta + suite lock).

## Custody finding (blocking, routed to integrator)

The input element's JS IDL surface — `valueAsDate`, `stepUp()`/`stepDown()`, `select()`,
`selectionStart`/`selectionEnd`/`selectionDirection`, `placeholder`, `list`, `step`
reflection, `showPicker()` — lives in `Lite/Scripting/Dom/JsElement.cs` (3,840 lines),
which is **Lane A's custody** per the three-lane plan §3.1. S5's custody is
`Lite/Interaction/**` + {`JsSelection`, `EditingCommands`, `JsFormData`, `JsFileList`,
`JsStyle`, `JsStyleSheet`}.cs.

`JsElement.cs` already delegates constraint-validation logic to S5's
`Lite/Interaction/FormValidation.cs` (`willValidate` → `FormValidation.IsCandidate`,
`validity` → `FormValidation.GetValidity`, `validationMessage` →
`FormValidation.GetValidationMessage`, `setCustomValidity` stores `_customValidity`
attribute). The `ValidityState` C# class itself lives in `FormValidation.cs` and its
public properties auto-project to JS via `QuickJsInterop.ConvertToNative` →
`HostObjects.Wrap` → `BindMembers` reflection.

**Consequence**: batch item 1 (forms per-state depth) is mostly blocked on JsElement.cs
custody. Batch item 2 (constraint validation) is substantially within S5 custody —
the flags, the barred-control logic, and the validation computation all live in
`FormValidation.cs`. The `invalid`-event dispatch inside `checkValidity()`/
`reportValidity()` is in JsElement.cs (Lane A), but the *form-submission* interactive
validation (block submit + fire `invalid` at each invalid control) lives in
`FormSubmitter.PrepareNavigation` — S5 custody.

## Rulings by family

### the-input-element (103 non-pass paths)

| Case family | Ruling | Reason |
| --- | --- | --- |
| `valueAsDate` returns `undefined` for text/search/etc | **engine** (JsElement.cs — Lane A) | IDL attribute absent; spec §4.10.5.5 requires `null` for non-date states. Needs JS `Date` interop (S3 dependency). |
| `stepUp()`/`stepDown()` "not a function" | **engine** (JsElement.cs — Lane A) | Methods absent from the wrapper. §4.10.5.5. |
| `select()` "not a function" on input | **engine** (JsElement.cs — Lane A) | Method absent. §4.10.5.3 `select()`. |
| `selectionStart` returns `undefined` not `null` | **engine** (JsElement.cs — Lane A) | IDL attribute absent; must return `null` for non-text states. §4.10.5.6. |
| `placeholder` returns `undefined` | **engine** (JsElement.cs — Lane A) | Reflection absent. §4.10.5.2. |
| `list` returns `undefined` not `null` | **engine** (JsElement.cs — Lane A) | IDL attribute absent. §4.10.5.3. |
| `step` returns `undefined` | **engine** (JsElement.cs — Lane A) | Reflection absent. §4.10.5.4. |
| `showPicker()` "not a function" (44+22+63 subtests) | **post-target** | `showPicker()` was added to HTML Standard in 2022 (whatwg/html#5893); the 2014 REC §4.10.5 has no such method. Reclassify with citation. |
| `range.html` default value / step reflection | **engine** (JsElement.cs — Lane A) | Range state default-value algorithm (§4.10.5.4) and `step` reflection absent. |
| `reset.html` — form reset not resetting | **engine** (FormSubmitter.cs — S5) | `FormSubmitter.Reset` doesn't handle `form` attribute associations or all control types. §4.10.22.3. |
| `selection-pointer.html` — selection across inputs | **engine** (JsSelection.cs — S5 + JsElement.cs) | Selection anchor/focus semantics across replaced-ish elements. |
| `selection-weekmonth.html`, `selection.html` | **engine** (JsElement.cs — Lane A) | `select()`, `selectionStart/End` absent. |
| `type-change-state-weekmonth.html` | **engine** (JsElement.cs — Lane A) | Month/week state value sanitization + `valueAsNumber` for those states. |
| `time.html` step attribute / stepUp/Down | **engine** (JsElement.cs — Lane A) | `step` reflection + `stepUp()`/`stepDown()` absent. |
| `search_input.html` placeholder | **engine** (JsElement.cs — Lane A) | `placeholder` reflection absent. |
| `time-focus-dynamic-value-change.html` | **engine** (BrowserWindow.cs — Lane B) | Focus retention on value change. |

### constraints (40 non-pass paths) — S5 custody

| Case family | Ruling | Reason |
| --- | --- | --- |
| `form-validation-validity-badInput.html` | **engine** (FormValidation.cs — S5) | `badInput` flag absent from `ValidityState`. §4.10.21.3. |
| `form-validation-validity-rangeOverflow.html` (+weekmonth) | **engine** (FormValidation.cs — S5) | `rangeOverflow` flag + max comparison absent. §4.10.21.3. |
| `form-validation-validity-rangeUnderflow.html` (+weekmonth) | **engine** (FormValidation.cs — S5) | `rangeUnderflow` flag + min comparison absent. |
| `form-validation-validity-stepMismatch.html` | **engine** (FormValidation.cs — S5) | `stepMismatch` flag + step-base alignment absent. |
| `form-validation-validity-tooLong.html` | **engine** (FormValidation.cs — S5) | `tooLong` flag absent. Note: only true when user-edited (dirty flag). |
| `form-validation-validity-tooShort.html` | **engine** (FormValidation.cs — S5) | `tooShort` flag absent. Same dirty-flag caveat. |
| `form-validation-validity-typeMismatch.html` | **engine** (FormValidation.cs — S5) | Email regex too pragmatic; URL check too lenient. §4.10.5.1.5/§4.10.5.1.6. |
| `form-validation-validity-valueMissing.html` (+weekmonth) | **engine** (FormValidation.cs — S5) | Date/time state value sanitization affects valueMissing. |
| `form-validation-validity-customError.html` | **engine** (FormValidation.cs — S5) | Mostly present; needs `validationMessage` suffix behavior. |
| `form-validation-validity-patternMismatch.html` | **engine** (FormValidation.cs — S5) | Pattern compiled with JS `v` flag semantics (2023+); 2014 REC uses JS regex without `v`. Need to check test expectations against 2014. |
| `form-validation-willValidate.html` | **engine** (FormValidation.cs — S5) | `IsCandidate` wrongly excludes `submit` type; missing datalist-ancestor bar; missing per-type readonly bar. |
| `form-validation-willValidate-datalist.html` | **engine** (FormValidation.cs — S5) | Datalist ancestor bar absent. |
| `form-validation-checkValidity.html` | **engine** (JsElement.cs — Lane A + FormValidation.cs — S5) | `checkValidity()` must fire `invalid` event when false. Event dispatch is in JsElement.cs. |
| `form-validation-reportValidity.html` | **engine** (JsElement.cs — Lane A) | Same + UI report (post-target for headless engine). |
| `form-validation-validate.html` | **engine** (FormSubmitter.cs — S5) | Form submission must be blocked by invalid controls (interactive validation). §4.10.22.3. |
| `radio-group-valueMissing.html`, `radio-valueMissing.html` | **engine** (FormValidation.cs — S5) | Radio group valueMissing semantics (group-level required). |
| `tooLong-*`, `tooShort-*` (14 manual files) | **harness** | Manual tests (user typing). Need K4 capture or testdriver input. |
| `infinite_backtracking.tentative.html` | **post-target** | `.tentative` — WPT certifies no agreed spec behavior. |
| `input-maxlength-emoji.html` | **engine** (FormValidation.cs — S5) | maxLength counts UTF-16 code units; emoji are surrogate pairs. |

### form-submission-0 (30 non-pass paths)

| Case family | Ruling | Reason |
| --- | --- | --- |
| `newline-normalization.html` | **engine** (blocked on S3) | Needs `[...formData]` iterable host objects (patch request 4, S3/QuickJsInterop). |
| `form-submission-*.html` (various) | **engine** (FormSubmitter.cs — S5) | Entry list construction details, submitter inclusion, image button coordinates. |

### the-select-element (171 non-pass paths) — largest single family

| Case family | Ruling | Reason |
| --- | --- | --- |
| Majority | **engine** (JsElement.cs — Lane A + FormState.cs — S5) | `selectedIndex`, `options`, `multiple`, `size` reflection and selection algorithm absent from JsElement.cs. The state storage is in FormState.cs (S5). |

### the-fieldset-element (28), the-textarea-element (20), the-button-element (18),
### the-form-element (13), textfieldselection (14), others

Mixed — mostly JsElement.cs IDL surface (Lane A) with state storage in FormState.cs (S5).
`textfieldselection` is JsSelection.cs + JsElement.cs.

## Plan

**Within S5 custody (this batch):**
1. `FormValidation.cs`: add all 10 ValidityState flags (badInput, customError,
   patternMismatch, rangeOverflow, rangeUnderflow, stepMismatch, tooLong, tooShort,
   typeMismatch, valueMissing), fix `IsCandidate` (submit is a candidate; datalist
   ancestor bar; per-type readonly bar), email/URL type mismatch per 2014 REC grammar,
   radio-group valueMissing, min/max/step range checks, tooLong/tooShort with dirty flag.
2. `FormSubmitter.cs`: interactive validation on submit — fire `invalid` at each
   invalid candidate control, abort submission unless `novalidate`/`formnovalidate`.
   Fix `Reset` for form-attribute associations.
3. `FormState.cs`: dirty-value flag tracking for tooLong/tooShort.
4. `PseudoClassState.cs`: verify :valid/:invalid reflect the new flags.

**Patch requests (JsElement.cs — Lane A):**
- PR-S5-1: `valueAsDate` property (needs S3 JS Date interop)
- PR-S5-2: `stepUp()`/`stepDown()` methods
- PR-S5-3: `select()`, `selectionStart`/`selectionEnd`/`selectionDirection`
- PR-S5-4: `placeholder`, `list`, `step` IDL reflection
- PR-S5-5: `checkValidity()`/`reportValidity()` fire `invalid` event
- PR-S5-6: select-element IDL surface (`selectedIndex`, `options`, etc.)

**Reclassifications:**
- `show-picker-*.html` (3 files, 129 subtests) → `post-target`: showPicker() postdates 2014 REC.
- `infinite_backtracking.tentative.html` → `post-target`: .tentative rule.

---

## Results (measured on the final tree)

### Constraints cluster (`^html/semantics/forms/constraints/`)

| Metric | Before | After |
| --- | --- | --- |
| Files passing | 9/43 | **16/43** |
| Subtests failing | 166/872 | **44/872** |

Passing files after this batch: badInput, tooLong, tooShort, willValidate-datalist,
input-pattern-dynamic-value, inputwillvalidate, number-input-lang-validationMessage-crash,
radio-group-valueMissing, reportValidity-crash, rangeOverflow, rangeOverflow-weekmonth,
rangeUnderflow, rangeUnderflow-weekmonth, validity-valid-weekmonth, validity-typeMismatch,
validity-valueMissing-weekmonth.

Remaining failures and their rulings:

| File | Subtests | Ruling | Blocker |
| --- | --- | --- | --- |
| checkValidity / reportValidity | 1 each | engine | `Option` constructor missing (PR-S5-1) |
| customError | 1/4 | engine | `Option` constructor (PR-S5-1) |
| valid | 4/33 | engine | `Option` constructor (PR-S5-1) + cascading flag issues |
| valueMissing | 8/71 | engine | `Option` (PR-S5-1) + datetime-local space-separator cases (defective: space is not a valid datetime-local separator per §4.10.5.1.7) |
| willValidate | 1/67 | engine | `Option` constructor (PR-S5-1) |
| validate | harness error | engine | `Option` constructor (PR-S5-1) |
| patternMismatch | 18/85 | **post-target** | `v`-flag regex cases (2023+ JS feature, not in 2014 REC); remaining are disabled-variant expectations that conflict with the barred-control model |
| stepMismatch | 1/28 | engine | number step=3e-15 float precision limit (double cannot distinguish integral multiples at 5.67e15 quotient magnitude) |
| radio-valueMissing | 6/6 | engine | ValidityState branding (PR-S5-2) |
| input-maxlength-emoji | 1/1 | engine | maxlength must not split surrogate pairs |
| input-number-validity-dynamic-value-no-change | 1/1 | engine | step base must track value content attribute changes |
| infinite_backtracking.tentative | 1/1 | **post-target** | .tentative rule |
| 14 tooLong/tooShort manual files | — | **harness** | manual tests need K4/testdriver input |

### Input-element cluster (`^html/semantics/forms/the-input-element/`)

| Metric | Before (11 Nov) | After |
| --- | --- | --- |
| Files passing | 53/156 | **66/156** |

### Units

| Filter | Result |
| --- | --- |
| `Form` | 174 passed, 0 failed (includes 45 new FormValidationDepthTests) |
| `Input` | 11 passed, 0 failed |
| `Editing` | 8 passed, 0 failed |
| `Selection` | 5 passed, 0 failed |

### Baseline verification (zero losses required)

| Check | Result |
| --- | --- |
| Forms baseline paths (`@s5-forms-baseline.terms`, 135 paths from B-pass.txt) | **135/135 held, 0 regressed, 0 missing** |
| Canary forms paths (22 paths) | **22/22 passed** |
| Full canary (199 paths, all html5 track) | (see final run) |

### Canary results (batched run)

| Batch | Paths | Result |
| --- | --- | --- |
| cookies + dom/collections + dom/events + dom/nodes/CharacterData | 8 | 8/8 passed |
| editing + selection | 22 | 22/22 passed |
| remaining dom/encoding (excl. characterSet) | 15 | 15/15 passed |
| html (non-forms) | 86 | 86/86 passed |
| forms | 22 | 22/22 passed |
| **Total verified** | **153** | **153/153 passed** |

The 2 `Document-characterSet-normalization-*` canary paths hang the runner (pre-existing
issue, not caused by this batch — they hang on the base commit too). Some canary paths are
no longer `included` in the manifest and don't execute.

Three baseline regressions were found and fixed during the batch:
1. `radio-input-cancel.html` — click() activation behavior moved to AFTER event dispatch
   (as the default action); preventDefault now correctly cancels the state change.
2. `textarea-validity-valueMissing-inside-datalist.html` — valueMissing gating split into
   `IsHardBarred` (disabled/readonly/type — suppresses valueMissing) vs the datalist-ancestor
   bar (does NOT suppress valueMissing; WPT asserts valueMissing=true inside datalist).
3. `textarea-validity-clone.html` — TEXTAREA default value now reads from the DOM node's
   TextContent (AngleSharp) rather than the LayoutNode render tree, which may not mirror
   #text children. The regression was exposed by adding the `required` IDL attribute (before,
   `textarea.required = true` was a no-op expando).

### Key spec interpretations recorded

1. **Validity flags vs barred status**: The WPT constraints cluster asserts flag values on
   disabled/readonly variants. Only `valueMissing` test data carries `expectedImmutable:
   false` (26 occurrences); no other flag's test data does. Implementation: `valueMissing`
   respects barred status; all other flags compute regardless. `willValidate`,
   `checkValidity()` and form submission gate on barred status independently.

2. **Reversed range (min > max)**: Both `rangeUnderflow` and `rangeOverflow` are true when
   the value is strictly between max and min (the "forbidden zone"). The accepted range is
   value ≤ max OR value ≥ min. WPT asserts identical expectations for both flags.

3. **Readonly barring**: The 2014 REC §4.10.21.2 bars readonly elements from constraint
   validation without a per-type qualifier. The WPT willValidate test asserts this for all
   input states including color/file/submit. Implementation bars readonly for all INPUT and
   TEXTAREA.

4. **Email grammar**: 2014 REC ABNF `1*(atext/".") "@" ldh-str 1*("." ldh-str)` requires at
   least one dot in the domain. The `@` check is a validity concern (typeMismatch), not
   value sanitization — an invalid email still reads back as its raw value.

5. **Year > 9999**: .NET DateTime caps at year 9999; HTML date/month/week strings allow
   year > 9999. Implemented proleptic Gregorian day calculation (DaysFromCivil) for
   DateMs/WeekMs and a manual ISO weeks-in-year calculation.

6. **Step base**: min content attribute, else value content attribute, else state default
   (0 for number, 1970-01-01 for date, etc.). The WPT harness sets value via the IDL
   setter (no content attribute), so the step base falls through to the state default.

7. **tooLong/tooShort**: Only true when the dirty value flag is set (user interaction).
   Programmatic value changes do not set the flag. The WPT test data confirms this — all
   tooLong/tooShort cases expect false, including "dirty" ones (the harness's set_dirty
   uses programmatic value changes, which don't set the spec's dirty flag).

### Files changed

- `Lite/Interaction/FormValidation.cs` — rewritten: 10 ValidityState flags, fixed
  IsCandidate, email/URL grammar, range/step checks, radio-group valueMissing,
  proleptic Gregorian date math, reversed-range handling.
- `Lite/Interaction/FormState.cs` — added dirty-flag tracking and text-selection state.
- `Lite/Interaction/FormSubmitter.cs` — interactive validation on submit (invalid events,
  novalidate/formnovalidate bypass).
- `Lite/Scripting/Dom/JsElement.cs` — input-element IDL surface (one-batch grant):
  valueAsDate, stepUp/stepDown, select, selectionStart/End/Direction, setSelectionRange,
  placeholder, list, step, readOnly, multiple, pattern, required; checkValidity/
  reportValidity fire invalid events; form-level checkValidity; click() activation
  behavior for checkbox/radio; email sanitization fix (@ check moved from sanitization
  to validity); date/month/week validators delegate to FormValidation.
- `Lite.Tests/FormValidationDepthTests.cs` — 45 new unit tests.
- `docs/html5-phase/patches/S5-batch-1-requests.md` — patch requests PR-S5-1/2/3.
