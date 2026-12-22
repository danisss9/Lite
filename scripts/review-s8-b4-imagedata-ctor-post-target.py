#!/usr/bin/env python3
"""S8 post-window review (integrator §6 ruling 2026-12-22, item 2): entries asserting the
ImageData constructor are post-target.

Ruling (integrator, 2026-12-22): `new ImageData(...)` is post-target — in the 2014 REC,
ImageData objects are created via `CanvasRenderingContext2D.createImageData()`; the
ImageData constructor was added to the HTML specification after 2014. Citation: "ImageData
constructor postdates the 2014 REC; 2014 creation path is createImageData()." The JsImageData
backing type stays (it backs createImageData); the global constructor registration is not
2014-target surface — the pending patch docs/html5-phase/patches/s8-b2-canvas-globals.diff
is amended to drop the ImageData global registration before S3 applies it.

Two manifest-included entries assert `new ImageData(`:

- `the-canvas-element/imagedata.html` — all 7 subtests construct via `new ImageData(...)`
  (width/height validation, exposed attributes, buffer-size validation). Entry-level
  post-target; the subtest names are inventoried in the reason.

- `the-canvas-element/historical.html` — only ONE subtest asserts the constructor
  ("ImageData support for resolution", guarded by `if ('ImageData' in window)`); the other
  21 are historical-absence assertions the §6 ruling did not adjudicate. This entry is
  marked MIXED with a complete subtest inventory (the Event-defaultPrevented.html /
  S8-B3-ERA precedent): the ruled subtest is post-target, the unruled subtests stay
  included with an explicit pending-adjudication reason so no coverage is silently
  dropped and nothing is absorbed. Flags for integrator adjudication (recorded in
  docs/html5-phase/rulings-post-window-1.md): (a) the setup() constructs `new Path2D()` —
  Path2D's era status is UNRULED and the file currently reports 0 subtests because the
  setup throws; (b) the drawSystemFocusRing/drawCustomFocusRing absence assertions bind
  post-2014 removals (drawSystemFocusRing was in the 2014 REC canvas surface); (c) the
  'Path' / bitmaprenderer assertions touch post-2014 surface.

Follows the review-script precedent: citation per entry, script-applied, manifest never
hand-edited, idempotent by marker, formatting-preserving writer, structural invariants
checked before write. Default mode is DRY RUN; `--apply` runs only with the manifest
owner's go-ahead (issued 2026-12-22, post-Integration-Window-1).
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
MARKER = "S8-B4-IDC"
DATE = "2026-12-22"

CANVAS = "html/semantics/embedded-content/the-canvas-element/"

CITATION = (
    "ImageData constructor postdates the 2014 REC; 2014 creation path is createImageData() "
    "(integrator §6 ruling 2026-12-22, item 2)"
)

IMAGEDATA_SUBTESTS = [
    "ImageData(w, h), width cannot be 0",
    "ImageData(w, h), height cannot be 0",
    "ImageData(w, h), exposed attributes check",
    "ImageData(buffer, w), the buffer size must be a multiple of 4",
    "ImageData(buffer, w), buffer size must be a multiple of the image width",
    "ImageData(buffer, w, h), buffer.length == 4 * w * h must be true",
    "ImageData(buffer, w, opt h), exposed attributes check",
]

# historical.html subtest names, derived statically from the file as written: the t()
# helper names each subtest `<ObjectName> support for <member>` with ObjectName taken from
# String(obj) ("[object CanvasRenderingContext2D]" etc.); the three inline test() calls
# carry literal names.
HISTORICAL_SUBTESTS = [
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
HISTORICAL_RULED_POST_TARGET = {"ImageData support for resolution"}

UNRULED_REASON = (
    "historical-absence assertion not adjudicated by the 2026-12-22 §6 ruling; retained as "
    "included pending integrator era adjudication (docs/html5-phase/rulings-post-window-1.md) "
    "so no coverage is silently dropped"
)

POST_TARGET_REASON = (
    CITATION + ". The subtest constructs `new ImageData(1, 1)` to assert the absent "
    "'resolution' member; on a 2014-target engine the ImageData global is not exposed, so "
    "the guard skips — but the entry as written binds the post-2014 constructor surface. "
    "Reclassified rather than absorbed (truth rules §4.6)"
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


def invariants(data: dict) -> list[str]:
    """Structural invariants (mirrors propose-html5-applicability.py's validate(), extended
    for the mixed assertion inventory)."""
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
        if e.get("classification") == "mixed":
            if e.get("assertionInventoryComplete") is not True or not e.get("assertions"):
                errors.append(f"mixed entry without complete inventory on {path}")
    return errors


def main() -> int:
    apply = "--apply" in sys.argv
    if not APP_PATH.exists():
        print(f"Missing manifest {APP_PATH}")
        return 2
    data = json.loads(APP_PATH.read_text(encoding="utf-8-sig"))
    by_path = {entry["path"]: entry for entry in data["tests"]}

    planned: list[tuple[str, dict]] = []  # (path, new entry fields)

    # 1. imagedata.html — entry-level post-target (all 7 subtests construct via the ctor).
    path = CANVAS + "imagedata.html"
    entry = by_path.get(path)
    if entry is None:
        print(f"ERROR: manifest does not hold {path}")
        return 2
    if MARKER in entry.get("reason", ""):
        print(f"  skip (already {MARKER}): {path}")
    elif entry.get("classification") not in ("included", "mixed"):
        print(f"  skip (already {entry.get('classification')}): {path}")
    else:
        reason = (
            f"Post-target ({DATE} {MARKER}, integrator §6 ruling item 2): {CITATION}. All "
            f"{len(IMAGEDATA_SUBTESTS)} subtests construct via `new ImageData(...)`: "
            + "; ".join(IMAGEDATA_SUBTESTS)
            + ". The JsImageData backing type is retained for createImageData() (ruling); "
            "the global constructor registration is not 2014-target surface — "
            "docs/html5-phase/patches/s8-b2-canvas-globals.diff is amended to drop it before "
            "S3 applies. Reclassified rather than absorbed (truth rules §4.6)."
        )
        planned.append((path, {"classification": "post-target", "reason": reason}))
        print(f"  {entry['classification']} -> post-target: {path} (all {len(IMAGEDATA_SUBTESTS)} subtests)")

    # 2. historical.html — mixed with complete subtest inventory (one ruled subtest).
    path = CANVAS + "historical.html"
    entry = by_path.get(path)
    if entry is None:
        print(f"ERROR: manifest does not hold {path}")
        return 2
    if MARKER in entry.get("reason", ""):
        print(f"  skip (already {MARKER}): {path}")
    elif entry.get("classification") not in ("included", "mixed"):
        print(f"  skip (already {entry.get('classification')}): {path}")
    else:
        assertions = [
            {"name": name,
             "classification": "post-target" if name in HISTORICAL_RULED_POST_TARGET else "included",
             "reason": POST_TARGET_REASON if name in HISTORICAL_RULED_POST_TARGET else UNRULED_REASON}
            for name in HISTORICAL_SUBTESTS
        ]
        post = [a["name"] for a in assertions if a["classification"] == "post-target"]
        note = (
            f" Era split ({DATE} {MARKER}, integrator §6 ruling item 2): "
            f"{len(post)} of {len(assertions)} subtests are post-target — {CITATION}. "
            f"Post-target subtests: {'; '.join(post)}. The other {len(assertions) - len(post)} "
            "subtests are historical-absence assertions the ruling did not adjudicate; they "
            "stay included with a pending-adjudication reason (flags: Path2D setup dependency "
            "— era status unruled, file currently reports 0 subtests because setup throws; "
            "drawSystemFocusRing/drawCustomFocusRing absence binds post-2014 removals; "
            "'Path'/bitmaprenderer touch post-2014 surface — see "
            "docs/html5-phase/rulings-post-window-1.md)."
        )
        planned.append((path, {
            "classification": "mixed",
            "reason": entry.get("reason", "") + note,
            "assertionInventoryComplete": True,
            "assertions": assertions,
        }))
        print(f"  {entry['classification']} -> mixed: {path} ({len(assertions)} subtests inventoried, {len(post)} post-target)")
        for name in post:
            print(f"      post-target: {name}")

    if not planned:
        print("Nothing to do.")
        return 0

    mode = "APPLY" if apply else "DRY RUN — pass --apply with the manifest owner's go-ahead"
    print(f"S8-B4 ImageData-ctor review {DATE}: {len(planned)} entries to reclassify ({mode})")
    if not apply:
        print("Dry run: manifest untouched.")
        return 0

    for path, fields in planned:
        by_path[path].update(fields)

    errors = invariants(data)
    if errors:
        for error in errors:
            print(f"SCHEMA ERROR: {error}")
        return 2

    write_manifest(data)
    counts: dict[str, int] = {}
    for e in data["tests"]:
        counts[e["classification"]] = counts.get(e["classification"], 0) + 1
    print(f"Applied: {len(planned)} entries reclassified. "
          f"Manifest now holds {len(data['tests'])} entries: {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
