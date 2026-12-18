# Lane B — environment

Browsing contexts, navigation, forms, editing and the dependency suites as HTTP-visible
user-agent behaviour. K3 (`window.open`, joint session history, frame document identity across
open/close), form submission and constraint validation, `fetch`/CORS/cookies/File API, hit
testing and focus, plus the evidence harness those need.

## Custody

`Lite/BrowserWindow.cs`, `Lite/Interaction/**`, `Lite/Network/**`,
`Lite/Models/{DocumentState,Page,HitRegion}.cs`, and in `Lite/Scripting/Dom/`: `JsWindow`,
`JsWindowProxy`, `JsHistory`, `SessionHistory`, `JsLocation`, `JsNavigator`, `JsWorker`,
`JsXmlHttpRequest`, `JsFetch`, `JsUrl`, `JsUrlSearchParams`, `JsStorage`, `JsMessageChannel`,
`JsPluginArray`, `JsBlob`, `JsFormData`, `JsFileList`, `JsSelection`, `EditingCommands`,
`JsStyle`, `JsStyleSheet`.

## Queue

`artifacts/lanes/html5/B.terms` / `B.txt` / `B-pass.txt`. Order:

1. K3 browsing contexts and session history (`html/browsers/**`) — the largest cheap cluster
2. the dependency suites — `cookies`, `url`, `FileAPI`, `uievents`, `mimesniff`, `fetch`, `cors`;
   each entry checked against the 2014 dependency snapshot first, with later bindings moved to
   `post-target` and given a reason
3. forms: `valueAsDate`, email/IDN validity, color and number formatting, activation and event
   order, cloning steps, submission encodings, constraint validation, keygen
4. focus and hit testing (`html/interaction/focus`)
5. editing/selection and drag-and-drop behind testdriver automation

The editing block (`editing/**`, `html/editing/**`, `selection/**`) is the designated
transferable package: if this lane is a wave behind after browsers, it moves to C by the plan's
§3.3 rule.

## Rules this lane carries

- Nothing here may be "fixed" by weakening the harness: a `manual-pending` or `unsupported`
  route is a decision with a reason, never a pass.
- Testdriver cases must run unattended in CI before their family flips.
- This lane also owns the rotating duty work when it is its turn: triage every
  `crash`/`timeout`/`empty`/`unsupported` outcome, and keep the K4 capture tool moving.

## Ruling log

| Date | Batch | Family | Judgement | Result |
| --- | --- | --- | --- | --- |
| — | — | — | — | — |
