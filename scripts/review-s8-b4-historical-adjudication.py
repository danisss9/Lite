#!/usr/bin/env python3
"""S8 post-window review, second pass (integrator adjudications 2026-12-22): final
classifications for the-canvas-element/historical.html's mixed subtest inventory.

The entry was marked mixed by review-s8-b4-imagedata-ctor-post-target.py (marker S8-B4-IDC)
with 21 subtests carried "included pending adjudication". The integrator's adjudications
rule them now:

- "CanvasRenderingContext2D support for drawSystemFocusRing" -> POST-TARGET. Ruling:
  drawSystemFocusRing WAS in the 2014 REC canvas surface; the WPT assertion that it is
  absent tests the post-2014 removal, not 2014 behavior. (The 2014 obligation that it
  EXISTS is an engine gap — drawSystemFocusRing/drawCustomFocusRing are not implemented in
  Lite/Scripting/Dom/JsCanvasContext2D.cs — tracked as engine work in
  docs/html5-phase/rulings-post-window-1.md §4, not a reclassification.)
- "CanvasRenderingContext2D support for drawCustomFocusRing" -> POST-TARGET. Same removal
  (the file's own comment groups both under whatwg/html commit ff07c6d, "dropped/renamed");
  ruled together with drawSystemFocusRing — flagged here so the integrator can split it if
  intended otherwise.
- "ImageBitmapRenderingContext support for transferImageBitmap" -> POST-TARGET. Ruling:
  ImageBitmapRenderingContext was added to the Canvas 2D spec in 2015+.
- The four Path-related subtests ("Window support for Path", "Path2D support for
  addPathByStrokingPath", "Path2D support for addText", "Path2D support for
  addPathByStrokingText") -> INCLUDED, 2014-target. Ruling: CanvasPath methods were in the
  2014 Canvas 2D CR (the W3C Candidate Recommendation of August 2014 that REC §4.11.4
  references). Citation basis: CR-2014 (the pinned snapshot is not fetchable from this
  environment — w3.org blocks automated access; recorded per the integrator's instruction).
- The remaining 14 subtests (pre-2014-removal absence assertions + the
  CanvasRenderingContext2D-constructors TypeError assertion) -> INCLUDED, 2014-target-
  consistent as written; the adjudications did not object.

"ImageData support for resolution" remains post-target (S8-B4-IDC, §6 item 2).

The subtest-level mixed instrument itself was APPROVED by the integrator ("more precise
than the entry-level letter… exists exactly for this case"); the override reason is
documented in docs/html5-phase/rulings-post-window-1.md §2.

Idempotent by marker (S8-B4-HIST). Default mode is DRY RUN; --apply performs the update.
The adjudication message is the go-ahead for this apply.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
MARKER = "S8-B4-HIST"
DATE = "2026-12-22"

ENTRY = "html/semantics/embedded-content/the-canvas-element/historical.html"

CR2014 = (
    "Canvas 2D Context W3C Candidate Recommendation, August 2014 — the specification REC "
    "§4.11.4 references for 2D context APIs (citation basis CR-2014; the pinned snapshot is "
    "not fetchable from this environment, w3.org blocks automated access)"
)

POST_TARGET = {
    "CanvasRenderingContext2D support for drawSystemFocusRing": (
        "drawSystemFocusRing was in the 2014 REC canvas surface; this absence assertion "
        "tests the post-2014 removal, not 2014 behavior (integrator adjudication "
        f"{DATE}). The 2014 obligation that it exists is an engine gap — not implemented in "
        "Lite/Scripting/Dom/JsCanvasContext2D.cs — tracked in "
        "docs/html5-phase/rulings-post-window-1.md §4"
    ),
    "CanvasRenderingContext2D support for drawCustomFocusRing": (
        "removed together with drawSystemFocusRing (the file groups both under whatwg/html "
        f"commit ff07c6d); ruled post-target with it (integrator adjudication {DATE}) — "
        "flagged so the integrator can split it if intended otherwise"
    ),
    "ImageBitmapRenderingContext support for transferImageBitmap": (
        "ImageBitmapRenderingContext was added to the Canvas 2D spec in 2015+; the "
        f"bitmaprenderer context is post-2014 surface (integrator adjudication {DATE})"
    ),
}

PATH_INCLUDED = {
    "Window support for Path",
    "Path2D support for addPathByStrokingPath",
    "Path2D support for addText",
    "Path2D support for addPathByStrokingText",
}

PATH_REASON = (
    "2014-target per integrator adjudication " + DATE + ": CanvasPath methods were in the "
    + CR2014
)

STANDING_INCLUDED_REASON = (
    "2014-target-consistent as written: absence assertion for a member removed before the "
    "2014 REC, or (CanvasRenderingContext2D constructors) the illegal-constructor "
    "TypeError the 2014 surface also produces; unopposed by the " + DATE + " adjudications"
)

IMAGEDATA_REASON = (
    "ImageData constructor postdates the 2014 REC; 2014 creation path is createImageData() "
    "(integrator §6 ruling 2026-12-22, item 2; marker S8-B4-IDC)"
)

SUBTESTS = [
    "Canvas support for supportsContext",
    "Canvas support for probablySupportsContext",
    "CanvasRenderingContext2D support for width",
    "CanvasRenderingContext2D support for height",
    "Canvas support for setContext",
    "Canvas support for transferControlToProxy",
    "Window support for CanvasProxy",
    "Canvas support for commit",
    "CanvasRenderingContext2D constructors",
    "Path2D support for addPathByStrokingPath",
    "Path2D support for addText",
    "Path2D support for addPathByStrokingText",
    "ImageBitmapRenderingContext support for transferImageBitmap",
    "Window support for Path",
    "Canvas support for toDataURLHD",
    "Canvas support for toBlobHD",
    "CanvasRenderingContext2D support for createImageDataHD",
    "CanvasRenderingContext2D support for getImageDataHD",
    "CanvasRenderingContext2D support for putImageDataHD",
    "ImageData support for resolution",
    "CanvasRenderingContext2D support for drawSystemFocusRing",
    "CanvasRenderingContext2D support for drawCustomFocusRing",
]


def classify(name: str) -> tuple[str, str]:
    if name == "ImageData support for resolution":
        return "post-target", IMAGEDATA_REASON
    if name in POST_TARGET:
        return "post-target", POST_TARGET[name]
    if name in PATH_INCLUDED:
        return "included", PATH_REASON
    return "included", STANDING_INCLUDED_REASON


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
    if entry.get("classification") != "mixed" or "S8-B4-IDC" not in entry.get("reason", ""):
        print(f"ERROR: expected {ENTRY} to be mixed from S8-B4-IDC, found "
              f"{entry.get('classification')}")
        return 2

    assertions = []
    for name in SUBTESTS:
        classification, reason = classify(name)
        assertions.append({"name": name, "classification": classification, "reason": reason})
    post = [a["name"] for a in assertions if a["classification"] == "post-target"]

    note = (
        f" Adjudications applied ({DATE} {MARKER}): {len(post)} of {len(assertions)} subtests "
        f"post-target ({'; '.join(post)}); the four Path-related subtests ruled 2014-target "
        f"({CR2014}); the remaining pre-2014-removal absence assertions stay included. The "
        "subtest-level mixed instrument was approved by the integrator as more precise than "
        "the entry-level letter (docs/html5-phase/rulings-post-window-1.md §2). Path2D ruled "
        "2014-target — registration un-held in "
        "docs/html5-phase/patches/s8-b4-path2d-global.diff."
    )

    mode = "APPLY" if apply else "DRY RUN"
    print(f"S8-B4 historical adjudication {DATE}: {len(assertions)} subtests, "
          f"{len(post)} post-target ({mode})")
    for a in assertions:
        if a["classification"] == "post-target":
            print(f"      post-target: {a['name']}")
    if not apply:
        print("Dry run: manifest untouched.")
        return 0

    entry["reason"] = entry.get("reason", "") + note
    entry["assertions"] = assertions
    entry["assertionInventoryComplete"] = True

    # Structural invariants.
    errors: list[str] = []
    seen: set[str] = set()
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
        if e.get("classification") == "mixed" and (
                e.get("assertionInventoryComplete") is not True or not e.get("assertions")):
            errors.append(f"mixed entry without complete inventory on {path}")
    if errors:
        for error in errors:
            print(f"SCHEMA ERROR: {error}")
        return 2

    write_manifest(data)
    counts: dict[str, int] = {}
    for e in data["tests"]:
        counts[e["classification"]] = counts.get(e["classification"], 0) + 1
    print(f"Applied: {ENTRY} inventory finalized ({len(post)} post-target of "
          f"{len(assertions)}). Manifest: {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
