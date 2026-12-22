# Rulings — batch 16 (S4: P1 architectural fix — `window.closed` belongs on Window.prototype)

Date: 2026-12-22 (program clock). Agent: **S4 Window & navigation**.
Branch: `vibe/you-are-s4-window-navigation-history` (post-batch-15 head `e5d01331`,
on integrated main `7a4d2583`).
Scope: the P1 dialog regression re-analysis. S3's control-worktree bisect
(rulings-batch-s3-6.md §5) proved the failure is **architectural, not just a test bug**:
pre-window PASS → S2/S6/S3 merges PASS → pure merged main FAIL (S4's merge is the
culprit). This batch lands the engine-side fix; the test-side rename from the P1
immediate fix (`0c87a3f4`) stays as defensive naming.

## 1. Ruling

**engine** deviation, S4 custody (`JsWindow.cs`), introduced by batch 12 (`b2933391`):
`window.closed` was registered as an **own getter-only accessor on globalThis**
(`Object.defineProperty(globalThis, 'closed', { get: __closedGetter })`). WebIDL places
the attribute on the **Window interface** — i.e. `Window.prototype` — where a top-level
`var closed` declaration creates an own data property on globalThis that **shadows** it,
exactly as in real browsers. An own getter-only accessor cannot be shadowed: the
sloppy-mode assignment silently no-ops and reads keep returning the getter. Any page
script declaring `var closed` (or any other own-getter global) at top level hits this.

**Fix:** define `closed` on `Window.prototype` from a `JsEngine.OnCreated` subscription
in `JsWindow`'s static constructor (my custody). OnCreated fires after the engine
bootstrap has created `Window.prototype` and before any page script runs; every engine
is created through `JsEngine.Create`, which fires it exactly once (verified: the only
construction sites are Parser.cs:499/1145 → Create). The getter closes over its own
engine (explicit carry). The instance-ctor definition was removed.

## 2. Audit of S4 batch-12/14 window globals (S3's request)

| Global | Placement | `var`-shadowing behavior | Verdict |
| --- | --- | --- | --- |
| `closed` | was own getter-only accessor → **now Window.prototype** | was silent no-op → now shadows correctly | **fixed this batch** |
| `opener` | own data property (SetValue, writable) | assignment works; no silent no-op | OK (placement deviation noted for the design review) |
| `name` | own data property (writable) | works | OK (pre-existing placement) |
| `close` | own data property (function) | `var close` overwrites, like browser prototype shadowing | OK |
| `captureEvents`/`releaseEvents` | own data properties (functions) | same as `close` | OK |

**Same collision class, NOT S4 custody — flagged to S3** (JsEngine.cs, pre-existing
lane-B/S3 registrations): own getter-only accessors on globalThis for `frames`
(JsEngine.cs:382), `innerWidth`, `innerHeight`, `scrollX`, `scrollY`, `pageXOffset`,
`pageYOffset` (JsEngine.cs:1112-1117). A top-level `var frames` / `var innerWidth` in a
page script hits the same silent-no-op class. Recommended: same Window.prototype
placement via an OnCreated subscription. Not edited here (custody).

## 3. Lessons recorded

- **Var hoisting matters for pins:** a top-level `var closed` hoists within its script,
  so the own property exists before the first statement runs — a same-script "read
  before declaration" pin observes the shadow, not the getter (true in real browsers
  too). The pin therefore reads the getter in a separate script first
  (`Window_ClosedLivesOnPrototypeAndVarDeclarationShadows`).
- **Program-wide test hygiene** (integrator's broadcast): bare variable names that
  collide with window globals (`closed`, `name`, `length`, `top`, `parent`, `self`,
  `window`, `frames`, `innerWidth`…) in test scripts are a collision hazard whenever
  the global is an own accessor; prototype-placed globals are shadowable and safe.

## 4. Verification

- Units: WindowOpen **26/26** (incl. the new
  `Window_ClosedLivesOnPrototypeAndVarDeclarationShadows` pin: prototype placement,
  getter answers `false` pre-shadowing, `var closed = 'shadow'` assignment works and
  shadows, aux-realm `window.closed` still reports real state false→true across
  `w.close()`), Dom **101/101** (P1 test green), Sandbox 8/8, DomAuthority 37/37,
  DocumentWrite 14/14, WindowObsoleteApi 1/1, S3 interop 8/8, S3 batch-5 8/8.
- Probe evidence (temporary test, since removed): `typeof Window === 'function'`;
  own `closed` descriptor on `Window.prototype` = yes, on globalThis = no;
  `window.closed` reads `false` through the chain; prototype chain walk finds the
  accessor on globalThis's direct prototype.
- WPT: open-close slice + canary after-runs — see §5 (filled at commit time).

## 5. WPT results (measured)

- open-close slice (`s4-b16-after-openclose.json`, all 33 tests reported): **9/33 pass —
  pass set identical to the batch-15 after-state** (closed-after-close,
  creating_browsing_context_test_01 4/4, 4× open-features-negative-*, 2×
  open-features-tokenization-*, open_initial_size). **Zero losses** from the prototype
  move; no WPT test asserts own-property descriptors on `closed` (grep-verified), so
  value-reads through the prototype chain are unaffected. (The run's `completed` flag is
  false — the process was killed by the program-wide broad-kill hazard after printing
  its final summary; all 33 test outcomes are present.)
- Canary (`s4-b16-after-canary.json`): **155/155 pass** — zero losses on the all-lane
  stratified sample.
