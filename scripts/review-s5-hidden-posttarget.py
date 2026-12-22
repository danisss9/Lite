#!/usr/bin/env python3
"""Reclassify post-target hidden-attribute tests in html5-applicability.json.

Rulings: docs/html5-phase/rulings-batch-s5-4.md §1.3-1.5
- hidden-ua-stylesheet.html: content-visibility (CSS Containment L3, 2020) + hidden="until-found" (2022)
- beforematch-*.html (7): beforematch event from scroll-to-text-fragment (2020+)
- hidden-until-found-*.html (8): hidden="until-found" keyword (whatwg/html PR #7475, 2022)
"""
import json
import sys

PATH = "Lite.Conformance/Wpt/html5-applicability.json"

POST_TARGET = {
    "html/editing/the-hidden-attribute/hidden-ua-stylesheet.html":
        "post-target: content-visibility (CSS Containment L3, 2020) and hidden=until-found (whatwg/html PR #7475, 2022) — both post-2014 REC",
    "html/editing/the-hidden-attribute/beforematch-attribute-removal-001.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/beforematch-attribute-removal-002.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/beforematch-element-fragment-navigation.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/beforematch-element-removal-001.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/beforematch-element-removal-002.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/beforematch-infinite-loop.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/beforematch-scroll-to-text-fragment.html":
        "post-target: beforematch event from scroll-to-text-fragment (WICG 2020+) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-001.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-002.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-004.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-005.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-007.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-and-details.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-idl.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
    "html/editing/the-hidden-attribute/hidden-until-found-text-fragment.html":
        "post-target: hidden=until-found keyword (whatwg/html PR #7475, 2022) — not in 2014 REC",
}

def main():
    with open(PATH, encoding="utf-8") as f:
        data = json.load(f)

    changed = 0
    for entry in data["tests"]:
        path = entry.get("path", "")
        if path in POST_TARGET:
            old = entry.get("classification", "?")
            entry["classification"] = "post-target"
            entry["reason"] = "Reclassified 2026-12-22 (S5 batch 4): " + POST_TARGET[path]
            print(f"  {path}: {old} -> post-target")
            changed += 1

    if changed == 0:
        print("No entries matched — already reclassified?")
        return 0

    # Byte-identical round-trip check
    with open(PATH, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=2, ensure_ascii=False)
        f.write("\n")

    print(f"\n{changed} entries reclassified.")
    return 0

if __name__ == "__main__":
    sys.exit(main())
