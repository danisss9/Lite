# Patch request S6-P1: URLUtils mixin on `a`/`area` elements

**To:** S2 (owner of `Lite/Scripting/Dom/JsElement.cs` in the 8-agent split)
**From:** S6 (Network, fetch & URL)
**Date:** 2026-12-18 (updated 2026-12-22 per integrator routing)
**Ruling:** `docs/html5-phase/rulings-batch-s6-1.md` §2

## Failing assertion

Every `url/a-element*.html` subtest fails because `href`, `protocol`, `host`,
`hostname`, `port`, `pathname`, `search`, `hash`, and `origin` are `undefined` on
`<a>` and `<area>` elements. Lane B measured this in HB8 (§4.2): there is no URLUtils
mixin on elements at all — `grep -rn URLUtils Lite/` returns nothing.

Example failure from the provisioned run:
```
assert_equals: href expected (string) "http://example.org/" but got (undefined) undefined
```

## Why the shared file must change

The URLUtils mixin (WHATWG URL §5.1, the 2014 snapshot REC §2.5.2 pins) is element
surface, but the delegation target — `JsUrl` — is S6's custody and already parses and
serialises correctly (this batch fixed the non-special-scheme serialisation). The
mixin members belong on the element wrapper, which is `JsElement.cs`.

## Requested change

Add to `JsElement` (for `a` and `area` tags only — those are the elements the URL
Standard defines URLUtils on):

```csharp
// URLUtils mixin (WHATWG URL §5.1) — delegates to JsUrl, parsed against the
// document base URL. Present on <a> and <area> only.
private JsUrl? UrlUtils =>
    Node.TagName is "A" or "AREA"
        ? new JsUrl(GetAttribute("href") ?? "", DocumentBaseUrl)
        : null;

public string protocol { get => UrlUtils?.protocol ?? ""; set { if (UrlUtils is { } u) { u.protocol = value; SyncHref(u); } } }
public string username { get => UrlUtils?.username ?? ""; set { ... } }
public string password { get => UrlUtils?.password ?? ""; set { ... } }
public string host { get => UrlUtils?.host ?? ""; set { ... } }
public string hostname { get => UrlUtils?.hostname ?? ""; set { ... } }
public string port { get => UrlUtils?.port ?? ""; set { ... } }
public string pathname { get => UrlUtils?.pathname ?? ""; set { ... } }
public string search { get => UrlUtils?.search ?? ""; set { ... } }
public string hash { get => UrlUtils?.hash ?? ""; set { ... } }
public string origin { get => UrlUtils?.origin ?? ""; }
```

Where `SyncHref(u)` writes `u.href` back to the element's `href` content attribute
(the mixin's setters are live: mutating `a.pathname` updates the `href` attribute).

## Sized impact

~34 `url/a-element*` cases × ~200 subtests each, plus the `url/url-tojson.any.js`
and `url/urlsearchparams-*` cases that are already passing (must not regress).

## Verification

S6 will re-run `^url/` against the owner's commit before closing the next batch.
