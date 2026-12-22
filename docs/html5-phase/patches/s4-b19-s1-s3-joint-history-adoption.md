# PR-S4-19b — Patch request to S1/S3: child parses adopt the joint SessionHistory (with context key)

Date: 2026-12-22 (post-Window 3)
From: S4 (Window, navigation & history)
Custody: `Lite/Parser.cs` (S1) `ParseChildPage` / `Lite/Scripting/JsEngine.cs` (S3)
adoption path. Evidence and ruling: `docs/html5-phase/rulings-batch-19.md` (R1/R3).
Depends on: PR-S4-19a (frame navigation wiring) landing first.

## Problem

Each iframe currently gets a **private** `SessionHistory` (created in the `JsHistory`
constructor, JsHistory.cs:22-23, seeded with the child URL) because `ParseChildPage`
(Parser.cs:1326) has no sessionHistory parameter and its call sites pass only
parentEngine/frameNode. The top-level context's shared list (BrowserWindow.cs:1072,
adopted via Parser.cs:1151) never sees frame navigations, so `history.length` in the
top context does not grow when frames navigate — the core joint-session-history
behavior (WPT `joint-session-history-only-fully-active.html` asserts the top length
grows when child/grandchild frames navigate).

## Requested change

Give `ParseChildPage` (and the dynamic frame re-parse path) a sessionHistory +
contextKey path so a child engine **adopts the unit's joint `SessionHistory`** instead
of keeping a private one — the same adoption the top level gets at Parser.cs:1151
(`sessionHistory?.AdoptFor(jsEngine, address)`), plus a stable key identifying which
browsing context the child is (the frame element's node key is the natural choice).

## Required companion model (S4 custody, offered)

Adoption is only safe together with the **per-context document-state model** in
`SessionHistory` (S4 custody): each joint entry must carry a document state *per
browsing context* (url, state object, owner engine), because
`joint-session-history-iframe-state.html` — which passes today on isolated lists —
asserts that a child's pushState does not change the parent's `history.state`. A naive
shared flat list regresses that test (rulings-batch-19 R1 has the full analysis).
S4 will implement the additive per-context `Entry` model (top-level behavior unchanged
when no context keys are in use) as soon as the adoption wiring exists to consume it.

## Sequencing

1. PR-S4-19a (frame navigation wiring) lands.
2. This adoption wiring lands; S4 lands the per-context Entry model + facade reads.
3. Traversal-across-contexts (a joint back/forward navigates every context to its
   document state in the target entry) — designed jointly once 1-2 are on main.
