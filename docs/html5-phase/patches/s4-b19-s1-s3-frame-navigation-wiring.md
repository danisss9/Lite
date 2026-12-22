# PR-S4-19a — Patch request to S1/S3: child-frame engine `OnNavigate` wiring (frame link navigation)

Date: 2026-12-22 (post-Window 3)
From: S4 (Window, navigation & history)
Custody: `Lite/Parser.cs` (S1) call sites / `Lite/Scripting/JsEngine.cs` (S3)
`SetParentContext`. Evidence and ruling: `docs/html5-phase/rulings-batch-19.md` (R2/R3).

## Problem

Link activation inside an iframe is a no-op: `JsElement` activation
(JsElement.cs:2073/2083) calls the **child** engine's `RequestNavigation`, which
enqueues `OnNavigate?.Invoke(request)` — and no child engine ever has `OnNavigate`
subscribed. Only top-level engines (BrowserWindow.cs:134/178/1221) and auxiliary
window.open engines (JsWindow.cs:340/392) subscribe. Result: clicking a link in a
frame, `location.assign` in a frame, or `history.go` cross-document in a frame all
silently do nothing.

## Evidence

WPT `html/browsers/history/joint-session-history/joint-session-history-only-fully-active.html`
times out because its chain needs `child1.html`'s `link.click()` to navigate the child
frame to `child2.html` (which then sets `data-child-loaded` via `window.frameElement`).
`window.frameElement` itself works (JsEngine.SetParentContext wires it).

## Requested change

When a child browsing context is wired to its parent (`SetParentContext`,
JsEngine.cs:2071, called from Parser.cs:510/1169/1306), subscribe the child engine's
`OnNavigate` to a frame-navigation handler that re-parses the frame through the
existing child-page pipeline.

**S4 offers the handler**: `JsWindow.NavigateFrame` (JsWindow.cs:398+, S4 custody)
already does exactly this re-parse for window.open-targeted frames (parent engine +
frame node, carries window.name, sets opener, queues the frame load event). It can be
generalized to serve as the child-`OnNavigate` handler — S4 will make that
generalization on our side once the subscription point is agreed.

## Why this order

Frame link navigation is the prerequisite for both the joint-session-history tests
(rulings-batch-19 R2) and the frame-document-identity queue item. Landing it first
gives every later history step real frame navigations to account.
