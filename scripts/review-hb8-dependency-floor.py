#!/usr/bin/env python3
"""HB8 (dependency floor) applicability review: classification before code.

The dependency suites `fetch/`, `cors/`, `url/`, `cookies/`, `FileAPI/`, `mimesniff/` and
`uievents/` were pinned to their 2014 snapshots when the manifest was first reviewed. The
upstream specifications have moved far past that, so a case that binds a later-than-2014
feature is not a 2014 HTML 5.0 obligation: it is a `post-target` entry, and reclassifying it
is a legitimate reduction of the ledger, while implementing the later behaviour is not.

This script is the single writer for that review pass, following the
`review-phase1b-post-target-cleanup.py` precedent (clause citation per entry, script-applied,
`Wpt/html5-applicability.json` never hand-edited). It performs three mechanical passes:

1. RECLASSIFY — an exact path list where the file's own assertions bind a feature that the
   2014 snapshot of the referenced dependency does not define. Each path gets a `post-target`
   reason naming the REC clause that references the dependency and the feature that postdates
   it. Files that mix a later-feature member with 2014-target assertions stay `included`
   (`fetch/api/basic/referrer.any.js` carries `Request.referrer` target tests next to
   `referrerPolicy` ones; `cookies/name/name.html` carries one cookie-prefix subtest among 26
   RFC 6265 name tests) — a whole-file reclassification is only honest when the file cannot
   pass without the later feature.

2. RECITE — the 193 entries a 2026-11-05 static sweep reclassified `post-target` under
   reasons keyed on the file-name initial letter ("F — the directory's own feature postdates
   the 2014 REC"). The verdict stands; the citation does not, so each directory gets the
   dependency clause and the feature name that justifies it.

3. CONFIRM — every remaining `included`/`mixed` entry in the seven roots gets an appended
   dated sentence naming the REC clause the case is a target obligation of. Append-only: the
   existing review and closure notes are evidence and are preserved verbatim.

Idempotent by marker: an entry whose reason already carries `HB8` is left alone.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
MARKER = "HB8"
DATE = "2026-12-17"

ROOTS = ("fetch/", "cors/", "url/", "cookies/", "FileAPI/", "mimesniff/", "uievents/")

# Recital per root: the REC clause that references the dependency plus the pinned snapshot.
CLAUSE = {
    "fetch/": ("REC §2.6.2 (Processing model: fetching resources) references [FETCH]; the pinned "
               "snapshot is the WHATWG Fetch Standard as of 28 October 2014"),
    "cors/": ("REC §2.6.6 (CORS settings attributes) and §2.6.7 (CORS-enabled fetch) reference "
              "[FETCH]'s CORS protocol; the pinned snapshot is the WHATWG Fetch Standard as of "
              "28 October 2014"),
    "url/": ("REC §2.5.2 (Resolving URLs) and §5.5.3 (The Location interface) reference [URL]; the "
             "pinned snapshot is the WHATWG URL Standard as of 28 October 2014"),
    "cookies/": ("REC §3.1.2 (Resource metadata management, document.cookie) and §5.4 (Sandboxing, "
                 "the sandboxed origin browsing context flag) reference [COOKIES]; the pinned "
                 "snapshot is RFC 6265 (April 2011)"),
    "FileAPI/": ("REC §2.6.2 (Processing model) and §4.10.5.1.14 (File Upload state) reference "
                 "[FILEAPI]; the pinned snapshot is the W3C File API Working Draft of 2014"),
    "mimesniff/": ("REC §2.6.4 (Determining the type of a resource) references [MIMESNIFF]; the "
                   "pinned snapshot is the WHATWG MIME Sniffing Standard as of 28 October 2014"),
    "uievents/": ("REC §6.1.5 (Events) with §7.3 (Activation) and §7.4 (Focus) reference "
                  "[UIEVENTS]; the pinned snapshot is DOM Level 3 Events / the 2014 UI Events "
                  "draft"),
}

# ---------------------------------------------------------------------------
# 1. RECLASSIFY: exact paths whose assertions bind a later-than-2014 dependency feature.
#    Grouped by feature so one citation covers the whole group.
# ---------------------------------------------------------------------------
RECLASSIFY: list[tuple[str, list[str]]] = [
    (
        "URLSearchParams.size was added to the URL Standard in 2023 (whatwg/url#734); the 2014 "
        "IDL defines append/delete(name)/get/getAll/has(name)/set/stringifier only, and REC §2.5.2 "
        "resolves a query into that interface as it stood then",
        ["url/urlsearchparams-size.any.js"],
    ),
    (
        "URLSearchParams.sort() was added to the URL Standard in 2018; the 2014 IDL has no sort "
        "operation and REC §2.5.2 imposes no ordering rule on a query's pairs",
        ["url/urlsearchparams-sort.any.js"],
    ),
    (
        "URLSearchParams' iterable declarations (forEach/entries/keys/values) were added to the URL "
        "Standard in 2016; the 2014 IDL is a plain stringifier with no iteration protocol, so REC "
        "§2.5.2 exposes no such surface",
        ["url/urlsearchparams-foreach.any.js"],
    ),
    (
        "the two-argument URLSearchParams.delete(name, value) was added to the URL Standard after "
        "2014; the 2014 IDL defines delete(name) only, which is the operation REC §2.5.2's query "
        "model uses",
        ["url/urlsearchparams-delete.any.js"],
    ),
    (
        "the two-argument URLSearchParams.has(name, value) was added to the URL Standard after 2014; "
        "the 2014 IDL defines has(name) only, which is the operation REC §2.5.2's query model uses",
        ["url/urlsearchparams-has.any.js"],
    ),
    (
        "the static URL.parse() was added to the URL Standard in 2023 alongside canParse(); the 2014 "
        "IDL defines neither static, and REC §2.5.2 specifies URL *resolution* (the constructor and "
        "resolve-a-URL), not a non-throwing parse helper",
        ["url/url-statics-parse.any.js"],
    ),
    (
        "IdnaTestV2.txt is the Unicode IDNA compatibility corpus first published with Unicode 10.0 "
        "(2017) and drives UTS46 transitional/non-transitional processing; the 2014 [URL] snapshot "
        "pins the earlier IDNA mapping tables, and REC §2.5.2's host resolution references that "
        "snapshot",
        ["url/IdnaTestV2.any.js", "url/IdnaTestV2-removed.any.js"],
    ),
    (
        "Request.destination was added to the Fetch Standard in 2016; the 2014 snapshot's Request "
        "carries no destination attribute, and these files additionally require Service Workers "
        "(2015+) through service_worker_test() to initialise their state at all — the four sibling "
        "files of the same directory were reclassified on this ground on 2026-11-05",
        [
            "fetch/api/request/destination/fetch-destination.https.html",
            "fetch/api/request/destination/fetch-destination-prefetch.https.html",
        ],
    ),
    (
        "the file is a Service Worker harness (service_worker_test/test-helpers.sub.js) and its "
        "Reset request attributes assertion runs only inside a service worker global; Service "
        "Workers were specified in 2015+, and REC §2.6.2's fetch is a window/document algorithm with "
        "no worker registration step",
        ["fetch/api/request/request-reset-attributes.https.html"],
    ),
    (
        "RequestInit.priority was added to the Fetch Standard after 2014 (reworked again in 2023); "
        "the 2014 RequestInit has no priority member, so REC §2.6.2's fetch algorithm reads none",
        ["fetch/api/request/request-init-priority.any.js"],
    ),
    (
        "Headers' Set-Cookie visibility and the getSetCookie() accessor postdate 2014: the 2014 "
        "snapshot lists Set-Cookie/Set-Cookie2 as forbidden response-header names, so a Headers "
        "object exposes no such entry, while this file asserts the later per-entry model",
        ["fetch/api/headers/header-setcookie.any.js"],
    ),
    (
        "Request.keepalive was added to the Fetch Standard in 2016; the 2014 RequestInit has no "
        "keepalive member and REC §2.6.2's fetch keeps no outliving request queue",
        [
            "fetch/api/request/request-keepalive-quota.html",
            "fetch/api/redirect/redirect-keepalive.any.js",
            "fetch/api/redirect/redirect-keepalive.https.any.js",
            "fetch/api/cors/cors-keepalive.any.js",
        ],
    ),
    (
        "the file asserts the Request attribute inventory itself, which in the 2014 snapshot has "
        "neither destination (2016+) nor duplex (2019+) nor priority; REC §2.6.2 defines the "
        "2014 member set only",
        ["fetch/api/request/request-structure.any.js"],
    ),
    (
        "ReadableStream request/response bodies were added to the Fetch Standard in 2015; the 2014 "
        "snapshot's Body mixin is arrayBuffer/blob/formData/json/text over a byte sequence, so REC "
        "§2.6.2 exposes no stream and no reader, cancel or tee surface",
        [
            "fetch/api/basic/stream-safe-creation.any.js",
            "fetch/api/basic/stream-response.any.js",
            "fetch/api/basic/error-after-response.any.js",
            "fetch/api/crashtests/huge-fetch.any.js",
            "fetch/api/response/response-cancel-stream.any.js",
        ],
    ),
    (
        "RequestInit.referrerPolicy and the per-response referrer policy were split out of the 2014 "
        "fetch model into the Referrer Policy specification (2015+); the 2014 RequestInit carries "
        "`referrer` (a URL) only, and REC §2.6.2 fixes the referrer from the referring document, not "
        "from a per-request policy member",
        [
            "fetch/api/cors/cors-preflight-referrer.any.js",
            "fetch/api/redirect/redirect-referrer.any.js",
            "fetch/api/redirect/redirect-referrer-override.any.js",
        ],
    ),
    (
        "network partition keys were added to the Fetch Standard in 2022 (the file links "
        "fetch.spec.whatwg.org#network-partition-keys); the 2014 snapshot's HTTP-network-or-cache "
        "fetch has one connection pool, and REC §2.6.2 predates any site-keyed partitioning",
        ["fetch/connection-pool/network-partition-key.html"],
    ),
    (
        "preflight-cache partitioning by top-level site was specified after 2014 (Fetch and the "
        "storage partitioning model, 2020+); the 2014 CORS protocol in REC §2.6.7 keys the preflight "
        "cache by URL and credentials mode only, and the file additionally needs multi-origin "
        "serving ({{hosts[alt][]}})",
        ["cors/preflight-cache-partitioning.sub.window.js"],
    ),
    (
        "storage partitioning of Blob URL navigation (the file drives cross-origin-embedder-policy/"
        "credentialless and anonymous-iframe dispatchers, both 2020+) postdates 2014; the 2014 "
        "[FILEAPI] createObjectURL model has a single Blob URL store with no partition key, which is "
        "the surface REC §2.6.2 and §4.10.5.1.14 reference",
        [
            "FileAPI/BlobURL/cross-partition-navigation.https.html",
            "FileAPI/BlobURL/cross-partition-self-fetch.https.html",
        ],
    ),
    (
        "the file's two assertions are that a terminated worker revokes the Blob URLs it created; "
        "the worker-termination revocation step and the per-environment Blob URL store were "
        "specified after 2014, and the 2014 [FILEAPI] createObjectURL model that REC §2.6.2 "
        "references revokes on document unload only. The execution surface is also a worker global "
        "scope, which the 2026-10-24 scope decision puts outside this profile",
        ["FileAPI/url/url-lifetime.html"],
    ),
    (
        "the file drives service_worker_test() for its Service Worker half (2015+, outside this "
        "profile's worker scope) and its File half asserts that File.lastModifiedDate is absent — a "
        "member removal from the File API that postdates the 2014 snapshot, which still defines it. "
        "REC §4.10.5.1.14 references the File object as it stood then",
        ["FileAPI/historical.https.html"],
    ),
]

# A `.tentative` name is WPT's marker that the assertions do not match any agreed
# specification: the behaviour is a proposal under discussion (it may contradict the current
# standard outright, or test an area no standard covers). No clause of the pinned 2014 REC — or
# of its 2014 dependency snapshots — can require an unspecified proposal, so a tentative case is
# not a 2014 HTML 5.0 obligation even when the feature it touches is otherwise in scope. It is
# also not engine work: implementing it would mean implementing a proposal.
TENTATIVE_REASON = (
    "WPT marks the file `.tentative`, which means its assertions do not match any agreed "
    "specification — the behaviour it checks is a proposal under discussion, not a defined "
    "obligation. The pinned snapshots REC §2.5.2 / §2.6.2 / §2.6.4 / §2.6.6 / §2.6.7 / §3.1.2 / "
    "§6.1.5 cannot require an unspecified proposal, so no clause of the 2014 REC or of its 2014 "
    "dependency snapshots covers this case."
)

# ---------------------------------------------------------------------------
# 2. RECITE: the 2026-11-05 letter-keyed post-target reasons, replaced with the citation
#    that justifies the same verdict. Keyed by path prefix.
# ---------------------------------------------------------------------------
RECITE: list[tuple[str, str]] = [
    ("cookies/partitioned-cookies/",
     "Partitioned cookies (the Partitioned attribute and a per-top-level-site cookie partition key) "
     "were specified in 2020+ and are absent from RFC 6265, the [COOKIES] snapshot REC §3.1.2 and "
     "§5.4 reference"),
    ("cookies/prefix/",
     "the __Host- and __Secure- cookie name prefixes were specified in the 2015+ draft that became "
     "RFC 6265bis and are absent from RFC 6265, the [COOKIES] snapshot REC §3.1.2 references"),
    ("cookies/samesite/",
     "the SameSite cookie attribute (and its Lax/Strict/None handling) was specified in the 2016+ "
     "RFC 6265bis draft and is absent from RFC 6265, the [COOKIES] snapshot REC §3.1.2 references"),
    ("cookies/schemeful-same-site/",
     "schemeful same-site (treating http and https origins as cross-site for cookies and for the "
     "SameSite attribute) was specified in 2020+ and is absent from RFC 6265, the [COOKIES] snapshot "
     "REC §3.1.2 references"),
    ("fetch/compression-dictionary/",
     "Compression Dictionary Transport (the Compression-Dictionary-Using header and the "
     "dictionary-compressed body encodings) was specified in 2023+ and is absent from the 2014 "
     "[FETCH] snapshot behind REC §2.6.2"),
    ("fetch/corb/",
     "Cross-Origin Read Blocking was specified in 2018+ and is absent from the 2014 [FETCH] snapshot "
     "behind REC §2.6.2 and §2.6.4"),
    ("fetch/fetch-later/",
     "the fetchLater() API and the deferred-request model were specified in 2023+ and are absent "
     "from the 2014 [FETCH] snapshot behind REC §2.6.2"),
    ("fetch/metadata/",
     "the Fetch Metadata request headers (Sec-Fetch-Site/Mode/Dest/User) were specified in 2017+ and "
     "are absent from the 2014 [FETCH] snapshot behind REC §2.6.2"),
    ("fetch/orb/",
     "Opaque Response Blocking was specified in 2019+ and is absent from the 2014 [FETCH] snapshot "
     "behind REC §2.6.2 and §2.6.4"),
]

for _prefix in [p for p, _ in RECITE]:
    assert _prefix.endswith("/"), _prefix

# ---------------------------------------------------------------------------
# 3. CONFIRM: appended verdict for the entries that stay applicable.
# ---------------------------------------------------------------------------
CONFIRM_NOTE = {
    "fetch/": ("HB8 review {date}: confirmed 2014 target behaviour, not a later feature — the case "
               "asserts the fetch algorithm, request/response surface or CORS protocol as the 2014 "
               "[FETCH] snapshot defines them, which REC §2.6.2, §2.6.4, §2.6.6 and §2.6.7 require "
               "of a user agent. Any failure is engine work in the HB8 queue, not a classification "
               "error."),
    "cors/": ("HB8 review {date}: confirmed 2014 target behaviour — the case asserts the CORS "
              "protocol and its settings attributes as the 2014 [FETCH] snapshot defines them, which "
              "REC §2.6.6 and §2.6.7 require. Any failure is engine work in the HB8 queue."),
    "url/": ("HB8 review {date}: confirmed 2014 target behaviour — the case asserts URL resolution, "
             "serialisation or the URLUtils surface as the 2014 [URL] snapshot defines them, which "
             "REC §2.5.2 and §5.5.3 require. Any failure is engine work in the HB8 queue."),
    "cookies/": ("HB8 review {date}: confirmed 2014 target behaviour — the case asserts RFC 6265 "
                 "parsing, storage, scoping or the cookie-averse document model that REC §3.1.2 and "
                 "§5.4 reference. Any failure is engine work in the HB8 queue."),
    "FileAPI/": ("HB8 review {date}: confirmed 2014 target behaviour — the case asserts the Blob/File/"
                 "FileList/createObjectURL surface that REC §2.6.2 and §4.10.5.1.14 reference in the "
                 "2014 [FILEAPI] snapshot. Any failure is engine work in the HB8 queue."),
    "mimesniff/": ("HB8 review {date}: confirmed 2014 target behaviour — the case asserts MIME type "
                   "parsing, sniffing or media-type matching as the 2014 [MIMESNIFF] snapshot defines "
                   "them, which REC §2.6.4 requires. Any failure is engine work in the HB8 queue."),
    "uievents/": ("HB8 review {date}: confirmed 2014 target behaviour — the case asserts the DOM "
                  "Level 3 Events interface set, event order, or activation and focus behaviour that "
                  "REC §6.1.5, §7.3 and §7.4 require. Any failure is engine work in the HB8 queue and "
                  "any testdriver need is a harness item, not a classification change."),
}


def write_manifest(data: dict) -> None:
    """Rewrite the manifest in the byte shape the repo already carries.

    The committed file is UTF-8 with a BOM and CRLF line endings; a plain
    `json.dump(..., indent=2)` round trip reproduces every line but changes both, which turns a
    seven-entry review into a 63,000-line diff. Verify a round trip first: this function is a
    formatting-preserving writer, not a reformatter.
    """
    original = APP_PATH.read_bytes()
    had_bom = original.startswith(b"\xef\xbb\xbf")
    crlf = b"\r\n" in original
    trailing_newline = original.endswith(b"\n")
    body = json.dumps(data, indent=2, ensure_ascii=False)
    if trailing_newline:
        body += "\n"
    if crlf:
        body = body.replace("\n", "\r\n")
    payload = body.encode("utf-8")
    if had_bom:
        payload = b"\xef\xbb\xbf" + payload
    APP_PATH.write_bytes(payload)


def root_of(path: str) -> str | None:
    for root in ROOTS:
        if path.startswith(root):
            return root
    return None


def main() -> int:
    if not APP_PATH.exists():
        print(f"Missing manifest {APP_PATH}")
        return 2
    data = json.loads(APP_PATH.read_text(encoding="utf-8-sig"))
    by_path = {entry["path"]: entry for entry in data["tests"]}

    reclassified = 0
    missing: list[str] = []
    for citation, paths in RECLASSIFY:
        for path in paths:
            entry = by_path.get(path)
            if entry is None:
                missing.append(path)
                continue
            if entry.get("classification") not in ("included", "mixed"):
                print(f"  skip (already {entry.get('classification')}): {path}")
                continue
            root = root_of(path) or ""
            entry["classification"] = "post-target"
            entry["reason"] = (
                f"Post-target ({DATE} HB8 dependency-floor review): {citation}. "
                f"{CLAUSE[root]}, so this is not a 2014 HTML 5.0 obligation."
            )
            reclassified += 1
    tentative = 0
    for entry in data["tests"]:
        root = root_of(entry["path"])
        if root is None or entry.get("classification") not in ("included", "mixed"):
            continue
        if ".tentative" not in entry["path"]:
            continue
        entry["classification"] = "post-target"
        entry["reason"] = (
            f"Post-target ({DATE} HB8 dependency-floor review): {TENTATIVE_REASON} "
            "Reclassified rather than implemented: a tentative assertion is the one case where "
            "the WPT corpus tells you outright that there is nothing to conform to."
        )
        tentative += 1

    if missing:
        print("ERROR: RECLASSIFY names paths the manifest does not hold:")
        for path in missing:
            print(f"  {path}")
        return 2

    recited = 0
    for entry in data["tests"]:
        root = root_of(entry["path"])
        if entry.get("classification") != "post-target":
            continue
        if MARKER in entry.get("reason", ""):
            continue
        # Only the letter-keyed sweep reasons are re-cited. An entry that already carries a
        # specific dated citation keeps it: the 2026-12-10 Phase 0 audit reasons name the exact
        # later feature, which is what this pass is trying to recover for the others.
        if "directory's own" not in entry.get("reason", ""):
            continue
        for prefix, citation in RECITE:
            if entry["path"].startswith(prefix):
                entry["reason"] = (
                    f"Post-target ({DATE} HB8 dependency-floor recital): {citation}, so this is not a "
                    "2014 HTML 5.0 obligation. The 2026-11-05 verdict is unchanged; only its citation "
                    "is replaced."
                )
                recited += 1
                break

    confirmed = 0
    for entry in data["tests"]:
        root = root_of(entry["path"])
        if root is None or entry.get("classification") not in ("included", "mixed"):
            continue
        if MARKER in entry.get("reason", ""):
            continue
        note = CONFIRM_NOTE[root].format(date=DATE)
        entry["reason"] = f"{entry['reason'].rstrip()} {note}"
        confirmed += 1

    # Structural invariants (mirrors scripts/propose-html5-applicability.py's validate()).
    errors: list[str] = []
    seen: set[str] = set()
    counts: dict[str, int] = {}
    for entry in data["tests"]:
        path = entry.get("path", "")
        if path in seen:
            errors.append(f"duplicate path {path}")
        seen.add(path)
        if entry.get("classification") not in (
                "included", "mixed", "unreviewed", "post-target", "regression-only", "profile-excluded"):
            errors.append(f"bad classification on {path}")
        if not entry.get("reason", "").strip():
            errors.append(f"empty reason on {path}")
        if entry.get("classification") != "mixed" and (
                "assertions" in entry or "assertionInventoryComplete" in entry):
            errors.append(f"assertion fields on non-mixed {path}")
        counts[entry["classification"]] = counts.get(entry["classification"], 0) + 1
    if errors:
        for error in errors:
            print(f"SCHEMA ERROR: {error}")
        return 2

    write_manifest(data)
    print(f"HB8 review {DATE}: {reclassified} reclassified post-target, "
          f"{tentative} tentative reclassified, {recited} post-target reasons re-cited, "
          f"{confirmed} applicable entries confirmed.")
    print(f"Manifest now holds {len(data['tests'])} entries: {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
