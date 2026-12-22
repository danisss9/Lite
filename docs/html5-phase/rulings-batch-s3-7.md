# Rulings — batch S3-7 (P1: seven getter-only own globalThis accessors → Window.prototype)

Date: 2026-12-22 (program clock). Agent: **S3 Script engine & events**.
Branch: `vibe/you-are-s3-script-engine-events` @ `97b0f68f` (post-Integration-Window-1 main
`7a4d2583` + batches 6). Scope: the P1 audit finding routed by the coordinator — seven
getter-only **own globalThis** accessors in `JsEngine.cs` (S3 custody) with the same
silent-no-op collision class as the `window.closed` dialog P1 (rulings-batch-s3-6.md §5).

## 1. Ruling (written before the fix)

### R1 — The collision class and the seven accessors — ruling: **engine defect, target**

S4's audit (coordinator message, P1) listed exactly seven getter-only own `globalThis`
accessors in my custody. Audit re-verified on `97b0f68f` by grep
(`defineProperty(globalThis` in `Lite/Scripting/JsEngine.cs`): **exactly these seven, no
others** —

| global | was defined at (pre-fix) | getter source |
|---|---|---|
| `frames` | JsEngine.cs ctor (`__getFrames`) | `GetFrameProxies(engine)` |
| `innerWidth` | InterfaceBootstrap shim (`__innerWidth`) | `_jsWindow.innerWidth` |
| `innerHeight` | InterfaceBootstrap shim (`__innerHeight`) | `_jsWindow.innerHeight` |
| `scrollX` | InterfaceBootstrap shim (`__scrollX`) | `_jsWindow.scrollX` |
| `scrollY` | InterfaceBootstrap shim (`__scrollY`) | `_jsWindow.scrollY` |
| `pageXOffset` | InterfaceBootstrap shim (aliases `__scrollX`) | `_jsWindow.scrollX` |
| `pageYOffset` | InterfaceBootstrap shim (aliases `__scrollY`) | `_jsWindow.scrollY` |

The other ~75 `SetValue` globals are own **data** properties — a top-level `var` assignment
overwrites them (no silent no-op), so they are NOT in this collision class (same conclusion
S4 reached for their own batch-12/14 globals: opener, name, close, captureEvents,
releaseEvents all writable data properties).

**Mechanism (ruling: target — WebIDL placement, REC §6.1 Window interface attributes):**
an own getter-only accessor cannot be shadowed by a top-level `var <name>` declaration —
the sloppy-mode assignment silently no-ops and reads keep returning the getter. This is
exactly the `window.closed` dialog P1 class (rulings-batch-s3-6.md §5, root-caused by
bisect to S4's batch-14 own-accessor registration; S4 fixed theirs in batch-16 commit
`69b7c5fc` by moving `closed` to `Window.prototype` via a static-ctor `JsEngine.OnCreated`
subscription). WebIDL places these attributes on the **Window interface**; with
`Object.setPrototypeOf(globalThis, Window.prototype)` (lite/window-properties.js,
JsEngine.cs) a **prototype** accessor is shadowed by global var/function declarations
exactly as in real browsers. **Fix: move all seven to `Window.prototype` using S4's
batch-16 OnCreated pattern** (the coordinator designated that commit as the reference
implementation, var-shadowing pin pattern included).

### R2 — Placement vehicle — ruling: static-ctor `OnCreated` subscription, not in-place retarget

Two placement options were evaluated:

- **In-place retarget inside the existing bootstrap** — rejected: the `frames`
  defineProperty ran in the ctor (pre-fix line 382) BEFORE `InterfaceBootstrap` executes
  (line 595) creates the `Window` global, so `Window.prototype` does not exist yet at that
  point; the six dimension/scroll defineProperty lines sit inside the `InterfaceBootstrap`
  string where `Window.prototype` does exist, but splitting the seven across two mechanisms
  invites drift.
- **Static-ctor `OnCreated` subscription** (S4's `69b7c5fc` pattern) — **adopted**: one
  place for all seven, runs after the full bootstrap (`Window.prototype` exists, prototype
  chain wired) and before any page script; every engine is created through
  `JsEngine.Create`, which fires `OnCreated` exactly once (verified: `new JsEngine(` appears
  only inside `Create`; all parse paths — Parser.cs:499, Parser.cs:1145 — call `Create`).
  The getters close over their own engine (explicit carry, no ambient `Instance` reads).

**Interaction hazards checked before editing:**

1. **HostShim `frames` fallback (pre-fix line 997)** — `if (!('frames' in globalThis))
   globalThis.frames = globalThis;`. Today this branch is DEAD (the ctor's own accessor at
   line 382 always exists before HostShim runs at line 581). After moving registration to
   `OnCreated` it would FIRE and create an own data property that shadows the new prototype
   accessor → **removed**, with a comment (nothing reads `frames` during bootstrap —
   grep-verified across all bootstrap strings).
2. **Other `OnCreated` subscribers** — `AuxiliaryBrowsingContexts` (static ctor, sets
   name/opener only), `WptRunner.Hook` (subscribes `ScriptExecuted`), `RecaptchaTests`
   (test-scoped): none read any of the seven globals inside their callbacks, so
   subscription order is irrelevant.
3. **Named-access filter** (lite/window-properties.js `__lite_addWindowName`): skips names
   already on `Window.prototype` — after the move, a named element called e.g. `innerWidth`
   is skipped at the filter instead of being shadowed later by an own global; the readable
   value is identical either way (the dimension getter wins both before and after).
   Spec-correct direction (named properties must not override interface members).
4. **Enumerability** — `Object.defineProperty` defaults keep all seven non-enumerable,
   exactly as the own accessors were; `for..in` / `Object.keys` surfaces unchanged.
5. **Temp getter globals** (`__getFrames`, `__innerWidth`, …) — moved into the
   subscription and `delete`d after the defineProperty calls (S4's pattern); previously
   they leaked as permanent globals. No bootstrap string references them outside the
   removed defineProperty lines (grep-verified).

### R3 — Out of scope (recorded, not fixed here)

- `window.length` (HostShim fallback `= 0`) and `parent`/`top`/`name` fallbacks: own **data**
  properties — not the silent-no-op class; live-`length` semantics are a separate
  approximation question, not this P1.
- The dialog P1 itself (`DomTests.Dialog_ShowCloseAndReturnValue`) remains red on this
  branch — it is S4's `closed` accessor, fixed on S4's branch (`69b7c5fc` + docs `81b0201d`),
  pending merge. Confirmed still the ONLY DomTests failure after this batch (36/37; the
  failure is byte-identical to the pre-batch one).
- Prototype-level member projection for host-backed interfaces generally, wrapper identity,
  and the interface-vs-constructor era-split pattern remain with the §4.6 design review
  (`design-prototype-projection.md`) — this batch applies only the placement precedent S4
  already landed and the coordinator designated as reference.

## 2. Implementation (JsEngine.cs, S3 custody — one file)

1. Ctor: removed the `__getFrames` SetValue + `defineProperty(globalThis,'frames',…)` line
   and the four `__innerWidth/__innerHeight/__scrollX/__scrollY` SetValue lines; comment
   points at the subscription.
2. `InterfaceBootstrap` string: removed the six `defineProperty(globalThis, …)` lines for
   innerWidth/innerHeight/scrollX/scrollY/pageXOffset/pageYOffset; comment records the move.
3. `HostShim` string: removed the dead `frames` fallback line (hazard R2.1).
4. New `static JsEngine()` subscribing to `OnCreated`: SetValue the five getter funcs
   closing over `engine`, one `Execute` defining all seven on `Window.prototype`
   (`lite/window-prototype-accessors.js`), then `delete` the five temp globals; wrapped in
   try/catch so a globals failure cannot break engine creation (S4's pattern).

## 3. Pins — `Html5BatchS3Batch7Tests` (5 tests, both-ways)

- `WindowPrototypeAccessors_LiveOnPrototypeNotOwnGlobal` — all seven: own on
  `Window.prototype`, NOT own on `globalThis`.
- `WindowPrototypeAccessors_StillAnswerReads` — no shadowing declaration: 800/600/0/0/0/0,
  `typeof frames === 'object'`, `window.X === X` through the chain.
- `WindowPrototypeAccessors_VarDeclarationShadows` — the P1 pin: `var innerWidth/
  scrollX/frames = 'shadow-*'` assignments take effect and shadow through both read paths;
  undeclared `innerHeight` still answers 600 via the prototype getter.
- `WindowPrototypeAccessors_FunctionDeclarationShadows` — `function pageYOffset(){}`
  shadows (global function declarations redefine configurable properties in both eras;
  preservation pin — passed pre-fix too, recorded as such).
- `WindowPrototypeAccessors_FramesStillProjectsIframes` — `frames[0]`, `frames['childWin']`
  and their identity still project the child context post-move.

**Both-ways pre-fix measurement** (JsEngine.cs reverted only, via saved patch +
`git checkout --`; new test file compiles against the pre-fix tree): 3 passed / 2 failed —
placement pin read the exact inverse (`noproto/own` × 7) and the var-shadowing pin read
`800|800|0|0|[object Object]|[object Object]` — the assignments silently no-oped and reads
kept returning the live getters, i.e. the P1 class reproduced verbatim. Post-fix: **5/5**.

## 4. Verification

All runs on the batch tree (JsEngine.cs fix + pins + this doc), quiet during every run:

- **Pins** `Html5BatchS3Batch7Tests`: **5/5 pass** (pre-fix both-ways: 3/5 with the exact
  P1 signature — see §3).
- **Preserved pins**: batch-5 **8/8**, batch-6 **10/10**, iterable host objects **10/10**,
  Image **3/3**, S3 events **14/14**, interop patch **8/8**.
- **Related units**: WindowOpen **18/18**, Iframe **22/22**, Sandbox **8/8**,
  TestDriverSequence **4/4**. DomTests **36/37** — the single failure is
  `Dialog_ShowCloseAndReturnValue`, the known S4-custody `closed` P1 (rulings-batch-s3-6.md
  §5; fixed on S4's branch `69b7c5fc`, pending merge), byte-identical to its pre-batch
  failure — not introduced by this batch.
- **Canary** (`artifacts/s3-canary-b7.json`, completed: True): **155/155 reviewed passed;
  baseline 58/58 in-scope held — 0 regressed, 0 missing** (identical to batch 6's canary).
- **dom/events cluster** (`artifacts/s3-run-b7.json`, completed: True): **50/138 reviewed
  passed; baseline 30/30 held — 0 regressed, 0 missing**; per-path outcomes **identical to
  batch 6's final report** (`s3-run-final.json`, 138 paths, 0 diffs).
- **ES2020 supervisor** (`scripts/run-es2020.py --require-ready`, report dir
  `artifacts/es2020/20261222T190353Z-25812`): **green on the committed quiet tree**
  (`5524aeec`) — host exit 0, all eight test262 shards exit 0, readiness exit 0
  (gating), every report `completed: True`. K1 scheduling untouched by this change
  (the subscription only adds prototype accessors at engine creation).

## 5. Design-review cross-reference

`docs/html5-phase/design-prototype-projection.md` updated: the prototype-placement agenda
item now cites S4's batch-16 `69b7c5fc` (closed) AND this batch (seven Window attributes)
as the landed precedent pair for "interface attributes live on the interface prototype,
not as own globals" — the position statement's recommendation is now backed by two landed
instances instead of one.
