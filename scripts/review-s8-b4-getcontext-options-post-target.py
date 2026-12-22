#!/usr/bin/env python3
"""S8 post-window review (integrator §6 ruling 2026-12-22, item 1): the getContext("2d")
options-conversion entry is post-target.

Ruling (integrator, 2026-12-22): the 2014 REC §4.11.4 references the Canvas 2D Context
specification as it existed at the 2014 snapshot. Modern dictionary members —
`willReadFrequently`, `colorSpace`, `desynchronized` — were added after 2014 and are
post-target. Citation: "Canvas 2D Context dictionary member postdates the 2014 REC's
referenced snapshot." The 2014-era `getContext("2d")` with no options, and the basic
options that existed in 2014 (alpha), remain target.

The single manifest-included entry asserting these members is
`html/semantics/embedded-content/the-canvas-element/2d-getcontext-options.html`. Its one
subtest asserts the five-member conversion order (alpha, colorSpace, "colorSpace
toString", desynchronized, willReadFrequently) on both creation and caching; a 2014-target
engine that converts only the 2014-era options cannot satisfy those order assertions, so
the entry as written binds post-2014 surface and is reclassified post-target entry-level.

The 2014-target behavior remains implemented and pinned: `alpha: false` creates an opaque
backing store (Lite/Scripting/Dom/JsCanvasContext2D.cs, S8 batch 2; pinned in
Lite.Tests/CanvasScriptTests.cs). No modern member is converted by the engine.

Follows the review-script precedent (review-s8-b1-vttcue-post-target.py): clause citation
per entry, script-applied, manifest never hand-edited, idempotent by marker,
formatting-preserving writer, structural invariants checked before write. Default mode is
DRY RUN; `--apply` runs only with the manifest owner's go-ahead (issued 2026-12-22,
post-Integration-Window-1).
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
MARKER = "S8-B4-GCO"
DATE = "2026-12-22"

CITATION = (
    "Canvas 2D Context dictionary member postdates the 2014 REC's referenced snapshot "
    "(integrator §6 ruling 2026-12-22, item 1; REC §4.11.4 references the 2014-era Canvas "
    "2D Context specification)"
)

ENTRY = "html/semantics/embedded-content/the-canvas-element/2d-getcontext-options.html"

REASON_TAIL = (
    "The file's single subtest asserts the five-member conversion order (alpha, colorSpace, "
    "\"colorSpace toString\", desynchronized, willReadFrequently) on both creation and "
    "caching; colorSpace, desynchronized and willReadFrequently were added to the Canvas 2D "
    "Context specification after 2014, so a 2014-target engine converting only the 2014-era "
    "options cannot satisfy the order assertions. The 2014-era getContext(\"2d\") with no "
    "options and the alpha option remain target: alpha:false creates an opaque backing store "
    "(Lite/Scripting/Dom/JsCanvasContext2D.cs, S8 batch 2) and is pinned in "
    "Lite.Tests/CanvasScriptTests.cs; no modern member is converted by the engine. "
    "Reclassified rather than absorbed (truth rules §4.6)."
)


def write_manifest(data: dict) -> None:
    """Rewrite the manifest in the byte shape the repo already carries (BOM + CRLF kept)."""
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


def main() -> int:
    apply = "--apply" in sys.argv
    if not APP_PATH.exists():
        print(f"Missing manifest {APP_PATH}")
        return 2
    data = json.loads(APP_PATH.read_text(encoding="utf-8-sig"))
    by_path = {entry["path"]: entry for entry in data["tests"]}

    entry = by_path.get(ENTRY)
    if entry is None:
        print(f"ERROR: manifest does not hold {ENTRY}")
        return 2
    if MARKER in entry.get("reason", ""):
        print(f"  skip (already {MARKER}): {ENTRY}")
        print("Nothing to do.")
        return 0
    if entry.get("classification") not in ("included", "mixed"):
        print(f"  skip (already {entry.get('classification')}): {ENTRY}")
        print("Nothing to do.")
        return 0

    mode = "APPLY" if apply else "DRY RUN — pass --apply with the manifest owner's go-ahead"
    print(f"S8-B4 getContext-options review {DATE}: 1 entry to reclassify post-target ({mode})")
    print(f"  {entry['classification']} -> post-target: {ENTRY}")
    print(f"      citation: {CITATION}")
    if not apply:
        print("Dry run: manifest untouched.")
        return 0

    entry["classification"] = "post-target"
    entry["reason"] = (
        f"Post-target ({DATE} {MARKER}, integrator §6 ruling item 1): {CITATION}. {REASON_TAIL}"
    )

    # Structural invariants (mirrors scripts/propose-html5-applicability.py's validate()).
    errors: list[str] = []
    seen: set[str] = set()
    counts: dict[str, int] = {}
    for e in data["tests"]:
        path = e.get("path", "")
        if path in seen:
            errors.append(f"duplicate path {path}")
        seen.add(path)
        if e.get("classification") not in (
                "included", "mixed", "unreviewed", "post-target", "regression-only", "profile-excluded"):
            errors.append(f"bad classification on {path}")
        if not e.get("reason", "").strip():
            errors.append(f"empty reason on {path}")
        if e.get("classification") != "mixed" and (
                "assertions" in e or "assertionInventoryComplete" in e):
            errors.append(f"assertion fields on non-mixed {path}")
        counts[e["classification"]] = counts.get(e["classification"], 0) + 1
    if errors:
        for error in errors:
            print(f"SCHEMA ERROR: {error}")
        return 2

    write_manifest(data)
    print(f"Applied: 1 reclassified post-target. "
          f"Manifest now holds {len(data['tests'])} entries: {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
