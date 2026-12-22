# Rulings — S5 batch 3: contenteditable region IDL + focus semantics (Interaction side)

Date: 2026-12-28 (post Integration Window 1, rebased on main `7a4d2583`).
Branch: `vibe/forms-per-state-depth`.

## Custody grants (integrator, written)

1. **JsElement.cs contenteditable region renewed for batch 3**: `spellcheck`,
   `designMode`, `contentEditable` IDL members and their inference logic.
   One-batch renewal, same terms as batch 1. Input-element IDL region from
   batch 1 is NOT renewed (reverts to S2).
2. **Focus (44 cases) ruled joint S4/S5**: S5 drives `Interaction/**` side;
   patch requests to S4 for `BrowserWindow.cs` changes.
3. **JsFile constructor assigned to S6** (JsFileList.cs is S6 custody).
4. **hidden-attribute (20 cases)**: S1 reports the `hidden`→display:none UA
   mapping already landed (S1 batch 13). Re-measure; if computed display still
   reads "", the gap is S2's JsComputedStyle read path.

## Hazard acknowledgments

- **Broad process kills**: S5 acknowledges having run unfiltered
  `Stop-Process dotnet` earlier in the session. Stopped immediately upon
  notice. All future cleanup is PID-targeted or worktree-path-filtered only.
- **Evidence runs**: no commits/edits while evidence runs are in flight.
- **Filter grammar**: `^prefix` only; `@file`+`--shard` stalls; no glob patterns.

## Work landed this batch

### spellcheck IDL (JsElement.cs — renewed grant)

Enumerated attribute, keywords "true"/"false", ASCII case-insensitive. Getter
resolves through the ancestor chain (own attribute → nearest ancestor → default
true). Non-ASCII lookalikes (e.g. "falſe" with U+017F) are invalid and fall
through to the ancestor. Setter reflects "true"/"false".

Measured: `spellcheck-enumerated-ascii-case-insensitive.html` FAIL → **PASS**.

### designMode IDL (JsDocument.cs — renewed grant)

`document.designMode` getter returns "on"/"off"; setter accepts "on"/"off"
case-insensitively, ignores other values. `isContentEditable` (JsElement.cs)
now consults the designMode flag: designMode="on" makes all elements editable
unless an ancestor explicitly sets `contenteditable="false"`.

Measured: all 4 designMode WPT tests require testdriver keyboard input
(S4 infrastructure) — the IDL alone cannot flip them. Patch request filed.

### JsFormData.forEach page-scoped engine lookup (PR-S5-6 follow-up)

Replaced `JsEngine.Instance` singleton read with `callback.Engine` (the JsValue
carries its realm's Engine). S3's PR-S5-6 diagnosis: singleton reads bind to
whichever page ran last; errors built on the wrong runtime degrade to plain
Error at the host boundary. Committed as `6a4acf37`.

### §4.6 design review position statement

`docs/html5-phase/design-prototype-projection.md` — documents the three
converging architectural gaps (wrapper identity, prototype projection,
DOMException shape) and what S5 needs from S2/S3. Committed as `48ec690a`.

## Focus cluster measurement (44 cases)

Individual test runs show the focus cluster is predominantly S4/S2 territory:

| Test | Failure | Owner |
| --- | --- | --- |
| focus-tabindex-default-value | `tabIndex` returns -1 for focusable elements (should be 0) | S2 (JsElement.cs IDL — not in renewed grant) |
| focus-tabindex-zero | Tab key navigation | S4 (BrowserWindow.cs sequential focus) + testdriver |
| document-level-apis | `document.hasFocus()` not a function; iframe activeElement | S2 (JsDocument.cs) + S4 (iframe focus) |
| focus-01 | hangs | infrastructure |

**S5 Interaction/ side**: `PseudoClassState.cs` already tracks `:focus`
pseudo-class state (`UpdateFocus`, `SetFocus`, `DynamicPseudoState.Focus`).
No changes needed — the gap is in the IDL/event layer, not the pseudo-class
state layer.

**Patch requests filed** (S5-batch-3-requests.md):
- PR-S5-8: `tabIndex` IDL default value (JsElement.cs — S2)
- PR-S5-9: `document.hasFocus()` / `document.activeElement` (JsDocument.cs — S2,
  BrowserWindow.cs — S4)
- PR-S5-10: testdriver keyboard input for designMode/editing tests (S4)
- PR-S5-11: `autocapitalize`/`autocorrect` IDL (JsElement.cs — S2, not in
  renewed grant scope)

## Units

| Filter | Result |
| --- | --- |
| Form | 177 passed, 0 failed |
| Input | 11 passed, 0 failed |
| Editing | 8 passed, 0 failed |
| Selection | 21 passed, 0 failed |
| ContentEditableRegion (11 new) | 11 passed, 0 failed |

## Baseline

Forms baseline: **135/135 held, 0 regressed, 0 missing**.
